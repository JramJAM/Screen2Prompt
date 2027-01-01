using System.Windows.Automation;

namespace ScreenToPrompt;

// Per-request binding for the packaged app. An app:// document has no web tab nonce,
// so require a new selected tab AND a different, empty composer in ChatGPT mode.
internal sealed class DesktopSession
{
    private AutomationElement? shell, strip, active;
    private string[]? originalTabs;
    private string[] originalEditors = [];
    internal string Problem { get; private set; } = "Keep the main ChatGPT app in front.";
    internal bool Started => originalTabs != null;

    private static string Id(AutomationElement element) => string.Join(".", element.GetRuntimeId());

    internal static bool ChatMode(string name) =>
        name is "Switch mode, current mode: ChatGPT" or "Switch mode, current mode: Chat";

    internal static bool FreshTab(string[] before, string[] after, string selected) =>
        before.Length > 0 && after.Length == before.Length + 1 && after.Distinct().Count() == after.Length &&
        !before.Contains(selected) && after.Contains(selected) && before.All(after.Contains);

    private static AutomationElement[] Items(AutomationElement parent, ControlType role) =>
        parent.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, role))
            .Cast<AutomationElement>().ToArray();

    private static AutomationElement[] Named(AutomationElement parent, ControlType role, params string[] names)
    {
        var labels = names.Select(n => new PropertyCondition(AutomationElement.NameProperty, n)).ToArray();
        var filter = new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, role),
            labels.Length == 1 ? labels[0] : new OrCondition(labels));
        return parent.FindAll(TreeScope.Descendants, filter).Cast<AutomationElement>()
            .Where(e => !e.Current.IsOffscreen).ToArray();
    }

    private static bool InHeader(AutomationElement button)
    {
        for (var parent = TreeWalker.RawViewWalker.GetParent(button); parent != null;
            parent = TreeWalker.RawViewWalker.GetParent(parent))
        {
            if (parent.Current.ControlType == ControlType.Document) break;
            if (parent.Current.LocalizedControlType == "header") return true;
        }
        return false;
    }

    internal static bool IsShell(string? address) => address == "app://-/index.html";

    private PageState Fail(string reason, bool blocked = false)
    {
        Problem = reason;
        return blocked || active != null ? PageState.Blocked : PageState.Waiting;
    }

    internal PageState Check(AutomationElement page, Func<bool> foreground)
    {
        if (!IsShell(BrowserTarget.Value(page)) || (shell != null && !Automation.Compare(shell, page)))
            return Fail("Keep the main ChatGPT desktop window in front and close overlays.", Started);
        if (Items(page, ControlType.Window).Any(e => !e.Current.IsOffscreen))
            return Fail("Close the desktop dialog and check ChatGPT.", true);
        var modes = Named(page, ControlType.Button, "Switch mode, current mode: ChatGPT",
            "Switch mode, current mode: Chat", "Switch mode, current mode: Codex");
        if (modes.Length != 1 || !ChatMode(modes[0].Current.Name))
            return Fail("Switch the desktop app to ChatGPT chat mode and keep the sidebar open. Codex cannot receive this capture.", Started);
        var bars = Named(page, ControlType.Tab, "Chat tabs");
        if (bars.Length != 1 || (strip != null && !Automation.Compare(strip, bars[0])))
            return Fail("Could not verify the desktop chat tabs.", Started);
        var tabs = Items(bars[0], ControlType.TabItem);
        var selected = tabs.Where(t => t.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var selection) &&
            ((SelectionItemPattern)selection).Current.IsSelected).ToArray();
        if (selected.Length != 1 || selected[0].Current.IsOffscreen)
            return Fail("Keep exactly one chat tab active.");
        var ids = tabs.Select(Id).ToArray();
        if (originalTabs == null)
        {
            var buttons = Named(page, ControlType.Button, "New tab").Where(e => e.Current.IsEnabled && InHeader(e)).ToArray();
            if (buttons.Length != 1 || !buttons[0].TryGetCurrentPattern(InvokePattern.Pattern, out var action))
                return Fail("Could not verify the desktop New tab button. Check the app language and sign-in.");
            // Remember identities only. Do not read text or titles from existing chats.
            originalEditors = Items(page, ControlType.Edit).Select(Id).ToArray();
            strip = bars[0];
            shell = page;
            originalTabs = ids;
            if (!foreground()) return Fail("ChatGPT lost focus.", true);
            ((InvokePattern)action).Invoke();
            return Fail("Waiting for a new desktop chat tab.");
        }
        if (!FreshTab(originalTabs, ids, Id(selected[0])))
            return Fail("The new desktop tab could not be verified.", !ids.SequenceEqual(originalTabs));
        if (active != null && !Automation.Compare(active, selected[0]))
            return Fail("The active desktop chat changed.");
        if (selected[0].Current.Name is not ("New chat" or "New Chat" or "ChatGPT" or "New tab"))
            return Fail("The desktop tab is not a new ChatGPT chat.", true);
        active = selected[0];
        return PageState.Empty;
    }

    internal bool NewEditor(AutomationElement field) => !originalEditors.Contains(Id(field));

    internal bool StillSelected(AutomationElement page) =>
        shell != null && Automation.Compare(shell, page) && IsShell(BrowserTarget.Value(page)) &&
        active != null && active.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var selection) &&
        ((SelectionItemPattern)selection).Current.IsSelected;
}
