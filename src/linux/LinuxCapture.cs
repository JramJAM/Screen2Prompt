using System.Diagnostics;
using System.Text.RegularExpressions;

namespace JAMScreen2Prompt;

internal static class LinuxCapture
{
    private const string Fallback = "Use Open PNG with a cropped screenshot.";

    private const string Slurp = "/usr/bin/slurp", Grim = "/usr/bin/grim";
    internal static bool HasDirectPicker => File.Exists(Slurp) && File.Exists(Grim);

    internal static Task<byte[]?> SelectAsync(bool portal) =>
        portal ? SelectPortalAsync() : LinuxDesktop.UseWaylandPicker ? SelectWaylandAsync() : Task.FromResult(SelectX11());

    internal static bool Readable(int width, int height) =>
        width >= 32 && height >= 16 && (long)width * height <= 40_000_000;

    private static byte[]? SelectX11()
    {
        var display = Gdk.Display.Default;
        if (!LinuxDesktop.NativeX11 || !display.SupportsShapes || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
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
            throw new InvalidOperationException("Drag a rectangle at least 32 pixels wide and 16 pixels high within the screen.");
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
        using var picker = Process.Start(new ProcessStartInfo(Slurp)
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
            throw new InvalidOperationException("Could not select an area. Try Desktop picker or Open PNG.");

        return await ReadCaptureAsync(new ProcessStartInfo(Grim)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            ArgumentList = { "-g", geometry, "-" }
        }, portal: false);
    }

    private static Task<byte[]?> SelectPortalAsync()
    {
        const string python = "/usr/bin/python3";
        string script = Path.Combine(AppContext.BaseDirectory, "portal.py");
        if (!File.Exists(python) || !File.Exists(script))
            throw new InvalidOperationException("Desktop picker needs Python 3 and PyGObject. " + Fallback);
        return ReadCaptureAsync(new ProcessStartInfo(python)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            ArgumentList = { "-I", script }
        }, portal: true);
    }

    private static async Task<byte[]?> ReadCaptureAsync(ProcessStartInfo start, bool portal)
    {
        using var capture = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(150));
        using var stop = timeout.Token.Register(() =>
        {
            try { capture.Kill(); }
            catch (InvalidOperationException) { }
        });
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
        if (portal && capture.ExitCode == 2) return null;
        if (portal && capture.ExitCode == 3)
            throw new InvalidOperationException("The screenshot exceeds 15 MB. " + Fallback);
        if (capture.ExitCode != 0 || image.Length == 0)
            throw new InvalidOperationException(portal
                ? "Desktop capture was denied or unavailable. Check the screenshot portal and Python 3 with PyGObject. " + Fallback
                : "Could not capture the selected area. Try Desktop picker or Open PNG.");
        return image.ToArray();
    }
}
