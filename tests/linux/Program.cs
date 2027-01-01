using JAMScreen2Prompt;

var folder = Directory.CreateTempSubdirectory("jam-screen2prompt-");
try
{
    if (!LinuxDesktop.Init()) throw new InvalidOperationException("No GTK display.");
    LinuxDesktop.CheckDisplay();
    LinuxCaptureTests.Run(folder.FullName);
    CornerClickTests.Run();
    await BrowserTests.Run(folder.FullName);
    await WorkflowTests.Run(folder.FullName);
    Console.WriteLine("Shared prompt, settings, capture, destination, license and Linux checks passed.");
}
finally { folder.Delete(true); }
