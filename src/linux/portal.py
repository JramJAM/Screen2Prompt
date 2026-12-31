"""One interactive XDG Screenshot request. Only the PNG goes to stdout."""

import os
import secrets
import stat
import sys

from gi.repository import Gio, GLib


DESKTOP = "/org/freedesktop/portal/desktop"
SCREENSHOT = "org.freedesktop.portal.Screenshot"
REQUEST = "org.freedesktop.portal.Request"
AREA = 4
MAX_BYTES = 15_000_000


def output_png(uri):
    if not isinstance(uri, str) or not uri.startswith("file:///"):
        return 1
    path, host = GLib.filename_from_uri(uri)
    if host:
        return 1
    # Check the opened descriptor, without waiting on a pipe or following a link.
    fd = os.open(path, os.O_RDONLY | os.O_NONBLOCK | os.O_NOFOLLOW | os.O_NOCTTY)
    with os.fdopen(fd, "rb") as image:
        info = os.fstat(fd)
        if not stat.S_ISREG(info.st_mode):
            return 1
        if info.st_size > MAX_BYTES:
            return 3
        data = image.read(MAX_BYTES + 1)
    if len(data) > MAX_BYTES:
        return 3
    # CaptureWorkflow checks dimensions before GTK decodes the stream.
    if len(data) < 33 or not data.startswith(b"\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR"):
        return 1
    sys.stdout.buffer.write(data)
    return 0


def capture(timeout_ms=90_000):
    portal = Gio.DBusProxy.new_for_bus_sync(
        Gio.BusType.SESSION, Gio.DBusProxyFlags.DO_NOT_CONNECT_SIGNALS, None,
        "org.freedesktop.portal.Desktop", DESKTOP, SCREENSHOT, None)
    owner = portal.get_name_owner()
    version = portal.get_cached_property("version")
    if not owner or not version or version.get_type_string() != "u" or version.unpack() < 2:
        return 1

    token = "stbc_" + secrets.token_hex(16)
    options = {"handle_token": GLib.Variant("s", token), "interactive": GLib.Variant("b", True)}
    if version.unpack() >= 3:
        targets = portal.get_cached_property("AvailableTargets")
        if not targets or targets.get_type_string() != "u" or not targets.unpack() & AREA:
            return 1
        options["target"] = GLib.Variant("u", AREA)

    bus = portal.get_connection()
    sender = bus.get_unique_name()[1:].replace(".", "_")
    path = f"{DESKTOP}/request/{sender}/{token}"
    loop = GLib.MainLoop()
    response = None

    def on_response(connection, source, object_path, interface, signal, parameters):
        nonlocal response
        response = parameters
        loop.quit()

    # The portal can signal before the method reply. Pin both to the same owner.
    subscription = bus.signal_subscribe(owner, REQUEST, "Response", path, None,
                                        Gio.DBusSignalFlags.NONE, on_response)
    try:
        reply = bus.call_sync(owner, DESKTOP, SCREENSHOT, "Screenshot",
                              GLib.Variant("(sa{sv})", ("", options)), GLib.VariantType.new("(o)"),
                              Gio.DBusCallFlags.NONE, 10_000, None)
        if reply.unpack() != (path,):
            return 1
        timer = GLib.timeout_add(timeout_ms, loop.quit)
        loop.run()
        if response is not None:
            GLib.source_remove(timer)
    finally:
        bus.signal_unsubscribe(subscription)
        # Also cover a timeout before the initial method reply.
        if response is None:
            bus.call_sync(owner, path, REQUEST, "Close", None, None, Gio.DBusCallFlags.NONE, 2000, None)

    if response is None or response.get_type_string() != "(ua{sv})":
        return 1
    status, results = response.unpack()
    if status == 1:
        return 2
    return output_png(results.get("uri")) if status == 0 else 1


if __name__ == "__main__":
    try:
        sys.exit(capture())
    except (GLib.Error, OSError, ValueError):
        sys.exit(1)
