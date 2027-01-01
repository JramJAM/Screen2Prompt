using Gtk;

namespace JAMScreen2Prompt;

internal static class Program
{
    public static int Main(string[] args)
    {
        if (!LinuxDesktop.Init())
        {
            Console.Error.WriteLine("Could not connect to the display. Run this app from your graphical desktop session.");
            return 1;
        }
        if (args is ["--manual"] or ["--smoke"]) return CheckWindow(args[0] == "--manual");
        if (args is not ([] or ["--capture"])) return 2;

        // GApplication forwards launches to the existing window on desktops with a session bus.
        // Keep the single-instance ID compatible with existing launchers and profiles.
        using var app = new Application("io.github.JramJAM.ScreenToPrompt", GLib.ApplicationFlags.None);
        using var capture = new GLib.SimpleAction("capture", null);
        LinuxWindow? window = null;
        capture.Activated += (_, _) => window?.SelectArea();
        app.AddAction(capture);
        app.Activated += (_, _) =>
        {
            if (window == null)
            {
                string config = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData,
                    Environment.SpecialFolderOption.DoNotVerify);
                window = new LinuxWindow(Preferences.DataFolder(config));
                app.AddWindow(window);
                if (args is ["--capture"])
                {
                    window.SelectArea();
                    return;
                }
            }
            window.ShowWhenReady();
        };
        if (args is ["--capture"] && app.Register(null) && app.IsRemote)
            app.ActivateAction("capture", null);
        return ((GLib.Application)app).Run("jam-screen2prompt", []);
    }

    private static int CheckWindow(bool manual)
    {
        LinuxDesktop.CheckDisplay();
        string folder = Directory.CreateTempSubdirectory("JAMScreen2Prompt-").FullName;
        try
        {
            if (manual)
            {
                Settings.Default.ThemeName = "Adwaita";
                new Preferences(Preferences.DefaultPrompt, null, Appearance: AppAppearance.Dark).Save(folder);
            }
            var window = new LinuxWindow(folder, isolated: true);
            window.ShowWhenReady();
            int result = 1;
            GLib.Timeout.Add(500, () =>
            {
                try
                {
                    if (manual)
                    {
                        // Render only this isolated GTK widget tree, even if another window overlaps it.
                        int width = window.AllocatedWidth, height = window.AllocatedHeight;
                        using var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, width, height);
                        using var context = new Cairo.Context(surface);
                        window.Draw(context);
                        using var image = new Gdk.Pixbuf(surface, 0, 0, width, height);
                        if (!image.Save("linux-setup.png", "png")) throw new IOException();
                    }
                    else window.SmokeTest();
                    result = 0;
                }
                catch (Exception e) { Console.Error.WriteLine(e); }
                finally { window.Destroy(); Application.Quit(); }
                return false;
            });
            Application.Run();
            return result;
        }
        finally { Directory.Delete(folder, true); }
    }
}
