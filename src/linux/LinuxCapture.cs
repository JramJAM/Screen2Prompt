using System.Diagnostics;
using System.Text.RegularExpressions;

namespace ScreenshotToChat;

internal static class LinuxCapture
{
    private const string Fallback = "Use Open PNG with a cropped image of the messages.";

    internal static Task<byte[]?> SelectAsync()
    {
        // An XWayland display cannot represent the Wayland desktop.
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) ||
            Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") == "wayland")
            return SelectWaylandAsync();

        return Task.FromResult(SelectX11());
    }

    private static bool Readable(int width, int height) =>
        width >= 32 && height >= 16 && (long)width * height <= 40_000_000;

    private static byte[]? SelectX11()
    {
        var display = Gdk.Display.Default;
        if (!display.SupportsShapes || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
            throw new InvalidOperationException("Area selection is unavailable. " + Fallback);

        var root = display.DefaultScreen.RootWindow;
        var overlay = new Gtk.Window(Gtk.WindowType.Popup) { AppPaintable = true };
        overlay.Move(0, 0);
        overlay.SetDefaultSize(root.Width, root.Height);
        overlay.AddEvents((int)(Gdk.EventMask.ButtonPressMask | Gdk.EventMask.ButtonReleaseMask |
            Gdk.EventMask.PointerMotionMask | Gdk.EventMask.KeyPressMask));
        overlay.Drawn += (_, e) => { e.Cr.SetSourceRGB(0.1, 0.72, 1); e.Cr.Paint(); };

        // Shape the overlay into an outline. No background pixels are needed for selection.
        void Outline(Gdk.Rectangle box)
        {
            using var border = new Cairo.Region(new Cairo.RectangleInt
            { X = box.X - 2, Y = box.Y - 2, Width = box.Width + 4, Height = box.Height + 4 });
            border.SubtractRectangle(new Cairo.RectangleInt
            { X = box.X, Y = box.Y, Width = box.Width, Height = box.Height });
            overlay.ShapeCombineRegion(border);
        }

        var loop = new GLib.MainLoop();
        Gdk.Point? start = null;
        Gdk.Rectangle? selected = null;
        overlay.KeyPressEvent += (_, e) => { if (e.Event.Key == Gdk.Key.Escape) loop.Quit(); };
        overlay.GrabBrokenEvent += (_, _) => loop.Quit();
        overlay.ButtonPressEvent += (_, e) =>
        {
            if (e.Event.Button == 1) start = new((int)e.Event.XRoot, (int)e.Event.YRoot);
            else loop.Quit();
        };
        overlay.MotionNotifyEvent += (_, e) =>
        {
            if (start is { } point) Outline(Box(point, (int)e.Event.XRoot, (int)e.Event.YRoot));
        };
        overlay.ButtonReleaseEvent += (_, e) =>
        {
            if (e.Event.Button != 1 || start is not { } point) return;
            selected = Box(point, (int)e.Event.XRoot, (int)e.Event.YRoot);
            loop.Quit();
        };

        using var cursor = new Gdk.Cursor(display, Gdk.CursorType.Crosshair);
        var seat = display.DefaultSeat;
        try
        {
            Outline(default);
            overlay.Show();
            if (seat.Grab(overlay.Window, Gdk.SeatCapabilities.Pointer | Gdk.SeatCapabilities.Keyboard,
                false, cursor, null, null) != Gdk.GrabStatus.Success)
                throw new InvalidOperationException("Could not start area selection. " + Fallback);
            try { loop.Run(); }
            finally { seat.Ungrab(); }
        }
        finally { overlay.Destroy(); }

        if (selected is not { } area) return null;
        display.Sync();
        if (!Readable(area.Width * root.ScaleFactor, area.Height * root.ScaleFactor) || area.X < 0 || area.Y < 0 ||
            area.X > root.Width - area.Width || area.Y > root.Height - area.Height)
            throw new InvalidOperationException("Drag a readable rectangle around the messages.");
        using var image = new Gdk.Pixbuf(root, area.X, area.Y, area.Width, area.Height);
        if (image.Handle == 0) throw new InvalidOperationException("Capture failed. " + Fallback);
        return image.SaveToBuffer("png");
    }

    internal static Gdk.Rectangle Box(Gdk.Point start, int x, int y) =>
        new(Math.Min(start.X, x), Math.Min(start.Y, y), Math.Abs(x - start.X), Math.Abs(y - start.Y));

    internal static bool ValidGeometry(string geometry)
    {
        var match = Regex.Match(geometry, @"\A-?[0-9]{1,6},-?[0-9]{1,6} ([0-9]{1,6})x([0-9]{1,6})\z");
        return match.Success && Readable(int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value));
    }

    private static async Task<byte[]?> SelectWaylandAsync()
    {
        const string slurp = "/usr/bin/slurp", grim = "/usr/bin/grim";
        if (!File.Exists(slurp) || !File.Exists(grim))
            throw new InvalidOperationException("Wayland selection needs slurp and grim on a compatible desktop. " + Fallback);

        using var picker = Process.Start(new ProcessStartInfo(slurp)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            ArgumentList = { "-f", "%x,%y %wx%h" }
        })!;
        picker.StandardInput.Close(); // Do not accept suggested rectangles from inherited input.
        var error = picker.StandardError.ReadToEndAsync();
        string geometry = (await picker.StandardOutput.ReadToEndAsync()).TrimEnd('\n');
        await picker.WaitForExitAsync();
        string reason = (await error).Trim();
        if (picker.ExitCode == 1 && reason is "" or "selection cancelled") return null;
        if (picker.ExitCode != 0 || !ValidGeometry(geometry))
            throw new InvalidOperationException("Wayland could not select a readable area. " + Fallback);

        using var capture = Process.Start(new ProcessStartInfo(grim)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            ArgumentList = { "-g", geometry, "-" }
        })!;
        using var image = new MemoryStream();
        var buffer = new byte[81920];
        int count;
        while ((count = await capture.StandardOutput.BaseStream.ReadAsync(buffer)) > 0)
        {
            if (image.Length + count > CaptureWorkflow.MaximumBytes)
            {
                capture.Kill();
                await capture.WaitForExitAsync();
                throw new InvalidOperationException("Select a smaller area to keep the image under 15 MB.");
            }
            image.Write(buffer, 0, count);
        }
        await capture.WaitForExitAsync();
        if (capture.ExitCode != 0 || image.Length == 0)
            throw new InvalidOperationException("Wayland could not capture the selected area. " + Fallback);
        return image.ToArray();
    }
}
