using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ScreenToPrompt;

internal static class CaptureTests
{
    internal static void Run()
    {
        var left = new ScreenCapture.Display(new(-1280, 40, 1280, 900), 120, "left");
        var right = new ScreenCapture.Display(new(0, 0, 1920, 1080), 96, "right");
        var layout = new ScreenCapture.Layout([left, right]);
        var crop = layout.FromScreenPoints(new(150, 230), new(-90, 40));
        if (crop != new CaptureRegion(-90, 40, 240, 190, layout.Key))
            throw new Exception("Physical desktop edges changed.");
        new ScreenCapture.Layout([right, left]).Validate(crop);
        MustReject(() => new ScreenCapture.Layout([right]).Validate(crop));
        MustReject(() => new ScreenCapture.Layout([left with { Dpi = 144 }, right]).Validate(crop));
        MustReject(() => new ScreenCapture.Layout([left, right with { Device = "other" }]).Validate(crop));
        foreach (var bad in new[]
        {
            crop with { X = -1281 }, crop with { Y = 39 }, crop with { Width = 0 },
            crop with { Height = -1 }, crop with { Width = int.MaxValue }, crop with { X = int.MaxValue },
            crop with { DisplayLayout = null }
        })
            MustReject(() => layout.Validate(bad));

        // Use only generated pixels. No desktop or real chat is required on a test runner.
        byte[] bytes = [1, 2, 3, 0, 1, 2, 3, 255];
        BitmapSource Sample() => BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null, bytes, 8);
        ScreenCapture.Encode(Sample()); // A uniform color is a valid selection.
        bytes[4] = 9;
        using var stream = new MemoryStream(ScreenCapture.Encode(Sample()));
        var frame = new PngBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        if (frame.PixelWidth != 2 || frame.PixelHeight != 1) throw new Exception("Unexpected PNG dimensions.");
        var decoded = new byte[6];
        new FormatConvertedBitmap(frame, PixelFormats.Bgr24, null, 0).CopyPixels(decoded, 6, 0);
        if (!decoded.SequenceEqual(new byte[] { 1, 2, 3, 9, 2, 3 }))
            throw new Exception("PNG changed the visible pixels.");
    }

    internal static async Task Countdown(string folder)
    {
        var display = new ScreenCapture.Display(new(-1300, 70, 1000, 700), 120, "fixture");
        var layout = new ScreenCapture.Layout([display]);
        var crop = layout.FromScreenPoints(new Point(-889.000001, 273), new Point(-1196.999999, 122));
        if (crop != new CaptureRegion(-1197, 122, 308, 151, layout.Key))
            throw new Exception("Selection changed physical pixel edges.");
        File.WriteAllText(Path.Combine(folder, "settings.json"), """
            {"Prompt":"Fictional orchard","Target":"BuiltIn",
             "Region":{"X":1,"Y":2,"Width":200,"Height":90,"ClientWidth":800,"ClientHeight":600,"ClientDpi":120}}
            """);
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
            layout.Validate(selected);
            if (selected != crop) throw new Exception("The capture moved.");
            reads++;
            var data = new byte[selected.Width * selected.Height * 3];
            data[0] = (byte)reads;
            data[^1] = 9;
            return ScreenCapture.Encode(BitmapSource.Create(selected.Width, selected.Height,
                96, 96, PixelFormats.Bgr24, null, data, selected.Width * 3));
        }
        Task Send(byte[] png)
        {
            using var stream = new MemoryStream(png);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            if (frame.PixelWidth != crop.Width || frame.PixelHeight != crop.Height)
                throw new Exception("Wrong handoff dimensions.");
            var first = new byte[3];
            new FormatConvertedBitmap(frame, PixelFormats.Bgr24, null, 0).CopyPixels(new Int32Rect(0, 0, 1, 1), first, 3, 0);
            if (first[0] != 2) throw new Exception("Reused the preview instead of taking a fresh capture.");
            sends++;
            return Task.CompletedTask;
        }
        Task Choose() => window.RunCaptureAsync(true, false, () => crop, Read, Send);
        try
        {
            window.Show();
            if (window.Send.IsEnabled || window.Prompt.Text != "Fictional orchard" || window.DestinationPicker.SelectedIndex != 1)
                throw new Exception("Unsafe legacy selection or lost prompt.");
            var timer = System.Diagnostics.Stopwatch.StartNew();
            long pickerStarted = 0;
            var selection = window.RunCaptureAsync(true, true, () =>
            {
                pickerStarted = timer.ElapsedMilliseconds;
                return crop;
            }, Read, Send);
            if (window.IsVisible || pickerStarted != 0) throw new Exception("Selection did not hide and wait.");
            await selection;
            if (pickerStarted < 2900) throw new Exception("Selection started before the countdown.");
            if (!window.Send.IsEnabled || reads != 1 || sends != 0 || window.Preview.Source == null)
                throw new Exception("Selection did not produce a preview only.");

            timer.Restart();
            var pending = window.RunCaptureAsync(false, true, () => null, Read, Send);
            if (window.IsVisible || reads != 1) throw new Exception("Countdown did not hide and wait.");
            await pending;
            if (timer.ElapsedMilliseconds < 2900 || reads != 2 || sends != 1)
                throw new Exception("Expected one delayed capture and one mock send.");

            layout = new ScreenCapture.Layout([display with { Dpi = 144 }]);
            await window.RunCaptureAsync(false, false, () => null, Read, Send);
            if (window.Send.IsEnabled || sends != 1 || !window.Status.Text.Contains("display layout"))
                throw new Exception("Changed display scaling must invalidate the crop.");
            layout = new ScreenCapture.Layout([display]);
            await Choose();
            await window.RunCaptureAsync(true, false, () => crop,
                _ => throw new InvalidOperationException("Read failed"), Send);
            if (window.Send.IsEnabled || window.Status.Text != "Read failed" || window.Preview.Source != null)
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
        throw new Exception("Accepted an unsafe crop.");
    }
}
