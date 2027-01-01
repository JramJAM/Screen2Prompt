using Gtk;

namespace JAMScreen2Prompt;

internal sealed class LinuxWindow : Window
{
    private readonly string folder;
    private readonly bool isolated;
    private Preferences preferences;
    internal Appearance Appearance { get; }
    private readonly CornerClick corner = new(Settings.Default.DndDragThreshold, Settings.Default.DndDragThreshold);
    private readonly TextView prompt = Editor();
    private readonly Label status = Line("");
    private readonly DrawingArea preview = new() { HeightRequest = 196 };
    private readonly Box selection = new(Orientation.Vertical, 12) { NoShowAll = true };
    private readonly Box workspace = new(Orientation.Horizontal, 22) { Homogeneous = true };
    private readonly Box footer = new(Orientation.Horizontal, 16);
    private readonly Label counter = new() { Xalign = 1, Hexpand = true };
    private readonly Button copyImage = ActionButton("Copy image", "image-x-generic-symbolic");
    private readonly Button copyPrompt = ActionButton("Copy prompt", "edit-copy-symbolic");
    private readonly Button clear = new("Clear preview") { Sensitive = false };
    private readonly Button open = ActionButton("Open ChatGPT", "window-new-symbolic");
    private readonly Button select = new("Select area");
    private readonly bool portalDefault = LinuxDesktop.UseWaylandPicker && !LinuxCapture.HasDirectPicker;
    private Gdk.Pixbuf? original;
    private Gdk.Pixbuf? thumbnail;
    private Dialog? license;
    private bool busy;

    internal LinuxWindow(string folder, bool isolated = false) : base("JAM Screen2Prompt")
    {
        this.folder = folder;
        this.isolated = isolated;
        SetDefaultSize(940, 600);
        if (LinuxDesktop.NativeX11) SetPosition(WindowPosition.Center);
        IconName = "camera-photo";
        var css = new CssProvider();
        css.LoadFromData("""
            .stp-preview { background-color: alpha(@theme_fg_color, .06);
                           border: 1px solid alpha(@theme_fg_color, .2); border-radius: 6px; }
            .stp-heading { font-size: 115%; font-weight: bold; }
            .stp-icon { background-color: @theme_selected_bg_color; color: @theme_selected_fg_color;
                        border-radius: 8px; padding: 7px; }
            .stp-prompt { font-size: 115%; }
            .stp-capture { padding: 9px 18px; font-weight: bold; }
            """);
        StyleContext.AddProviderForScreen(Screen, css, 600);
        var page = new Box(Orientation.Vertical, 14);
        var scroll = new ScrolledWindow { Margin = 18 };
        scroll.SetPolicy(PolicyType.Automatic, PolicyType.Automatic);
        scroll.Add(page);
        // Measure the hidden license gesture from the content, excluding GTK's
        // client-side title bar and resize shadow on Wayland.
        var content = new EventBox();
        content.Add(scroll);
        Add(content);

        var icon = Image.NewFromIconName("camera-photo-symbolic", IconSize.LargeToolbar);
        icon.StyleContext.AddClass("stp-icon");
        status.Text = "Nothing is uploaded automatically. Copying replaces your clipboard.";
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
        var destination = Line("ChatGPT in your default browser", "stp-heading");
        page.PackStart(Row(icon, destination, open, Appearance.Toggle), false, false, 0);
        page.PackStart(new Separator(Orientation.Horizontal), false, false, 0);

        select.StyleContext.AddClass("suggested-action");
        select.StyleContext.AddClass("stp-capture");
        if (portalDefault) select.Label = "Desktop picker…";
        select.Clicked += (_, _) => SelectArea();
        var controls = Row();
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
        copyImage.Sensitive = false;
        preview.Accessible.Name = "Selected screenshot";
        controls.PackStart(file, false, false, 0);
        controls.PackStart(select, false, false, 0);
        preview.Drawn += DrawPreview;
        var frame = new Box(Orientation.Vertical, 0);
        frame.StyleContext.AddClass("stp-preview");
        frame.PackStart(preview, true, true, 0);
        selection.PackStart(Row(Line("Screen selection", "stp-heading"), clear), false, false, 0);
        selection.PackStart(frame, true, true, 0);
        selection.PackStart(Row(copyImage), false, false, 0);
        foreach (var child in selection.Children) child.ShowAll();
        workspace.PackStart(selection, true, true, 0);

        var reset = new Button("Restore default");
        reset.Clicked += (_, _) => prompt.Buffer.Text = Preferences.DefaultPrompt;
        prompt.Accessible.Name = "Your prompt";
        prompt.StyleContext.AddClass("stp-prompt");
        var edit = new ScrolledWindow { HeightRequest = 196, ShadowType = ShadowType.In };
        edit.Add(prompt);
        var editor = new Box(Orientation.Vertical, 12);
        editor.PackStart(Row(Line("Your prompt", "stp-heading"), reset), false, false, 0);
        editor.PackStart(edit, true, true, 0);
        editor.PackStart(Row(copyPrompt, counter), false, false, 0);
        workspace.PackStart(editor, true, true, 0);
        page.PackStart(workspace, true, true, 0);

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
        page.PackStart(new Separator(Orientation.Horizontal), false, false, 0);
        var guide = new Box(Orientation.Vertical, 5) { Hexpand = true };
        guide.PackStart(Line("Finish in ChatGPT", "stp-heading"), false, false, 0);
        guide.PackStart(Line("Paste the image, then the prompt into a new chat. Review both before sending."), false, false, 0);
        var actions = new Box(Orientation.Vertical, 6) { Valign = Align.Center, Halign = Align.End };
        actions.PackStart(controls, false, false, 0);
        actions.PackStart(new Label("Selection starts in 3 seconds"), false, false, 0);
        footer.PackStart(guide, true, true, 0);
        footer.PackStart(actions, false, false, 0);
        page.PackStart(footer, false, false, 0);
        page.PackStart(status, false, false, 0);
        SizeAllocated += (_, args) => ArrangeWorkspace(args.Allocation.Width);
        prompt.Buffer.Text = preferences.Prompt;
        UpdateCounter();
        Destroyed += (_, _) => Appearance.Dispose();
        copyPrompt.Sensitive = ValidPrompt;
        prompt.Buffer.Changed += (_, _) => SavePrompt();
        Destroyed += (_, _) => DisposeImages();
        WatchCorner(content);
    }

    private void ArrangeWorkspace(int width)
    {
        var orientation = width < 740 ? Orientation.Vertical : Orientation.Horizontal;
        if (workspace.Orientation == orientation) return;
        workspace.Orientation = footer.Orientation = orientation;
    }

    private static Button ActionButton(string label, string icon)
    {
        var image = Image.NewFromIconName(icon, IconSize.Button);
        image.MarginEnd = 6;
        return new Button(label) { AlwaysShowImage = true, Image = image };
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

    private void UpdateCounter() => counter.Text = $"{prompt.Buffer.Text.Length:N0} / {4000:N0}";

    private bool ValidPrompt => prompt.Buffer.Text is { Length: <= 4000 } text && !string.IsNullOrWhiteSpace(text);

    private void SavePrompt()
    {
        UpdateCounter();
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

    private void StartSelection(bool portal)
    {
        if (isolated || busy || license != null) return;
        busy = true;
        ClearPreview();
        if (portal)
        {
            ShowAll();
            var consent = new MessageDialog(this, DialogFlags.Modal | DialogFlags.DestroyWithParent,
                MessageType.Question, ButtonsType.Cancel, "Use your desktop’s screenshot picker?")
            {
                SecondaryText = "Your desktop may capture and save the entire screen. Hide private details first. " +
                    "After you continue, you have 3 seconds to switch windows. Choose an area if offered, then crop it here. Nothing is copied automatically."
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
        HideThenPick(() => _ = PickAsync(portal));
    }

    internal void HideThenPick(System.Action pick)
    {
        Hide();
        GLib.Timeout.Add(3000, () => { pick(); return false; });
    }

    private async Task PickAsync(bool portal)
    {
        byte[]? bytes = null;
        string message = "Selection cancelled. No image is ready.";
        try { bytes = await CaptureWorkflow.SelectAsync(() => LinuxCapture.SelectAsync(portal)); }
        catch (InvalidOperationException ex) { message = ex.Message; }
        catch { message = "Selection failed. Try Open PNG with a cropped screenshot."; }
        Application.Invoke((_, _) =>
        {
            try
            {
                if (portal && bytes != null)
                {
                    ShowAll();
                    bytes = CropDialog.Run(this, bytes);
                }
                if (bytes == null) status.Text = message;
                else ShowPreview(bytes);
            }
            catch { status.Text = "Could not crop the screenshot. Try Open PNG with a smaller image."; }
            finally { busy = false; ShowWhenReady(); }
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
            // Bound Cairo's working copy during live resizing. Copy image still uses the full PNG.
            double ratio = 2048.0 / Math.Max(original.Width, original.Height);
            if (ratio < 1)
                thumbnail = original.ScaleSimple(Math.Max(1, (int)(original.Width * ratio)),
                    Math.Max(1, (int)(original.Height * ratio)), Gdk.InterpType.Bilinear);
            selection.Show();
            preview.QueueDraw();
            copyImage.Sensitive = clear.Sensitive = true;
            status.Text = "Check your selection for private details before copying.";
        }
        catch
        {
            ClearPreview();
            status.Text = "This image could not be read. Try a smaller PNG.";
        }
    }

    private void DrawPreview(object sender, DrawnArgs args)
    {
        var image = thumbnail ?? original;
        if (image == null) return;
        int width = preview.AllocatedWidth, height = preview.AllocatedHeight;
        double scale = Math.Min((width - 24.0) / image.Width, (height - 24.0) / image.Height);
        if (scale <= 0) return;
        var cr = args.Cr;
        cr.Save();
        cr.Translate((width - scale * image.Width) / 2, (height - scale * image.Height) / 2);
        cr.Scale(scale, scale);
        Gdk.CairoHelper.SetSourcePixbuf(cr, image, 0, 0);
        cr.Paint();
        cr.Restore();
    }

    private void ClearPreview()
    {
        selection.Hide();
        DisposeImages();
        copyImage.Sensitive = clear.Sensitive = false;
    }

    private void DisposeImages()
    {
        thumbnail?.Dispose();
        thumbnail = null;
        original?.Dispose();
        original = null;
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
        license = new Dialog("JAM Screen2Prompt — License", this, DialogFlags.Modal | DialogFlags.DestroyWithParent,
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
        if (!isolated || Title != "JAM Screen2Prompt" || prompt.Buffer.Text != Preferences.DefaultPrompt || copyImage.Sensitive || clear.Sensitive)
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
        if (!copyImage.Sensitive || !selection.Visible || !preview.Visible) throw new InvalidDataException();
        ArrangeWorkspace(440);
        if (workspace.Orientation != Orientation.Vertical || footer.Orientation != Orientation.Vertical)
            throw new InvalidDataException("Narrow workspace did not stack.");
        ArrangeWorkspace(940);
        if (workspace.Orientation != Orientation.Horizontal || !selection.Visible || original == null)
            throw new InvalidDataException("Split workspace lost its selection.");
        using var wide = new Gdk.Pixbuf(Gdk.Colorspace.Rgb, false, 8, 4096, 120);
        wide.Fill(0x3975caff);
        ShowPreview(wide.SaveToBuffer("png"));
        if (original?.Width != 4096 || thumbnail?.Width != 2048)
            throw new InvalidDataException("Preview scaling changed the original.");
        clear.Click();
        ShowAll();
        if (copyImage.Sensitive || selection.Visible || original != null || thumbnail != null || prompt.Buffer.Text.Length != 4001)
            throw new InvalidDataException("Clearing the selection changed the draft or left a preview.");
        if (corner.Press(3, 3, false) || !corner.Press(3, 3, ShiftOnly(Gdk.ModifierType.ShiftMask))) throw new InvalidDataException();
        FinishClick(3, 3, true);
        string packaged = File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "LICENSE"));
        if (license is not { Visible: true } ||
            license.ContentArea.Children.OfType<ScrolledWindow>().Single().Child is not TextView { Editable: false } document ||
            document.Buffer.Text.ReplaceLineEndings() != packaged.ReplaceLineEndings()) throw new InvalidDataException();
        license.Destroy();
    }
}
