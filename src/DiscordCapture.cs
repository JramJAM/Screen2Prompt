using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ScreenToPrompt;

internal sealed class InvalidSelectionException(string message) : InvalidOperationException(message);

internal static class DiscordCapture
{
    private sealed record Target(nint Window, uint ProcessId, Int32Rect Client, uint Dpi);

    internal static CaptureRegion? SelectRegion()
    {
        var target = ForegroundDiscord();
        var client = target.Client;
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
            Text = "Drag around the messages to share. Press Esc to cancel.",
            FontSize = 16,
            Padding = new Thickness(12),
            Foreground = Brushes.White,
            Background = Brushes.Black
        };
        canvas.Children.Add(hint);
        var overlay = new Window
        {
            Title = "Choose Discord messages",
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            Width = 1,
            Height = 1,
            Content = canvas
        };
        CaptureRegion? selected = null;
        Point? start = null;
        bool positioned = false;
        overlay.Loaded += (_, _) =>
        {
            nint window = new WindowInteropHelper(overlay).Handle;
            // Moving to a different monitor can change the WPF scale during the first move.
            for (int i = 0; i < 2; i++)
                SetWindowPos(window, 0, client.X, client.Y, client.Width, client.Height, 0);
            positioned = TryReadClient(window) == client;
            if (!positioned) overlay.Close();
        };
        overlay.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) overlay.Close(); };
        bool closing = false;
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
            positioned = TryReadClient(new WindowInteropHelper(overlay).Handle) == client;
            if (positioned)
                selected = FromScreenPoints(client, target.Dpi, canvas.PointToScreen(anchor),
                    canvas.PointToScreen(e.GetPosition(canvas)));
            canvas.ReleaseMouseCapture();
            overlay.Close();
        };
        overlay.ShowDialog();
        if (!positioned)
            throw new InvalidOperationException("Could not align the selection. Move Discord onto one screen and try again.");
        if (selected is null) return null;
        if (TryReadClient(target.Window) != client || GetDpiForWindow(target.Window) != target.Dpi)
            throw new InvalidOperationException("Discord moved during setup. Choose the message area again.");
        ValidateRegion(selected, client, target.Dpi);
        CheckVisible(target, selected);
        return selected;
    }

    internal static CaptureRegion FromScreenPoints(Int32Rect client, uint dpi, Point start, Point end)
    {
        // PointToScreen already returns device pixels. Round the two edges independently.
        int X(double x) => (int)Math.Clamp(Math.Round(x - client.X), 0, client.Width);
        int Y(double y) => (int)Math.Clamp(Math.Round(y - client.Y), 0, client.Height);
        var box = new Rect(start, end);
        int left = X(box.Left), top = Y(box.Top);
        return new(left, top, X(box.Right) - left, Y(box.Bottom) - top, client.Width, client.Height, dpi);
    }

    internal static byte[] Capture(CaptureRegion region)
    {
        // Match the PerMonitorV2 selection overlay even on a reused thread-pool thread.
        nint previous = SetThreadDpiAwarenessContext(-4);
        if (previous == 0) throw new InvalidOperationException("Could not verify display scaling. Nothing was sent.");
        try { return CapturePhysicalPixels(region); }
        finally { SetThreadDpiAwarenessContext(previous); }
    }

    private static byte[] CapturePhysicalPixels(CaptureRegion region)
    {
        var target = ForegroundDiscord();
        ValidateRegion(region, target.Client, target.Dpi);
        CheckVisible(target, region);
        var pixels = ReadPixels(target.Window, region);
        if (ForegroundDiscord() != target)
            throw new InvalidOperationException("Discord changed during capture. Keep it in front and try again.");
        CheckVisible(target, region);
        if (pixels.PixelWidth != region.Width || pixels.PixelHeight != region.Height)
            throw new InvalidSelectionException("The capture did not match the selected area. Choose the area again.");
        return Encode(pixels);
    }

    internal static void ValidateRegion(CaptureRegion region, Int32Rect client, uint dpi)
    {
        if (region.ClientWidth != client.Width || region.ClientHeight != client.Height)
            throw new InvalidSelectionException($"The area was selected at {region.ClientWidth} × {region.ClientHeight}. " +
                $"Discord is now {client.Width} × {client.Height}. Choose the area again.");
        if (dpi == 0 || region.ClientDpi != dpi)
            throw new InvalidSelectionException("The area does not match the current display scaling. Choose the area again.");
        if (region.X < 0 || region.Y < 0 || region.Width < 32 || region.Height < 16 ||
            region.X > client.Width - region.Width || region.Y > client.Height - region.Height ||
            (long)client.Width * client.Height > 40_000_000)
            throw new InvalidSelectionException("Choose a readable rectangle of messages inside Discord.");
    }

    private static Target ForegroundDiscord()
    {
        var error = new InvalidOperationException("Bring the Discord desktop chat to the front and try again.");
        nint window = GetForegroundWindow();
        var className = new StringBuilder(128);
        if (window == 0 || IsIconic(window) || !IsWindowVisible(window) ||
            GetClassName(window, className, className.Capacity) == 0 || className.ToString() != "Chrome_WidgetWin_1" ||
            GetWindowThreadProcessId(window, out uint pid) == 0) throw error;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            string? file = process.MainModule?.FileName;
            if (file is null || !IsDiscordPath(file) || process.MainWindowHandle != window) throw error;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            throw error;
        }
        uint dpi = GetDpiForWindow(window);
        if (dpi == 0) throw error;
        return new(window, pid, TryReadClient(window) ?? throw error, dpi);
    }

    internal static bool IsDiscordPath(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        if (name is not ("Discord" or "DiscordPTB" or "DiscordCanary")) return false;
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var folder = Path.GetDirectoryName(path);
        string version = Path.GetFileName(folder) ?? "";
        return version.StartsWith("app-", StringComparison.OrdinalIgnoreCase) &&
            Version.TryParse(version[4..], out _) &&
            path.Equals(Path.Combine(local, name, version, name + ".exe"), StringComparison.OrdinalIgnoreCase);
    }

    private static Int32Rect? TryReadClient(nint window)
    {
        NativePoint origin = default;
        if (!GetClientRect(window, out var size) || !ClientToScreen(window, ref origin) ||
            size.Right <= 0 || size.Bottom <= 0)
            return null;
        return new(origin.X, origin.Y, size.Right, size.Bottom);
    }

    private static void CheckVisible(Target target, CaptureRegion region)
    {
        int x = target.Client.X + region.X, y = target.Client.Y + region.Y;
        NativeRect crop = new() { Left = x, Top = y, Right = x + region.Width, Bottom = y + region.Height };
        MonitorInfo info = new() { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromRect(ref crop, 0), ref info) ||
            crop.Left < info.Bounds.Left || crop.Top < info.Bounds.Top ||
            crop.Right > info.Bounds.Right || crop.Bottom > info.Bounds.Bottom)
            throw new InvalidOperationException("Keep the whole message area visible on one screen.");

        bool reached = false;
        EnumWindows((window, _) =>
        {
            if (window == target.Window) { reached = true; return false; }
            if (!IsWindowVisible(window) || IsIconic(window)) return true;
            if (!GetWindowRect(window, out var other)) return false;
            if (other.Left >= crop.Right || other.Right <= crop.Left ||
                other.Top >= crop.Bottom || other.Bottom <= crop.Top) return true;
            const int DWMWA_CLOAKED = 14;
            return DwmGetWindowAttribute(window, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0;
        }, 0);
        if (!reached) throw new InvalidOperationException("Uncover the Discord messages and try again.");
    }

    private static BitmapSource ReadPixels(nint window, CaptureRegion region)
    {
        // Ask only Discord to render. Never fall back to copying pixels from the desktop.
        const uint PW_CLIENTONLY = 1, PW_RENDERFULLCONTENT = 2;
        var error = new InvalidOperationException("Windows could not capture Discord. Restore the window and try again.");
        nint source = GetDC(window);
        if (source == 0) throw error;
        nint dc = CreateCompatibleDC(source);
        nint bitmap = CreateCompatibleBitmap(source, region.ClientWidth, region.ClientHeight);
        ReleaseDC(window, source);
        try
        {
            if (dc == 0 || bitmap == 0) throw error;
            nint original = SelectObject(dc, bitmap);
            if (original == 0) throw error;
            try
            {
                if (!PrintWindow(window, dc, PW_CLIENTONLY | PW_RENDERFULLCONTENT)) throw error;
            }
            finally { SelectObject(dc, original); }
            return Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0,
                new Int32Rect(region.X, region.Y, region.Width, region.Height), BitmapSizeOptions.FromEmptyOptions());
        }
        finally
        {
            if (dc != 0) DeleteDC(dc);
            if (bitmap != 0) DeleteObject(bitmap);
        }
    }

    internal static byte[] Encode(BitmapSource pixels)
    {
        var rgb = new FormatConvertedBitmap(pixels, PixelFormats.Bgr24, null, 0);
        int stride = rgb.PixelWidth * 3;
        var data = new byte[stride * rgb.PixelHeight];
        rgb.CopyPixels(data, stride, 0);
        if (data.AsSpan(3).SequenceEqual(data.AsSpan(0, data.Length - 3)))
            throw new InvalidOperationException("The capture was blank. Check that Discord shows messages and try again.");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rgb));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }

    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public NativeRect Bounds, Work; public int Flags; }
    private delegate bool EnumProc(nint window, nint data);
    [DllImport("user32")] private static extern nint SetThreadDpiAwarenessContext(nint context);
    [DllImport("user32")] private static extern uint GetDpiForWindow(nint window);
    [DllImport("user32")] private static extern nint GetForegroundWindow();
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, StringBuilder name, int max);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32")] private static extern bool IsIconic(nint window);
    [DllImport("user32")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] private static extern bool GetClientRect(nint window, out NativeRect rect);
    [DllImport("user32")] private static extern bool ClientToScreen(nint window, ref NativePoint point);
    [DllImport("user32")] private static extern bool GetWindowRect(nint window, out NativeRect rect);
    [DllImport("user32")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32")] private static extern bool EnumWindows(EnumProc callback, nint data);
    [DllImport("user32")] private static extern nint MonitorFromRect(ref NativeRect rect, uint flags);
    [DllImport("user32")] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("dwmapi")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
    [DllImport("user32")] private static extern nint GetDC(nint window);
    [DllImport("user32")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("user32")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] private static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32")] private static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32")] private static extern bool DeleteObject(nint obj);
    [DllImport("gdi32")] private static extern bool DeleteDC(nint dc);
}
