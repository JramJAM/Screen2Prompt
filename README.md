# Screen to Bot Check

## Overview

Screen to Bot Check helps you ask ChatGPT about possible signs of automation in Discord messages. Select the picture and customize the question on Windows or Linux. Both versions can open your usual browser. Windows also offers a separate built-in browser and a supported ChatGPT desktop app.

The default question asks about the latest visible sender, evidence on both sides, possible human explanations, and uncertainty. A screenshot cannot prove who wrote a message. Treat the answer as a second opinion.

## Getting Started

### Windows

1. Open **Screen to Bot Check.exe**. Leave **Open ChatGPT in** set to **System browser (default)** to use your usual browser session. Click **Open ChatGPT** to check your sign-in. No API key is needed.
2. Bring the Discord desktop app to the front. Press **Ctrl + Alt + R** and drag a rectangle around the messages. Press **Esc** to cancel. You can also click **Choose area** and switch to Discord within three seconds.
3. Review the sample. Choosing an area sends nothing. Exclude names, avatars, unrelated conversations, and anything else you do not want to share.
4. Read or edit **Your prompt**. Keep Screen to Bot Check running while using the shortcuts.

![Screen to Bot Check in dark mode with System browser selected, the message area controls, editable question, and clipboard notice](docs/screenshots/setup.png)

### Linux

1. Run **Screen to Bot Check**. Open Discord and make sure no unrelated content covers the messages.
2. Click **Select area** and drag around only the messages you want to share. Alternatively, use your desktop screenshot tool to take a cropped picture, then choose **Open PNG…**.
3. Review the preview and edit the question. Click **Open ChatGPT** and check that you have a new, empty chat in your normal browser.
4. Use **Copy image** and paste into ChatGPT. Use **Copy prompt** and paste again. Check both items, then send. Keep the app open until you have pasted both.

![Screen to Bot Check on Linux in dark mode with the capture, question, and manual copy controls](docs/screenshots/linux-setup.png)

## How to Use

### Choose where ChatGPT opens on Windows

The app remembers your choice. You can change it from **Open ChatGPT in** at any time between captures.

| Destination | What happens |
| --- | --- |
| **System browser (default)** | Windows opens a new ChatGPT link in your regular browser. On supported Edge or Chrome installations the app checks the new tab, enters the question, pastes the screenshot, and clicks Send once when it can verify the attachment and button. If it cannot verify the controls, use the copy buttons. |
| **Built-in browser** | Opens a separate browser window with its own ChatGPT sign-in. The app checks the new chat, attaches the image, and submits the prompt without using the Windows clipboard. The built-in browser only starts when you use this choice. |
| **ChatGPT desktop (manual)** | Appears when Windows can identify a supported ChatGPT installation. The app opens ChatGPT. Start a new chat yourself, then use **Copy image** and **Copy prompt**. No automatic paste or send is attempted. |

### Capture messages on Windows

With Discord in front, check the contents of the rectangle and press **Ctrl + Alt + G**. Alternatively, click the capture button and switch to Discord within three seconds. **Browser modes can send immediately without a confirmation.** Keep the new chat in front until the transfer finishes. Read the response there.

The rectangle stays in the same place relative to the Discord window. Choose the area again after changing zoom, sidebars, layout, display scaling, or window size. A layout change can put different information inside the rectangle. Keep it visible on one monitor with no other windows covering it.

### Capture messages on Linux

Linux asks you to select a fresh area each time. It cannot verify the Discord window or browser composer, so you review and paste the result yourself. Under X11, drag to select the area or press **Esc** to cancel. Under Wayland, direct selection requires a desktop that supports **slurp** and **grim**. If selection is unavailable, use **Open PNG…**. Choose a PNG of up to 15 MB and 40 megapixels.

For a shortcut, add the full path of the Linux launcher in your desktop’s custom keyboard shortcuts, followed by `--capture`. Put the path in quotes if it contains spaces. The shortcut starts selection. It never sends anything.

### Change the question

Edit **Your prompt**. For example, “Do the repeated reminders about the Moon Orchard festival look scheduled? Explain what else could account for them.” Select **Restore default** to go back to the original question. Your question is saved locally on each computer. Windows also saves the selected rectangle and destination.

### Finish manually

Check whether anything has already been sent or entered. In an empty chat, select **Copy image**, paste with **Ctrl + V**, then select **Copy prompt** and paste again. Review the picture and question before sending. If one item is already present, copy only the missing item. **Clear preview** removes the picture from Screen to Bot Check.

### Privacy

Only share messages you are allowed to send. Uploading can start before Send is clicked. On Windows, the automatic system browser link contains a random tab identifier. It carries no prompt or image. The app uses Windows accessibility controls to check the browser and composer. It does not read sign-in credentials.

On Windows, automatic image paste replaces the clipboard. The app asks Windows to exclude that paste from history and cloud sync, then tries to clear it if unchanged. Manual copying can leave content in clipboard history. The app keeps its preview in memory. ChatGPT, your browser, or clipboard managers may retain their own data.

Linux settings are in `~/.config/ScreenToBotCheck` or your chosen XDG configuration directory. Windows settings are under `%LOCALAPPDATA%\ScreenToBotCheck`. Upgrades keep using the existing `ScreenshotToChat` folder so saved prompts, capture areas, destinations, and browser sign-ins stay in place. The optional built-in browser keeps a separate profile there. Closing the main window closes built-in chats. External browser and desktop windows stay open.

## System Requirements

### Windows

- Windows 11 x64 and a standard per-user installation of Discord, Discord PTB, or Discord Canary. Discord in a web browser is unsupported.
- Internet access and a ChatGPT account with image uploads available.
- A default browser. Automatic paste and send require a supported Edge or Chrome installation under Program Files and recognizable English controls. Other browsers use manual paste.
- Microsoft Edge WebView2 Runtime only for the built-in browser.

### Linux

- An x64 Linux desktop with GTK 3, a default browser, and the desktop’s link opener (usually **xdg-open**).
- X11 or Wayland. For supported Wayland desktops install **slurp** and **grim** using your distribution’s package manager, or use the PNG option.
- A Discord window or a cropped screenshot, internet access, and a ChatGPT account that can upload images.

## Installation

These are development builds. There is no published release yet. Both packages include their own .NET runtime. If you are upgrading, point your existing shortcuts at the renamed launcher. Keep **app** and **docs** beside the launcher.

- **Windows** — Extract the entire Windows ZIP. Open **Screen to Bot Check.exe**.
- **Linux** — Extract the Linux **.tar.gz** archive into a writable folder on your computer. Open the extracted **Screen to Bot Check** folder and run **Screen to Bot Check**. If your file manager opens it as text, open a terminal in that folder and run `./"Screen to Bot Check"`.

## Troubleshooting

- **Linux selection is unavailable.** Use the desktop screenshot tool to select just the message area and open the resulting PNG in the app.
- **The Windows capture button is disabled.** Choose an area and enter a question.
- **A Windows shortcut does nothing.** Keep the app open and use the buttons if another program owns a shortcut.
- **Windows cannot capture Discord.** Restore its main window, uncover the selection, and choose the area again. The app rejects blank captures.
- **Automatic sending stops.** Check the new tab first. Sign-in screens, restored drafts, redirects, changes to the website, or a change of focus can interrupt the transfer. Use the copy buttons to finish manually and avoid duplicate messages.
- **ChatGPT desktop is missing on Windows.** Use System browser if Windows cannot identify a supported ChatGPT app.
- **The built-in window fails to open.** Use your system browser or repair the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).

[Screen to Bot Check](https://github.com/JramJAM/Screen-to-Bot-Check) is licensed under [MIT + Commons Clause](LICENSE). Copyright 2026 JramJAM.
