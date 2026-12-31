# Development

The Windows WPF and Linux GTK interfaces compile the same files in `src/Core`. Tests in `tests/Core` run on both systems. Use the .NET 10 SDK. CI pins 10.0.405. On Ubuntu, 10.0.116 has the same 10.0.16 runtime.

## Windows

Use Windows x64, Git, PowerShell 7.4 or later, and an installed Edge WebView2 Runtime for the optional browser tests. From the project root run the following.

```powershell
./scripts/verify.ps1
```

This restores locked dependencies, checks NuGet advisory warnings and formatting, builds with warnings treated as errors, runs synthetic browser and capture tests, and launches the extracted executable in isolated smoke mode. The app is in `dist/windows/Screen to Bot Check`. The ZIP is in `dist/packages`. Use `./scripts/verify.ps1 -StageOnly` to test both under `build/validated` while an older app is open. The manual GitHub workflow checks a fresh build and logs its hash without retaining artifacts.

## Linux

Use a recent x64 Ubuntu installation or WSL 2 with GTK 3, the .NET 10 SDK, Bash, Python 3, Xvfb, xauth, dbus-run-session, GNU tar, and the standard common licenses. On Ubuntu 24.04 the native test dependencies include `libgtk-3-0t64 xvfb xauth dbus-x11`.

```bash
bash scripts/verify-linux.sh
```

The Linux checks run under an isolated X display. The native folder is in `dist/linux` and the executable archive is in `dist/packages`. Run the extracted launcher with `--manual` from `docs/screenshots` under Xvfb to generate `linux-setup.png`. For example, use `env -u WAYLAND_DISPLAY XDG_SESSION_TYPE=x11 GDK_BACKEND=x11 dbus-run-session -- xvfb-run -a "../../dist/linux/Screen to Bot Check/Screen to Bot Check" --manual`.

## Screenshots and testing

On Windows run the built executable with `--manual` from `docs/screenshots` to capture the running window in dark mode with isolated defaults and inactive hotkeys. Review every image before committing. Never capture real Discord content, even for redaction.

The external browser uses Windows shell activation and accessibility. Keep the exact HTTPS origin, per-request fragment, browser process, document, editor, foreground, attachment, and Send checks. Never use browser debugging ports or read credentials. Desktop activation verifies a known AppsFolder identity and label. Do not automate an unverified desktop conversation.

Automated tests use synthetic controls and fictional in-memory pages. They do not verify live authenticated submission. For manual compatibility tests, use isolated test accounts and fictional conversations only. Check that switching destinations persists, that a changed tab or draft stops automation, and that a successful handoff submits one image and one prompt once. Confirm desktop stays manual.

For the hidden license check, hold only Shift and left-click within the top-left eight logical pixels of the main content directly below the title bar. Check that the complete license appears once and Escape closes it. Ordinary clicks, modifiers, and drags must leave it closed.
