using System.Diagnostics;
using System.Text.Json;
using Gtk;

namespace ScreenToPrompt;

// The helper only receives commands over private pipes. No prompt, image or URL on its command line.
internal sealed class LinuxBrowserTarget(TransferClipboard clipboard, Process helper, CancellationToken token) : IBrowserTarget
{
    private bool attemptedSend;
    public string? Problem { get; private set; }

    internal static async Task<string> Transfer(Window owner, string prompt, byte[] png)
    {
        string url = BrowserHandoff.FreshUrl();
        const string unavailable = "Browser accessibility unavailable. ";
        try
        {
            if (!Gtk.Global.ShowUriOnWindow(owner, url, Gtk.Global.CurrentEventTime))
                return "Could not open ChatGPT. Open a new chat and copy the image and prompt manually.";
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var token = deadline.Token;
            var selection = new TransferClipboard(owner);
            return await Task.Run(async () =>
            {
                var start = new ProcessStartInfo("/usr/bin/python3")
                {
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    ArgumentList = { "-I", "-B", Path.Combine(AppContext.BaseDirectory, "browser.py") }
                };
                using var helper = Process.Start(start)!;
                void Stop()
                {
                    try { if (!helper.HasExited) helper.Kill(); }
                    catch (InvalidOperationException) { }
                }
                using var cancel = token.Register(Stop);
                var target = new LinuxBrowserTarget(selection, helper, token);
                try
                {
                    if (target.Command("start", url) != "OK") return unavailable + BrowserHandoff.Manual;
                    return await BrowserHandoff.Transfer(target, prompt, png, token);
                }
                catch
                {
                    return target.attemptedSend ? "Send could not be confirmed. Check ChatGPT before doing anything else." :
                        unavailable + BrowserHandoff.Manual;
                }
                finally { Stop(); }
            });
        }
        catch { return unavailable + BrowserHandoff.Manual; }
    }

    private string Command(string operation, string value)
    {
        token.ThrowIfCancellationRequested();
        if (clipboard.Lost) return "Blocked";
        helper.StandardInput.WriteLine(JsonSerializer.Serialize(new[] { operation, value }));
        helper.StandardInput.Flush();
        string result = helper.StandardOutput.ReadLine() ?? throw new IOException();
        if (result == "Confirm")
        {
            if (operation is not ("prompt" or "image" or "send") ||
                !OnGtk(() => clipboard.Owned && (operation != "send" || clipboard.Served))) return "Blocked";
            helper.StandardInput.WriteLine("OK");
            helper.StandardInput.Flush();
            result = helper.StandardOutput.ReadLine() ?? throw new IOException();
        }
        if (result == "Blocked") Problem = "Could not verify the active browser, empty chat or composer.";
        return result;
    }

    public PageState Check(string expected) =>
        Enum.TryParse<PageState>(Command("check", expected), out var state) ? state : PageState.Blocked;

    private bool OnGtk(Func<bool> check)
    {
        var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Application.Invoke((_, _) =>
        {
            try { completed.SetResult(!token.IsCancellationRequested && check()); }
            catch { completed.SetResult(false); }
        });
        return completed.Task.WaitAsync(token).GetAwaiter().GetResult();
    }

    public bool SetPrompt(string prompt) => Check("") == PageState.Empty &&
        OnGtk(() => clipboard.Set("UTF8_STRING", System.Text.Encoding.UTF8.GetBytes(prompt))) &&
        Command("prompt", prompt) == "OK";

    public bool PasteImage(string prompt, byte[] image) => Check(prompt) == PageState.Empty &&
        OnGtk(() => clipboard.Owned && clipboard.Served && clipboard.Set("image/png", image)) &&
        Command("image", prompt) == "OK";

    public bool Send(string prompt)
    {
        if (attemptedSend || clipboard.Lost) return false;
        attemptedSend = true;
        if (Command("send", prompt) == "OK") return true;
        Problem = "Send was not confirmed. Check ChatGPT before continuing.";
        return false;
    }
}

// Each claim has a separate generation. Replacing our own text with our PNG
// must not be mistaken for a third party taking the selection.
internal sealed class TransferClipboard(Window owner)
{
    private readonly Clipboard clipboard = Clipboard.Get(Gdk.Atom.Intern("CLIPBOARD", false));
    private int generation;
    internal volatile bool Lost;
    internal bool Served { get; private set; }
    internal bool Owned => !Lost && clipboard.Owner == owner;

    internal bool Set(string type, byte[] data)
    {
        int current = ++generation;
        Served = false;
        return clipboard.SetWithOwner([new TargetEntry(type, 0, 0)],
            (_, selection, _) =>
            {
                if (current != generation || Lost) return;
                selection.Set(Gdk.Atom.Intern(type, false), 8, data);
                Served = true;
            },
            _ => { if (current == generation) Lost = true; }, owner) && Owned;
    }
}
