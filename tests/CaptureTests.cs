using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ScreenshotToChat;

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
        var region = new CaptureRegion(100, 200, 900, 500, 1000, 700);
        DiscordCapture.ValidateRegion(region, client);
        foreach (var bad in new[]
        {
            region with { X = -1 }, region with { Y = -1 }, region with { Width = 0 },
            region with { Height = 1 }, region with { Width = 901 }, region with { Height = 501 },
            region with { X = int.MaxValue }, region with { Height = int.MaxValue },
            region with { ClientWidth = 999 }, region with { ClientHeight = 701 }
        })
            MustReject(() => DiscordCapture.ValidateRegion(bad, client));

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

    private static void MustReject(Action action)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Accepted an unsafe crop or blank capture.");
    }
}
