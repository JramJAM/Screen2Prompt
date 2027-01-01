using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace JAMScreen2Prompt;

// Keep a long prompt or a large bitmap from expanding the page inside the outer scroller.
public sealed class WorkspaceView : Decorator
{
    protected override Size MeasureOverride(Size constraint)
    {
        Child.Measure(new Size(constraint.Width, MinHeight));
        return new Size(0, MinHeight);
    }
}

public partial class MainWindow : Window
{
    private const int CaptureKey = 1;
    private readonly string folder;
    private readonly bool isolated;
    private bool busy;
    private bool canSave;
    private bool closing;
    private nint handle;
    private bool sendKey;
    private readonly CancellationTokenSource lifetime = new();
    private sealed record Choice(Destination Target, string Label)
    {
        public override string ToString() => Label;
    }
    private Destination Selected => (DestinationPicker.SelectedItem as Choice)?.Target ?? Destination.Browser;

    internal MainWindow(string folder, bool isolated, bool manual = false)
    {
        this.folder = folder;
        this.isolated = isolated;
        InitializeComponent();
        Width = Math.Clamp(Math.Floor(SystemParameters.WorkArea.Width * 0.95), MinWidth, Width);
        Height = Math.Clamp(Math.Floor(SystemParameters.WorkArea.Height * 0.9), MinHeight, Height);
        WatchCorner();
        var choices = new List<Choice>
        {
            new(Destination.Browser, "System browser (default)"),
            new(Destination.BuiltIn, "Built-in browser")
        };
        if (DesktopChat.Available()) choices.Add(new(Destination.Desktop, "ChatGPT desktop (manual)"));
        DestinationPicker.ItemsSource = choices;
        DestinationPicker.SelectedIndex = 0;
        try
        {
            var saved = Preferences.Load(folder);
            appearance = manual ? AppAppearance.Dark : saved.Appearance;
            Prompt.Text = saved.Prompt;
            if (choices.Find(c => c.Target == saved.Target) is Choice selected) DestinationPicker.SelectedItem = selected;
            else Status.Text = "ChatGPT desktop is unavailable. The system browser is selected.";
            canSave = true;
        }
        catch
        {
            Prompt.Text = Preferences.DefaultPrompt;
            Status.Text = "Settings could not be read. Check settings.json before saving changes.";
        }
        WatchAppearance();
        UpdateLabels();
        SourceInitialized += (_, _) =>
        {
            handle = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle).AddHook(Hotkey);
            const uint modifiers = 0x4003; // Ctrl + Alt, no repeats
            sendKey = isolated || RegisterHotKey(handle, CaptureKey, modifiers, 'G');
            UpdateLabels();
        };
        Closing += (_, _) =>
        {
            closing = true;
            lifetime.Cancel();
            if (!isolated)
            {
                if (sendKey) UnregisterHotKey(handle, CaptureKey);
                Save();
            }
        };
    }

    private void LayoutChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) ArrangeWorkspace();
    }

    private void ArrangeWorkspace()
    {
        bool narrow = Controls.ActualWidth < 740;
        bool preview = Fallback.Visibility == Visibility.Visible;
        bool stack = narrow && preview;
        DestinationLabel.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
        DockPanel.SetDock(CaptureActions, narrow ? Dock.Bottom : Dock.Right);
        CaptureActions.Margin = narrow ? new Thickness(0, 12, 0, 0) : new Thickness(22, 0, 0, 0);
        ImageColumn.Width = preview && !stack ? new GridLength(1.2, GridUnitType.Star) : new GridLength(0);
        EditorRow.Height = stack ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumnSpan(Fallback, stack ? 2 : 1);
        Grid.SetRow(Editor, stack ? 1 : 0);
        Fallback.Margin = stack ? new Thickness(0, 0, 0, 18) : new Thickness(0, 0, 22, 0);
    }

    private void TargetChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateLabels();
        if (canSave) Save();
    }

    private void UpdateLabels()
    {
        bool manual = Selected == Destination.Desktop;
        TargetDescription.Text = Selected switch
        {
            Destination.Desktop => "Opens the installed app. Start a new chat and paste the image and prompt yourself.",
            Destination.BuiltIn => "Uses a separate sign-in here. Automatically attaches and sends in a verified new chat.",
            _ => "Brave, Firefox, Chrome and Edge can send automatically after checks. Other browsers use manual paste."
        };
        ModeTitle.Text = manual ? "Finish in ChatGPT" : "Before you select";
        Notice.Text = Selected switch
        {
            Destination.Desktop => "Paste the image, then the prompt into a new chat. Review both before sending.",
            Destination.BuiltIn => "Check what’s visible. The selected area and prompt go to a new ChatGPT chat.",
            _ => "Release to send what’s inside the rectangle. Automatic paste replaces your clipboard. Keep the new tab in front."
        };
        Send.Content = manual ? "Select area and open ChatGPT" : "Select area and send";
        Shortcut.Text = "Selection starts in 3 seconds" + (sendKey ? "   ·   Ctrl + Alt + G" : "   ·   Shortcut unavailable");
        Send.IsEnabled = !string.IsNullOrWhiteSpace(Prompt.Text);
        Counter.Text = $"{Prompt.Text.Length:N0} / {Prompt.MaxLength:N0}";
    }

    private nint Hotkey(nint hwnd, int msg, nint id, nint value, ref bool handled)
    {
        if (msg == 0x0312 && id == CaptureKey)
        {
            handled = true;
            if (!busy && license == null) _ = CaptureAsync();
        }
        return 0;
    }

    private void Save()
    {
        if (isolated || !canSave) return;
        try { new Preferences(Prompt.Text, null, Selected, appearance).Save(folder); }
        catch { Status.Text = "Could not save settings. Check the local app folder."; }
    }

    private void PromptChanged(object sender, TextChangedEventArgs e)
    {
        if (Send != null) UpdateLabels();
    }

    private void ResetPrompt(object sender, RoutedEventArgs e) => Prompt.Text = Preferences.DefaultPrompt;
    private async void SendClick(object sender, RoutedEventArgs e) => await CaptureAsync();
    private async void OpenChat(object sender, RoutedEventArgs e) => await ChatAsync();

    private void Restore()
    {
        if (closing) return;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        if (!isolated) Activate();
    }

    private static async Task<byte[]> ReadRegion(CaptureRegion selection, Func<CaptureRegion, byte[]> capture)
    {
        try
        {
            return (await CaptureWorkflow.SelectAsync(async () =>
                await Task.Run(() => capture(selection)).WaitAsync(TimeSpan.FromSeconds(6))))!;
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException("Screen capture timed out. Try again.");
        }
    }

    private Task CaptureAsync() =>
        RunCaptureAsync(() => ScreenCapture.SelectRegion(Selected != Destination.Desktop), ScreenCapture.Capture, ChatAsync);

    internal async Task RunCaptureAsync(Func<CaptureRegion?> select, Func<CaptureRegion, byte[]> capture,
        Func<byte[], Task> handoff, int delayMs = 3000)
    {
        if (busy || closing || string.IsNullOrWhiteSpace(Prompt.Text)) return;
        busy = true;
        Controls.IsEnabled = false;
        try
        {
            Status.Text = "";
            Save();
            Hide();
            await Task.Delay(delayMs);
            if (closing) return;
            var selection = select();
            if (closing) return;
            if (selection == null)
            {
                Status.Text = "Selection canceled. Nothing was sent.";
                return;
            }
            byte[] png = await ReadRegion(selection, capture);
            if (closing) return;
            ShowPreview(png);
            await handoff(png);
        }
        catch (InvalidOperationException ex) { Status.Text = ex.Message; }
        catch { Status.Text = "Capture failed. Select a visible screen area and try again."; }
        finally
        {
            if (!closing && !IsVisible) Restore();
            if (!closing) Status.BringIntoView();
            Controls.IsEnabled = true;
            busy = false;
        }
    }

    private async Task ChatAsync(byte[]? png = null)
    {
        busy = true;
        Controls.IsEnabled = false;
        Fallback.IsEnabled = false;
        Status.Text = png == null ? "Opening ChatGPT…" : "Checking the new chat and image upload…";
        try
        {
            Status.Text = Selected switch
            {
                Destination.BuiltIn => await OpenBuiltIn(png),
                Destination.Desktop => OpenDesktop(png),
                _ => await OpenBrowser(png)
            };
            if (png != null && (Status.Text == Handoff.Clicked || Status.Text == BrowserHandoff.Sent))
            {
                DiscardPreview();
                // Stay available on the taskbar without taking focus from the chat.
                if (!closing)
                {
                    WindowState = WindowState.Minimized;
                    ShowActivated = false;
                    Show();
                    ShowActivated = true;
                }
            }
        }
        catch
        {
            Status.Text = png == null ? "Could not open ChatGPT. Check your chosen destination."
                : "Handoff interrupted. Check ChatGPT before retrying. Use the copy buttons if needed.";
            Restore();
        }
        finally
        {
            Fallback.IsEnabled = true;
            Controls.IsEnabled = true;
            busy = false;
        }
    }

    private async Task<string> OpenBrowser(byte[]? png)
    {
        if (png == null)
        {
            BrowserHandoff.Open(BrowserHandoff.Home);
            return "Use your normal ChatGPT sign-in in the browser.";
        }

        string url = BrowserHandoff.FreshUrl();
        string prompt = Prompt.Text;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(55));
        var token = timeout.Token;
        BrowserHandoff.Open(url);
        try
        {
            return await Task.Run(async () =>
            {
                using var target = new BrowserTarget(url, Dispatcher, token);
                return await BrowserHandoff.Transfer(target, prompt, png, token);
            }, token).WaitAsync(token);
        }
        catch (OperationCanceledException) when (!lifetime.IsCancellationRequested)
        {
            return "The browser took too long to respond. " + BrowserHandoff.Manual;
        }
    }

    private static string OpenDesktop(byte[]? png)
    {
        DesktopChat.Open();
        return png == null ? "Opened the installed ChatGPT app." :
            "Capture ready. Nothing was sent.";
    }

    private async Task<string> OpenBuiltIn(byte[]? png)
    {
        var chat = new ChatWindow(folder);
        try { return await chat.Open(Prompt.Text, png); }
        catch
        {
            if (chat.IsVisible && !closing && chat.Content is Microsoft.Web.WebView2.Wpf.WebView2 { CoreWebView2: null }) chat.Close();
            throw;
        }
    }

    private void ShowPreview(byte[] png)
    {
        using var stream = new MemoryStream(png);
        Preview.Source = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Fallback.Visibility = Visibility.Visible;
        ArrangeWorkspace();
        _ = Dispatcher.InvokeAsync(() => Fallback.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void ClearPreview(object sender, RoutedEventArgs e) => DiscardPreview();

    private void DiscardPreview()
    {
        Preview.Source = null;
        Fallback.Visibility = Visibility.Collapsed;
        ArrangeWorkspace();
    }

    private void CopyImage(object sender, RoutedEventArgs e) => Copy(() => Clipboard.SetImage((BitmapSource)Preview.Source));
    private void CopyPrompt(object sender, RoutedEventArgs e) => Copy(() => Clipboard.SetText(Prompt.Text));

    private void Copy(Action action)
    {
        try { action(); Status.Text = "Copied. Paste into the chat before copying the next item."; }
        catch { Status.Text = "Clipboard unavailable. Try again."; }
    }

    [DllImport("user32")] private static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32")] private static extern bool UnregisterHotKey(nint hwnd, int id);
}
