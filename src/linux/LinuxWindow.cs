using Gtk;

namespace ScreenToPrompt;

internal sealed class LinuxWindow : Window
{
    private readonly string folder;
    private readonly bool isolated;
    private Preferences preferences;
    internal Appearance Appearance { get; }
    private readonly CornerClick corner = new(Settings.Default.DndDragThreshold, Settings.Default.DndDragThreshold);
    private readonly TextView prompt = Editor();
    private readonly Label status = Line("");
    private readonly Image preview = new() { NoShowAll = true };
    private readonly Button copyImage = new("Copy image") { Sensitive = false };
    private readonly Button copyPrompt = new("Copy prompt");
    private readonly Button clear = new("Clear preview") { Sensitive = false };
    private readonly Button open = new("Open ChatGPT");
    private readonly Button select = new("Select area and send");
    private readonly bool portalDefault = LinuxDesktop.UseWaylandPicker && !LinuxCapture.HasDirectPicker;
    private Gdk.Pixbuf? original;
    private Dialog? license;
    private bool busy;

    internal LinuxWindow(string folder, bool isolated = false) : base("Screen to Prompt")
    {
        this.folder = folder;
        this.isolated = isolated;
        SetDefaultSize(618, 654);
        if (LinuxDesktop.NativeX11) SetPosition(WindowPosition.Center);
        IconName = "camera-photo";
        var css = new CssProvider();
        css.LoadFromData("""
            .stp-card { background-color: alpha(@theme_base_color, .45);
                        border: 1px solid alpha(@theme_fg_color, .16); border-radius: 11px; padding: 15px; }
            .stp-title { font-size: 180%; font-weight: bold; }
            .stp-heading { font-size: 117%; font-weight: bold; }
            .stp-icon { background-color: @theme_selected_bg_color; color: @theme_selected_fg_color;
                        border-radius: 12px; padding: 11px; }
            """);
        StyleContext.AddProviderForScreen(Screen, css, 600);
        var page = new Box(Orientation.Vertical, 12);
        var scroll = new ScrolledWindow { Margin = 20 };
        scroll.SetPolicy(PolicyType.Automatic, PolicyType.Automatic);
        scroll.Add(page);
        // Measure the hidden license gesture from the content, excluding GTK's
        // client-side title bar and resize shadow on Wayland.
        var content = new EventBox();
        content.Add(scroll);
        Add(content);

        var title = new Box(Orientation.Vertical, 2);
        title.PackStart(Line("Screen to Prompt", "stp-title"), false, false, 0);
        title.PackStart(Line("Pair a screenshot with a prompt for ChatGPT"), false, false, 0);
        var icon = Image.NewFromIconName("camera-photo-symbolic", IconSize.LargeToolbar);
        icon.StyleContext.AddClass("stp-icon");
        status.Text = "Select area and send shares the crop and prompt with ChatGPT and replaces your clipboard.";
        try { preferences = Preferences.Load(folder); }
        catch
        {
            preferences = new Preferences(Preferences.DefaultPrompt, null);
            status.Text = "Could not load your saved settings. Using defaults until you edit them.";
        }
        Appearance = new Appearance(preferences.Appearance, choice =>
        {
            preferences = preferences with { Appearance = choice };
            try { preferences.Save(folder); }
            catch { status.Text = "Could not save your appearance preference."; }
        });
        title.Hexpand = true;
        page.PackStart(Row(icon, title, Appearance.Toggle), false, false, 0);

        select.StyleContext.AddClass("suggested-action");
        select.Clicked += (_, _) => StartSelection(portalDefault, send: true);
        var controls = Row(select);
        if (LinuxDesktop.UseWaylandPicker && !portalDefault)
        {
            var desktop = new Button("Desktop picker…");
            desktop.Clicked += (_, _) => StartSelection(portal: true);
            controls.PackStart(desktop, false, false, 0);
        }
        var file = new Button("Open PNG…");
        file.Clicked += (_, _) => ChooseFile();
        clear.Clicked += (_, _) =>
        {
            ClearPreview();
            status.Text = "Preview cleared. Your clipboard is unchanged.";
        };
        preview.Accessible.Name = "Selected screenshot";
        controls.PackStart(file, false, false, 0);
        controls.PackStart(clear, false, false, 0);
        page.PackStart(Card(Line("Screen area", "stp-heading"),
            Line(LinuxDesktop.UseWaylandPicker
                ? "After 3 seconds, select an area to send with your prompt. If the desktop picker opens, confirm the crop here."
                : "You have 3 seconds to switch windows. Drag around the area to send it with your prompt in a new ChatGPT chat."),
            controls, preview), false, false, 0);

        var reset = new Button("Restore default");
        reset.Clicked += (_, _) => prompt.Buffer.Text = Preferences.DefaultPrompt;
        prompt.Accessible.Name = "Your prompt";
        var edit = new ScrolledWindow { HeightRequest = 125, ShadowType = ShadowType.In };
        edit.Add(prompt);
        page.PackStart(Card(Row(Line("Your prompt", "stp-heading"), reset), edit), false, false, 0);

        open.Clicked += (_, _) =>
        {
            if (isolated) return;
            try
            {
                if (!Gtk.Global.ShowUriOnWindow(this, BrowserHandoff.Home, Gtk.Global.CurrentEventTime))
                    throw new InvalidOperationException();
                status.Text = "Check that ChatGPT is showing a new, empty chat before pasting.";
            }
            catch { status.Text = "Open https://chatgpt.com/ in your browser and start a new chat."; }
        };
        copyImage.Clicked += (_, _) =>
        {
            if (isolated || original == null) return;
            Clipboard.Get(Gdk.Atom.Intern("CLIPBOARD", false)).Image = original;
            status.Text = "Image copied. Paste it in a new chat before copying the prompt.";
        };
        copyPrompt.Clicked += (_, _) =>
        {
            if (isolated || !ValidPrompt) return;
            Clipboard.Get(Gdk.Atom.Intern("CLIPBOARD", false)).Text = prompt.Buffer.Text.Trim();
            status.Text = "Prompt copied. Paste it with the image, review both, then send in ChatGPT.";
        };
        page.PackStart(Card(Line("ChatGPT in your default browser", "stp-heading"),
            Line("Keep the new chat in front. If sending stops or you open a PNG, check the chat and paste only what is missing."),
            Row(open, copyImage, copyPrompt)), false, false, 0);
        page.PackStart(status, false, false, 0);
        prompt.Buffer.Text = preferences.Prompt;
        Destroyed += (_, _) => Appearance.Dispose();
        copyPrompt.Sensitive = ValidPrompt;
        prompt.Buffer.Changed += (_, _) => SavePrompt();
        Destroyed += (_, _) => original?.Dispose();
        WatchCorner(content);
    }

    private static TextView Editor() => new()
    {
        WrapMode = WrapMode.WordChar,
        AcceptsTab = false,
        LeftMargin = 10,
        RightMargin = 10,
        TopMargin = 8,
        BottomMargin = 8
    };

    private static Label Line(string text, string? style = null)
    {
        var label = new Label(text) { Wrap = true, Xalign = 0, Hexpand = true, MaxWidthChars = 62 };
        if (style != null) label.StyleContext.AddClass(style);
        return label;
    }

    private static Box Row(params Widget[] items)
    {
        var row = new Box(Orientation.Horizontal, 10);
        foreach (Widget item in items) row.PackStart(item, item.Hexpand, true, 0);
        return row;
    }

    private static Box Card(params Widget[] items)
    {
        var card = new Box(Orientation.Vertical, 9);
        card.StyleContext.AddClass("stp-card");
        foreach (Widget item in items) card.PackStart(item, false, false, 0);
        return card;
    }

    private bool ValidPrompt => prompt.Buffer.Text is { Length: <= 4000 } text && !string.IsNullOrWhiteSpace(text);

    private void SavePrompt()
    {
        copyPrompt.Sensitive = ValidPrompt;
        if (!ValidPrompt)
        {
            status.Text = "Enter a prompt of 1 to 4,000 characters. This edit has not been saved.";
            return;
        }
        try
        {
            preferences = preferences with { Prompt = prompt.Buffer.Text };
            preferences.Save(folder);
            status.Text = "Prompt saved on this computer.";
        }
        catch { status.Text = "Could not save this prompt. You can still copy it."; }
    }

    internal void ShowWhenReady()
    {
        if (busy || license != null) return;
        ShowAll();
        Present();
    }

    internal void SelectArea() => StartSelection(portalDefault);

    private void StartSelection(bool portal, bool send = false)
    {
        if (isolated || busy || license != null) return;
        if (send && !ValidPrompt)
        {
            status.Text = "Enter a prompt of 1 to 4,000 characters before sending.";
            return;
        }
        string? request = send ? prompt.Buffer.Text : null;
        busy = true;
        ClearPreview();
        if (portal)
        {
            ShowAll();
            var consent = new MessageDialog(this, DialogFlags.Modal | DialogFlags.DestroyWithParent,
                MessageType.Question, ButtonsType.Cancel, "Use your desktop’s screenshot picker?")
            {
                SecondaryText = "Your desktop may capture and save the entire screen. Hide private details first. " +
                    "After you continue, you have 3 seconds to switch windows. Choose an area if offered, then crop it here. " +
                    (send ? "Crop and send shares only your crop and prompt with ChatGPT." : "Nothing is copied automatically.")
            };
            consent.AddButton("Continue", ResponseType.Accept);
            consent.DefaultResponse = ResponseType.Cancel;
            bool proceed = consent.Run() == (int)ResponseType.Accept;
            consent.Destroy();
            if (!proceed)
            {
                busy = false;
                status.Text = "Selection cancelled. No image is ready.";
                return;
            }
        }
        HideThenPick(() => _ = PickAsync(portal, request));
    }

    internal void HideThenPick(System.Action pick)
    {
        Hide();
        GLib.Timeout.Add(3000, () => { pick(); return false; });
    }

    private async Task PickAsync(bool portal, string? request)
    {
        byte[]? bytes = null;
        string message = "Selection cancelled. No image is ready.";
        try { bytes = await CaptureWorkflow.SelectAsync(() => LinuxCapture.SelectAsync(portal)); }
        catch (InvalidOperationException ex) { message = ex.Message; }
        catch { message = "Selection failed. Try Open PNG with a cropped screenshot."; }
        Application.Invoke(async (_, _) =>
        {
            try
            {
                if (portal && bytes != null)
                {
                    ShowAll();
                    bytes = CropDialog.Run(this, bytes, send: request != null);
                }
                if (bytes == null) status.Text = message;
                else
                {
                    ShowPreview(bytes);
                    if (request != null && original != null)
                    {
                        Hide();
                        string result = await LinuxBrowserTarget.Transfer(this, request, bytes);
                        Application.Invoke((_, _) =>
                        {
                            status.Text = result;
                            busy = false;
                            if (result == BrowserHandoff.Sent) ClearPreview();
                            FocusOnMap = false;
                            ShowAll();
                            FocusOnMap = true;
                        });
                        return;
                    }
                }
            }
            catch { status.Text = "Could not crop the screenshot. Try Open PNG with a smaller image."; }
            busy = false;
            ShowWhenReady();
        });
    }

    private void ChooseFile()
    {
        if (isolated || busy) return;
        busy = true;
        ClearPreview();
        var chooser = new FileChooserNative("Open a cropped screenshot", this, FileChooserAction.Open,
            "Open", "Cancel")
        { Modal = true };
        var filter = new FileFilter { Name = "PNG screenshots" };
        filter.AddMimeType("image/png");
        chooser.AddFilter(filter);
        try
        {
            if (chooser.Run() == (int)ResponseType.Accept) ShowPreview(CaptureWorkflow.LoadPng(chooser.Filename));
            else status.Text = "No image selected.";
        }
        catch { status.Text = "Could not open this file. Choose a readable PNG up to 15 MB."; }
        finally { chooser.Destroy(); busy = false; }
    }

    private void ShowPreview(byte[] png)
    {
        ClearPreview();
        try
        {
            original = new Gdk.Pixbuf(CaptureWorkflow.ValidatePng(png));
            double ratio = Math.Min(1, Math.Min(480.0 / original.Width, 155.0 / original.Height));
            using var thumbnail = original.ScaleSimple(Math.Max(1, (int)(original.Width * ratio)),
                Math.Max(1, (int)(original.Height * ratio)), Gdk.InterpType.Bilinear);
            preview.Pixbuf = thumbnail;
            preview.Show();
            copyImage.Sensitive = clear.Sensitive = true;
            status.Text = "Check your selection for private details before copying.";
        }
        catch
        {
            ClearPreview();
            status.Text = "This image could not be read. Try a smaller PNG.";
        }
    }

    private void ClearPreview()
    {
        preview.Hide();
        preview.Clear();
        original?.Dispose();
        original = null;
        copyImage.Sensitive = clear.Sensitive = false;
    }

    private static bool ShiftOnly(Gdk.ModifierType state) =>
        (state & ~(Gdk.ModifierType.Button1Mask | Gdk.ModifierType.LockMask | Gdk.ModifierType.Mod2Mask)) == Gdk.ModifierType.ShiftMask;

    private void WatchCorner(EventBox content)
    {
        content.AddEvents((int)(Gdk.EventMask.ButtonPressMask | Gdk.EventMask.ButtonReleaseMask | Gdk.EventMask.PointerMotionMask));
        content.ButtonPressEvent += (_, e) =>
        {
            var ev = e.Event;
            if (corner.Press(ev.X, ev.Y, ev.Window == content.Window && ev.Button == 1 && ShiftOnly(ev.State)))
                e.RetVal = true;
        };
        content.MotionNotifyEvent += (_, e) =>
        {
            if (corner.Pending) corner.Move(e.Event.X, e.Event.Y, e.Event.Window == content.Window && ShiftOnly(e.Event.State));
        };
        content.ButtonReleaseEvent += (_, e) =>
        {
            var ev = e.Event;
            if (!corner.Pending) return;
            e.RetVal = true;
            FinishClick(ev.X, ev.Y, ev.Window == content.Window && ev.Button == 1 && ShiftOnly(ev.State));
        };
        FocusOutEvent += (_, _) => corner.Cancel();
        content.LeaveNotifyEvent += (_, _) => corner.Cancel();
        KeyReleaseEvent += (_, _) => corner.Cancel();
        ScrollEvent += (_, _) => corner.Cancel();
    }

    private void FinishClick(double x, double y, bool eligible)
    {
        if (!corner.Release(x, y, eligible) || busy || license != null) return;
        license = new Dialog("Screen to Prompt — License", this, DialogFlags.Modal | DialogFlags.DestroyWithParent,
            "Close", ResponseType.Close);
        license.SetDefaultSize(620, 520);
        var text = Editor();
        text.Editable = false;
        text.Accessible.Name = "License";
        text.Buffer.Text = LicenseDocument.Text;
        var scroll = new ScrolledWindow { Margin = 12 };
        scroll.Add(text);
        license.ContentArea.PackStart(scroll, true, true, 0);
        license.Response += (_, _) => license?.Destroy();
        license.Destroyed += (_, _) => license = null;
        license.ShowAll();
    }

    internal void SmokeTest()
    {
        if (!isolated || Title != "Screen to Prompt" || prompt.Buffer.Text != Preferences.DefaultPrompt || copyImage.Sensitive || clear.Sensitive)
            throw new InvalidDataException();
        Appearance.Toggle.Click();
        prompt.Buffer.Text = "Fictional sample prompt";
        var saved = Preferences.Load(folder);
        if (saved.Prompt != prompt.Buffer.Text || saved.Appearance != Appearance.Choice) throw new InvalidDataException();
        prompt.Buffer.Text = new string('x', 4001);
        if (copyPrompt.Sensitive || Preferences.Load(folder).Prompt != "Fictional sample prompt") throw new InvalidDataException();
        Appearance.Switch(system: true);
        if (Preferences.Load(folder).Prompt != "Fictional sample prompt") throw new InvalidDataException();
        using var sample = new Gdk.Pixbuf(Gdk.Colorspace.Rgb, false, 8, 160, 90);
        sample.Fill(0x3975caff);
        var png = sample.SaveToBuffer("png");
        if (LinuxDesktop.UseWaylandPicker)
        {
            bool cancelled = false;
            GLib.Timeout.Add(250, () =>
            {
                var dialog = ListToplevels().OfType<Dialog>().Single(d => d.TransientFor == this && d.Visible);
                cancelled = !dialog.GetWidgetForResponse((int)ResponseType.Accept).Sensitive;
                dialog.Respond(ResponseType.Cancel);
                return false;
            });
            if (CropDialog.Run(this, png) != null || !cancelled || copyImage.Sensitive)
                throw new InvalidDataException("Cancelled crop enabled image copy.");
            png = CropDialog.Crop(sample, new Gdk.Rectangle(12, 14, 120, 60));
        }
        ShowPreview(png);
        if (!copyImage.Sensitive || !preview.Visible) throw new InvalidDataException();
        ClearPreview();
        if (copyImage.Sensitive || preview.Visible || original != null) throw new InvalidDataException();
        if (corner.Press(3, 3, false) || !corner.Press(3, 3, ShiftOnly(Gdk.ModifierType.ShiftMask))) throw new InvalidDataException();
        FinishClick(3, 3, true);
        string packaged = File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "LICENSE"));
        if (license is not { Visible: true } ||
            license.ContentArea.Children.OfType<ScrolledWindow>().Single().Child is not TextView { Editable: false } document ||
            document.Buffer.Text.ReplaceLineEndings() != packaged.ReplaceLineEndings()) throw new InvalidDataException();
        license.Destroy();
    }
}
