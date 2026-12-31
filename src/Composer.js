// Executed in the top-level WebView only. Each call repeats all destination checks.
(action, data) => {
    if (window !== top || location.href !== "https://chatgpt.com/") return "wrong";
    const visible = element => element.getClientRects().length && getComputedStyle(element).visibility !== "hidden";
    const shown = (root, selector) => Array.from(root.querySelectorAll(selector)).filter(visible);
    if (shown(document, "[data-login-button], [data-testid='login-button'], form[data-logged-out='true']").length)
        return "login";
    if (shown(document, "[data-message-author-role], [data-testid^='conversation-turn-']").length) return "wrong";
    if (shown(document, "[role='dialog'], dialog[open]").length) return "blocked";

    const editors = shown(document, "#prompt-textarea, textarea#mobile-composer-prompt, [data-composer-editor-host] [contenteditable=true]");
    if (editors.length !== 1) return "waiting";
    const editor = editors[0];
    const form = editor.closest("form");
    if (!form || editor.disabled || editor.readOnly) return "waiting";
    const read = () => (editor.value ?? editor.innerText).replace(/\r\n/g, "\n").trim();
    const image = "img[src^='blob:'],img[src^='data:image/'],img[alt*='upload' i],img[alt*='attachment' i],img[alt*='screenshot' i]";
    const attachment = "[data-testid*='attachment'],[data-file-id],[data-composer-attachment],button[aria-label*='remove' i]";
    const previews = shown(form, image);
    const hasPreview = previews.length === 1 && previews[0].complete && previews[0].naturalWidth > 0;
    const text = read();
    if (action === "inspect" || action === "prepare") {
        if (text || shown(form, image + "," + attachment).length || Array.from(form.querySelectorAll("input[type=file]")).some(input => input.files.length)) return "occupied";
        if (action === "inspect") return "ready";

        editor.focus();
        if (!document.execCommand("insertText", false, data.prompt) || read() !== data.prompt)
            return "draft";
        const bytes = Uint8Array.from(atob(data.png), c => c.charCodeAt(0));
        const transfer = new DataTransfer();
        transfer.items.add(new File([bytes], "screenshot.png", {type: "image/png"}));
        const file = form.querySelector("#octane-mobile-composer-photos-input[type=file],input[type=file][accept*='image']:not([capture])");
        if (file && !file.disabled) {
            file.files = transfer.files;
            file.dispatchEvent(new Event("change", {bubbles: true}));
        } else {
            editor.dispatchEvent(new ClipboardEvent("paste", {clipboardData: transfer, bubbles: true, cancelable: true}));
        }
        return "prepared";
    }

    if (text !== data.prompt) return "draft";
    if (shown(document, "[role='alert'],[data-upload-error]").length) return "failed";
    if (!hasPreview || shown(form, "[role='progressbar'],progress,[aria-busy=true],[data-uploading=true]").length)
        return "uploading";
    const send = shown(form, "button[data-testid='send-button'],button[data-composer-submit],button#composer-submit-button");
    if (send.length !== 1 || send[0].disabled || send[0].getAttribute("aria-disabled") === "true" ||
        send[0].getAttribute("data-visually-disabled") === "true" ||
        /stop|voice|cancel/i.test(send[0].getAttribute("aria-label") || "")) return "uploading";
    if (action !== "send") return "ready";
    send[0].click();
    return "clicked";
}
