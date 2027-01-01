# Screen to Prompt

## Overview

Screen to Prompt lets you ask ChatGPT about anything visible on your screen. Select a rectangle around a chart, an error message, a photo, or part of a web page. Edit the prompt to ask your own question.

On Windows and Linux, **Select area and send** can share your selection with ChatGPT automatically. Check the area before releasing the mouse. If the app cannot verify a fresh chat or a ready upload, check ChatGPT before finishing manually.

## Getting Started

### Windows

1. Open **Screen to Prompt.exe**. Leave **Open ChatGPT in** set to **System browser (default)** to use your usual browser session. Click **Open ChatGPT** to check your sign-in. No API key is needed.
2. Edit **Your prompt** and click **Select area and send**. The app hides for three seconds so you can switch windows.
3. When the screen dims, drag around what you want to share. **Release the mouse button to send.** Press **Esc** before releasing to cancel.
4. Keep the new ChatGPT tab in front while the app attaches the image and sends your prompt. After a successful handoff, Screen to Prompt stays minimized on the taskbar.

![Screen to Prompt on Windows with the editable prompt and Select area and send button](docs/screenshots/setup.png)

### Linux

1. Run **Screen to Prompt**. Use **Open ChatGPT** to sign in through your default browser. Edit **Your prompt** and hide anything private.
2. Click **Select area and send**. Use the three seconds while the app is hidden to switch windows. With direct selection, releasing the mouse sends the selected area. Press **Esc** before releasing to cancel.
3. If your desktop requires a screenshot picker, read the warning and choose **Continue** to start the delay. Grant permission only if you want to proceed. In **Crop screenshot**, drag around what you want to share and choose **Crop and send**.
4. Keep the new ChatGPT tab in front. The app checks the chat, enters your prompt, attaches the crop and clicks Send once when ready. If it stops, check the draft and copy only what is missing.

![Screen to Prompt on Linux with Select area and send and the manual copy controls](docs/screenshots/linux-setup.png)

## How to Use

### Choose where ChatGPT opens on Windows

The app remembers your choice. You can change it from **Open ChatGPT in** at any time between captures.

| Destination | What happens |
| --- | --- |
| **System browser (default)** | Windows opens a fresh ChatGPT tab in your default browser. In Brave, Firefox, Chrome and Edge, the app checks that the chat is empty, enters your prompt, pastes the screenshot and clicks Send once when the attachment is ready. |
| **Built-in browser** | Opens a separate browser window with its own ChatGPT sign-in. The app checks the new chat, attaches the image, and submits the prompt without using the Windows clipboard. The built-in browser only starts when you use this choice. |
| **ChatGPT desktop** | Uses the installed Windows ChatGPT app. Sign in, choose **ChatGPT** or **Chat** mode and leave the sidebar open. Screen to Prompt looks for **New tab**, checks that a new empty chat opened and sends the image and prompt once. It will stop in Codex mode. |

Sign in at your chosen destination before capturing. The system browser and desktop app open a new tab to keep existing conversations untouched. Leave the new tab in front without typing, switching tabs or using the clipboard until the transfer finishes. You can keep using your usual browser sign-in.

### Capture a screen area on Windows

Each time you select an area, Windows captures the visible pixels inside the rectangle once, as soon as you finish dragging. Hide private information and notifications first. There is no preview or second countdown before automatic sending.

- **Ctrl + Alt + G** starts the same three-second delay and selection while the app is running. The former selection-only shortcut **Ctrl + Alt + R** is retired.
- **Esc** cancels selection without opening a chat or sending anything. Previous rectangles are never reused.
- **Upgrading from manual desktop paste?** The desktop option now uses **Select area and send** too. Releasing can send immediately. Use **Open ChatGPT** by itself to open the app without capturing.

### Capture a screen area on Linux

- **Direct selection** works on X11 and on compatible Wayland desktops with **slurp** and **grim** installed. The app sends only the selected rectangle.
- **Desktop picker** uses the desktop screenshot portal. **Some desktops capture and save the entire screen.** Hide private information first. The original file may remain in your desktop’s screenshot folder even if you cancel. Screen to Prompt requires a crop before sharing a portal screenshot.
- **Manual review** is available with **Open PNG…** for an existing screenshot up to 15 MB and 40 megapixels. The separate **Desktop picker…** button, when shown, also keeps the result for manual copying.

![Wayland window with Select area and send, Open PNG and manual copy controls](docs/screenshots/wayland-setup.png)

For a shortcut, add the full path of the Linux launcher in your desktop’s custom keyboard shortcuts, followed by `--capture`. Put the path in quotes if it contains spaces. The shortcut starts direct selection when available. Otherwise on Wayland it opens the desktop picker notice. It never sends anything.

### Change the app appearance

The top-right icon shows the current appearance. The sun means light and the moon means dark. Click it to switch. Screen to Prompt remembers your choice on this computer.

**System Default** follows your desktop’s appearance until you choose a mode. To restore it, right-click or Shift-click the icon, or focus it with Tab and press **Shift + Space**. Contrast themes take priority.

### Change the question

Edit **Your prompt**. For example, “What does this error mean, and how can I fix it?” Select **Restore default** to use the general screenshot prompt. Your question is saved locally on each computer. Windows also saves the destination.

### Finish manually

Check whether anything has already been sent or entered. In an empty chat, select **Copy image**, paste with **Ctrl + V**, then select **Copy prompt** and paste again. Review the picture and question before sending. If one item is already present, copy only the missing item. **Clear preview** removes the picture from Screen to Prompt.

### Privacy

Only share content you are allowed to send. Uploading can start before Send is clicked. The automatic system browser link contains a random tab identifier. It carries no prompt or image. The app uses desktop accessibility controls to check the destination and chat editor. It does not read sign-in credentials.

On Windows, automatic paste into the desktop app or system browser replaces the clipboard with the prompt and then the image. The app asks Windows to exclude both from history and cloud sync, then tries to clear its last item if unchanged. On Linux, automatic paste replaces your clipboard and may leave the last item there. Clipboard managers and manual copying can leave content in clipboard history. The app keeps its preview in memory. ChatGPT, your browser, or clipboard managers may retain their own data.

Linux settings are in `~/.config/ScreenToPrompt` or your chosen XDG configuration directory. Windows settings are under `%LOCALAPPDATA%\ScreenToPrompt`. If the new folder does not exist, upgrades reuse `ScreenToBotCheck` or, on older installations, `ScreenshotToChat` so saved prompts, destinations, and browser sign-ins stay in place. The optional built-in browser keeps a separate profile there. Closing the main window closes built-in chats. External browser and desktop windows stay open.

## System Requirements

### Windows

- Windows 11 x64.
- Internet access and a ChatGPT account with image uploads available.
- A default browser. Automatic paste and send require a standard installation of Brave, Firefox, Chrome or Edge under Program Files or Program Files (x86) and recognizable English controls. Other browsers use manual paste.
- For desktop sending, a recognized Windows ChatGPT installation with English controls, a visible mode selector and chat tabs. If your version has a different layout, use the copy buttons or the system browser.
- Microsoft Edge WebView2 Runtime only for the built-in browser.

### Linux

- An x64 Linux desktop with GTK 3 and a default browser registered for web links. The app runs on native X11 or Wayland and does not require XWayland.
- For **Desktop picker…**, a working desktop screenshot portal with interactive support and Python 3 with PyGObject (`python3-gi` on Ubuntu). Direct Wayland selection uses **slurp** and **grim** on desktops that support them. **Open PNG…** works without either capture method.
- Automatic sending needs desktop accessibility (AT-SPI), Python 3, PyGObject and the AT-SPI bindings (`python3-gi` and `gir1.2-atspi-2.0` on Ubuntu). Your default browser must expose its address, page, focused editor, paste action and English ChatGPT controls. Standard system installations of Chrome, Chromium, Brave, Edge and Firefox are recognized. Custom installations, Snap and Flatpak may require manual paste.
- Internet access and a ChatGPT account that can upload images.

## Installation

These are development builds. There is no published release yet. Both packages include their own .NET runtime. If you are upgrading, point your existing shortcuts at the renamed launcher. Keep **app** and **docs** beside the launcher.

- **Windows** — Extract the entire Windows ZIP. Open **Screen to Prompt.exe**.
- **Linux** — Extract the Linux **.tar.gz** archive into a writable folder on your computer. Open the extracted **Screen to Prompt** folder and run **Screen to Prompt**. If your file manager opens it as text, open a terminal in that folder and run `./"Screen to Prompt"`.

## Troubleshooting

- **Linux selection is unavailable.** Check that your desktop allows screenshots. If the picker is unavailable or you decline permission, use your desktop screenshot tool to select the area you want and open the resulting PNG in the app. The app will not try another capture automatically.
- **The Windows capture button is disabled.** Enter a question and wait for any current transfer to finish. If the display layout or scaling changes, select the area again. Nothing is sent when these checks fail.
- **A Windows shortcut does nothing.** Keep the app open and use the buttons if another program owns a shortcut.
- **The picture shows the wrong content.** Keep the content visible until you release the mouse button. Some protected video or secure windows may appear blank.
- **Automatic sending stops.** Check the new tab first. Sign-in screens, restored drafts, redirects, changes to the website or a change of focus can interrupt the transfer. If the message already went through, stop there. Otherwise use **Copy image** or **Copy prompt** only for what is missing. The app never retries Send.
- **ChatGPT desktop is missing on Windows.** Use System browser if Windows cannot identify a supported ChatGPT app.
- **The built-in window fails to open.** Use your system browser or repair the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).

[Screen to Prompt](https://github.com/JramJAM/Screen-to-Prompt) is licensed under [MIT + Commons Clause](LICENSE). Copyright 2026 JramJAM.
