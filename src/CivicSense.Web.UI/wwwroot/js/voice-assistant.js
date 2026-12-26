/* CIVICSENSE_VOICE_ASSISTANT_JS_V1 */

(() => {
    "use strict";

    const shell = document.getElementById("cc-shell");

    // This feature is only initialized for signed-in users.
    if (!shell) return;

    const role = shell.dataset.role || "";
    const isAdmin = role === "Admin";

    const SpeechRecognition =
        window.SpeechRecognition ||
        window.webkitSpeechRecognition;
const commandButton =
        document.getElementById("cs-voice-commands-toggle");
const feedback = document.getElementById(
        "cs-voice-feedback"
    );

    let feedbackTimer = null;
    let lastTextTarget = null;

    let commandEnabled = false;
    let shouldListen = false;
    let commandRunning = false;
    let commandBlocked = false;
    let commandRecognizer = null;
    let restartTimer = null;

    let dictationRecognizer = null;

    function showMessage(message, isError = false) {
        if (!feedback) return;

        feedback.textContent = message;
        feedback.dataset.visible = "true";
        feedback.dataset.error = String(isError);

        if (feedbackTimer) {
            window.clearTimeout(feedbackTimer);
        }

        feedbackTimer = window.setTimeout(() => {
            feedback.dataset.visible = "false";
        }, 5500);
    }

    function getSpeechLanguage() {
        try {
            return localStorage.getItem("civicsense.language") === "bn"
                ? "bn-BD"
                : "en-US";
        } catch {
            return "en-US";
        }
    }

    function normalize(text) {
        return String(text || "")
            .toLowerCase()
            .replace(/[.,!?;:]/g, " ")
            .replace(/\s+/g, " ")
            .trim();
    }

    function isTextEntry(element) {
        if (element instanceof HTMLTextAreaElement) {
            return !element.disabled && !element.readOnly;
        }

        if (element instanceof HTMLInputElement) {
            const allowedTypes = [
                "text",
                "search",
                "email",
                "url",
                "tel"
            ];

            return allowedTypes.includes(
                (element.type || "text").toLowerCase()
            ) && !element.disabled && !element.readOnly;
        }

        return false;
    }

    // Remember the last text field selected by the user.
    document.addEventListener("focusin", event => {
        if (isTextEntry(event.target)) {
            lastTextTarget = event.target;
        }
    });

    function insertVoiceText(target, spokenText) {
        if (!target || !target.isConnected || !spokenText) {
            return false;
        }

        let start = target.value.length;
        let end = target.value.length;

        try {
            if (target.selectionStart !== null) {
                start = target.selectionStart;
                end = target.selectionEnd;
            }
        } catch {
            // Some input types do not expose text selection.
        }

        const before = target.value.slice(0, start);

        const separator =
            before.length > 0 && !/\s$/.test(before)
                ? " "
                : "";

        const insertedText = separator + spokenText;

        try {
            target.setRangeText(
                insertedText,
                start,
                end,
                "end"
            );
        } catch {
            target.value += " " + spokenText;
        }

        target.dispatchEvent(
            new Event("input", { bubbles: true })
        );

        target.dispatchEvent(
            new Event("change", { bubbles: true })
        );

        target.focus();

        return true;
    }

    // ========================================
            // ========================================
        // PER-FIELD SPEECH TO TEXT
        // Available to all signed-in users
        // ========================================

        const voiceFieldSelector = [
            'input:not([type])',
            'input[type="text"]',
            'input[type="search"]',
            'input[type="email"]',
            'input[type="url"]',
            'input[type="tel"]',
            'textarea'
        ].join(",");

        let inlineRecognition = null;
        let inlineMicButton = null;
        let pendingInlineStart = null;

        function enhanceVoiceField(field) {

            if (!field || field.dataset.csVoiceEnhanced === "true") {
                return;
            }

            if (
                field.disabled ||
                field.readOnly ||
                field.matches(":disabled") ||
                field.closest("[data-no-voice]")
            ) {
                return;
            }

            const parent = field.parentNode;

            if (!parent) return;

            // Do not create another wrapper if already enhanced.
            if (field.closest(".cs-voice-field")) return;

            const wrapper = document.createElement("div");
            wrapper.className = "cs-voice-field";

            // Handle fields placed directly inside a label.
            const labelParent =
                field.parentElement?.tagName === "LABEL"
                    ? field.parentElement
                    : null;

            const wrapElement = labelParent || field;

            wrapElement.parentNode.insertBefore(
                wrapper,
                wrapElement
            );

            wrapper.appendChild(wrapElement);

            field.classList.add("cs-voice-input");
            field.dataset.csVoiceEnhanced = "true";

            // Create microphone button.
            const mic = document.createElement("button");

            mic.type = "button";
            mic.className = "cs-inline-mic";

            mic.setAttribute("aria-pressed", "false");
            mic.setAttribute("aria-label", "Start voice typing");

            const fieldName =
                field.labels?.[0]?.textContent?.trim() ||
                field.getAttribute("placeholder") ||
                field.name ||
                "this field";

            mic.title = "Speak to enter text in " + fieldName;

            mic.innerHTML = `
                <svg viewBox="0 0 24 24"
                     fill="none"
                     stroke="currentColor"
                     stroke-width="2"
                     stroke-linecap="round"
                     stroke-linejoin="round"
                     aria-hidden="true">
                    <rect x="9" y="2" width="6" height="12" rx="3"></rect>
                    <path d="M5 10a7 7 0 0 0 14 0"></path>
                    <path d="M12 17v5"></path>
                    <path d="M8 22h8"></path>
                </svg>
            `;

            wrapper.appendChild(mic);
        }

        // Add microphone buttons to all existing fields.
        function enhanceVoiceFields(root = document) {

            if (
                root instanceof Element &&
                root.matches(voiceFieldSelector)
            ) {
                enhanceVoiceField(root);
            }

            if (root.querySelectorAll) {
                root.querySelectorAll(
                    voiceFieldSelector
                ).forEach(enhanceVoiceField);
            }
        }

        // Initial page.
        enhanceVoiceFields();

        // Support forms loaded using AJAX navigation.
        const voiceFieldObserver = new MutationObserver(
            mutations => {

                mutations.forEach(mutation => {

                    mutation.addedNodes.forEach(node => {

                        if (node instanceof Element) {
                            enhanceVoiceFields(node);
                        }

                    });

                });

            }
        );

        voiceFieldObserver.observe(
            document.getElementById("main-content") || document.body,
            {
                childList: true,
                subtree: true
            }
        );

        // ========================================
                // ========================================
        // AUTOMATIC MICROPHONE SWITCHING
        // Only one field listens at a time
        // ========================================

        function resetInlineMicrophone(mic) {

            if (!mic) return;

            mic.classList.remove("cs-mic-listening");

            mic.setAttribute("aria-pressed", "false");

            mic.setAttribute(
                "aria-label",
                "Start voice typing"
            );

            mic.title = "Click to start voice typing";
        }

        function startInlineDictation(mic, target) {

            if (!mic || !target || !target.isConnected) {
                return;
            }

            if (!SpeechRecognition) {
                showMessage(
                    "Speech recognition is not supported in this browser.",
                    true
                );
                return;
            }

            const recognition = new SpeechRecognition();

            inlineRecognition = recognition;
            inlineMicButton = mic;

            recognition.lang = getSpeechLanguage();
            recognition.continuous = true;
            recognition.interimResults = false;
            recognition.maxAlternatives = 1;

            mic.classList.add("cs-mic-listening");

            mic.setAttribute("aria-pressed", "true");

            mic.setAttribute(
                "aria-label",
                "Stop voice typing"
            );

            mic.title = "Listening... click to stop";

            target.focus();

            recognition.onstart = () => {

                showMessage(
                    "Listening for " +
                    (
                        target.labels?.[0]?.textContent?.trim() ||
                        target.placeholder ||
                        "text"
                    ) +
                    ". Speak now."
                );

            };

            recognition.onresult = event => {

                for (
                    let i = event.resultIndex;
                    i < event.results.length;
                    i++
                ) {

                    const result = event.results[i];

                    if (!result.isFinal) continue;

                    const spokenText =
                        result[0].transcript.trim();

                    if (!spokenText) continue;

                    // Insert text only into the selected field.
                    insertVoiceText(target, spokenText);

                    showMessage(
                        "Text added to the selected field."
                    );

                }

            };

            recognition.onerror = event => {

                if (event.error === "no-speech") {

                    showMessage(
                        "No speech detected. Please speak again.",
                        true
                    );

                }
                else if (
                    event.error === "not-allowed" ||
                    event.error === "service-not-allowed"
                ) {

                    showMessage(
                        "Microphone permission denied.",
                        true
                    );

                }
                else if (event.error !== "aborted") {

                    showMessage(
                        "Speech recognition error: " + event.error,
                        true
                    );

                }

            };

            recognition.onend = () => {

                // Ignore an old recognition session.
                if (inlineRecognition !== recognition) {
                    return;
                }

                inlineRecognition = null;

                resetInlineMicrophone(inlineMicButton);

                inlineMicButton = null;

                // Start the newly selected field automatically.
                const next = pendingInlineStart;

                pendingInlineStart = null;

                if (next) {

                    window.setTimeout(() => {

                        if (
                            next.mic.isConnected &&
                            next.target.isConnected
                        ) {

                            startInlineDictation(
                                next.mic,
                                next.target
                            );

                        }

                    }, 150);

                }

            };

            try {

                recognition.start();

            } catch (error) {

                if (inlineRecognition === recognition) {

                    inlineRecognition = null;

                    resetInlineMicrophone(mic);

                    inlineMicButton = null;

                }

                showMessage(
                    "Could not start microphone. Please try again.",
                    true
                );

            }

        }

        // ========================================
        // MICROPHONE CLICK EVENT
        // ========================================

        document.addEventListener("click", event => {

            const mic = event.target instanceof Element
                ? event.target.closest(".cs-inline-mic")
                : null;

            if (!mic) return;

            event.preventDefault();
            event.stopPropagation();

            const wrapper = mic.closest(".cs-voice-field");

            const target = wrapper?.querySelector(
                ".cs-voice-input"
            ) || wrapper?.querySelector(
                "input, textarea"
            );

            if (!target || !target.isConnected) {
                showMessage(
                    "The selected text field is unavailable.",
                    true
                );
                return;
            }

            // Prevent simultaneous dictation and Admin commands.
            if (isAdmin && commandEnabled) {

                if (!inlineRecognition) {

                    showMessage(
                        "Turn OFF Admin voice commands before using field dictation."
                    );

                    return;
                }

            }

            // Clicking the currently active microphone stops it.
            if (
                inlineRecognition &&
                inlineMicButton === mic
            ) {

                pendingInlineStart = null;

                inlineRecognition.stop();

                showMessage("Voice typing stopped.");

                return;

            }

            // Another microphone is already active.
            // Stop the previous one, then start the new one.
            if (inlineRecognition) {

                pendingInlineStart = {
                    mic: mic,
                    target: target
                };

                showMessage(
                    "Switching to the selected text field..."
                );

                try {

                    inlineRecognition.stop();

                } catch (error) {

                    console.error(
                        "Could not stop previous microphone:",
                        error
                    );

                    inlineRecognition.abort();

                }

                return;

            }

            // No microphone is active.
            startInlineDictation(mic, target);

        });

        // VOICE RESPONSE - ADMIN
    // ========================================

    function speak(message) {
        if (!window.speechSynthesis) return;

        window.speechSynthesis.cancel();

        const utterance =
            new SpeechSynthesisUtterance(message);

        utterance.lang = getSpeechLanguage();
        utterance.rate = 1;

        window.speechSynthesis.speak(utterance);
    }

    // ========================================
    // ADMIN COMMAND BUTTON UI
    // ========================================

    function renderCommandButton(enabled) {
        if (!commandButton) return;

        commandEnabled = Boolean(enabled);

        commandButton.dataset.enabled = String(commandEnabled);

        commandButton.setAttribute(
            "aria-pressed",
            String(commandEnabled)
        );

        const buttonTitle = commandEnabled
            ? "Disable Admin voice commands"
            : "Enable Admin voice commands";

        commandButton.setAttribute("aria-label", buttonTitle);
        commandButton.title = buttonTitle;
    }

    // ========================================
    // NAVIGATION COMMAND - CORRECTED V3

function normalizeCommandText(value) {
    return String(value || "")
        .normalize("NFKC")
        .toLowerCase()
        .replace(/&/g, " and ")
        .replace(/[^\p{L}\p{N}\s]/gu, " ")
        .replace(/\s+/g, " ")
        .trim();
}

function cleanNavigationTarget(raw) {

    let target = normalizeCommandText(raw);

    target = target.replace(
        /\b(?:please|could you|can you|would you|for me|right now)\b/g,
        " "
    );

    const prefixes = [
        "i want to",
        "i need you to",
        "take me to",
        "bring me to",
        "go to",
        "navigate to",
        "open",
        "show me",
        "show",
        "visit",
        "switch to",
        "load",
        "display"
    ];

    for (let i = 0; i < 4; i++) {

        let changed = false;

        for (const prefix of prefixes) {

            if (target.startsWith(prefix + " ")) {
                target = target.substring(prefix.length).trim();
                changed = true;
                break;
            }
        }

        if (!changed) break;
    }

    target = target.replace(/^(?:the|a|an)\s+/, "");

    target = target.replace(
        /\s+(?:page|screen|section|menu|option|tab|dropdown)$/,
        ""
    );

    return normalizeCommandText(target);
}

// Aliases for existing CivicSense Admin pages.
const voiceRouteAliases = {

    "dashboard": [
        "home",
        "admin home",
        "admin dashboard",
        "main dashboard"
    ],

    "submission approval": [
        "submission approvals",
        "approval queue",
        "pending submissions",
        "issue approval"
    ],

    "normal review queue": [
        "review queue",
        "issue review queue",
        "normal review"
    ],

    "manage categories": [
        "category management",
        "manage category",
        "categories management"
    ],

    "delegated operations": [
        "delegated work",
        "delegated operation"
    ],

    "provider directory": [
        "providers",
        "provider list",
        "service providers"
    ],

    "provider applications": [
        "provider application",
        "applications"
    ],

    "application decisions": [
        "provider application decisions",
        "application decision"
    ],

    "private issue review": [
        "private issues",
        "private service review"
    ],

    "provider offboarding": [
        "offboarding"
    ],

    "manage users": [
        "users",
        "user management",
        "manage user"
    ],

    "manage roles": [
        "roles",
        "role management"
    ],

    "permission groups": [
        "manage permission groups",
        "permissions"
    ],

    "payment monitoring": [
        "payments",
        "payment management"
    ],

    "verification queue": [
        "payment verification",
        "verification"
    ],

    "community feed": [
        "community",
        "community page",
        "feed",
        "community posts"
    ],

    "browse categories": [
        "browse category",
        "browse all categories"
    ],

    "feedback and ratings": [
        "feedback",
        "ratings",
        "feedback ratings"
    ],

    "notifications": [
        "notification",
        "my notifications",
        "notification page"
    ],

    "privacy and safety": [
        "privacy",
        "safety",
        "privacy safety"
    ],

    "public landing page": [
        "landing page",
        "public home page",
        "website home"
    ]
};

const voiceAliasLookup = new Map();

for (const [destination, aliases] of Object.entries(voiceRouteAliases)) {

    voiceAliasLookup.set(destination, destination);

    aliases.forEach(alias => {
        voiceAliasLookup.set(
            normalizeCommandText(alias),
            destination
        );
    });
}

// ============================================
// SAFE SIDEBAR NAVIGATION
// ============================================

function navigateByVoice(rawTarget, quiet = false) {

    const target = cleanNavigationTarget(rawTarget);

    const canonical =
        voiceAliasLookup.get(target) || target;

    const nav = document.getElementById("cc-nav");

    if (!nav) return false;

    // IMPORTANT:
    // Only use actual CivicSense sidebar navigation.
    // Never search topbar notification icons or profile menus.

    const links = Array.from(
        nav.querySelectorAll("a.cc-nav-link[href]")
    );

    const entries = links.map(link => {

        const translatedLabel = link.querySelector(
            "[data-cc-i18n]"
        )?.getAttribute("data-cc-i18n");

        const label =
            translatedLabel ||
            link.getAttribute("title") ||
            link.innerText ||
            "";

        return {
            element: link,
            label: normalizeCommandText(label)
        };

    }).filter(item => item.label.length > 0);

    // Exact matching prevents accidental navigation.
    const match = entries.find(
        item => item.label === canonical
    );

    if (!match) {

        if (!quiet) {
            showMessage(
                "I heard '" + rawTarget +
                "', but that page was not found in your available sidebar.",
                true
            );

            speak("That page was not found.");
        }

        return false;
    }

    const link = match.element;

    // Expand sidebar group if needed.
    const group = link.closest("details");

    if (group) {
        group.open = true;
    }

    showMessage("Opening " + match.label + ".");
    speak("Opening " + match.label + ".");

    // Let existing CivicSense AJAX navigation handle the click.
    link.click();

    return true;
}

// ============================================
// SCROLL AND OTHER COMMANDS
// ============================================

function processCommand(rawCommand, quiet = false) {

    const original = String(rawCommand || "").trim();

    const command = normalizeCommandText(original)
        .replace(
            /\b(?:please|could you|can you|would you|for me|the)\b/g,
            " "
        )
        .replace(/\s+/g, " ")
        .trim();

    if (!command) return false;

    if (!quiet) {
        showMessage("I heard: " + original);
    }

    // Scroll down
    if (/^(?:scroll|move|go)\s+down(?:\s+(?:a bit|a little|slowly|slightly))?$/.test(command)
        || command === "page down") {

        window.scrollBy({
            top: 550,
            behavior: "smooth"
        });

        speak("Scrolling down.");
        return true;
    }

    // Scroll up
    if (/^(?:scroll|move|go)\s+up(?:\s+(?:a bit|a little|slowly|slightly))?$/.test(command)
        || command === "page up") {

        window.scrollBy({
            top: -550,
            behavior: "smooth"
        });

        speak("Scrolling up.");
        return true;
    }

    // Go to top
    if ([
        "go to top",
        "scroll to top",
        "go top",
        "top of page"
    ].includes(command)) {

        window.scrollTo({
            top: 0,
            behavior: "smooth"
        });

        speak("Going to the top.");
        return true;
    }

    // Go to bottom
    if ([
        "go to bottom",
        "scroll to bottom",
        "go bottom",
        "bottom of page"
    ].includes(command)) {

        window.scrollTo({
            top: document.documentElement.scrollHeight,
            behavior: "smooth"
        });

        speak("Going to the bottom.");
        return true;
    }

    // Go back
    if (
        command === "go back" ||
        command === "previous page"
    ) {

        speak("Going back.");
        window.history.back();

        return true;
    }

    // Type command
    if (/^(?:type|write)\s+/i.test(original)) {

        const spokenText = original.replace(
            /^(?:type|write)\s+/i,
            ""
        ).trim();

        const target =
            isTextEntry(document.activeElement)
                ? document.activeElement
                : lastTextTarget;

        if (!target || !target.isConnected) {

            if (!quiet) {
                showMessage(
                    "Please select a text field first.",
                    true
                );
            }

            return false;
        }

        insertVoiceText(target, spokenText);
        speak("Text added.");

        return true;
    }

    // Navigation command
    if (navigateByVoice(original, quiet)) {
        return true;
    }

    if (!quiet) {

        showMessage(
            "I heard '" + original +
            "', but I did not understand the command.",
            true
        );

        speak("Sorry, I did not understand that command.");
    }

    return false;
}

// ADMIN CONTINUOUS VOICE LISTENER
    // ========================================

    function startCommandRecognition() {
        if (!shouldListen || commandBlocked ||
            !commandRecognizer || commandRunning) {
            return;
        }

        try {
            commandRecognizer.start();
        } catch {
            // Prevent duplicate start calls.
        }
    }

    function startCommandListening() {
        if (!SpeechRecognition) {
            showMessage(
                "This browser does not support continuous voice commands. Use Chrome or Edge.",
                true
            );

            return false;
        }

        if (!isAdmin) return false;

        shouldListen = true;
        commandBlocked = false;

        if (!commandRecognizer) {
            commandRecognizer = new SpeechRecognition();

            commandRecognizer.lang = getSpeechLanguage();
            commandRecognizer.continuous = true;
            commandRecognizer.interimResults = false;
            commandRecognizer.maxAlternatives = 5;

            commandRecognizer.onstart = () => {
                commandRunning = true;

                showMessage(
                    "Voice commands are ON. Listening for Admin commands."
                );
            };

            commandRecognizer.onresult = event => {

                for (
                    let i = event.resultIndex;
                    i < event.results.length;
                    i++
                ) {

                    const result = event.results[i];

                    if (!result.isFinal) continue;

                    // Chrome may provide multiple interpretations.
                    const alternatives = [];

                    for (let j = 0; j < result.length; j++) {
                        alternatives.push(
                            result[j].transcript.trim()
                        );
                    }

                    let handled = false;

                    for (const candidate of alternatives) {

                        if (processCommand(candidate, true)) {
                            handled = true;
                            break;
                        }
                    }

                    // Show the first recognized interpretation if none matched.
                    if (!handled && alternatives.length > 0) {
                        processCommand(alternatives[0], false);
                    }
                }
            };

            commandRecognizer.onerror = event => {
                if (
                    event.error === "not-allowed" ||
                    event.error === "service-not-allowed" ||
                    event.error === "audio-capture" ||
                    event.error === "network"
                ) {
                    commandBlocked = true;

                    showMessage(
                        "Voice recognition stopped: " + event.error +
                        ". Check microphone permission and connection.",
                        true
                    );
                }
            };

            commandRecognizer.onend = () => {
                commandRunning = false;

                if (shouldListen && !commandBlocked) {
                    if (restartTimer) {
                        window.clearTimeout(restartTimer);
                    }

                    restartTimer = window.setTimeout(() => {
                        startCommandRecognition();
                    }, 900);
                }
            };
        }

        startCommandRecognition();

        return true;
    }

    function stopCommandListening() {
        shouldListen = false;
        commandRunning = false;
        commandBlocked = false;

        if (restartTimer) {
            window.clearTimeout(restartTimer);
            restartTimer = null;
        }

        if (commandRecognizer) {
            try {
                commandRecognizer.stop();
            } catch { }
        }

        showMessage("Admin voice commands are OFF.");
    }

    // ========================================
    // SAVE ADMIN SETTING IN SQL SERVER
    // ========================================

    async function saveCommandPreference(enabled) {
        const token = document.querySelector(
            "#csVoiceAntiForgery input[name='__RequestVerificationToken']"
        )?.value;

        if (!token) {
            throw new Error("Security token was not found.");
        }

        const body = new URLSearchParams();

        body.set("enabled", String(enabled));
        body.set("__RequestVerificationToken", token);

        const response = await fetch(
            "/VoiceAssistant/SetEnabled",
            {
                method: "POST",
                credentials: "same-origin",
                headers: {
                    "Content-Type":
                        "application/x-www-form-urlencoded;charset=UTF-8"
                },
                body
            }
        );

        if (!response.ok) {
            throw new Error(
                "Could not save the Admin voice preference."
            );
        }

        return await response.json();
    }

    async function loadCommandPreference() {
        if (!isAdmin || !commandButton) return;

        try {
            const response = await fetch(
                "/VoiceAssistant/Status",
                {
                    method: "GET",
                    credentials: "same-origin",
                    cache: "no-store"
                }
            );

            if (!response.ok) {
                throw new Error("Could not load voice settings.");
            }

            const data = await response.json();

            renderCommandButton(Boolean(data.enabled));

            // Resume listening when the saved preference is ON.
            if (data.enabled) {
                if (SpeechRecognition) {
                    startCommandListening();
                } else {
                    showMessage(
                        "Voice commands are enabled in your account, but this browser does not support speech recognition.",
                        true
                    );
                }
            }
        } catch (error) {
            showMessage(
                "Could not load Admin voice settings.",
                true
            );
        }
    }

    if (isAdmin && commandButton) {
        commandButton.addEventListener("click", async () => {
            const next = !commandEnabled;

            if (next && !SpeechRecognition) {
                showMessage(
                    "Use Chrome or Edge for voice commands.",
                    true
                );
                return;
            }

            commandButton.disabled = true;

            try {
                await saveCommandPreference(next);

                renderCommandButton(next);

                if (next) {
                    startCommandListening();

                    showMessage(
                        "Voice commands enabled. You can now speak Admin commands."
                    );
                } else {
                    stopCommandListening();
                }
            } catch (error) {
                showMessage(error.message, true);
            } finally {
                commandButton.disabled = false;
            }
        });

        loadCommandPreference();
    }

    // Clear an old field reference after AJAX navigation.
    document.addEventListener(
        "civicsense:navigated",
        () => {
            if (
                lastTextTarget &&
                !document.contains(lastTextTarget)
            ) {
                lastTextTarget = null;
            }
        }
    );

})();