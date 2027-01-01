namespace JAMScreen2Prompt;

internal static class DesktopChat
{
    private const string AppId = "OpenAI.Codex_2p2nqsd0c76g0!App";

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
