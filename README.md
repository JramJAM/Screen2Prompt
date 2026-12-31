# Screenshot to Chat

## Overview

Screenshot to Chat lets you ask ChatGPT whether a Discord sender shows signs of automation. You choose a message area once. Each time you send, the app captures that area, opens a fresh ChatGPT window, attaches the image, and submits your prompt.

The default prompt asks about the latest visible sender, evidence on both sides, human explanations, and uncertainty. A screenshot cannot prove who wrote a message. Treat the answer as a second opinion.

## Getting Started

1. Start **Screenshot to Chat.exe**. Choose **Open ChatGPT** and sign in in that window. You can close the chat window afterward. The app uses a separate browser profile.
2. Open the Discord desktop app. With Discord in front, press **Ctrl + Alt + R** and drag a rectangle around the messages. Press **Esc** to cancel. You can also click **Choose area** and switch to Discord within three seconds.
3. Check the sample in Screenshot to Chat. Selecting an area sends nothing. Exclude names, avatars, unrelated conversations, and anything else you do not want to share.
4. Read or change **Your prompt**. Keep Screenshot to Chat running while using the shortcuts.

![Screenshot to Chat in dark mode with sign-in, Discord area selection, the default prompt, and capture controls](docs/screenshots/setup.png)

## How to Use

### Send a screenshot

With Discord in front, check the contents of your rectangle and press **Ctrl + Alt + G**. This sends immediately, without a confirmation. Alternatively, click **Capture and send in 3 seconds** and switch to Discord. The app asks ChatGPT in a new window. Read the answer there. No API key is needed.

The rectangle stays in the same place relative to the Discord window. **Choose the area again after changing zoom, sidebars, layout, display scaling, or window size.** A layout change can put different information inside the same rectangle. Keep it visible on one monitor with no windows covering it.

### Change the question

Edit **Your prompt**. For example, “Do the repeated reminders about the Moon Orchard festival look scheduled? Explain what else could account for them.” Use **Restore default** to return to the original question. Your prompt and area are saved locally when you choose an area, send, or close the app.

### Privacy and manual sending

Only send content you are allowed to share with ChatGPT. The upload can start before the Send button is clicked. The app keeps its preview in memory. **Clear preview** removes it. Using a copy button places that item on the Windows clipboard, where clipboard history or sync may retain it. ChatGPT and the embedded browser can retain their own history and data.

Settings and the separate browser profile are under `%LOCALAPPDATA%\ScreenshotToChat`. Sign out in the chat window when using a shared PC. Closing the main window closes the app’s chat windows.

## System Requirements

- Windows 11 on an x64 PC with the Microsoft Edge WebView2 Runtime.
- Discord, Discord PTB, or Discord Canary installed in the standard per-user location. The Discord website is unsupported.
- Internet access and a ChatGPT account with image uploads available.

## Installation

This is a development build. There is no published release yet. If you have the Windows ZIP, extract the whole **Screenshot to Chat** folder. Keep its **app** and **docs** folders alongside the executable. Open **Screenshot to Chat.exe**. The .NET runtime is included.

## Troubleshooting

- **The send button is disabled.** Choose a message area and enter a prompt.
- **A shortcut does nothing.** Keep the app open and use the buttons if another program owns a shortcut.
- **Discord cannot be captured.** Restore the main desktop window, uncover the selection, and choose the area again. A blank capture is rejected.
- **ChatGPT asks you to sign in or shows a dialog.** Complete that step in the app’s chat window. Check that uploads are available before trying again.
- **An upload or send stops.** Check the chat first to avoid a duplicate. The website may have changed or restored a draft. To finish manually, open an empty chat, click **Copy image**, paste, then click **Copy prompt** and paste. Check both items before sending. If the embedded window cannot sign in, use your normal browser at [ChatGPT](https://chatgpt.com/).
- **The chat window fails to open.** Check your connection and install or repair the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).

Screenshot to Chat is licensed under [MIT + Commons Clause](LICENSE). Copyright 2026 JramJAM.
