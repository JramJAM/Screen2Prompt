using System.Diagnostics;

namespace JAMScreen2Prompt;

// Bind the handoff to one new document. Neither the prompt nor the image goes into the URL.
internal static class BrowserHandoff
{
    internal const string Home = "https://chatgpt.com/";
    internal const string Manual = "Check the new tab before using Copy image and Copy prompt. Do not duplicate anything already there.";
    internal const string Sent = "Send clicked once. Check your browser for the response.";
    private const string FreshPrefix = Home + "#stp-";
    internal static string FreshUrl() => FreshPrefix + Guid.NewGuid().ToString("N");

    private static bool IsFreshUrl(string url) =>
        url.StartsWith(FreshPrefix, StringComparison.Ordinal) &&
        Guid.TryParseExact(url[FreshPrefix.Length..], "N", out _);

    internal static bool AddressMatches(string url, string? address) =>
        IsFreshUrl(url) && (address == url || address == url["https://".Length..]);

    internal static bool Match(string url, string? address, string? page) =>
        page == url && AddressMatches(url, address);

    internal static void Open(string url)
    {
        if (url != Home && !IsFreshUrl(url))
            throw new InvalidOperationException();
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
    }

    internal static async Task<string> Transfer(IBrowserTarget target, string prompt, byte[] png,
        CancellationToken token, int interval = 350)
    {
        prompt = prompt.ReplaceLineEndings("\n").Trim();
        string Stop(string reason) => (target.Problem ?? reason) + " " + Manual;
        if (prompt.Length is 0 or > 4000 || png.Length is 0 or > 15_000_000)
            return "Check the prompt and try a smaller screen area.";
        for (int attempt = 0; attempt < 36; attempt++)
        {
            await Task.Delay(interval, token);
            var state = target.Check("");
            if (state == PageState.Waiting) continue;
            if (state != PageState.Empty) return Stop("The new chat is not empty or ready.");
            // Allow a restored draft or sign-in overlay to appear before transferring anything.
            await Task.Delay(interval * 3, token);
            if (target.Check("") != PageState.Empty || !target.SetPrompt(prompt))
                return Stop("Could not enter the prompt in a verified empty chat.");
            // The editor may expose the previous empty value briefly. Only poll:
            // never repeat a write, paste or submission.
            for (int read = 0; read < 6; read++)
            {
                await Task.Delay(interval, token);
                state = target.Check(prompt);
                if (state != PageState.PendingPrompt) break;
            }
            if (state != PageState.Empty || !target.PasteImage(prompt, png))
                return Stop("Could not verify the prompt and paste the image. Keep the editor focused and release modifier keys.");
            for (int wait = 0; wait < 70; wait++)
            {
                await Task.Delay(interval, token);
                state = target.Check(prompt);
                if (state is PageState.Blocked or PageState.Waiting or PageState.PendingPrompt)
                    return Stop("The browser changed during upload.");
                if (state != PageState.Ready) continue;
                // Give the browser one extra second to finish processing the pasted image.
                await Task.Delay(interval * 2 + 1000, token);
                if (target.Check(prompt) != PageState.Ready || !target.Send(prompt))
                    return Stop("Could not verify a single ready attachment and Send button.");
                return Sent;
            }
            return Stop("The attachment or Send button was not ready in time.");
        }
        return Stop("Keep the new ChatGPT tab in front until the transfer finishes.");
    }
}

internal enum PageState { Waiting, Blocked, Empty, PendingPrompt, Uploading, Ready }
internal interface IBrowserTarget
{
    string? Problem => null;
    PageState Check(string expected);
    bool SetPrompt(string prompt);
    bool PasteImage(string prompt, byte[] image);
    bool Send(string prompt);
}
