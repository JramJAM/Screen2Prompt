namespace ScreenshotToChat;

internal static class LinuxCaptureTests
{
    internal static void Run()
    {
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
    }
}
