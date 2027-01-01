# Development

The Windows WPF and Linux GTK interfaces compile the same files in `src/Core`. Tests in `tests/Core` run on both systems. Use the .NET 10 SDK. CI pins 10.0.405. On Ubuntu, 10.0.116 has the same 10.0.16 runtime.

## Windows

Use Windows x64, Git, PowerShell 7.4 or later, and an installed Edge WebView2 Runtime for the optional browser tests. From the project root run the following.

```powershell
./scripts/verify.ps1
```

This restores locked dependencies, checks NuGet advisory warnings and formatting, builds with warnings treated as errors, runs synthetic browser and capture tests, and launches the extracted executable in isolated smoke mode. The app is in `dist/windows/Screen to Prompt`. The ZIP is in `dist/packages`. Use `./scripts/verify.ps1 -StageOnly` to test both under `build/validated` while an older app is open. The manual GitHub workflow checks a fresh build and logs its hash without retaining artifacts.

## Linux

Use a recent x64 Ubuntu installation or WSL 2 with GTK 3, the .NET 10 SDK, Bash, Python 3 with PyGObject, Weston, Xvfb, xauth, dbus-run-session, GNU tar, and the standard common licenses. On Ubuntu 24.04 the native test dependencies include `libgtk-3-0t64 weston xvfb xauth dbus-x11 python3-gi gir1.2-atspi-2.0`.

```bash
bash scripts/verify-linux.sh
```

The Linux checks run the tests and extracted launcher on private displays. Headless Weston runs without `DISPLAY`. Xvfb runs without Wayland sockets. Both check the actual GTK backend. A private D-Bus service tests the packaged screenshot helper with fictional data, including denial, cancellation and timeout. It does not exercise a live permission prompt. The native folder is in `dist/linux` and the executable archive is in `dist/packages`.

Use an empty temporary directory and an isolated profile for each screenshot. Run the absolute launcher path with `--manual` under Xvfb or a Wayland compositor with `DISPLAY` unset. Review the generated `linux-setup.png` before copying it to `docs/screenshots` as `linux-setup.png` for X11 or `wayland-setup.png` for Wayland. The app renders only its own GTK widget tree.

## Screenshots and testing

On Windows run the built executable with `--manual` from `docs/screenshots` to capture the running window in dark mode with isolated defaults and inactive hotkeys. Review every image before committing. Never capture private desktop content, even for redaction. Test screen selection and capture with a fictional surface and a mock destination.

The external browser uses Windows shell activation or Linux desktop URI activation and accessibility. Keep the exact HTTPS origin, per-request fragment, browser process, document, editor, foreground, attachment, and Send checks. Verify the address bar outside the web document. Brave exposes a different address class from Chrome and Edge. Firefox exposes a URL bar and a document without the Chromium identifier. Check that the rich editor receives an input event and that the exact prompt is readable before pasting the image. A visible text change alone can leave a web editor unaware of the prompt. Poll delayed readback without repeating the paste. Never use browser debugging ports or read credentials. On Linux, test the packaged AT-SPI helper with synthetic controls and a private display. Never inject global shortcuts or change desktop permissions to force a paste.

Windows desktop activation verifies the AppsFolder identity and label. Verify the foreground process identity, main app document and ChatGPT mode before invoking New tab once. Check for exactly one additional selected chat tab and a new editor before reading its value. Never paste into Codex or a companion window.

Automated tests use synthetic controls and fictional in-memory pages. They do not verify live authenticated submission. For manual compatibility tests, use isolated test accounts and fictional conversations only. Check that switching destinations persists, that a changed tab or draft stops automation, and that a successful handoff submits one image and one prompt once. Confirm that an unrecognized desktop mode or unchanged tab prevents all writes.

For the hidden license check, hold only Shift and left-click within the top-left eight logical pixels of the main content directly below the title bar. Check that the complete license appears once and Escape closes it. Ordinary clicks, modifiers, and drags must leave it closed.
