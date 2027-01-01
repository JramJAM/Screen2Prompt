using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ScreenToPrompt;

internal static class CaptureTests
{
    internal static void Run()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var expected = Path.Combine(local, "Discord", "app-1.2.3", "Discord.exe");
        if (!DiscordCapture.IsDiscordPath(expected) ||
            DiscordCapture.IsDiscordPath(Path.Combine(local, "Other", "app-1.2.3", "Discord.exe")) ||
            DiscordCapture.IsDiscordPath(Path.Combine(local, "Discord", "app-1.2.3", "chrome.exe")) ||
            DiscordCapture.IsDiscordPath(Path.Combine(local, "Discord", "app-test", "Discord.exe")))
            throw new Exception("Discord process path verification failed.");

        // The monitor may be to the left of the primary display. The crop stays client-relative.
        var client = new Int32Rect(-1200, 80, 1000, 700);
        var region = new CaptureRegion(100, 200, 900, 500, 1000, 700, 120);
        DiscordCapture.ValidateRegion(region, client, 120);
        MustReject(() => DiscordCapture.ValidateRegion(region, client, 96));
        MustReject(() => DiscordCapture.ValidateRegion(region with { ClientDpi = 0 }, client, 120));
        foreach (var bad in new[]
        {
            region with { X = -1 }, region with { Y = -1 }, region with { Width = 0 },
            region with { Height = 1 }, region with { Width = 901 }, region with { Height = 501 },
            region with { X = int.MaxValue }, region with { Height = int.MaxValue },
            region with { ClientWidth = 999 }, region with { ClientHeight = 701 }
        })
            MustReject(() => DiscordCapture.ValidateRegion(bad, client, 120));

        // Use only generated pixels. No desktop or real chat is required on a test runner.
        byte[] bytes = [1, 2, 3, 0, 1, 2, 3, 255];
        BitmapSource Sample() => BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null, bytes, 8);
        MustReject(() => DiscordCapture.Encode(Sample()));
        bytes[4] = 9;
        using var stream = new MemoryStream(DiscordCapture.Encode(Sample()));
        var frame = new PngBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        if (frame.PixelWidth != 2 || frame.PixelHeight != 1) throw new Exception("Unexpected PNG dimensions.");
        var decoded = new byte[6];
        new FormatConvertedBitmap(frame, PixelFormats.Bgr24, null, 0).CopyPixels(decoded, 6, 0);
        if (!decoded.SequenceEqual(new byte[] { 1, 2, 3, 9, 2, 3 }))
            throw new Exception("PNG changed the visible pixels.");
    }

    internal static async Task Countdown(string folder)
    {
        var client = new Int32Rect(-1300, 70, 1000, 700);
        // Reverse drag from a 125% overlay, with fractional round-trip noise at the edges.
        var crop = DiscordCapture.FromScreenPoints(client, 120,
            new Point(-889.000001, 273), new Point(-1196.999999, 122));
        if (crop != new CaptureRegion(103, 52, 308, 151, 1000, 700, 120))
            throw new Exception("Selection changed physical pixel edges.");
        var old = new CaptureRegion(1, 2, 200, 90, 800, 600);
        new Preferences("Fictional orchard", old).Save(folder);
        var window = new MainWindow(folder, isolated: true)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -6000,
            Top = 0,
            ShowActivated = false,
            ShowInTaskbar = false
        };
        int reads = 0, sends = 0;
        byte[] Read(CaptureRegion selected)
        {
            DiscordCapture.ValidateRegion(selected, client, 120);
            reads++;
            var data = new byte[selected.Width * selected.Height * 3];
            data[0] = 5;
            data[^1] = 9;
            return DiscordCapture.Encode(BitmapSource.Create(selected.Width, selected.Height,
                96, 96, PixelFormats.Bgr24, null, data, selected.Width * 3));
        }
        Task Send(byte[] png)
        {
            using var stream = new MemoryStream(png);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            if (frame.PixelWidth != crop.Width || frame.PixelHeight != crop.Height)
                throw new Exception("Wrong handoff dimensions.");
            sends++;
            return Task.CompletedTask;
        }
        Task Choose() => window.RunCaptureAsync(true, false, () => crop, Read, Send);
        try
        {
            window.Show();
            if (window.Send.IsEnabled || window.Prompt.Text != "Fictional orchard")
                throw new Exception("Unsafe legacy selection or lost prompt.");
            await Choose();
            if (!window.Send.IsEnabled || reads != 1 || sends != 0 || window.Preview.Source == null)
                throw new Exception("Selection did not produce a preview only.");

            client.X += 120;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var pending = window.RunCaptureAsync(false, true, () => null, Read, Send);
            if (window.IsVisible || reads != 1) throw new Exception("Countdown did not hide and wait.");
            await pending;
            if (timer.ElapsedMilliseconds < 2900 || reads != 2 || sends != 1)
                throw new Exception("Expected one delayed capture and one mock send.");

            client.Width++;
            await window.RunCaptureAsync(false, false, () => null, Read, Send);
            if (window.Send.IsEnabled || sends != 1 || !window.Status.Text.Contains("1001"))
                throw new Exception("A resized window must invalidate the crop.");
            client.Width--;
            await Choose();
            await window.RunCaptureAsync(true, false, () => crop,
                _ => throw new InvalidOperationException("Covered"), Send);
            if (window.Send.IsEnabled || window.Status.Text != "Covered" || window.Preview.Source != null)
                throw new Exception("Failed preview left a stale area.");
            await Choose();
            await window.RunCaptureAsync(true, false, () => null, Read, Send);
            await window.RunCaptureAsync(false, false, () => null, Read, Send);
            if (window.Send.IsEnabled || sends != 1 || reads != 4)
                throw new Exception("Canceled selection reused a previous crop.");
        }
        finally { window.Close(); }
    }

    private static void MustReject(Action action)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Accepted an unsafe crop or blank capture.");
    }
}
