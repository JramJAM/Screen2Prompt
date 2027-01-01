"""One request, one verified browser composer. No global keystrokes or browser profiles."""
import json
import os
import re
import sys
import time

import gi
gi.require_version("Atspi", "2.0")
from gi.repository import Atspi, Gio, GLib

R, S = Atspi.Role, Atspi.StateType
BUTTON = getattr(R, "BUTTON", None) or R.PUSH_BUTTON
BROWSERS = {
    "google-chrome.desktop": ("/opt/google/chrome/chrome",),
    "chromium.desktop": ("/usr/lib/chromium/chromium", "/usr/lib64/chromium/chromium"),
    "chromium-browser.desktop": ("/usr/lib/chromium-browser/chromium-browser",),
    "brave-browser.desktop": ("/opt/brave.com/brave/brave",),
    "microsoft-edge.desktop": ("/opt/microsoft/msedge/msedge",),
    "firefox.desktop": ("/usr/lib/firefox/firefox", "/usr/lib/firefox/firefox-bin",
                        "/usr/lib64/firefox/firefox", "/usr/lib64/firefox/firefox-bin"),
}


def default_browser():
    app = Gio.AppInfo.get_default_for_uri_scheme("https")
    if not app or not isinstance(app, Gio.DesktopAppInfo):
        return None
    name = app.get_id()
    if name not in BROWSERS or app.get_filename() != "/usr/share/applications/" + name:
        return None
    return name if os.stat(app.get_filename()).st_uid == 0 else None


def trusted(app, browser):
    try:
        exe = os.readlink(f"/proc/{app.get_process_id()}/exe")
        return exe in BROWSERS[browser] and os.stat(exe).st_uid == 0
    except (OSError, GLib.Error):
        return False


def has(node, *states):
    current = node.get_state_set()
    return all(current.contains(state) for state in states)


def children(node):
    count = node.get_child_count()
    if not 0 <= count <= 1500:
        raise ValueError()
    for i in range(count):
        child = node.get_child_at_index(i)
        if child is None:
            raise ValueError()
        yield child


def walk(root, chrome=False):
    # Never treat controls inside a web document as browser UI.
    todo = [(root, None)]
    for _ in range(2500):
        if not todo:
            return
        node, form = todo.pop()
        node.clear_cache()
        role = node.get_role()
        if role in (R.DOCUMENT_WEB, R.DOCUMENT_FRAME):
            if not chrome:
                raise ValueError()
            if has(node, S.SHOWING):
                yield node, role, None
            continue
        if role == R.FORM:
            form = node
        if has(node, S.SHOWING):
            yield node, role, form
        elif role in (R.MENU, R.MENU_ITEM):
            continue
        todo.extend((child, form) for child in children(node))
    raise ValueError()


def read(node):
    text = node.get_text_iface()
    if not text or not 0 <= text.get_character_count() <= 4001:
        raise ValueError()
    return Atspi.Text.get_text(text, 0, -1)


def editor_text(node):
    value = read(node).replace("\r\n", "\n")
    if value == "\n" and "ProseMirror" in node.get_attributes().get("class", "").split():
        return ""
    return value


def match_editor(node):
    attrs = node.get_attributes()
    name = attrs.get("id", "")
    return name in ("prompt-textarea", "mobile-composer-prompt") or (
        not name and "ProseMirror" in attrs.get("class", "").split())


def document_url(page):
    return page.get_document_attribute_value("URI") or page.get_document_attribute_value("DocURL")


def action(node, names):
    interface = node.get_action_iface()
    if not interface:
        return None
    indices = [i for i in range(interface.get_n_actions()) if interface.get_action_name(i).lower() in names]
    return (lambda: interface.do_action(indices[0])) if len(indices) == 1 else None


def locate(browser, url):
    if default_browser() != browser:
        raise ValueError()
    desktop = Atspi.get_desktop(0)
    desktop.clear_cache()
    frames = []
    for app in children(desktop):
        if trusted(app, browser):
            for frame in children(app):
                frame.clear_cache()
                if has(frame, S.ACTIVE, S.SHOWING):
                    frames.append(frame)
    if len(frames) != 1 or frames[0].get_role() != R.FRAME:
        return None
    frame = frames[0]
    bars, pages = [], []
    for node, role, _ in walk(frame, chrome=True):
        if role == R.DIALOG:
            return None
        if role in (R.DOCUMENT_WEB, R.DOCUMENT_FRAME):
            pages.append(node)
        if role in (R.ENTRY, R.TEXT) and (node.get_attributes().get("id") == "urlbar-input"
                or node.get_attributes().get("class") in ("OmniboxViewViews", "BraveOmniboxViewViews")):
            bars.append(node)
    if len(bars) != 1 or len(pages) != 1:
        return None
    bar, page = bars[0], pages[0]
    if has(bar, S.FOCUSED) or read(bar) not in (url, url.removeprefix("https://")):
        return None
    if document_url(page) != url:
        return None
    return frame, bar, page


class Target:
    def __init__(self, browser, url):
        self.browser, self.url = browser, url
        self.bound = self.prompt = self.attachment = None
        self.pasted = self.submitted = False

    def check(self, expected):
        self.send = None
        if self.submitted:
            return "Blocked"
        waiting = "Waiting" if not self.bound else "Blocked"
        found = locate(self.browser, self.url)
        if not found:
            return waiting
        frame, bar, page = found
        fields, add, remove, send = [], [], [], []
        uploading = has(page, S.BUSY)
        for node, role, form in self.controls(page):
            if role in (R.DIALOG, R.PASSWORD_TEXT):
                return "Blocked"
            if role in (R.ENTRY, R.TEXT) and has(node, S.EDITABLE) and match_editor(node):
                fields.append((node, form))
            if role == R.PROGRESS_BAR:
                uploading = True
            if role != BUTTON:
                continue
            name = node.get_name()
            if name in ("Log in", "Sign up", "Sign up for free", "Copy response") or name.startswith("Edit message"):
                return "Blocked"
            if name in ("Add files and more", "Attach files", "Add photos & files", "Upload files"):
                add.append((node, form))
            if name == "Remove" or name.startswith(("Remove attachment", "Remove image", "Remove file")):
                remove.append((node, form))
            if name in ("Send message", "Send prompt", "Send"):
                send.append((node, form))
        if len(fields) != 1 or len(add) != 1:
            return waiting
        editor, form = fields[0]
        if not form and not editor.get_attributes().get("id"):
            return "Blocked"
        if any(parent != form for _, parent in add + remove + send):
            return "Blocked"
        identity = frame, bar, page, editor, form
        if self.bound and self.bound != identity:
            return "Blocked"
        if len(remove) > 1 or len(send) > 1 or (remove and not self.pasted):
            return "Blocked"
        if not has(editor, S.ENABLED, S.FOCUSED):
            return waiting
        if self.browser == "firefox.desktop" and not editor.get_editable_text_iface():
            return waiting
        if self.browser != "firefox.desktop" and not action(editor, {"showcontextmenu"}):
            return waiting
        if editor.get_text_iface().get_n_selections() != 0:
            return "Blocked"
        value = editor_text(editor)
        if value != expected:
            return "PendingPrompt" if expected and not value and not self.pasted else "Blocked"
        if not has(frame, S.ACTIVE) or document_url(page) != self.url:
            return "Blocked"
        self.bound = identity
        if self.attachment and (not remove or self.attachment != remove[0][0]):
            return "Blocked"
        if remove:
            self.attachment = remove[0][0]
        if uploading:
            return "Uploading"
        if not remove:
            return "Empty"
        if not send or not has(send[0][0], S.ENABLED, S.SENSITIVE):
            return "Uploading"
        self.send = send[0][0]
        return "Ready"

    @staticmethod
    def controls(page):
        for child in children(page):
            yield from walk(child)

    def paste(self, expected):
        # Chromium has no EditableText interface. Use the verified editor's own
        # native Paste action. Never inject a shortcut into the foreground app.
        frame, bar, page, editor, _ = self.bound
        editable = editor.get_editable_text_iface()
        if editable and self.browser == "firefox.desktop":
            return self.confirm() and editable.paste_text(editor.get_text_iface().get_character_count())
        show = action(editor, {"showcontextmenu"})
        if not show or not show():
            return False
        for _ in range(15):
            time.sleep(.06)
            while GLib.MainContext.default().iteration(False):
                pass
            frame.clear_cache()
            hosts = [n for n in children(frame) if n.get_role() == R.FRAME
                     and n.get_attributes().get("class") == "MenuHostRootView" and has(n, S.ACTIVE, S.SHOWING)]
            if not hosts:
                continue
            if len(hosts) != 1:
                return False
            items = [node for node, role, _ in walk(hosts[0], chrome=True)
                     if role == R.MENU_ITEM and node.get_attributes().get("class") == "MenuItemView"
                     and node.get_name() in ("Paste", "Paste Ctrl+V")]
            if len(items) != 1 or not has(items[0], S.ENABLED, S.SENSITIVE):
                return False
            paste = action(items[0], {"select", "dodefault", "press", "click"})
            editor.clear_cache()
            if not paste or not has(editor, S.FOCUSED, S.EDITABLE) or editor.get_text_iface().get_n_selections():
                return False
            if editor_text(editor) != expected or document_url(page) != self.url or read(bar) not in (
                    self.url, self.url.removeprefix("https://")):
                return False
            hosts[0].clear_cache()
            return has(hosts[0], S.ACTIVE) and self.confirm() and paste()
        return False

    @staticmethod
    def confirm():
        # Re-check clipboard ownership in the GTK process immediately before acting.
        print("Confirm", flush=True)
        return sys.stdin.readline().strip() == "OK"

    def run(self, command, value):
        if command == "check":
            return self.check(value)
        if command == "prompt" and not self.prompt and value and self.check("") == "Empty":
            self.prompt = value
            if self.paste(""):
                return "OK"
        elif command == "image" and value == self.prompt and not self.pasted and self.check(value) == "Empty":
            self.pasted = True
            if self.paste(value):
                return "OK"
        elif command == "send" and value == self.prompt and self.pasted and self.check(value) == "Ready":
            click = action(self.send, {"click", "press", "activate"})
            if click and self.confirm():
                self.submitted = True
                if click():
                    return "OK"
        return "Blocked"


def main():
    command, url = json.loads(sys.stdin.readline())
    browser = default_browser()
    if not browser or command != "start" or not re.fullmatch(r"https://chatgpt\.com/#stp-[0-9a-f]{32}", url):
        return
    Atspi.init()
    Atspi.set_timeout(1000, 2000)
    target = Target(browser, url)
    print("OK", flush=True)
    for line in sys.stdin:
        while GLib.MainContext.default().iteration(False):
            pass
        result = target.run(*json.loads(line))
        print(result, flush=True)
        if result == "Blocked" or target.submitted:
            return


if __name__ == "__main__":
    try:
        main()
    except Exception:
        # Never print browser content, user text or exception details.
        pass
