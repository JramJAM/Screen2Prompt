using System.IO;

namespace JAMScreen2Prompt;

internal static class WorkflowTests
{
    internal static async Task Run(string folder)
    {
        byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aK3sAAAAASUVORK5CYII=");
        var sample = Path.Combine(folder, "fixture.png");
        File.WriteAllBytes(sample, png);
        if (!CaptureWorkflow.LoadPng(sample).SequenceEqual(png)) throw new Exception("PNG file changed");
        if (await CaptureWorkflow.SelectAsync(() => Task.FromResult<byte[]?>(null)) != null)
            throw new Exception("Cancellation returned a capture");
        if (await CaptureWorkflow.SelectAsync(() => Task.FromResult<byte[]?>(png)) != png)
            throw new Exception("Unexpected image conversion");
        foreach (var bad in new[] { png[..20], new byte[png.Length], png.ToArray() })
        {
            bad[16] = 0x7f;
            try { CaptureWorkflow.ValidatePng(bad); }
            catch (InvalidOperationException) { continue; }
            throw new Exception("Unsafe PNG accepted");
        }
    }
}
