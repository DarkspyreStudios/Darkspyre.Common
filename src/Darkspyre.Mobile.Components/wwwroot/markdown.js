// The colours and font mobile.css gives the page now, which a mermaid diagram is drawn in.
function readMermaidTheme(element) {
    const style = getComputedStyle(element);
    const read = name => style.getPropertyValue(name).trim();
    return { background: read("--panel"), foreground: read("--text"), line: read("--line"), accent: read("--accent"), fontFamily: read("--font-body") };
}

// Each view owns one listener and its block feedback timers. No clipboard is read by this script.
const codeCopyViews = new WeakMap();

function attachCodeCopy(element, receiver) {
    if (!element) return;
    let state = codeCopyViews.get(element);
    if (!state) {
        state = { receiver, blocks: new Map(), disposed: false };
        state.click = async event => {
            const button = event.target.closest("button[data-code-copy]");
            const block = state.blocks.get(button);
            if (!block || state.disposed || !element.contains(button)) return;
            const attempt = ++block.attempt;
            clearTimeout(block.timer);
            button.textContent = "Copy code";
            button.setAttribute("aria-label", "Copy code");
            try {
                // Markdig 1.1.2 writes a delimiter after every code line. LiveMarkdown 2.4.3 joins
                // those same lines with breaks only between them. Remove just the HTML-added final LF,
                // never meaningful trailing blank lines or spaces (including in incomplete streamed blocks).
                const rendered = block.code.textContent;
                const text = rendered.endsWith("\n") ? rendered.slice(0, -1) : rendered;
                const copied = await state.receiver.invokeMethodAsync("CopyCode", text);
                if (state.disposed || !button.isConnected || !element.contains(button) ||
                    block.attempt !== attempt || state.blocks.get(button) !== block) return;
                if (!copied) return;
                button.textContent = "\u2713 Copied";
                button.setAttribute("aria-label", "Copied");
                block.timer = setTimeout(() => {
                    if (state.disposed || !button.isConnected || !element.contains(button) ||
                        block.attempt !== attempt || state.blocks.get(button) !== block) return;
                    button.textContent = "Copy code";
                    button.setAttribute("aria-label", "Copy code");
                }, 2000);
            } catch {
                // A missing/disconnected .NET receiver is unavailable, never a successful copy.
                if (!state.disposed && button.isConnected && block.attempt === attempt) button.disabled = true;
            }
        };
        element.addEventListener("click", state.click);
        codeCopyViews.set(element, state);
    }
    for (const [button, block] of state.blocks) {
        if (!element.contains(button) || !element.contains(block.code)) {
            clearTimeout(block.timer);
            state.blocks.delete(button);
        }
    }
    for (const code of element.querySelectorAll("pre > code")) {
        const pre = code.parentElement;
        if (Array.from(state.blocks.values()).some(block => block.code === code)) continue;
        const button = document.createElement("button");
        button.type = "button";
        button.className = "button code-copy";
        button.dataset.codeCopy = "";
        button.textContent = "Copy code";
        button.setAttribute("aria-label", "Copy code");
        button.setAttribute("aria-live", "polite");
        state.blocks.set(button, { code, timer: undefined, attempt: 0 });
        pre.insertBefore(button, code);
    }
}

function detachCodeCopy(element) {
    const state = codeCopyViews.get(element);
    if (!state) return;
    state.disposed = true;
    element.removeEventListener("click", state.click);
    for (const [button, block] of state.blocks) {
        clearTimeout(block.timer);
        button.remove();
    }
    state.blocks.clear();
    state.receiver = null;
    codeCopyViews.delete(element);
}

// Colours each code block under element that is not coloured yet and whose language-<name> class names a language
// highlight.js knows. A block in an unknown language, or one highlight.js fails on, stays plain text.
function highlightNew(element) {
    if (!element || typeof hljs === "undefined") return;
    for (const block of element.querySelectorAll("pre code")) {
        if (block.dataset.highlighted) continue;
        const language = Array.from(block.classList).find(name => name.startsWith("language-"));
        if (!language || !hljs.getLanguage(language.substring("language-".length))) continue;
        try {
            hljs.highlightElement(block);
        } catch {
            // The block keeps its plain text.
        }
    }
}
