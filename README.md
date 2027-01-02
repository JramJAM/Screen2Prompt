# JAM Screen2Prompt

## Overview

Select any visible part of your screen and ask ChatGPT your own question about it. Type your instructions in **Your prompt**, then drag a rectangle around just the part you want to share. JAM Screen2Prompt remembers your prompt on this computer so you can use it again with the next selection.

| Select | Try this prompt |
| --- | --- |
| An error dialog | “Explain this error in plain English. What should I check first?” |
| A sales chart | “Which month changed the most? Include the numbers you can read and flag any estimates.” |
| A menu in another language | “Translate each dish into English. Keep the original names and prices beside the translations.” |
| A table in a PDF | “Turn these rows into CSV. Keep the column headings and leave unreadable cells blank.” |
| A few Discord messages | “What patterns might suggest a bot wrote these messages? Give possible human explanations too.” |

The built-in prompt asks ChatGPT to describe what it sees, explain important details, treat text in the image as content and say when something is unclear. Use it for a first look at any of these examples. A screenshot alone cannot establish who wrote a message.

On Windows, supported browsers can send your selection and prompt automatically. The Windows ChatGPT desktop option and Linux let you review, paste and send them yourself.

[Download JAM Screen2Prompt for Windows or Linux](https://github.com/JramJAM/Screen2Prompt/releases/latest) · [Installation instructions](#installation)

## Getting Started

### Windows

1. Open **JAM Screen2Prompt.exe**. Leave **Open ChatGPT in** set to **System browser (default)** to use your usual browser session. Click **Open ChatGPT** to check your sign-in. No API key is needed.
2. Hide anything private. Edit **Your prompt** and click **Select area and send**. The app hides for three seconds so you can switch windows.
3. When the screen dims, drag around what you want to share. **Release the mouse button to send.** Press **Esc** before releasing to cancel.
4. In Brave, Firefox, Chrome or Edge, keep the new ChatGPT tab in front while the app attaches the image and sends your prompt. After a successful handoff, JAM Screen2Prompt stays minimized on the taskbar. With other browsers, [finish manually](#finish-manually).

![JAM Screen2Prompt on Windows with the editable prompt and Select area and send button](docs/screenshots/setup.png)

### Linux

1. Run **JAM Screen2Prompt**. Hide private information before selecting an area.
2. Click **Select area**. The app hides for three seconds before selection begins. On Wayland, **Desktop picker…** may appear instead. Read its notice, click **Continue**, then use the three seconds to switch windows. In **Crop screenshot**, drag around the part you want and click **Use crop**. You can also use **Open PNG…** to load a cropped screenshot.
3. Review the preview and edit the question. Click **Open ChatGPT** and check that you have a new, empty chat in your normal browser.
4. Use **Copy image** and paste into ChatGPT. Use **Copy prompt** and paste again. Check both items, then send. Keep the app open until you have pasted both.

![JAM Screen2Prompt on Linux in dark mode with the prompt editor, character count and Select area button](docs/screenshots/linux-setup.png)

## How to Use

### Work with the preview and prompt

The prompt editor now fills the window until a preview is available. On Windows and Linux, **Screen selection** appears beside **Your prompt** in a wide window and above it in a narrow one. A character counter shows how much of the 4,000-character limit you’ve used. **Clear preview** removes the image and keeps your prompt.

For a closer look, enlarge the window. Resizing the preview leaves the captured image unchanged. On Windows, automatic sending still starts when you release the mouse. To review the picture before sending, use the manual desktop option when available.

### Write, save or reset your prompt

Replace the text in **Your prompt** with any question or instructions up to 4,000 characters. You can specify an output format, such as “List the steps in order” or “Give me a two-column table.”

- **Windows** saves your prompt when you start a selection with the button or **Ctrl + Alt + G**, before the three-second delay. It stays saved even if you cancel the selection or the browser stops. Closing the app normally also saves your edits.
- **Linux** saves each valid edit as you type. Look for **Prompt saved on this computer.** A blank prompt or one over the limit leaves your last saved prompt in place.

The next time you open the app on that computer, your saved prompt is already in the box. **Restore default** replaces it with the original screenshot description prompt. Copy your custom wording somewhere safe first if you want to keep it. On Windows, close the app normally or start a selection to save the reset.

Saving a prompt is local. When you send a request, you share the prompt and selected image with ChatGPT.

### Choose where ChatGPT opens on Windows

The app remembers your choice. You can change it from **Open ChatGPT in** at any time between captures.

| Destination | What happens |
| --- | --- |
| **System browser (default)** | Windows opens a fresh ChatGPT tab in your default browser. In Brave, Firefox, Chrome and Edge, the app checks that the chat is empty, enters your prompt, pastes the screenshot and clicks Send once when the attachment is ready. |
| **Built-in browser** | Opens a separate browser window with its own ChatGPT sign-in. The app checks the new chat, attaches the image, and submits the prompt without using the Windows clipboard. The built-in browser only starts when you use this choice. |
| **ChatGPT desktop (manual)** | Appears when Windows can identify a supported ChatGPT installation. The app opens ChatGPT. Start a new chat yourself, then use **Copy image** and **Copy prompt**. No automatic paste or send is attempted. |

Sign in to ChatGPT in your default browser before capturing. A new tab opens even if ChatGPT is already open so your existing conversation stays untouched. Leave the new tab in front without typing, switching tabs or using the clipboard until the transfer finishes. You can keep using your usual browser sign-in.

### Capture a screen area on Windows

Each time you select an area, Windows captures the visible pixels inside the rectangle once, as soon as you finish dragging. Hide private information and notifications first. There is no preview or second countdown before automatic sending.

- **Ctrl + Alt + G** starts the same three-second delay and selection while the app is running. The former selection-only shortcut **Ctrl + Alt + R** is retired.
- **Esc** cancels selection without opening a chat or sending anything. Previous rectangles are never reused.
- For the manual desktop destination, **Select area and open ChatGPT** opens the desktop app after the drag. Use the copy buttons to finish.

### Capture a screen area on Linux

Linux asks you to select a fresh area each time. Review and paste the result yourself. Use a PNG of up to 15 MB and 40 megapixels.

- **Wayland** — **Desktop picker…** asks your desktop for a screenshot. **Hide private information first. Some desktops can capture and save the entire screen.** The app requires you to crop the result before you can copy it. The original file may remain in your desktop’s screenshot folder even if you cancel or clear the preview. If you prefer, use your desktop’s own area tool and **Open PNG…**.
- **Direct selection** — On X11, or on a compatible Wayland desktop with **slurp** and **grim** installed, click **Select area** and drag. Press **Esc** to cancel. If these tools are installed but incompatible, choose **Desktop picker…** yourself.

![Wayland window with Desktop picker, Open PNG and Copy prompt](docs/screenshots/wayland-setup.png)

For a shortcut, add the full path of the Linux launcher in your desktop’s custom keyboard shortcuts, followed by `--capture`. Put the path in quotes if it contains spaces. The shortcut starts direct selection when available. Otherwise on Wayland it opens the desktop picker notice. It never sends anything.

### Change the app appearance

The top-right icon shows the current appearance. The sun means light and the moon means dark. Click it to switch. JAM Screen2Prompt remembers your choice on this computer.

**System Default** follows your desktop’s appearance until you choose a mode. To restore it, right-click or Shift-click the icon, or focus it with Tab and press **Shift + Space**. Contrast themes take priority.

### Finish manually

Check whether anything has already been sent or entered. In an empty chat, select **Copy image**, paste with **Ctrl + V**, then select **Copy prompt** and paste again. Review the picture and question before sending. If one item is already present, copy only the missing item. **Clear preview** removes the picture from JAM Screen2Prompt.

### Privacy

Only share content you are allowed to send. Uploading can start before Send is clicked. On Windows, the automatic system browser link contains a random tab identifier. It carries no prompt or image. The app uses Windows accessibility controls to check the browser and composer. It does not read sign-in credentials.

On Windows, automatic paste in your system browser replaces the clipboard with the prompt and then the image. The app asks Windows to exclude both from history and cloud sync, then tries to clear its last item if unchanged. Manual copying can leave content in clipboard history. The app keeps its preview in memory. ChatGPT, your browser, or clipboard managers may retain their own data.

Linux settings are in `~/.config/JAMScreen2Prompt` or your chosen XDG configuration directory. Windows settings are under `%LOCALAPPDATA%\JAMScreen2Prompt`. Upgrades reuse an existing profile in `ScreenToPrompt`, `ScreenToBotCheck` or `ScreenshotToChat`, in that order, if the new folder does not exist. Keep your old profile folder in place to retain saved prompts, appearance, destination and built-in browser sign-in. The optional built-in browser keeps a separate profile there. Closing the main window closes built-in chats. External browser and desktop windows stay open.

## System Requirements

### Windows

- Windows 11 x64.
- Internet access and a ChatGPT account with image uploads available.
- A default browser. Automatic paste and send require a standard installation of Brave, Firefox, Chrome or Edge under Program Files or Program Files (x86) and recognizable English controls. Other browsers use manual paste.
- Microsoft Edge WebView2 Runtime only for the built-in browser.

### Linux

- An x64 Linux desktop with GTK 3 and a default browser registered for web links. The app runs on native X11 or Wayland and does not require XWayland.
- For **Desktop picker…**, a working desktop screenshot portal with interactive support and Python 3 with PyGObject (`python3-gi` on Ubuntu). Direct Wayland selection uses **slurp** and **grim** on desktops that support them. **Open PNG…** works without either capture method.
- Internet access and a ChatGPT account that can upload images.

## Installation

Open the [latest release](https://github.com/JramJAM/Screen2Prompt/releases/latest). Under **Assets**, choose the **JAM Screen2Prompt Windows ZIP** or **JAM Screen2Prompt Linux tar.gz** for your computer. Skip the source code archives. Both app packages include their own .NET runtime. Keep **app** and **docs** beside the launcher. If you are upgrading, point your existing shortcuts at the new launcher.

- **Windows** — Extract the entire Windows ZIP. Open **JAM Screen2Prompt.exe**.
- **Linux** — Extract the Linux **.tar.gz** archive into a writable folder on your computer. Open the extracted **JAM Screen2Prompt** folder and run **JAM Screen2Prompt**. If your file manager opens it as text, open a terminal in that folder and run `./"JAM Screen2Prompt"`.

## Troubleshooting

- **Linux selection is unavailable.** Check that your desktop allows screenshots. If the picker is unavailable or you decline permission, use your desktop screenshot tool to select the area you want and open the resulting PNG in the app. The app will not try another capture automatically.
- **The Windows capture button is disabled.** Enter a question and wait for any current transfer to finish. If the display layout or scaling changes, select the area again. Nothing is sent when these checks fail.
- **A Windows shortcut does nothing.** Keep the app open and use the buttons if another program owns a shortcut.
- **The picture shows the wrong content.** Keep the content visible until you release the mouse button. Some protected video or secure windows may appear blank.
- **Automatic sending stops.** Check the new tab first. Sign-in screens, restored drafts, redirects, changes to the website or a change of focus can interrupt the transfer. If the message already went through, stop there. Otherwise use **Copy image** or **Copy prompt** only for what is missing. The app never retries Send.
- **ChatGPT desktop is missing on Windows.** Use System browser if Windows cannot identify a supported ChatGPT app.
- **The built-in window fails to open.** Use your system browser or repair the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).

[JAM Screen2Prompt](https://github.com/JramJAM/Screen2Prompt) is licensed under [MIT + Commons Clause](LICENSE). Copyright 2026 JramJAM.
