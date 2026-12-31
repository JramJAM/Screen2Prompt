# Windows development

Use Windows x64, Git, the .NET SDK in `global.json`, PowerShell 7.4 or later, and an installed Edge WebView2 Runtime. From the project root run the following.

```powershell
./scripts/verify.ps1
```

This restores locked dependencies, checks NuGet advisory warnings and formatting, builds with warnings treated as errors, exercises synthetic capture and browser fixtures, and launches the extracted executable in isolated smoke mode. The app is in `dist/windows/Screenshot to Chat`. The development ZIP is in `dist/packages`. The manual GitHub workflow checks a fresh build and logs its hash without retaining artifacts.

To regenerate the setup illustration, run the built executable with `--manual` from `docs/screenshots`. This renders the running window in dark mode using isolated defaults without hotkeys. Visually check the output before committing. Never capture real Discord material, even for redaction.

Automated tests intercept browser requests with fictional in-memory forms. They do not verify live authenticated submission. For a manual compatibility check, use an isolated test account and an entirely fictional conversation. Confirm the exact crop, a single image and prompt in a new chat, no duplicate send, and unchanged existing drafts. Check both the button and the shortcut. Never use personal messages.

For the hidden license check, hold only Shift and left-click within the top-left eight logical pixels of the main content directly below the title bar. Check that the complete license appears once and Escape closes it. Ordinary clicks, modifiers, and drags must leave it closed.
