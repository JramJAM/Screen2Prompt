using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ScreenToBotCheck;

// Use only the foreground browser's accessibility controls. Never inspect browser profiles.
internal sealed class BrowserTarget(string url, Dispatcher ui, CancellationToken cancel) : IBrowserTarget, IDisposable
{
    private nint window;
    private AutomationElement? document, editor, addressBar;
    private InvokePattern? submit;
    private uint clipboard;
    private static readonly string[] Editors = ["prompt-textarea", "mobile-composer-prompt"];

    private static bool TrustedProcess(int pid)
    {
        using var process = Process.GetProcessById(pid);
        string? file = process.MainModule?.FileName;
        if (file == null) return false;
        foreach (var location in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            string root = Environment.GetFolderPath(location);
            if (file.Equals(Path.Combine(root, @"Microsoft\Edge\Application\msedge.exe"), StringComparison.OrdinalIgnoreCase) ||
                file.Equals(Path.Combine(root, @"Google\Chrome\Application\chrome.exe"), StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static string? Value(AutomationElement e) =>
        e.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) ? ((ValuePattern)pattern).Current.Value : null;

    private static IEnumerable<AutomationElement> Visible(AutomationElement parent, System.Windows.Automation.Condition condition) =>
        parent.FindAll(TreeScope.Descendants, condition).Cast<AutomationElement>().Where(e => !e.Current.IsOffscreen);

    private static PropertyCondition Role(ControlType type) => new(AutomationElement.ControlTypeProperty, type);

    public PageState Check(string expected)
    {
        cancel.ThrowIfCancellationRequested();
        submit = null;
        var hwnd = GetForegroundWindow();
        if (window != 0 && window != hwnd) return PageState.Blocked;
        if (hwnd == 0) return PageState.Waiting;
        var root = AutomationElement.FromHandle(hwnd);
        if (!TrustedProcess(root.Current.ProcessId)) return PageState.Waiting;
        var address = Visible(root, new PropertyCondition(AutomationElement.ClassNameProperty, "OmniboxViewViews")).SingleOrDefault();
        if (address == null || address.Current.HasKeyboardFocus) return PageState.Waiting;
        if (Value(address) is not string link || (link != url && link != url["https://".Length..])) return PageState.Waiting;
        var docs = Visible(root, Role(ControlType.Document)).ToArray();
        if (docs.Length != 1 || !BrowserHandoff.Match(url, Value(address), Value(docs[0]))) return PageState.Waiting;
        var page = docs[0];
        if (document != null && !Automation.Compare(document, page)) return PageState.Blocked;
        if (page.Current.AutomationId != "RootWebArea") return PageState.Blocked;
        var fields = Visible(page, Role(ControlType.Edit)).Where(e => Editors.Contains(e.Current.AutomationId)).ToArray();
        if (fields.Length != 1) return PageState.Waiting;
        var input = fields[0];
        if (editor != null && !Automation.Compare(editor, input)) return PageState.Blocked;
        if (!input.Current.IsEnabled || input.Current.IsPassword ||
            Value(input)?.ReplaceLineEndings("\n") != expected) return PageState.Blocked;

        var controls = Visible(page, new OrCondition(Role(ControlType.Button), Role(ControlType.ProgressBar),
            Role(ControlType.Window))).ToArray();
        int attachments = 0, senders = 0;
        bool uploading = false, attachAction = false;
        foreach (var item in controls)
        {
            var info = item.Current;
            string name = info.Name;
            if (info.ControlType == ControlType.Window || name is "Log in" or "Sign up" or "Sign up for free" or "Copy response"
                || name.StartsWith("Edit message", StringComparison.OrdinalIgnoreCase)
                || info.AutomationId.StartsWith("conversation-turn-", StringComparison.Ordinal)) return PageState.Blocked;
            if (info.ControlType == ControlType.ProgressBar) uploading = true;
            if (info.ControlType != ControlType.Button) continue;
            if (name is "Add files and more" or "Attach files" or "Add photos & files" or "Upload files") attachAction = true;
            if (name.StartsWith("Remove attachment", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Remove image", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Remove file", StringComparison.OrdinalIgnoreCase)) attachments++;
            if (name is "Send message" or "Send prompt" or "Send")
            {
                senders++;
                if (info.IsEnabled && item.TryGetCurrentPattern(InvokePattern.Pattern, out var action))
                    submit = (InvokePattern)action;
            }
        }
        if (!attachAction) return PageState.Waiting;
        if (attachments > 1 || senders > 1 || GetForegroundWindow() != hwnd) return PageState.Blocked;
        window = hwnd;
        addressBar = address;
        document = page;
        editor = input;
        if (uploading) return PageState.Uploading;
        if (attachments == 0) return PageState.Empty;
        return submit == null ? PageState.Uploading : PageState.Ready;
    }

    public bool SetPrompt(string prompt)
    {
        if (Check("") != PageState.Empty || editor == null) return false;
        editor.SetFocus();
        if (Check("") != PageState.Empty || !Focused() ||
            !editor.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern)) return false;
        ((ValuePattern)pattern).SetValue(prompt);
        return true;
    }

    private bool Focused() => !cancel.IsCancellationRequested && editor != null &&
        document != null && addressBar != null && BrowserHandoff.Match(url, Value(addressBar), Value(document)) &&
        Automation.Compare(editor, AutomationElement.FocusedElement) && GetForegroundWindow() == window;

    public bool PasteImage(string prompt, byte[] image)
    {
        if (Check(prompt) != PageState.Empty || !Focused()) return false;
        ui.Invoke(() =>
        {
            cancel.ThrowIfCancellationRequested();
            using var stream = new MemoryStream(image);
            var data = new DataObject();
            data.SetImage(BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
            data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream([1, 0, 0, 0]));
            data.SetData("CanIncludeInClipboardHistory", new MemoryStream([0, 0, 0, 0]));
            data.SetData("CanUploadToCloudClipboard", new MemoryStream([0, 0, 0, 0]));
            Clipboard.SetDataObject(data, true);
            clipboard = GetClipboardSequenceNumber();
        });
        if (Check(prompt) != PageState.Empty || !Focused() || clipboard == 0 ||
            GetClipboardSequenceNumber() != clipboard) return false;
        foreach (int key in new[] { 0x10, 0x11, 0x12, 0x5b, 0x5c, 0x56 })
            if (GetAsyncKeyState(key) < 0) return false;
        // One paste only. Submission uses a specific UIA button, never Enter.
        KeyInput[] keys = [new(0x11, 0), new(0x56, 0), new(0x56, 2), new(0x11, 2)];
        return GetForegroundWindow() == window && !cancel.IsCancellationRequested && GetClipboardSequenceNumber() == clipboard &&
            SendInput(4, keys, Marshal.SizeOf<KeyInput>()) == 4;
    }

    public bool Send(string prompt)
    {
        if (Check(prompt) != PageState.Ready || submit == null || !Focused()) return false;
        submit.Invoke();
        return true;
    }

    public void Dispose()
    {
        if (clipboard == 0 || ui.HasShutdownStarted) return;
        ui.Invoke(() =>
        {
            try { if (GetClipboardSequenceNumber() == clipboard) Clipboard.Clear(); }
            catch (COMException) { /* Clipboard is locked by another application. */ }
        });
    }

    // Win64 INPUT has a 32-byte union aligned to eight bytes.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct KeyInput
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(12)] public uint Flags;
        internal KeyInput(ushort key, uint flags) { Type = 1; Key = key; Flags = flags; }
    }

    [DllImport("user32")] private static extern nint GetForegroundWindow();
    [DllImport("user32")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] private static extern uint GetClipboardSequenceNumber();
    [DllImport("user32")] private static extern uint SendInput(uint count, KeyInput[] inputs, int size);
}
