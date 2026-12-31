"""Run with /usr/bin/python3 -I tests/linux/portal_test.py. Uses a private bus."""

import base64
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import threading
import unittest

from gi.repository import Gio, GLib


HELPER = Path(sys.argv.pop(1)) if len(sys.argv) == 2 and sys.argv[1].endswith("/portal.py") else (
    Path(__file__).resolve().parents[2] / "src/linux/portal.py")
PNG = base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk"
                       "+A8AAQUBAScY42YAAAAASUVORK5CYII=")
DESKTOP = "/org/freedesktop/portal/desktop"
REQUEST = "org.freedesktop.portal.Request"
NODE = Gio.DBusNodeInfo.new_for_xml("""
<node>
  <interface name="org.freedesktop.portal.Screenshot">
    <property name="version" type="u" access="read"/>
    <property name="AvailableTargets" type="u" access="read"/>
    <method name="Screenshot">
      <arg type="s" direction="in"/><arg type="a{sv}" direction="in"/>
      <arg type="o" direction="out"/>
    </method>
  </interface>
  <interface name="org.freedesktop.portal.Request"><method name="Close"/></interface>
</node>""")


class PortalTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.private = Gio.TestDBus.new(Gio.TestDBusFlags.NONE)
        cls.private.up()
        cls.bus = Gio.DBusConnection.new_for_address_sync(
            cls.private.get_bus_address(), Gio.DBusConnectionFlags.AUTHENTICATION_CLIENT |
            Gio.DBusConnectionFlags.MESSAGE_BUS_CONNECTION, None, None)
        cls.bus.call_sync("org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus",
                          "RequestName", GLib.Variant("(su)", ("org.freedesktop.portal.Desktop", 0)),
                          None, Gio.DBusCallFlags.NONE, 1000, None)
        cls.loop = GLib.MainLoop()
        cls.thread = threading.Thread(target=cls.loop.run, daemon=True)
        cls.thread.start()

    @classmethod
    def tearDownClass(cls):
        cls.loop.quit()
        cls.thread.join()
        cls.bus.close_sync(None)
        cls.private.down()

    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.image = Path(directory.name) / "fictional image.png"
        self.image.write_bytes(PNG)
        self.uri = self.image.as_uri()
        self.props = {"version": 3, "AvailableTargets": 7}
        self.status = 0
        self.calls = []
        self.closed = False
        registration = self.bus.register_object(
            DESKTOP, NODE.interfaces[0], self.screenshot,
            lambda bus, sender, path, interface, prop: GLib.Variant("u", self.props[prop]), None)
        self.addCleanup(self.bus.unregister_object, registration)

    def screenshot(self, bus, sender, path, interface, method, args, invocation):
        parent, options = args.unpack()
        self.calls.append(options)
        client = sender[1:].replace(".", "_")
        handle = f"{DESKTOP}/request/{client}/{options['handle_token']}"
        if self.status is None:
            registration = bus.register_object(handle, NODE.interfaces[1], self.close, None, None)
            self.addCleanup(bus.unregister_object, registration)
        else:
            # Deliver a misleading response on another path, then the real one before the reply.
            bus.emit_signal(sender, handle + "_other", REQUEST, "Response", GLib.Variant("(ua{sv})", (2, {})))
            bus.emit_signal(sender, handle, REQUEST, "Response",
                            GLib.Variant("(ua{sv})", (self.status, {"uri": GLib.Variant("s", self.uri)})))
        invocation.return_value(GLib.Variant("(o)", (handle,)))

    def close(self, bus, sender, path, interface, method, args, invocation):
        self.closed = True
        invocation.return_value(None)

    def check(self, code):
        command = [sys.executable, "-I", str(HELPER)]
        if self.status is None:
            command[2:2] = ["-c", "import runpy,sys; sys.exit(runpy.run_path(sys.argv[1])['capture'](100))"]
        result = subprocess.run(command, capture_output=True, timeout=5)
        self.assertEqual(result.stderr, b"")
        self.assertEqual(result.returncode, code)
        self.assertEqual(result.stdout, PNG if code == 0 else b"")

    def test_area(self):
        self.check(0)
        self.assertEqual(len(self.calls), 1)
        self.assertIs(self.calls[0]["interactive"], True)
        self.assertEqual(self.calls[0]["target"], 4)
        self.assertEqual(self.image.read_bytes(), PNG)

    def test_v2_cancel(self):
        self.props["version"] = 2
        self.status = 1
        self.check(2)
        self.assertIs(self.calls[0]["interactive"], True)
        self.assertNotIn("target", self.calls[0])

    def test_denied(self):
        self.status = 2
        self.check(1)
        self.assertEqual(len(self.calls), 1)

    def test_unsupported(self):
        self.props["AvailableTargets"] = 3
        self.check(1)
        self.props["version"] = 1
        self.check(1)
        self.assertEqual(self.calls, [])

    def test_timeout(self):
        self.status = None
        self.check(1)
        self.assertTrue(self.closed)

    def test_reject_unsafe_results(self):
        self.image.write_bytes(b"invalid")
        self.check(1)
        with self.image.open("wb") as output:
            output.truncate(15_000_001)
        self.check(3)
        self.image.unlink()
        os.mkfifo(self.image)
        self.check(1)
        self.uri = "file://example.invalid/test.png"
        self.check(1)


if __name__ == "__main__":
    unittest.main()
