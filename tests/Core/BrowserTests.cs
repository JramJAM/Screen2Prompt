using System.IO;
using System.Text.Json;

namespace JAMScreen2Prompt;

internal static class BrowserTests
{
    private const string Prompt = "Fictional moon orchard";
    private static readonly byte[] Sample = [1, 2, 3];

    private static void Require(bool ok, string description)
    {
        if (!ok) throw new InvalidOperationException(description);
    }

    private sealed class Fixture(params PageState[] states) : IBrowserTarget
    {
        private readonly Queue<PageState> queue = new(states);
        internal string Calls = "";
        internal readonly System.Diagnostics.Stopwatch ReadyTime = new();
        public string? Problem { get; init; }
        public PageState Check(string expected)
        {
            Require(expected == (Calls.Length == 0 ? "" : Prompt), "Unexpected prompt state");
            var state = queue.Count == 0 ? PageState.Blocked : queue.Dequeue();
            if (state == PageState.Ready && Calls == "PI" && !ReadyTime.IsRunning) ReadyTime.Start();
            else if (ReadyTime.IsRunning) ReadyTime.Stop();
            return state;
        }

        public bool SetPrompt(string prompt)
        {
            Calls += "P";
            return prompt == Prompt;
        }

        public bool PasteImage(string prompt, byte[] png)
        {
            Calls += "I";
            return prompt == Prompt && png == Sample;
        }

        public bool Send(string prompt)
        {
            Calls += "S";
            return prompt == Prompt;
        }
    }

    internal static async Task Run(string folder)
    {
        string root = Path.Combine(folder, "upgrade");
        string current = Path.Combine(root, "JAMScreen2Prompt");
        string previous = Path.Combine(root, "ScreenshotToChat");
        Require(Preferences.DataFolder(root) == current, "New installs use the renamed folder");
        var saved = new Preferences(Prompt + "\nFictional question", new CaptureRegion(1, 2, 300, 150, "sample layout"), Destination.BuiltIn, AppAppearance.Dark);
        saved.Save(previous);
        string profile = Path.Combine(previous, "Browser");
        Directory.CreateDirectory(profile);
        File.WriteAllText(Path.Combine(profile, "fictional.txt"), "sample");
        string upgrade = Preferences.DataFolder(root);
        Require(upgrade == previous && Preferences.Load(upgrade) == saved &&
            File.Exists(Path.Combine(upgrade, "Browser", "fictional.txt")), "Preserve existing settings and browser profile");
        string lastVersion = Path.Combine(root, "ScreenToBotCheck");
        saved.Save(lastVersion);
        Directory.Move(profile, Path.Combine(lastVersion, "Browser"));
        Require(Preferences.DataFolder(root) == lastVersion && Preferences.Load(lastVersion) == saved &&
            File.Exists(Path.Combine(lastVersion, "Browser", "fictional.txt")), "Prefer the most recent legacy profile");
        string prior = Path.Combine(root, "ScreenToPrompt");
        saved.Save(prior);
        Directory.Move(Path.Combine(lastVersion, "Browser"), Path.Combine(prior, "Browser"));
        Require(Preferences.DataFolder(root) == prior && Preferences.Load(prior) == saved &&
            File.Exists(Path.Combine(prior, "Browser", "fictional.txt")), "Keep pre-rename settings and sign-in together");
        Directory.CreateDirectory(current);
        Require(Preferences.DataFolder(root) == current && Preferences.Load(previous) == saved,
            "Keep existing folders separate");

        string url = BrowserHandoff.FreshUrl();
        Require(url != BrowserHandoff.FreshUrl() && BrowserHandoff.Match(url, url, url), "Fresh tab address");
        Require(BrowserHandoff.Match(url, url["https://".Length..], url), "Browser hides scheme");
        foreach (string other in new[] { BrowserHandoff.Home, BrowserHandoff.FreshUrl(),
            url.Replace("chatgpt.com", "chatgpt.com.example.invalid"), url.Replace("https", "http"),
            url.Replace("/#", "/c/old#"), url.Replace("/#", "/auth/login#"), url + "1" })
        {
            Require(!BrowserHandoff.Match(url, other, url) && !BrowserHandoff.Match(url, url, other) &&
                !BrowserHandoff.Match(other, other, url), "Incorrect tab accepted");
        }

        Require(!BrowserHandoff.Match(BrowserHandoff.Home, BrowserHandoff.Home, BrowserHandoff.Home),
            "A plain home tab must never receive a capture");
        var region = new CaptureRegion(10, 20, 300, 100, "sample layout");
        File.WriteAllText(Path.Combine(folder, "settings.json"), JsonSerializer.Serialize(new { Prompt, Region = region }));
        Require(Preferences.Load(folder) == new Preferences(Prompt, region, Destination.Browser), "Upgrade defaults");
        foreach (var target in Enum.GetValues<Destination>())
        {
            var prefs = new Preferences(Prompt, region, target);
            prefs.Save(folder);
            Require(Preferences.Load(folder) == prefs, "Destination persistence");
        }

        static async Task Scenario(string calls, params PageState[] states)
        {
            var target = new Fixture(states);
            string result = await BrowserHandoff.Transfer(target, Prompt, Sample, CancellationToken.None, 0);
            Require(target.Calls == calls && (result == BrowserHandoff.Sent) == calls.EndsWith('S'), "Wrong handoff sequence " + calls);
        }

        const PageState empty = PageState.Empty, ready = PageState.Ready, blocked = PageState.Blocked;
        var timed = new Fixture(empty, empty, empty, PageState.Uploading, ready, ready);
        string outcome = await BrowserHandoff.Transfer(timed, Prompt, Sample, CancellationToken.None);
        Console.WriteLine($"Browser ready to final check: {timed.ReadyTime.ElapsedMilliseconds} ms");
        Require(outcome == BrowserHandoff.Sent && timed.Calls == "PIS" && !timed.ReadyTime.IsRunning &&
            timed.ReadyTime.ElapsedMilliseconds >= 1680, "Recheck readiness after the full pre-send delay");
        await Scenario("PIS", PageState.Waiting, empty, empty, empty, PageState.Uploading, ready, ready);
        const PageState pending = PageState.PendingPrompt;
        await Scenario("PIS", empty, empty, pending, pending, empty, PageState.Uploading, ready, ready);
        await Scenario("P", empty, empty, pending, pending, pending, pending, pending, pending, empty);
        await Scenario("PI", empty, empty, empty, pending, ready, ready);
        await Scenario("PI", empty, empty, empty, PageState.Uploading, blocked);
        await Scenario("PI", empty, empty, empty, ready, PageState.Uploading);
        await Scenario("PI", empty, empty, empty, ready, empty);
        await Scenario("PI", empty, empty, empty, ready, PageState.Waiting);
        var draft = new Fixture(blocked) { Problem = "Existing draft." };
        string advice = await BrowserHandoff.Transfer(draft, Prompt, Sample, CancellationToken.None, 0);
        Require(draft.Calls == "" && advice == draft.Problem + " " + BrowserHandoff.Manual, "Missing stop reason");
        await Scenario("", blocked);
        await Scenario("", empty, blocked);
        await Scenario("", ready);
        await Scenario("P", empty, empty, blocked);
        await Scenario("P", empty, empty, ready);
        await Scenario("PI", empty, empty, empty, PageState.Waiting);
        await Scenario("PI", empty, empty, empty, ready, blocked);
        await Scenario("PI", Enumerable.Repeat(empty, 80).ToArray());
        var canceled = new Fixture(empty);
        try
        {
            await BrowserHandoff.Transfer(canceled, Prompt, Sample, new CancellationToken(true));
            throw new InvalidOperationException("Cancellation was ignored");
        }
        catch (OperationCanceledException) { Require(canceled.Calls == "", "Canceled transfer made changes"); }
    }
}
