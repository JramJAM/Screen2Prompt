namespace ScreenToPrompt;

internal static class LinuxCaptureTests
{
    internal static void Run(string folder)
    {
        if (!LinuxDesktop.PreferWayland("wayland", null, null) ||
            !LinuxDesktop.PreferWayland(null, "wayland-1", null) ||
            !LinuxDesktop.PreferWayland(null, null, "9") ||
            LinuxDesktop.PreferWayland("x11", "stale", null) || LinuxDesktop.PreferWayland(null, null, null))
            throw new Exception("Unexpected backend preference.");
        if (LinuxDesktop.NativeX11 == LinuxDesktop.UseWaylandPicker)
            throw new Exception("Expected one native selection route.");

        var window = new LinuxWindow(folder, isolated: true);
        window.ShowWhenReady();
        var appearance = window.Appearance;
        bool initial = appearance.Dark;
        appearance.Toggle.Click();
        if (appearance.Dark == initial || Preferences.Load(folder).Appearance != (initial ? AppAppearance.Light : AppAppearance.Dark) ||
            !appearance.Toggle.Accessible.Name.Contains(initial ? "Light" : "Dark"))
            throw new Exception("Appearance toggle failed to change and save the displayed mode.");
        appearance.Switch(system: true);
        if (appearance.Dark != initial || Preferences.Load(folder).Appearance != AppAppearance.System)
            throw new Exception("System Default was not restored.");
        var settings = Gtk.Settings.Default;
        string theme = settings.ThemeName;
        try
        {
            settings.ThemeName = "HighContrastInverse";
            if (!appearance.Dark || !appearance.Toggle.Accessible.Name.Contains("high contrast"))
                throw new Exception("Did not follow the desktop high contrast theme.");
            appearance.Toggle.Click();
            if (!appearance.Dark || appearance.Choice != AppAppearance.Light)
                throw new Exception("High contrast must take priority without replacing the saved choice.");
            settings.ThemeName = "Adwaita";
            if (appearance.Dark) throw new Exception("The saved light choice must resume after high contrast.");
            appearance.Switch(system: true);
        }
        finally { settings.ThemeName = theme; }
        // Exercise ownership only on the private Xvfb desktop. Headless Weston has no input seat.
        if (LinuxDesktop.NativeX11 && Environment.GetEnvironmentVariable("STP_EXPECT_BACKEND") == "x11")
        {
            using var pixels = new Gdk.Pixbuf(Gdk.Colorspace.Rgb, false, 8, 50, 25);
            pixels.Fill(0x1478ceff);
            byte[] image = pixels.SaveToBuffer("png");
            var transfer = new TransferClipboard(window);
            var clipboard = Gtk.Clipboard.Get(Gdk.Atom.Intern("CLIPBOARD", false));
            if (!transfer.Set("UTF8_STRING", "Fictional"u8.ToArray()) ||
                clipboard.WaitForText() != "Fictional" || !transfer.Served)
                throw new Exception("Could not confirm prompt ownership.");
            if (!transfer.Set("image/png", image) || !transfer.Owned || transfer.Served)
                throw new Exception("Could not confirm image ownership.");
            using var contents = clipboard.WaitForContents(Gdk.Atom.Intern("image/png", false));
            if (!image.SequenceEqual(contents.Data)) throw new Exception("Clipboard PNG changed.");
            clipboard.Clear();
            if (!transfer.Lost) throw new Exception("Lost clipboard ownership was not detected.");
        }

        var loop = new GLib.MainLoop();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        bool hiddenAtSelection = false;
        window.HideThenPick(() =>
        {
            clock.Stop();
            hiddenAtSelection = !window.Visible;
            loop.Quit();
        });
        if (window.Visible) throw new Exception("The app must hide before the delay starts.");
        loop.Run();
        window.Destroy();
        if (!hiddenAtSelection || clock.ElapsedMilliseconds < 2999)
            throw new Exception("Selection must start after three seconds with the app hidden.");

        var forward = LinuxCapture.Box(new(10, 50), 410, 250);
        var reverse = LinuxCapture.Box(new(410, 250), 10, 50);
        if (forward != reverse || forward != new Gdk.Rectangle(10, 50, 400, 200))
            throw new Exception("Dragging backwards should select the same pixels.");

        if (!LinuxCapture.ValidGeometry("-120,30 400x200") || !LinuxCapture.ValidGeometry("0,0 32x16"))
            throw new Exception("Valid area was rejected.");
        foreach (var invalid in new[] { "", "0,0 0x0", "0,0 31x16", "0,0 32x15", "0,0 999999x999999",
                     "0,0 100x100\n1,1 100x100", "-o screen", "0,0 100x100 --help" })
            if (LinuxCapture.ValidGeometry(invalid))
                throw new Exception("Invalid area was accepted.");

        var anchor = CropDialog.Pixel(22, 10, 160, 90, .5);
        var end = CropDialog.Pixel(-10, 80, 160, 90, .5);
        var box = LinuxCapture.Box(anchor, end.X, end.Y);
        if (box != new Gdk.Rectangle(0, 20, 44, 70)) throw new Exception("Crop did not match scaled pixels.");
        using var sample = new Gdk.Pixbuf(Gdk.Colorspace.Rgb, false, 8, 160, 90);
        sample.Fill(0xff0000ff);
        using var region = new Gdk.Pixbuf(sample, 0, 20, 44, 70);
        region.Fill(0x3975caff);
        using var cropped = new Gdk.Pixbuf(CropDialog.Crop(sample, box));
        if (cropped.Width != 44 || cropped.Height != 70 || System.Runtime.InteropServices.Marshal.ReadByte(cropped.Pixels) != 0x39)
            throw new Exception("Unexpected pixels in the cropped PNG.");
        foreach (var bad in new Gdk.Rectangle[] { default, new(-1, 0, 40, 20), new(0, 75, 40, 20), new(140, 0, 40, 20) })
        {
            try { CropDialog.Crop(sample, bad); }
            catch (InvalidOperationException) { continue; }
            throw new Exception("Accepted an empty or out-of-bounds crop.");
        }
    }
}
