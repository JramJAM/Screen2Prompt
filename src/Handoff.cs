using System.IO;
using System.Text.Json;
using Microsoft.Web.WebView2.Wpf;

namespace ScreenToBotCheck;

internal static class Handoff
{
    internal const string Home = "https://chatgpt.com/";
    internal const string Clicked = "Send clicked once. Check the new ChatGPT window for the response.";
    private static readonly string Composer = ReadComposer();

    private static string ReadComposer()
    {
        using var stream = typeof(Handoff).Assembly.GetManifestResourceStream("ScreenToBotCheck.Composer.js")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    internal static async Task<string> Submit(WebView2 browser, string prompt, byte[] image, CancellationToken cancel)
    {
        prompt = prompt.ReplaceLineEndings("\n").Trim();
        if (prompt.Length is 0 or > 4000 || image.Length is 0 or > 15_000_000)
            return "Check the prompt and try a smaller message area.";

        async Task<string> Step(string action)
        {
            cancel.ThrowIfCancellationRequested();
            if (browser.CoreWebView2.Source != Home) return "wrong";
            var payload = JsonSerializer.Serialize(new
            {
                prompt = action == "inspect" ? null : prompt,
                png = action == "prepare" ? image : null
            });
            var result = await browser.ExecuteScriptAsync($"({Composer})('{action}',{payload})").WaitAsync(cancel);
            return JsonSerializer.Deserialize<string>(result) ?? "failed";
        }

        // Let the page hydrate and restore any saved draft before touching the editor.
        var status = "waiting";
        for (int i = 0; i < 40 && status == "waiting"; i++)
        {
            await Task.Delay(350, cancel);
            status = await Step("inspect");
        }
        if (status != "ready") return Explain(status);
        await Task.Delay(900, cancel);
        status = await Step("prepare");
        if (status != "prepared") return Explain(status);

        // Require two stable checks. Never repeat a click, including on a timeout.
        for (int i = 0; i < 75; i++)
        {
            await Task.Delay(400, cancel);
            status = await Step("check");
            if (status == "uploading") continue;
            if (status != "ready") return Explain(status);
            await Task.Delay(600, cancel);
            status = await Step("send");
            if (status == "clicked") return Clicked;
            if (status != "uploading") return Explain(status);
        }
        return Explain(status);
    }

    private static string Explain(string reason) => reason switch
    {
        "login" => "Sign in to ChatGPT in the new window, then capture again.",
        "occupied" => "ChatGPT restored a draft. It was left untouched.",
        "wrong" => "The page is not an empty new ChatGPT chat. Automation stopped.",
        "blocked" => "A dialog is open in ChatGPT. Close it and try again.",
        "draft" => "The prompt changed. Review the draft and attachment before sending.",
        "uploading" or "failed" => "Could not verify the upload. Check the ChatGPT draft before sending manually.",
        _ => "Could not find the chat box. Use the copy buttons to finish manually."
    };
}
