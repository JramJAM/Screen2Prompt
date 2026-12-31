using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace ScreenshotToChat;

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

    internal MainWindow(string folder, bool isolated)
    {
        this.folder = folder;
        this.isolated = isolated;
        InitializeComponent();
        WatchCorner();
        try
        {
            var saved = Preferences.Load(folder);
            region = saved.Region;
            Prompt.Text = saved.Prompt;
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
            if (!isolated)
            {
                if (sendKey) UnregisterHotKey(handle, CaptureKey);
                if (chooseKey) UnregisterHotKey(handle, ChooseKey);
                Save();
            }
        };
    }

    private void UpdateLabels()
    {
        Area.Text = region == null ? "No area selected" : $"{region.Width} × {region.Height} pixels selected";
        if (chooseKey) Area.Text += "   ·   Ctrl + Alt + R";
        Shortcut.Text = sendKey ? "Or press Ctrl + Alt + G in Discord to send immediately" : "Send shortcut unavailable. Use the button above.";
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
        try { new Preferences(Prompt.Text, region).Save(folder); }
        catch { Status.Text = "Could not save settings. Check the local app folder."; }
    }

    private void PromptChanged(object sender, TextChangedEventArgs e)
    {
        if (Send != null) UpdateLabels();
    }

    private void ResetPrompt(object sender, RoutedEventArgs e) => Prompt.Text = Preferences.DefaultPrompt;
    private async void Choose(object sender, RoutedEventArgs e) => await CaptureAsync(true, true);
    private async void SendClick(object sender, RoutedEventArgs e) => await CaptureAsync(false, true);
    private async void SignIn(object sender, RoutedEventArgs e) => await ChatAsync();

    private void Restore()
    {
        if (closing) return;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private static async Task<byte[]> ReadRegion(CaptureRegion selection)
    {
        try
        {
            return await Task.Run(() => DiscordCapture.Capture(selection)).WaitAsync(TimeSpan.FromSeconds(6));
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException("Discord did not respond in time. Wait for it to recover before trying again.");
        }
    }

    private async Task CaptureAsync(bool choose, bool delay)
    {
        if (busy || closing) return;
        busy = true;
        Controls.IsEnabled = false;
        DiscardPreview();
        try
        {
            if (!choose && (region == null || string.IsNullOrWhiteSpace(Prompt.Text)))
                throw new InvalidOperationException("Choose an area and enter a prompt before sending.");
            if (delay)
            {
                Hide();
                await Task.Delay(3000);
            }
            if (closing) return;
            if (choose)
            {
                var selection = DiscordCapture.SelectRegion();
                if (selection == null) { Status.Text = "Selection canceled."; return; }
                await Task.Delay(180);
                var sample = await ReadRegion(selection);
                ShowPreview(sample);
                region = selection;
                UpdateLabels();
                Status.Text = "Area selected. Review the sample below. Nothing was sent.";
                Save();
                return;
            }

            byte[] png = await ReadRegion(region!);
            Save();
            ShowPreview(png);
            Restore();
            await ChatAsync(png);
        }
        catch (InvalidOperationException ex) { Status.Text = ex.Message; Restore(); }
        catch { Status.Text = "Capture failed. Check Discord and choose an area again."; Restore(); }
        finally
        {
            if (choose) Restore();
            Controls.IsEnabled = true;
            busy = false;
        }
    }

    private async Task ChatAsync(byte[]? png = null)
    {
        busy = true;
        Controls.IsEnabled = false;
        Status.Text = png == null ? "Opening ChatGPT…" : "Checking the new chat and image upload…";
        var chat = new ChatWindow(folder);
        try
        {
            Status.Text = await chat.Open(Prompt.Text, png);
            if (png != null && Status.Text == Handoff.Clicked)
                DiscardPreview();
            else if (png != null) Restore();
        }
        catch
        {
            if (chat.IsVisible && !closing && chat.Content is Microsoft.Web.WebView2.Wpf.WebView2 { CoreWebView2: null }) chat.Close();
            Status.Text = "Chat interrupted. Check ChatGPT before retrying. Use the copy buttons if needed.";
            Restore();
        }
        finally
        {
            Controls.IsEnabled = true;
            busy = false;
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
