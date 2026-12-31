using ScreenToPrompt;

var folder = Directory.CreateTempSubdirectory("screen-to-prompt-");
try
{
    if (!LinuxDesktop.Init()) throw new InvalidOperationException("No GTK display.");
    LinuxDesktop.CheckDisplay();
    CornerClickTests.Run();
    await BrowserTests.Run(folder.FullName);
    await WorkflowTests.Run(folder.FullName);
    LinuxCaptureTests.Run();
    Console.WriteLine("Shared prompt, settings, capture, destination, license and Linux checks passed.");
}
finally { folder.Delete(true); }
