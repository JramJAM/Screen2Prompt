using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace JAMScreen2Prompt;

internal sealed class InvalidSelectionException(string message) : InvalidOperationException(message);

internal static class ScreenCapture
{
    internal sealed record Display(Int32Rect Bounds, uint Dpi, string Device);

    internal sealed class Layout
    {
        private readonly Display[] displays;
        internal readonly Int32Rect Bounds;
        internal readonly string Key;

        internal Layout(IEnumerable<Display> screens)
        {
            displays = screens.OrderBy(d => d.Bounds.X).ThenBy(d => d.Bounds.Y).ToArray();
            if (displays.Length == 0) throw DisplayError();
            int left = displays.Min(d => d.Bounds.X), top = displays.Min(d => d.Bounds.Y);
            Bounds = new(left, top, displays.Max(d => d.Bounds.X + d.Bounds.Width) - left,
                displays.Max(d => d.Bounds.Y + d.Bounds.Height) - top);
            Key = "desktop-v1|" + string.Join("|", displays.Select(d => FormattableString.Invariant(
                $"{d.Device}:{d.Bounds.X},{d.Bounds.Y},{d.Bounds.Width},{d.Bounds.Height},{d.Dpi}")));
        }

        internal CaptureRegion FromScreenPoints(Point start, Point end)
        {
            int X(double x) => (int)Math.Clamp(Math.Round(x), Bounds.X, Bounds.X + Bounds.Width);
            int Y(double y) => (int)Math.Clamp(Math.Round(y), Bounds.Y, Bounds.Y + Bounds.Height);
            var box = new Rect(start, end);
            int left = X(box.Left), top = Y(box.Top);
            return new(left, top, X(box.Right) - left, Y(box.Bottom) - top, Key);
        }

        internal void Validate(CaptureRegion area)
        {
            if (area.DisplayLayout != Key) throw DisplayError();
            if (area.Width is < 1 or > 32768 || area.Height is < 1 or > 32768 ||
                (long)area.Width * area.Height > 40_000_000)
                throw new InvalidSelectionException("Drag to select an area up to 40 megapixels.");

            // A virtual desktop may have gaps between differently sized monitors.
            long covered = 0;
            foreach (var display in displays)
            {
                var b = display.Bounds;
                long w = Math.Min((long)area.X + area.Width, b.X + b.Width) - Math.Max(area.X, b.X);
                long h = Math.Min((long)area.Y + area.Height, b.Y + b.Height) - Math.Max(area.Y, b.Y);
                if (w > 0 && h > 0) covered += w * h;
            }
            if (covered != (long)area.Width * area.Height)
                throw new InvalidSelectionException("Keep the entire rectangle on visible screens. Choose the area again.");
        }
    }

    private static InvalidSelectionException DisplayError() =>
        new("The display layout or scaling changed or could not be verified. Choose the screen area again.");

    private static Layout CurrentLayout()
    {
        var displays = new List<Display>();
        if (!EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            MonitorInfo info = new() { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(monitor, ref info) || GetDpiForMonitor(monitor, 0, out uint dpi, out _) != 0 || dpi == 0)
                return false;
            var b = info.Bounds;
            displays.Add(new(new(b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top), dpi, info.Device));
            return true;
        }, 0)) throw DisplayError();
        return new(displays);
    }

    internal static CaptureRegion? SelectRegion(bool automatic)
    {
        var layout = CurrentLayout();
        var desktop = layout.Bounds;
        var canvas = new Canvas { Background = Brushes.Transparent, Cursor = Cursors.Cross };
        var bounds = new RectangleGeometry();
        var cutout = new RectangleGeometry();
        var shade = new System.Windows.Shapes.Path
        {
            Fill = new SolidColorBrush(Color.FromArgb(125, 0, 0, 0)),
            Data = new CombinedGeometry(GeometryCombineMode.Exclude, bounds, cutout)
        };
        canvas.SizeChanged += (_, e) => bounds.Rect = new Rect(e.NewSize);
        canvas.Children.Add(shade);
        canvas.Children.Add(new System.Windows.Shapes.Path { Data = cutout, Stroke = Brushes.White, StrokeThickness = 2 });
        var hint = new TextBlock
        {
            Text = automatic ? "Drag to select. Release to send to ChatGPT. Esc cancels."
                : "Drag to select. Release to open ChatGPT for manual paste. Esc cancels.",
            FontSize = 16,
            Padding = new Thickness(12),
            Foreground = Brushes.White,
            Background = Brushes.Black
        };
        canvas.Children.Add(hint);
        var overlay = new Window
        {
            Title = "Choose screen area",
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Topmost = true,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            Width = 1,
            Height = 1,
            Content = canvas
        };
        CaptureRegion? selected = null;
        Point? start = null;
        bool positioned = false, closing = false;
        overlay.Loaded += (_, _) =>
        {
            nint window = new WindowInteropHelper(overlay).Handle;
            for (int i = 0; i < 2; i++)
                SetWindowPos(window, -1, desktop.X, desktop.Y, desktop.Width, desktop.Height, 0);
            positioned = Aligned(window, desktop);
            if (!positioned) { overlay.Close(); return; }
            var origin = canvas.PointFromScreen(new Point(0, 0));
            Canvas.SetLeft(hint, origin.X);
            Canvas.SetTop(hint, origin.Y);
            overlay.Activate();
        };
        overlay.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) overlay.Close(); };
        overlay.Closing += (_, _) => closing = true;
        overlay.Deactivated += (_, _) => { if (!closing) overlay.Close(); };
        canvas.MouseLeftButtonDown += (_, e) =>
        {
            if (!canvas.CaptureMouse()) return;
            start = e.GetPosition(canvas);
            hint.Visibility = Visibility.Collapsed;
        };
        canvas.MouseMove += (_, e) =>
        {
            if (start is not { } anchor || !canvas.IsMouseCaptured) return;
            var box = new Rect(anchor, e.GetPosition(canvas));
            box.Intersect(new Rect(canvas.RenderSize));
            cutout.Rect = box;
        };
        canvas.MouseLeftButtonUp += (_, e) =>
        {
            if (start is not { } anchor || !canvas.IsMouseCaptured) return;
            positioned = Aligned(new WindowInteropHelper(overlay).Handle, desktop);
            if (positioned)
                selected = layout.FromScreenPoints(canvas.PointToScreen(anchor), canvas.PointToScreen(e.GetPosition(canvas)));
            canvas.ReleaseMouseCapture();
            if (!closing) overlay.Close();
        };
        overlay.ShowDialog();
        if (!positioned) throw DisplayError();
        if (selected != null) CurrentLayout().Validate(selected);
        return selected;
    }

    private static bool Aligned(nint window, Int32Rect desktop) =>
        GetWindowRect(window, out var r) && r.Left == desktop.X && r.Top == desktop.Y &&
        r.Right - r.Left == desktop.Width && r.Bottom - r.Top == desktop.Height;

    internal static byte[] Capture(CaptureRegion area)
    {
        // Match the PerMonitorV2 selector even on a reused worker thread.
        nint previous = SetThreadDpiAwarenessContext(-4);
        if (previous == 0) throw DisplayError();
        try
        {
            CurrentLayout().Validate(area);
            // Let the compositor finish removing the main window or selection overlay.
            if (DwmFlush() != 0) throw CaptureError();
            var pixels = ReadPixels(area);
            CurrentLayout().Validate(area);
            return Encode(pixels);
        }
        finally { SetThreadDpiAwarenessContext(previous); }
    }

    private static InvalidOperationException CaptureError() =>
        new("Windows could not capture the selected screen area. Try again.");

    private static BitmapSource ReadPixels(CaptureRegion area)
    {
        // Copy just the requested pixels, including layered windows visible in the rectangle.
        const uint Srccopy = 0x00CC0020, CaptureBlt = 0x40000000;
        nint screen = GetDC(0);
        if (screen == 0) throw CaptureError();
        nint dc = 0, bitmap = 0;
        try
        {
            dc = CreateCompatibleDC(screen);
            bitmap = CreateCompatibleBitmap(screen, area.Width, area.Height);
            if (dc == 0 || bitmap == 0) throw CaptureError();
            nint original = SelectObject(dc, bitmap);
            if (original == 0 || original == -1) throw CaptureError();
            try
            {
                if (!BitBlt(dc, 0, 0, area.Width, area.Height, screen, area.X, area.Y, Srccopy | CaptureBlt))
                    throw CaptureError();
            }
            finally { SelectObject(dc, original); }
            return Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        }
        finally
        {
            if (dc != 0) DeleteDC(dc);
            if (bitmap != 0) DeleteObject(bitmap);
            ReleaseDC(0, screen);
        }
    }

    internal static byte[] Encode(BitmapSource pixels)
    {
        var rgb = new FormatConvertedBitmap(pixels, PixelFormats.Bgr24, null, 0);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rgb));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }

    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Bounds, Work;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    private delegate bool MonitorProc(nint monitor, nint dc, nint rect, nint data);
    [DllImport("user32")] private static extern bool EnumDisplayMonitors(nint dc, nint rect, MonitorProc callback, nint data);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("shcore")] private static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32")] private static extern nint SetThreadDpiAwarenessContext(nint context);
    [DllImport("user32")] private static extern bool GetWindowRect(nint window, out NativeRect rect);
    [DllImport("user32")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("dwmapi")] private static extern int DwmFlush();
    [DllImport("gdi32")] private static extern bool BitBlt(nint dc, int x, int y, int w, int h, nint src, int sx, int sy, uint op);
    [DllImport("user32")] private static extern nint GetDC(nint window);
    [DllImport("user32")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] private static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32")] private static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32")] private static extern bool DeleteObject(nint obj);
    [DllImport("gdi32")] private static extern bool DeleteDC(nint dc);
}
