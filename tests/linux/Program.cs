using ScreenshotToChat;

var folder = Directory.CreateTempSubdirectory("screenshot-to-chat-");
try
{
    Gtk.Application.Init();
    CornerClickTests.Run();
    await BrowserTests.Run(folder.FullName);
    await WorkflowTests.Run(folder.FullName);
    LinuxCaptureTests.Run();
    Console.WriteLine("Shared prompt, settings, capture, destination, license and Linux checks passed.");
}
finally { folder.Delete(true); }
