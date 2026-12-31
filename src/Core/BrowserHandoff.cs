using System.Diagnostics;

namespace ScreenshotToChat;

// Bind the handoff to one new document. Neither the prompt nor the image goes into the URL.
internal static class BrowserHandoff
{
    internal const string Home = "https://chatgpt.com/";
    internal const string Manual = "Automatic handoff stopped. Check the browser draft before using Copy image and Copy prompt.";
    internal const string Sent = "Send clicked once. Check your browser for the response.";
    internal static string FreshUrl() => Home + "#sct-" + Guid.NewGuid().ToString("N");

    internal static bool Match(string url, string? address, string? page) =>
        url.StartsWith(BrowserHandoff.Home + "#sct-", StringComparison.Ordinal) &&
        Guid.TryParseExact(url[(BrowserHandoff.Home.Length + 5)..], "N", out _) &&
        page == url && (address == url || address == url["https://".Length..]);

    internal static void Open(string url)
    {
        if (url != Home && !(url.StartsWith(Home + "#sct-", StringComparison.Ordinal) &&
            Guid.TryParseExact(url[(Home.Length + 5)..], "N", out _)))
            throw new InvalidOperationException();
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
    }

    internal static async Task<string> Transfer(IBrowserTarget target, string prompt, byte[] png,
        CancellationToken token, int interval = 350)
    {
        prompt = prompt.ReplaceLineEndings("\n").Trim();
        if (prompt.Length is 0 or > 4000 || png.Length is 0 or > 15_000_000) return Manual;
        for (int attempt = 0; attempt < 36; attempt++)
        {
            await Task.Delay(interval, token);
            var state = target.Check("");
            if (state == PageState.Waiting) continue;
            if (state != PageState.Empty) return Manual;
            // Allow a restored draft or sign-in overlay to appear before transferring anything.
            await Task.Delay(interval * 3, token);
            if (target.Check("") != PageState.Empty || !target.SetPrompt(prompt)) return Manual;
            await Task.Delay(interval, token);
            if (target.Check(prompt) != PageState.Empty || !target.PasteImage(prompt, png)) return Manual;
            for (int wait = 0; wait < 70; wait++)
            {
                await Task.Delay(interval, token);
                state = target.Check(prompt);
                if (state == PageState.Blocked || state == PageState.Waiting) return Manual;
                if (state != PageState.Ready) continue;
                await Task.Delay(interval * 2, token);
                return target.Check(prompt) == PageState.Ready && target.Send(prompt) ? Sent : Manual;
            }
            return Manual;
        }
        return Manual;
    }
}

internal enum PageState { Waiting, Blocked, Empty, Uploading, Ready }
internal interface IBrowserTarget
{
    PageState Check(string expected);
    bool SetPrompt(string prompt);
    bool PasteImage(string prompt, byte[] image);
    bool Send(string prompt);
}
