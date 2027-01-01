"""Offline AT-SPI fixture. No real application, browser, network, or user clipboard."""
import runpy
import sys
import unittest
from unittest.mock import patch

helper = runpy.run_path(sys.argv.pop(1))
Target, R, S, BUTTON = (helper[k] for k in ("Target", "R", "S", "BUTTON"))
url = "https://chatgpt.com/#stp-" + "a" * 32
prompt = "Describe the fictional picture."


class Node:
    def __init__(self, role, name="", *children, states=(), text="", **attrs):
        self.role, self.name, self.children = role, name, list(children)
        self.attrs, self.text = attrs, text
        self.states = {S.ENABLED, S.SENSITIVE, S.SHOWING, *states}
        self.url = url
        self.writes = self.pastes = self.clicks = 0

    def clear_cache(self): pass
    def get_child_count(self): return len(self.children)
    def get_child_at_index(self, index): return self.children[index]
    def get_state_set(self): return self
    def contains(self, state): return state in self.states
    def get_role(self): return self.role
    def get_name(self): return self.name
    def get_attributes(self): return self.attrs
    def get_document_attribute_value(self, key): return self.url if key == "DocURL" else None
    def get_editable_text_iface(self): return self
    def get_text_iface(self): return self
    def get_n_selections(self): return 0
    def get_character_count(self): return len(self.text)
    def get_action_iface(self): return self
    def get_n_actions(self): return 1
    def get_action_name(self, index): return "click"

    def insert_text(self, position, value, length):
        self.writes += 1
        self.text = value
        return True

    def paste_text(self, position):
        if not self.text:
            self.text = prompt
            self.writes += 1
            return True
        self.pastes += 1
        return True

    def do_action(self, index):
        self.clicks += 1
        return True


class BrowserTest(unittest.TestCase):
    def setUp(self):
        self.bar = Node(R.ENTRY, "Address and search bar", text=url, id="urlbar-input")
        self.editor = Node(R.ENTRY, id="prompt-textarea", states=(S.EDITABLE, S.FOCUSED))
        self.send = Node(BUTTON, "Send message")
        self.remove = Node(BUTTON, "Remove image")
        self.form = Node(R.FORM, "", self.editor, Node(BUTTON, "Add files and more"), self.send)
        self.page = Node(R.DOCUMENT_WEB, "", self.form)
        self.frame = Node(R.FRAME, "", self.bar, self.page, states=(S.ACTIVE,))
        self.desktop = Node(R.DESKTOP_FRAME, "", Node(R.APPLICATION, "", self.frame))
        self.target = Target("firefox.desktop", url)
        self.target.confirm = lambda: True
        self.globals = Target.run.__globals__
        self.overrides = patch.dict(self.globals, {
            "default_browser": lambda: "firefox.desktop",
            "trusted": lambda app, browser: True,
            "read": lambda node: node.text,
        })
        self.overrides.start()
        self.addCleanup(self.overrides.stop)
        desktop = patch.object(helper["Atspi"], "get_desktop", return_value=self.desktop)
        desktop.start()
        self.addCleanup(desktop.stop)

    def prepare(self):
        self.assertEqual(self.target.run("check", ""), "Empty")
        self.assertEqual(self.target.run("prompt", prompt), "OK")
        self.assertEqual(self.target.run("image", prompt), "OK")
        self.form.children.append(self.remove)

    def test_single_transfer(self):
        self.prepare()
        for command in ("prompt", "image"):
            self.assertEqual(self.target.run(command, prompt), "Blocked")
        self.assertEqual(self.target.run("check", prompt), "Ready")
        self.assertEqual(self.target.run("send", prompt), "OK")
        self.assertEqual(self.target.run("send", prompt), "Blocked")
        self.assertEqual((self.editor.writes, self.editor.pastes, self.send.clicks), (1, 1, 1))

    def test_no_draft_or_existing_attachment(self):
        self.editor.text = "fictional draft"
        self.assertEqual(self.target.run("prompt", prompt), "Blocked")
        self.editor.text = ""
        self.form.children.append(self.remove)
        self.assertEqual(self.target.run("prompt", prompt), "Blocked")
        self.assertEqual(self.editor.writes, 0)

    def test_active_browser_and_url(self):
        self.assertEqual(self.target.check(""), "Empty")
        self.frame.states.remove(S.ACTIVE)
        self.assertEqual(self.target.check(""), "Blocked")
        self.frame.states.add(S.ACTIVE)
        self.bar.text = "https://example.invalid/"
        self.assertEqual(self.target.check(""), "Blocked")
        self.bar.text = url
        self.page.url = url + "0"
        self.assertEqual(self.target.check(""), "Blocked")
        self.page.url = url
        self.globals["trusted"] = lambda app, browser: False
        self.assertEqual(self.target.check(""), "Blocked")

    def test_upload_and_changes(self):
        self.prepare()
        self.form.children.append(Node(R.PROGRESS_BAR))
        self.assertEqual(self.target.check(prompt), "Uploading")
        self.form.children.pop()
        self.send.states.remove(S.ENABLED)
        self.assertEqual(self.target.check(prompt), "Uploading")
        self.send.states.add(S.ENABLED)
        self.assertEqual(self.target.check(prompt), "Ready")
        self.form.children.append(Node(BUTTON, "Remove file"))
        self.assertEqual(self.target.run("send", prompt), "Blocked")
        self.form.children.pop()
        self.form.children[-1] = Node(BUTTON, "Remove image")
        self.assertEqual(self.target.run("send", prompt), "Blocked")
        self.assertEqual(self.send.clicks, 0)

    def test_focus_dialog_and_unrelated_buttons(self):
        self.prepare()
        self.editor.states.remove(S.FOCUSED)
        self.assertEqual(self.target.run("send", prompt), "Blocked")
        self.editor.states.add(S.FOCUSED)
        for node in (Node(R.DIALOG), Node(BUTTON, "Copy response"), Node(BUTTON, "Send")):
            self.page.children.append(node)
            self.assertEqual(self.target.run("send", prompt), "Blocked")
            self.page.children.pop()
        self.assertEqual(self.send.clicks, 0)


unittest.main()
