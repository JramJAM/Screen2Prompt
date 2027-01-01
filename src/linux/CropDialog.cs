using Gtk;

namespace ScreenToPrompt;

// The portal's interactive option is a hint. Require an explicit local selection
// even when the desktop has already shown its own area picker.
internal static class CropDialog
{
    internal static Gdk.Point Pixel(double x, double y, int width, int height, double scale) =>
        new(Math.Clamp((int)Math.Round(x / scale), 0, width),
            Math.Clamp((int)Math.Round(y / scale), 0, height));

    internal static byte[] Crop(Gdk.Pixbuf source, Gdk.Rectangle box)
    {
        if (!LinuxCapture.Readable(box.Width, box.Height) || box.X < 0 || box.Y < 0 ||
            box.X > source.Width - box.Width || box.Y > source.Height - box.Height)
            throw new InvalidOperationException("Select a readable area inside the screenshot.");
        using var part = new Gdk.Pixbuf(source, box.X, box.Y, box.Width, box.Height);
        return CaptureWorkflow.ValidatePng(part.SaveToBuffer("png"));
    }

    internal static byte[]? Run(Window parent, byte[] png, bool send = false)
    {
        using var source = new Gdk.Pixbuf(CaptureWorkflow.ValidatePng(png));
        var dialog = new Dialog("Crop screenshot", parent, DialogFlags.Modal | DialogFlags.DestroyWithParent,
            "Cancel", ResponseType.Cancel, send ? "Crop and send" : "Use crop", ResponseType.Accept);
        dialog.SetDefaultSize(900, 620);
        dialog.SetResponseSensitive(ResponseType.Accept, false);
        var canvas = new DrawingArea { Margin = 10 };
        canvas.Accessible.Name = "Drag around the area to keep";
        dialog.ContentArea.PackStart(new Label("Drag around the area you want to keep. Check the outline before using the crop.")
        { Margin = 10, Wrap = true }, false, false, 0);
        dialog.ContentArea.PackStart(canvas, true, true, 0);
        canvas.AddEvents((int)(Gdk.EventMask.ButtonPressMask | Gdk.EventMask.ButtonReleaseMask | Gdk.EventMask.PointerMotionMask));
        Gdk.Point? start = null;
        Gdk.Rectangle box = default;
        double Scale() => Math.Min((double)canvas.AllocatedWidth / source.Width, (double)canvas.AllocatedHeight / source.Height);
        Gdk.Point Point(double x, double y) => Pixel(x, y, source.Width, source.Height, Scale());
        void Update(double x, double y)
        {
            if (start is not { } anchor) return;
            var point = Point(x, y);
            box = LinuxCapture.Box(anchor, point.X, point.Y);
            canvas.QueueDraw();
        }
        canvas.ButtonPressEvent += (_, e) =>
        {
            if (e.Event.Button != 1) return;
            dialog.SetResponseSensitive(ResponseType.Accept, false);
            start = Point(e.Event.X, e.Event.Y);
            Update(e.Event.X, e.Event.Y);
        };
        canvas.MotionNotifyEvent += (_, e) => Update(e.Event.X, e.Event.Y);
        canvas.ButtonReleaseEvent += (_, e) =>
        {
            if (e.Event.Button != 1 || start == null) return;
            Update(e.Event.X, e.Event.Y);
            start = null;
            dialog.SetResponseSensitive(ResponseType.Accept, LinuxCapture.Readable(box.Width, box.Height));
        };
        canvas.Drawn += (_, e) =>
        {
            double scale = Scale();
            var cr = e.Cr;
            cr.Scale(scale, scale);
            Gdk.CairoHelper.SetSourcePixbuf(cr, source, 0, 0);
            cr.Paint();
            if (box.Width == 0 || box.Height == 0) return;
            cr.Rectangle(0, 0, source.Width, source.Height);
            cr.Rectangle(box.X, box.Y, box.Width, box.Height);
            cr.FillRule = Cairo.FillRule.EvenOdd;
            cr.SetSourceRGBA(0, 0, 0, .58);
            cr.Fill();
            cr.Rectangle(box.X, box.Y, box.Width, box.Height);
            cr.LineWidth = 2 / scale;
            cr.SetSourceRGB(.1, .72, 1);
            cr.Stroke();
        };
        try
        {
            dialog.ShowAll();
            return dialog.Run() == (int)ResponseType.Accept ? Crop(source, box) : null;
        }
        finally { dialog.Destroy(); }
    }
}
