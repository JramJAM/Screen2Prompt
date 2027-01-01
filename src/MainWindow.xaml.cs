using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace ScreenToPrompt;

public partial class MainWindow : Window
{
    private const int CaptureKey = 1;
    private const int ChooseKey = 2;
    private readonly string folder;
    private readonly bool isolated;
    private CaptureRegion? region;
    private bool busy;
    private bool canSave;
    private bool closing;
    private nint handle;
    private bool sendKey, chooseKey;
    private readonly CancellationTokenSource lifetime = new();
    private sealed record Choice(Destination Target, string Label)
    {
        public override string ToString() => Label;
    }
    private Destination Selected => (DestinationPicker.SelectedItem as Choice)?.Target ?? Destination.Browser;

    internal MainWindow(string folder, bool isolated)
    {
        this.folder = folder;
        this.isolated = isolated;
        InitializeComponent();
        // Fit the initial content only. Later previews and edits scroll within the user's window.
        MaxHeight = Math.Max(MinHeight, Math.Floor(SystemParameters.WorkArea.Height * 0.9));
        Loaded += FinishStartupSizing;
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
            // A window-relative selection must never become a desktop capture.
            region = saved.Region is { DisplayLayout.Length: > 0 } ? saved.Region : null;
            if (saved.Region != null && region == null)
                Status.Text = "Choose a screen area to replace the old window selection. Your prompt is unchanged.";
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
        UpdateLabels();
        SourceInitialized += (_, _) =>
        {
            handle = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle).AddHook(Hotkey);
            const uint modifiers = 0x4003; // Ctrl + Alt, no repeats
            sendKey = isolated || RegisterHotKey(handle, CaptureKey, modifiers, 'G');
            chooseKey = isolated || RegisterHotKey(handle, ChooseKey, modifiers, 'R');
            UpdateLabels();
        };
        Closing += (_, _) =>
        {
            closing = true;
            lifetime.Cancel();
            if (!isolated)
            {
                if (sendKey) UnregisterHotKey(handle, CaptureKey);
                if (chooseKey) UnregisterHotKey(handle, ChooseKey);
                Save();
            }
        };
    }

    private void FinishStartupSizing(object sender, RoutedEventArgs e)
    {
        Loaded -= FinishStartupSizing;
        Height = ActualHeight;
        SizeToContent = SizeToContent.Manual;
        ClearValue(MaxHeightProperty);
    }

    private void TargetChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateLabels();
        if (canSave) Save();
    }

    private void UpdateLabels()
    {
        Area.Text = region == null ? "No area selected" : $"{region.Width} × {region.Height} pixels selected";
        if (chooseKey) Area.Text += "   ·   Ctrl + Alt + R";
        bool manual = Selected == Destination.Desktop;
        TargetDescription.Text = Selected switch
        {
            Destination.Desktop => "Opens the installed app. Start a new chat and paste the image and prompt yourself.",
            Destination.BuiltIn => "Uses a separate sign-in here. Automatically attaches and sends in a verified new chat.",
            _ => "Brave, Firefox, Chrome and Edge can send automatically after checks. Other browsers use manual paste."
        };
        Notice.Text = Selected switch
        {
            Destination.Desktop => "Review the capture, then use Copy image and Copy prompt below.",
            Destination.BuiltIn => "Check what’s visible. The selected area and prompt go to a new ChatGPT chat.",
            _ => "Check what’s visible. Automatic paste replaces your clipboard. Keep the new tab in front."
        };
        Send.Content = manual ? "Capture and open in 3 seconds" : "Capture and send in 3 seconds";
        Shortcut.Text = !sendKey ? "Send shortcut unavailable. Use the button above." : manual
            ? "Or press Ctrl + Alt + G to capture and open"
            : "Or press Ctrl + Alt + G to send immediately";
        Send.IsEnabled = region != null && !string.IsNullOrWhiteSpace(Prompt.Text);
    }

    private nint Hotkey(nint hwnd, int msg, nint id, nint value, ref bool handled)
    {
        if (msg == 0x0312 && (id == CaptureKey || id == ChooseKey))
        {
            handled = true;
            if (!busy && license == null) _ = CaptureAsync(id == ChooseKey, false);
        }
        return 0;
    }

    private void Save()
    {
        if (isolated || !canSave) return;
        try { new Preferences(Prompt.Text, region, Selected).Save(folder); }
        catch { Status.Text = "Could not save settings. Check the local app folder."; }
    }

    private void PromptChanged(object sender, TextChangedEventArgs e)
    {
        if (Send != null) UpdateLabels();
    }

    private void ResetPrompt(object sender, RoutedEventArgs e) => Prompt.Text = Preferences.DefaultPrompt;
    private async void Choose(object sender, RoutedEventArgs e) => await CaptureAsync(true, true);
    private async void SendClick(object sender, RoutedEventArgs e) => await CaptureAsync(false, true);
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

    private Task CaptureAsync(bool choose, bool delay) =>
        RunCaptureAsync(choose, delay, ScreenCapture.SelectRegion, ScreenCapture.Capture, ChatAsync);

    private void ForgetArea()
    {
        region = null;
        UpdateLabels();
        Save();
    }

    internal async Task RunCaptureAsync(bool choose, bool delay, Func<CaptureRegion?> select,
        Func<CaptureRegion, byte[]> capture, Func<byte[], Task> handoff)
    {
        if (busy || closing) return;
        busy = true;
        Controls.IsEnabled = false;
        DiscardPreview();
        try
        {
            // Never fall back to the previous crop after a failed or canceled replacement.
            if (choose && region != null) ForgetArea();
            if (!choose && (region == null || string.IsNullOrWhiteSpace(Prompt.Text)))
                throw new InvalidOperationException("Choose an area and enter a prompt before sending.");
            Hide();
            if (delay) await Task.Delay(3000);
            if (closing) return;
            if (choose)
            {
                var selection = select();
                if (selection == null) { Status.Text = "Selection canceled. No area is selected."; return; }
                await Task.Delay(180);
                var sample = await ReadRegion(selection, capture);
                if (closing) return;
                ShowPreview(sample);
                region = selection;
                UpdateLabels();
                Status.Text = "Screen area selected. Review the sample below. Nothing was sent.";
                Save();
                return;
            }

            byte[] png = await ReadRegion(region!, capture);
            if (closing) return;
            Save();
            ShowPreview(png);
            Restore();
            await handoff(png);
        }
        catch (InvalidOperationException ex)
        {
            if (ex is InvalidSelectionException && region != null) ForgetArea();
            Status.Text = ex.Message;
            Restore();
        }
        catch { Status.Text = "Capture failed. Choose a visible screen area and try again."; Restore(); }
        finally
        {
            if (choose) Restore();
            if (!closing && Preview.Source == null) Status.BringIntoView();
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
                DiscardPreview();
            else if (png != null)
            {
                Restore();
                Status.BringIntoView();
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
            "Start a new chat in the desktop app. Copy and paste the image first, then the prompt. Nothing was sent.";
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
        _ = Dispatcher.InvokeAsync(() => Fallback.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void ClearPreview(object sender, RoutedEventArgs e) => DiscardPreview();

    private void DiscardPreview()
    {
        Preview.Source = null;
        Fallback.Visibility = Visibility.Collapsed;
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
