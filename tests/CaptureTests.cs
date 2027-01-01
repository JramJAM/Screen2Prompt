using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace JAMScreen2Prompt;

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
            if (first[0] != 1 || window.IsVisible || window.Prompt.Text != "Fictional orchard")
                throw new Exception("Handoff changed the selection or restored the window.");
            sends++;
            return Task.CompletedTask;
        }
        try
        {
            window.Show();
            if (!window.Send.IsEnabled || window.DestinationPicker.SelectedIndex != 1 ||
                window.FindName("Area") != null || !Equals(window.Send.Content, "Select area and send"))
                throw new Exception("Expected a single action with the saved destination.");
            var timer = System.Diagnostics.Stopwatch.StartNew();
            long pickerStarted = 0;
            var selection = window.RunCaptureAsync(() =>
            {
                pickerStarted = timer.ElapsedMilliseconds;
                return crop;
            }, Read, Send);
            if (window.IsVisible || pickerStarted != 0) throw new Exception("Selection did not hide and wait.");
            await window.RunCaptureAsync(() => crop, Read, Send, 0);
            await selection;
            if (pickerStarted < 2900 || timer.ElapsedMilliseconds - pickerStarted >= 2900 ||
                reads != 1 || sends != 1 || window.Preview.Source == null)
                throw new Exception("Expected one countdown, one read and one immediate mock handoff.");
            window.Width = 940;
            window.UpdateLayout();
            if (!window.CopyPromptButton.IsVisible || window.Fallback.ActualWidth < 300 ||
                window.Editor.TranslatePoint(new Point(), window.Workspace).X < window.Fallback.ActualWidth)
                throw new Exception("The selection and prompt should be side by side.");
            window.Width = window.MinWidth;
            window.UpdateLayout();
            if (window.Editor.TranslatePoint(new Point(), window.Workspace).Y < window.Fallback.ActualHeight ||
                window.Prompt.ActualWidth < 300 || window.Surface.ScrollableHeight <= 0)
                throw new Exception("Narrow windows should stack both panes and allow scrolling.");
            window.ClearButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            window.Width = 940;
            window.UpdateLayout();
            if (window.CopyPromptButton.IsVisible || window.Preview.Source != null ||
                window.Editor.ActualWidth != window.Workspace.ActualWidth || window.Prompt.Text != "Fictional orchard")
                throw new Exception("Clearing a preview should restore the full-width editor and retain the prompt.");
            await window.RunCaptureAsync(() => null, Read, Send, 0);
            if (!window.IsVisible || reads != 1 || sends != 1 || !window.Status.Text.Contains("canceled"))
                throw new Exception("Canceled selection reused a previous crop.");
            layout = new ScreenCapture.Layout([display with { Dpi = 144 }]);
            await window.RunCaptureAsync(() => crop, Read, Send, 0);
            if (sends != 1 || !window.Status.Text.Contains("display layout"))
                throw new Exception("Changed display scaling must invalidate the crop.");
            await window.RunCaptureAsync(() => crop, _ => throw new InvalidOperationException("Read failed"), Send, 0);
            if (sends != 1 || window.Status.Text != "Read failed")
                throw new Exception("Failed capture must stop the handoff.");
            window.Prompt.Text = " ";
            if (window.Send.IsEnabled) throw new Exception("Empty prompt allowed.");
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
