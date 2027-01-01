using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ScreenToPrompt;

internal static class DesktopChat
{
    private const string AppId = "OpenAI.Codex_2p2nqsd0c76g0!App";

    // The same executable also hosts Codex, so process identity alone is insufficient.
    internal static bool Trusted(Process process)
    {
        int size = 256;
        var id = new StringBuilder(size);
        return GetApplicationUserModelId(process.Handle, ref size, id) == 0 && id.ToString() == AppId &&
            Path.GetFileName(process.MainModule?.FileName)?.Equals("ChatGPT.exe", StringComparison.OrdinalIgnoreCase) == true;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetApplicationUserModelId(nint process, ref int length, StringBuilder id);

    private static object? Find()
    {
        var shellType = Type.GetTypeFromProgID("Shell.Application");
        if (shellType is null) return null;
        dynamic? shell = Activator.CreateInstance(shellType);
        dynamic? apps = shell?.NameSpace("shell:AppsFolder");
        dynamic? item = apps?.ParseName(AppId);
        if (item is null || (string?)item.Path != AppId || (string?)item.Name != "ChatGPT") return null;
        return item;
    }

    internal static bool Available()
    {
        try { return Find() is not null; }
        catch (Exception) { return false; }
    }

    internal static void Open()
    {
        // Resolve again at launch and invoke only the verified AppsFolder item.
        dynamic item = Find() ?? throw new InvalidOperationException("Windows could not verify the ChatGPT desktop app.");
        item.InvokeVerb();
    }
}
