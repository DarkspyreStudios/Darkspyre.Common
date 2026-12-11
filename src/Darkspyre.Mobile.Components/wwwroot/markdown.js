// The colours and font mobile.css gives the page now, which a mermaid diagram is drawn in.
function readMermaidTheme(element) {
    const style = getComputedStyle(element);
    const read = name => style.getPropertyValue(name).trim();
    return { background: read("--panel"), foreground: read("--text"), line: read("--line"), accent: read("--accent"), fontFamily: read("--font-body") };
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

// One delegated copy handler per view. Buttons sit beside the pre, so they never enter copied text.
const codeCopyViews = new WeakMap();

function attachCodeCopy(element, receiver) {
    if (!element) return;
    let state = codeCopyViews.get(element);
    if (!state) {
        state = { receiver, timers: new Map(), attempts: new WeakMap(), handler: null };
        state.handler = async event => {
            const button = event.target && event.target.closest ? event.target.closest("button[data-code-copy]") : null;
            if (!button || !element.contains(button)) return;
            const pre = button.parentElement.querySelector(":scope > pre");
            if (!pre) return;
            const code = pre.querySelector(":scope > code");
            const text = (code || pre).textContent;
            const attempt = (state.attempts.get(button) || 0) + 1;
            state.attempts.set(button, attempt);
            clearTimeout(state.timers.get(button));
            state.timers.delete(button);
            button.textContent = "Copy code";
            button.setAttribute("aria-label", "Copy code");
            let copied = false;
            try { copied = await state.receiver.invokeMethodAsync("CopyCode", text); }
            catch { return; }
            if (!copied || codeCopyViews.get(element) !== state || !element.contains(button) || state.attempts.get(button) !== attempt) return;
            button.textContent = "✓ Copied";
            button.setAttribute("aria-label", "Copied");
            const timer = setTimeout(() => {
                state.timers.delete(button);
                if (codeCopyViews.get(element) !== state || !element.contains(button) || state.attempts.get(button) !== attempt) return;
                button.textContent = "Copy code";
                button.setAttribute("aria-label", "Copy code");
            }, 2000);
            state.timers.set(button, timer);
        };
        codeCopyViews.set(element, state);
        element.addEventListener("click", state.handler);
    }
    for (const pre of element.querySelectorAll("pre")) {
        if (!pre.querySelector(":scope > code") && !pre.classList.contains("mermaid")) continue;
        if (pre.parentElement.matches("[data-code-copy-wrapper]")) continue;
        const wrapper = document.createElement("div");
        wrapper.className = "markdown-code-wrapper";
        wrapper.dataset.codeCopyWrapper = "";
        const button = document.createElement("button");
        button.type = "button";
        button.className = "markdown-code-copy";
        button.dataset.codeCopy = "";
        button.setAttribute("aria-label", "Copy code");
        button.textContent = "Copy code";
        pre.before(wrapper);
        wrapper.append(pre, button);
    }
}

function detachCodeCopy(element) {
    const state = element && codeCopyViews.get(element);
    if (!state) return;
    element.removeEventListener("click", state.handler);
    for (const timer of state.timers.values()) clearTimeout(timer);
    state.timers.clear();
    codeCopyViews.delete(element);
}

// Turns taps on links that are not web or mail under element into a call on the DotNetObjectReference callback with
// the link's raw href. Web and mail taps reach the link policy as they do now. One listener: Blazor keeps this
// element across renders and replaces only its children.
function interceptFileLinks(element, callback) {
    element.addEventListener("click", event => {
        const link = event.target && event.target.closest ? event.target.closest("a") : null;
        if (!link) return;
        const href = link.getAttribute("href");
        if (href === null || /^(?:https?:|mailto:)/i.test(href)) return;
        event.preventDefault();
        callback.invokeMethodAsync("FileLinkActivated", href);
    });
}
