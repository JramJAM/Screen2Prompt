using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ScreenToPrompt;

// Use only the foreground browser's accessibility controls. Never inspect browser profiles.
internal sealed class BrowserTarget(string? url, Dispatcher ui, CancellationToken cancel) : IBrowserTarget, IDisposable
{
    private readonly DesktopSession? desktop = url == null ? new() : null;
    private nint window;
    private AutomationElement? attachment;
    private AutomationElement? document, editor, addressBar;
    private InvokePattern? submit;
    private uint clipboard;
    internal enum Browser { Unsupported, Chromium, Brave, Firefox }

    public string? Problem { get; private set; }
    private bool promptAttempted, imageAttempted, submitted;

    internal static Browser Identify(string? file)
    {
        if (string.IsNullOrEmpty(file)) return Browser.Unsupported;
        foreach (var location in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            string root = Environment.GetFolderPath(location);
            if (root.Length == 0) continue;
            bool Matches(string relative) => file.Equals(Path.Combine(root, relative), StringComparison.OrdinalIgnoreCase);
            if (Matches(@"Microsoft\Edge\Application\msedge.exe") || Matches(@"Google\Chrome\Application\chrome.exe"))
                return Browser.Chromium;
            if (Matches(@"BraveSoftware\Brave-Browser\Application\brave.exe")) return Browser.Brave;
            if (Matches(@"Mozilla Firefox\firefox.exe")) return Browser.Firefox;
        }
        return Browser.Unsupported;
    }

    private static bool RichEditor(string classes) => classes.Split(' ').Contains("ProseMirror", StringComparer.Ordinal);

    internal static string EditorText(string text, string classes)
    {
        // A single empty ProseMirror paragraph (<p><br></p>) can expose one line break.
        text = text.ReplaceLineEndings("\n");
        return text == "\n" && RichEditor(classes) ? "" : text;
    }

    internal static bool EditorMatches(string id, string classes) =>
        id is "prompt-textarea" or "mobile-composer-prompt" ||
        (id.Length == 0 && RichEditor(classes));

    private PageState Stop(string reason, PageState state = PageState.Blocked)
    {
        Problem = reason;
        return state;
    }

    private PageState Wait(string reason) => Stop(reason, window == 0 ? PageState.Waiting : PageState.Blocked);

    private static bool InBrowserChrome(AutomationElement control, AutomationElement root)
    {
        for (var parent = TreeWalker.RawViewWalker.GetParent(control); parent != null;
             parent = TreeWalker.RawViewWalker.GetParent(parent))
        {
            if (parent.Current.ControlType == ControlType.Document) return false;
            if (Automation.Compare(root, parent)) return true;
        }
        return false;
    }

    private AutomationElement? FindForm(AutomationElement input, AutomationElement page)
    {
        for (var parent = TreeWalker.RawViewWalker.GetParent(input); parent != null;
             parent = TreeWalker.RawViewWalker.GetParent(parent))
        {
            if (Automation.Compare(parent, page) || parent.Current.ControlType == ControlType.Document) break;
            if (parent.Current.LocalizedControlType == "form" ||
                (desktop != null && parent.Current.LocalizedControlType == "region" && parent.Current.Name == "Conversation"))
                return parent;
        }
        return null;
    }

    internal static string? Value(AutomationElement e) =>
        e.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) ? ((ValuePattern)pattern).Current.Value : null;

    private static IEnumerable<AutomationElement> Visible(AutomationElement parent, System.Windows.Automation.Condition condition) =>
        parent.FindAll(TreeScope.Descendants, condition).Cast<AutomationElement>().Where(e => !e.Current.IsOffscreen);

    private static PropertyCondition Role(ControlType type) => new(AutomationElement.ControlTypeProperty, type);

    public PageState Check(string expected)
    {
        cancel.ThrowIfCancellationRequested();
        submit = null;
        Problem = null;
        var hwnd = GetForegroundWindow();
        if (submitted || (window != 0 && window != hwnd)) return Stop("The active browser window changed.");
        if (hwnd == 0) return Wait("Keep the new ChatGPT tab in front.");
        var root = AutomationElement.FromHandle(hwnd);
        using var process = Process.GetProcessById(root.Current.ProcessId);
        AutomationElement page;
        AutomationElement? address = null;
        if (url == null)
        {
            if (!DesktopChat.Trusted(process) || root.Current.ClassName != "Chrome_WidgetWin_1")
                return Wait("Keep the installed ChatGPT desktop app in front.");
            var docs = Visible(root, Role(ControlType.Document)).ToArray();
            if (docs.Length != 1 || docs[0].Current.AutomationId != "RootWebArea")
                return Wait("Open the main ChatGPT desktop window and close any dialogs.");
            page = docs[0];
            var state = desktop!.Check(page, () => !cancel.IsCancellationRequested && GetForegroundWindow() == hwnd);
            if (desktop.Started) window = hwnd;
            if (state != PageState.Empty) return Stop(desktop.Problem, state);
        }
        else
        {
            var browser = Identify(process.MainModule?.FileName);
            if (browser == Browser.Unsupported)
                return Wait("Keep the new tab in front in Brave, Firefox, Chrome or Edge installed under Program Files.");

            var addressCondition = browser switch
            {
                Browser.Brave => new PropertyCondition(AutomationElement.ClassNameProperty, "BraveOmniboxViewViews"),
                Browser.Firefox => new PropertyCondition(AutomationElement.AutomationIdProperty, "urlbar-input"),
                _ => new PropertyCondition(AutomationElement.ClassNameProperty, "OmniboxViewViews")
            };
            var bars = Visible(root, addressCondition).Where(e => InBrowserChrome(e, root)).ToArray();
            if (bars.Length != 1 || bars[0].Current.HasKeyboardFocus)
                return Wait("Could not verify the browser address bar. Leave the new tab active with the address bar unfocused.");
            address = bars[0];
            if (addressBar != null && !Automation.Compare(addressBar, address)) return Stop("The browser address bar changed.");
            if (!BrowserHandoff.AddressMatches(url, Value(address)))
                return Wait("Could not verify the new ChatGPT address. Keep the original new tab open.");
            var docs = Visible(root, Role(ControlType.Document)).ToArray();
            if (docs.Length != 1 || !BrowserHandoff.Match(url, Value(address), Value(docs[0])))
                return Wait("Could not verify the ChatGPT page. Keep the new tab visible and allow it to finish loading.");
            page = docs[0];
            if (document != null && !Automation.Compare(document, page)) return Stop("The chat page changed.");
            if (browser == Browser.Firefox ? page.Current.AutomationId.Length != 0 : page.Current.AutomationId != "RootWebArea")
                return Stop("Could not verify the browser document.");
        }

        var fields = Visible(page, Role(ControlType.Edit))
            .Where(e => EditorMatches(e.Current.AutomationId, e.Current.ClassName)).ToArray();
        if (fields.Length == 0 && desktop != null && editor == null)
            return Stop("Waiting for a new ChatGPT editor.", PageState.Waiting);
        if (fields.Length != 1)
            return Wait("Could not find one ChatGPT editor. Sign in and close any dialogs.");
        var input = fields[0];
        if (desktop != null && !desktop.NewEditor(input))
            return Stop("The desktop app did not create a fresh composer.");
        if (editor != null && !Automation.Compare(editor, input)) return Stop("The chat editor changed.");
        if (!input.Current.IsEnabled || input.Current.IsPassword || Value(input) is not string text)
            return Wait("The chat editor is unavailable. Check your sign-in.");
        text = EditorText(text, input.Current.ClassName);
        if (text != expected)
        {
            if (expected.Length > 0 && text.Length == 0 && !imageAttempted)
                return Stop("The browser has not confirmed the prompt.", PageState.PendingPrompt);
            return Stop("The chat already has a draft or its text changed. No text was overwritten.");
        }

        var form = FindForm(input, page);
        if (form == null && (desktop != null || input.Current.AutomationId.Length == 0))
            return Wait("Could not verify the chat form. Check that ChatGPT is using English controls.");
        var controls = Visible(page, new OrCondition(Role(ControlType.Button), Role(ControlType.ProgressBar),
            Role(ControlType.Window))).ToArray();
        int attachments = 0, senders = 0;
        bool uploading = false, attachAction = false;
        foreach (var item in controls)
        {
            var info = item.Current;
            string name = info.Name;
            if (info.ControlType == ControlType.Window || name is "Log in" or "Sign up" or "Sign up for free")
                return Stop("Sign in to ChatGPT and close any dialogs before capturing.");
            if (name == "Copy response" || name.StartsWith("Edit message", StringComparison.OrdinalIgnoreCase)
                || info.AutomationId.StartsWith("conversation-turn-", StringComparison.Ordinal))
                return Stop("The tab already contains a conversation.");
            if (info.ControlType == ControlType.ProgressBar) uploading = true;
            if (info.ControlType != ControlType.Button) continue;
            bool add = name is "Add files and more" or "Attach files" or "Add photos & files" or "Upload files";
            bool remove = name.StartsWith("Remove attachment", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Remove image", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Remove file", StringComparison.OrdinalIgnoreCase) || name == "Remove";
            bool send = name is "Send message" or "Send prompt" or "Send";
            if (!add && !remove && !send) continue;
            if (form != null && (FindForm(item, page) is not { } owner || !Automation.Compare(form, owner)))
                return Stop("Found a chat action outside the active composer.");
            if (add) attachAction = true;
            if (remove)
            {
                if (desktop != null)
                {
                    if (!imageAttempted || (attachment != null && !Automation.Compare(attachment, item)))
                        return Stop("The desktop attachment changed.");
                    attachment = item;
                }
                attachments++;
            }
            if (send)
            {
                senders++;
                if (info.IsEnabled && item.TryGetCurrentPattern(InvokePattern.Pattern, out var action))
                    submit = (InvokePattern)action;
            }
        }
        if (attachment != null && attachments == 0) return Stop("ChatGPT removed the attachment.");
        if (!attachAction) return Wait("Could not verify ChatGPT's attachment controls. Check sign-in and site language.");
        if (attachments > 1 || senders > 1 || (expected.Length == 0 && attachments != 0))
            return Stop("The chat has an existing attachment or ambiguous controls.");
        if (GetForegroundWindow() != hwnd) return Stop("The browser lost focus.");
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
        if (promptAttempted || Check("") != PageState.Empty || editor == null) return false;
        promptAttempted = true;
        editor.SetFocus();
        if (Check("") != PageState.Empty || !Focused()) return false;
        // Chromium SetValue can change visible text without firing the input event
        // used by the rich-text editor. A single plain-text paste updates both.
        if (RichEditor(editor.Current.ClassName))
            return PasteOnce("", data => data.SetText(prompt, TextDataFormat.UnicodeText));
        if (!editor.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) ||
            ((ValuePattern)pattern).Current.IsReadOnly) return false;
        ((ValuePattern)pattern).SetValue(prompt);
        return true;
    }

    private bool Focused() => !cancel.IsCancellationRequested && editor != null &&
        document != null && (url == null ? desktop!.StillSelected(document) :
            addressBar != null && BrowserHandoff.Match(url, Value(addressBar), Value(document))) &&
        Automation.Compare(editor, AutomationElement.FocusedElement) && GetForegroundWindow() == window;

    public bool PasteImage(string prompt, byte[] image)
    {
        if (imageAttempted || Check(prompt) != PageState.Empty || !Focused()) return false;
        imageAttempted = true;
        return PasteOnce(prompt, data =>
        {
            using var stream = new MemoryStream(image);
            data.SetImage(BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
        });
    }

    private bool PasteOnce(string expected, Action<DataObject> populate)
    {
        uint previous = clipboard;
        clipboard = ui.Invoke(() =>
        {
            cancel.ThrowIfCancellationRequested();
            var data = new DataObject();
            populate(data);
            data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream([1, 0, 0, 0]));
            data.SetData("CanIncludeInClipboardHistory", new MemoryStream([0, 0, 0, 0]));
            data.SetData("CanUploadToCloudClipboard", new MemoryStream([0, 0, 0, 0]));
            if (previous != 0 && previous != GetClipboardSequenceNumber()) return 0u;
            Clipboard.SetDataObject(data, true);
            return GetClipboardSequenceNumber();
        });
        if (clipboard == 0 || Check(expected) != PageState.Empty || !Focused() ||
            GetClipboardSequenceNumber() != clipboard) return false;
        foreach (int key in new[] { 0x10, 0x11, 0x12, 0x5b, 0x5c, 0x56 })
            if (GetAsyncKeyState(key) < 0) return false;
        // One paste per item. Submission uses a specific UIA button, never Enter.
        KeyInput[] keys = [new(0x11, 0), new(0x56, 0), new(0x56, 2), new(0x11, 2)];
        return GetForegroundWindow() == window && !cancel.IsCancellationRequested && GetClipboardSequenceNumber() == clipboard &&
            SendInput(4, keys, Marshal.SizeOf<KeyInput>()) == 4;
    }

    public bool Send(string prompt)
    {
        if (Check(prompt) != PageState.Ready || submit == null || !Focused()) return false;
        submitted = true;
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
