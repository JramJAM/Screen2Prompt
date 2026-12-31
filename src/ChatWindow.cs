using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ScreenToBotCheck;

internal sealed class ChatWindow : Window
{
    private readonly WebView2 browser = new();
    private readonly CancellationTokenSource lifetime = new();
    private bool navigatingAway;

    internal ChatWindow(string folder)
    {
        Title = "ChatGPT  ·  Screen to Bot Check";
        Width = Math.Min(1120, SystemParameters.WorkArea.Width);
        Height = Math.Min(850, SystemParameters.WorkArea.Height);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        browser.CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = Path.Combine(folder, "Browser") };
        Content = browser;
        Closed += (_, _) =>
        {
            lifetime.Cancel();
            browser.Dispose();
        };
    }

    internal async Task<string> Open(string? prompt = null, byte[]? image = null)
    {
        Show();
        Activate();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(75));
        var token = timeout.Token;
        await browser.EnsureCoreWebView2Async().WaitAsync(token);
        var core = browser.CoreWebView2;
        core.Settings.IsWebMessageEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsStatusBarEnabled = true;
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.DownloadStarting += (_, e) => e.Cancel = true;
        var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool first = true;
        core.NavigationStarting += (_, e) =>
        {
            if (!first || e.Uri != Handoff.Home) navigatingAway = true;
            first = false;
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) || uri.Scheme != "https")
                e.Cancel = true;
        };
        core.SourceChanged += (_, _) =>
        {
            if (core.Source != Handoff.Home) navigatingAway = true;
            Title = Uri.TryCreate(core.Source, UriKind.Absolute, out var url)
                ? $"{url.Host}  ·  Screen to Bot Check" : "Screen to Bot Check";
        };
        core.NavigationCompleted += (_, e) => loaded.TrySetResult(e.IsSuccess);
        core.Navigate(Handoff.Home);
        if (!await loaded.Task.WaitAsync(token))
            return "ChatGPT did not load. Check the connection and sign-in window.";
        if (image == null || prompt == null) return "Sign in here once. You can close the chat window when ready.";
        if (navigatingAway) return "The page redirected. Check your sign-in and capture again.";

        void StopOnNavigation(object? sender, CoreWebView2NavigationStartingEventArgs e) => timeout.Cancel();
        core.NavigationStarting += StopOnNavigation;
        try
        {
            return await Handoff.Submit(browser, prompt, image, token);
        }
        finally
        {
            if (!lifetime.IsCancellationRequested) core.NavigationStarting -= StopOnNavigation;
        }
    }
}
