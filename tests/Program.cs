using System.IO;
using System.Text;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ScreenToPrompt;

internal static class Program
{
    private const string Fiction = "Is the moon orchard keeper automated? \"Consider both sides.\"";
    private static readonly byte[] Image = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aK3sAAAAASUVORK5CYII=");

    private static void CheckSystemBrowser()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        foreach (var (path, browser) in new[]
        {
            (@"BraveSoftware\Brave-Browser\Application\brave.exe", BrowserTarget.Browser.Brave),
            (@"Mozilla Firefox\firefox.exe", BrowserTarget.Browser.Firefox),
            (@"Google\Chrome\Application\chrome.exe", BrowserTarget.Browser.Chromium),
            (@"Microsoft\Edge\Application\msedge.exe", BrowserTarget.Browser.Chromium)
        })
        {
            Require(BrowserTarget.Identify(Path.Combine(root, path)) == browser, "Standard browser location");
            Require(BrowserTarget.Identify(Path.Combine(root, "Other", path)) == BrowserTarget.Browser.Unsupported &&
                BrowserTarget.Identify(Path.GetFileName(path)) == BrowserTarget.Browser.Unsupported, "Untrusted browser location");
        }
        Require(DesktopSession.ChatMode("Switch mode, current mode: ChatGPT") &&
            !DesktopSession.ChatMode("Switch mode, current mode: Codex") && !DesktopSession.ChatMode("ChatGPT"),
            "Never paste into a coding session");
        Require(DesktopSession.IsShell("app://-/index.html") && !DesktopSession.IsShell("app://-/index.html?initialRoute=overlay") &&
            !DesktopSession.IsShell("https://chatgpt.com/"), "Desktop shell identity");
        Require(DesktopSession.FreshTab(["old"], ["old", "new"], "new") &&
            !DesktopSession.FreshTab(["old"], ["old"], "old") &&
            !DesktopSession.FreshTab(["old"], ["new"], "new") &&
            !DesktopSession.FreshTab(["old"], ["old", "new"], "old") &&
            !DesktopSession.FreshTab(["old"], ["old", "new", "other"], "new") &&
            !DesktopSession.FreshTab(["old"], ["other", "new"], "new"), "Require one additional active desktop tab");
        const string rich = "ProseMirror ProseMirror-focused";
        Require(BrowserTarget.EditorMatches("", rich) && BrowserTarget.EditorMatches("prompt-textarea", ""),
            "Recognize the chat editor");
        Require(!BrowserTarget.EditorMatches("other", rich) && !BrowserTarget.EditorMatches("", "ProseMirror-focused") &&
            !BrowserTarget.EditorMatches("", ""), "Reject unrelated fields");
        Require(BrowserTarget.EditorText("\r\n", rich) == "" && BrowserTarget.EditorText("\n", "") == "\n" &&
            BrowserTarget.EditorText("\n\n", rich) == "\n\n" && BrowserTarget.EditorText(" \n", rich) == " \n" &&
            BrowserTarget.EditorText("draft\r\ntext", rich) == "draft\ntext", "Protect existing drafts");
    }

    private static async Task CheckAppearance(string root)
    {
        var folder = Path.Combine(root, "appearance");
        var prefs = new Preferences(Fiction, null, Destination.BuiltIn, AppAppearance.Light);
        prefs.Save(folder);
        var window = new MainWindow(folder, isolated: true)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -6000,
            ShowActivated = false,
            ShowInTaskbar = false
        };
        try
        {
            window.Show();
            var button = window.AppearanceButton;
            await Task.Yield();
            Require(button.Focusable && button.IsTabStop &&
                System.Windows.Automation.AutomationProperties.GetHelpText(button).Contains("Shift+Space"), "Appearance keyboard access");
#pragma warning disable WPF0001
            if (!SystemParameters.HighContrast)
            {
                Require(Application.Current.ThemeMode == ThemeMode.Light && Equals(button.Content, "\uE706"), "Saved light appearance");
                button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                await Task.Yield();
                Require(Application.Current.ThemeMode == ThemeMode.Dark && Equals(button.Content, "\uE708") &&
                    System.Windows.Automation.AutomationProperties.GetName(button).Contains("Dark"), "Dark appearance");
                window.ChangeAppearance(false);
                Require(Application.Current.ThemeMode == ThemeMode.Light && Equals(button.Content, "\uE706"), "Return to light");
            }
            button.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
                Environment.TickCount, System.Windows.Input.MouseButton.Right)
            { RoutedEvent = UIElement.PreviewMouseRightButtonDownEvent });
            await Task.Yield();
            Require(Application.Current.ThemeMode == ThemeMode.System &&
                System.Windows.Automation.AutomationProperties.GetName(button).Contains(SystemParameters.HighContrast
                    ? "Windows contrast theme" : "System Default"), "Follow Windows");
#pragma warning restore WPF0001
            if (!SystemParameters.HighContrast)
            {
                // Simulate live Fluent resource updates without changing the user's personalization.
                foreach (var (brush, icon) in new[] { (System.Windows.Media.Brushes.Black, "\uE708"), (System.Windows.Media.Brushes.White, "\uE706") })
                {
                    window.Surface.Background = brush;
                    await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    Require(Equals(button.Content, icon), "System brush change left a stale appearance icon");
                }
            }
            Require(window.Prompt.Text == Fiction && window.DestinationPicker.SelectedIndex == 1 &&
                Preferences.Load(folder) == prefs, "Appearance changed the prompt or isolated settings");
        }
        finally { window.Close(); }
    }

    [STAThread]
    private static int Main()
    {
        var folder = Directory.CreateTempSubdirectory("SyntheticChat-");
        var app = new Application();
        var browser = new WebView2
        {
            CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = folder.FullName }
        };
        var window = new Window { Content = browser, Left = -6000, Top = 0, Width = 900, Height = 600, ShowActivated = false, ShowInTaskbar = false };
        window.Loaded += async (_, _) =>
        {
            int result = 1;
            try
            {
                await CheckAppearance(folder.FullName);
                CheckSystemBrowser();
                await BrowserTests.Run(folder.FullName);
                await WorkflowTests.Run(folder.FullName);
                CaptureTests.Run();
                await CaptureTests.Countdown(folder.FullName);
                CornerClickTests.Run();
                var settings = new Preferences(Fiction, new(40, 50, 300, 100, "test display"));
                settings.Save(folder.FullName);
                Require(Preferences.Load(folder.FullName) == settings, "Settings round-trip");
                CheckStartup(folder.FullName, Fiction);
                var longPrompt = new string('A', 4000);
                (settings with { Prompt = longPrompt, Target = Destination.BuiltIn }).Save(folder.FullName);
                CheckStartup(folder.FullName, longPrompt);
                await browser.EnsureCoreWebView2Async();
                await TestComposer(browser);
                Console.WriteLine("Synthetic PNG, capture boundaries, destination, guarded browser handoff, preferences and offline WebView2 checks passed.");
                result = 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); }
            finally
            {
                browser.Dispose();
                app.Shutdown(result);
            }
        };
        int code = app.Run(window);
        for (int i = 0; i < 15 && folder.Exists; i++)
        {
            try { folder.Delete(true); break; }
            catch (IOException) { Thread.Sleep(150); }
            catch (UnauthorizedAccessException) { Thread.Sleep(150); }
        }
        return code;
    }

    private static void CheckStartup(string folder, string expectedPrompt)
    {
        var window = new MainWindow(folder, isolated: true)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -6000,
            Top = 0,
            ShowActivated = false,
            ShowInTaskbar = false
        };
        try
        {
            window.Show();
            window.UpdateLayout();
            var limit = Math.Max(window.MinHeight, Math.Floor(SystemParameters.WorkArea.Height * 0.9));
            Console.WriteLine($"Saved prompt ({expectedPrompt.Length} chars): {window.ActualWidth} x {window.ActualHeight}, work height {SystemParameters.WorkArea.Height}, scroll {window.Surface.ScrollableHeight}");
            Require(window.Prompt.Text == expectedPrompt && window.WindowState == WindowState.Normal, "Normal saved launch");
            Require(window.ActualHeight <= limit + 1 && window.ActualHeight >= window.MinHeight - 1, "Compact startup");
            Require(window.SizeToContent == SizeToContent.Manual && double.IsPositiveInfinity(window.MaxHeight) &&
                window.ResizeMode == ResizeMode.CanResize, "Release startup sizing");
            window.Height = window.MinHeight;
            window.UpdateLayout();
            Require(window.Surface.ScrollableHeight > 0, "Small windows retain scrolling");
        }
        finally { window.Close(); }
    }

    private static void Require(bool condition, string name)
    {
        if (!condition) throw new Exception($"Failed: {name}");
    }

    private static async Task TestComposer(WebView2 browser)
    {
        // Serve an entirely fictional chat in memory. Intercept every WebView request before navigation.
        var core = browser.CoreWebView2;
        string html = "";
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            var bytes = Encoding.UTF8.GetBytes(e.ResourceContext == CoreWebView2WebResourceContext.Document ? html : "");
            e.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(bytes), 200, "OK", "Content-Type: text/html; charset=utf-8");
        };
        const string modern = """
            <textarea id="mobile-composer-prompt"></textarea>
            <input id="octane-mobile-composer-photos-input" type="file" accept="image/*" onchange="attach(this.files[0])">
            <button type="button" data-composer-submit onclick="clicks++">Send</button>
            """;
        const string legacy = """
            <div id="prompt-textarea" contenteditable="true" onpaste="attach(event.clipboardData.files[0]);event.preventDefault()"></div>
            <button type="button" data-testid="send-button" onclick="clicks++">Send</button>
            """;
        async Task Run(string body, string expected, string url = Handoff.Home, string after = "", int clicks = 0, int uploads = 0)
        {
            html = $$"""
                <!DOCTYPE html><form>{{body}}</form>
                <script>
                let clicks=0, uploads=0;
                function attach(file) {
                    if (file.type !== 'image/png' || file.size !== {{Image.Length}}) return;
                    uploads++;
                    let img = new Image(); img.src = URL.createObjectURL(file); img.width = img.height = 30;
                    document.forms[0].append(img);
                    {{after}}
                }
                </script>
                """;
            var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Load(object? s, CoreWebView2NavigationCompletedEventArgs e) => loaded.TrySetResult(e.IsSuccess);
            core.NavigationCompleted += Load;
            core.Navigate(url);
            Require(await loaded.Task.WaitAsync(TimeSpan.FromSeconds(10)), "Load fixture");
            core.NavigationCompleted -= Load;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            string result = await Handoff.Submit(browser, Fiction, Image, timeout.Token);
            Require(result.Contains(expected), expected + " / " + result);
            Require(await browser.ExecuteScriptAsync("[clicks, uploads]") == $"[{clicks},{uploads}]", "Upload and send counts");
        }

        await Run(modern, "Send clicked once", clicks: 1, uploads: 1);
        await Run(legacy, "Send clicked once", clicks: 1, uploads: 1);
        await Run(modern, "not an empty", "https://chatgpt.com/c/fictional");
        await Run(modern, "not an empty", "https://chatgpt.com.example.invalid/");
        await Run(modern.Replace("</textarea>", "Existing draft</textarea>"), "untouched");
        await Run(modern + "<button data-login-button>Login</button>", "Sign in");
        await Run(modern + "<div role='dialog'>Fictional dialog</div>", "dialog");
        await Run(modern + "<div data-message-author-role='user'>fiction</div>", "not an empty");
        await Run(modern + "<button aria-label='Remove attachment'>Remove</button>", "untouched");
        await Run(modern, "Send clicked once", after: "let send=document.querySelector('button'); send.disabled=true; setTimeout(()=>send.disabled=false,1100)", clicks: 1, uploads: 1);
        await Run(modern, "prompt changed", after: "document.querySelector('textarea').value='different'", uploads: 1);
        await Run(modern, "not an empty", after: "history.pushState({},'', '/c/other')", uploads: 1);
        await Run(modern, "verify the upload", after: "img.setAttribute('data-upload-error','true')", uploads: 1);
    }
}
