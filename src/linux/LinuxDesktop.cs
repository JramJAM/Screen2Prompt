namespace ScreenToBotCheck;

internal static class LinuxDesktop
{
    internal static bool PreferWayland(string? session, string? display, string? socket) =>
        session == "wayland" || (session != "x11" && (!string.IsNullOrEmpty(display) || !string.IsNullOrEmpty(socket)));

    private static bool WaylandSession => PreferWayland(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"),
        Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"), Environment.GetEnvironmentVariable("WAYLAND_SOCKET"));

    internal static bool Init()
    {
        // GTK can prefer XWayland when both sockets are advertised.
        if (WaylandSession && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GDK_BACKEND")))
            Gdk.Global.AllowedBackends = "wayland";
        string[] args = [];
        return Gtk.Application.InitCheck("screen-to-bot-check", ref args);
    }

    private static bool IsDisplay(string name)
    {
        var type = GLib.GType.FromName(name);
        return type.Val != IntPtr.Zero && type.IsInstance(Gdk.Display.Default.Handle);
    }

    // Never read an XWayland root even when GTK was explicitly forced to X11.
    internal static bool UseWaylandPicker => WaylandSession || IsDisplay("GdkWaylandDisplay");
    internal static bool NativeX11 => !WaylandSession && IsDisplay("GdkX11Display");

    internal static void CheckDisplay()
    {
        string? expected = Environment.GetEnvironmentVariable("STBC_EXPECT_BACKEND");
        if (expected == null) return;
        bool matches = expected switch
        {
            "wayland" => IsDisplay("GdkWaylandDisplay") && Environment.GetEnvironmentVariable("DISPLAY") == null,
            "x11" => NativeX11 && Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") == null,
            _ => false
        };
        if (!matches) throw new InvalidOperationException($"Expected an isolated native {expected} display.");
        Console.WriteLine($"Verified native GTK backend: {expected}.");
    }
}
