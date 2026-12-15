
(() => {
    "use strict";

    const form = document.getElementById("civicIssueForm");
    const imageInput = document.getElementById("issueImages");
    const uploadZone = document.getElementById("uploadZone");
    const status = document.getElementById("civicPhotoAiStatus");

    const title = document.getElementById("Title");
    const description = document.getElementById("Description");
    const category = document.getElementById("CategoryId");

    if (
        !form || !imageInput || !uploadZone || !status ||
        !title || !description || !category
    ) {
        console.warn(
            "CivicSense AI: Required issue form elements missing."
        );
        return;
    }

    const fields = { title, description, category };

    const edited = {
        title: false,
        description: false,
        category: false
    };

    const lastSuggestion = {
        title: "",
        description: "",
        category: ""
    };

    let applying = false;
    let currentRequest = null;
    let sequence = 0;

    for (const [name, element] of Object.entries(fields)) {
        const eventName =
            name === "category" ? "change" : "input";

        element.addEventListener(eventName, () => {
            if (!applying) edited[name] = true;
        });
    }

    function notify(message, isError = false) {
        status.textContent = message;

        status.classList.remove(
            "hidden",
            "bg-emerald-50",
            "text-emerald-900",
            "bg-red-50",
            "text-red-800"
        );

        status.classList.add(
            isError ? "bg-red-50" : "bg-emerald-50",
            isError ? "text-red-800" : "text-emerald-900"
        );
    }

    function sameFile(a, b) {
        return a.name === b.name &&
            a.size === b.size &&
            a.lastModified === b.lastModified;
    }

    function isSelected(file) {
        return Array.from(imageInput.files)
            .some(x => sameFile(x, file));
    }

    // Resizing strips ordinary metadata from
    // the analysis copy. The original file remains
    // unchanged in CivicSense's normal upload form.
    async function compressImage(file) {
        const bitmap = await createImageBitmap(file);

        try {
            const scale = Math.min(
                1,
                768 / Math.max(bitmap.width, bitmap.height)
            );

            const canvas = document.createElement("canvas");

            canvas.width = Math.max(
                1, Math.round(bitmap.width * scale)
            );

            canvas.height = Math.max(
                1, Math.round(bitmap.height * scale)
            );

            const context = canvas.getContext("2d");

            if (!context) {
                throw new Error("Image processing unavailable.");
            }

            context.drawImage(
                bitmap, 0, 0, canvas.width, canvas.height
            );

            const blob = await new Promise((resolve, reject) => {
                canvas.toBlob(
                    value => value
                        ? resolve(value)
                        : reject(new Error("Compression failed.")),
                    "image/jpeg",
                    0.75
                );
            });

            return new File(
                [blob],
                "civicsense-ai-image.jpg",
                { type: "image/jpeg" }
            );
        }
        finally {
            bitmap.close();
        }
    }

    function applyField(name, value) {
        const element = fields[name];

        if (edited[name] || typeof value !== "string") {
            return false;
        }

        if (
            element.value.trim() &&
            element.value !== lastSuggestion[name]
        ) {
            return false;
        }

        if (!value.trim()) return false;

        applying = true;

        try {
            element.value = value;
            lastSuggestion[name] = value;

            element.dispatchEvent(
                new Event("input", { bubbles: true })
            );

            element.dispatchEvent(
                new Event("change", { bubbles: true })
            );
        }
        finally {
            applying = false;
        }

        return true;
    }

    async function analyzePhoto(file) {
        if (
            !file ||
            !["image/jpeg", "image/png", "image/webp"]
                .includes(file.type) ||
            file.size === 0 ||
            file.size > 5 * 1024 * 1024
        ) {
            return;
        }

        currentRequest?.abort();

        const request = new AbortController();
        currentRequest = request;

        const run = ++sequence;

        notify("Analyzing picture with Gemini AI...");

        try {
            const resized = await compressImage(file);

            if (run !== sequence || !isSelected(file)) {
                return;
            }

            const data = new FormData();
            data.append("photo", resized);

            const token = form.querySelector(
                'input[name="__RequestVerificationToken"]'
            );

            if (!token?.value) {
                throw new Error("Reload the page and try again.");
            }

            data.append(
                "__RequestVerificationToken",
                token.value
            );

            const response = await fetch(
                status.dataset.url,
                {
                    method: "POST",
                    credentials: "same-origin",
                    body: data,
                    signal: request.signal
                }
            );

            const result = await response.json()
                .catch(() => ({}));

            if (!response.ok) {
                throw new Error(
                    result.message || "Gemini analysis failed."
                );
            }

            if (run !== sequence || !isSelected(file)) {
                return;
            }

            let updated = 0;

            if (applyField("title", result.title)) {
                updated++;
            }

            if (applyField("description", result.description)) {
                updated++;
            }

            const suggestedId = result.categoryId;

            if (Number.isInteger(suggestedId) &&
                suggestedId > 0) {

                const option = Array.from(category.options)
                    .find(x =>
                        x.value === String(suggestedId) &&
                        !x.disabled
                    );

                if (option &&
                    applyField("category", option.value)) {
                    updated++;
                }
            }

            notify(
                updated > 0
                    ? `Gemini suggested ${updated} field(s). ` +
                    "You can edit them before submitting."
                    : "AI completed analysis. Your existing " +
                    "field values were kept unchanged."
            );
        }
        catch (error) {
            if (request.signal.aborted || run !== sequence) {
                return;
            }

            notify(
                error.message ||
                "Gemini could not analyze this photo.",
                true
            );
        }
    }

    function handleFiles(fileList) {
        const incoming = Array.from(fileList);

        // The existing CivicSense upload handler first
        // validates the files and updates its FileList.
        queueMicrotask(() => {
            const accepted = incoming.find(isSelected);

            if (accepted) {
                void analyzePhoto(accepted);
            }
        });
    }

    imageInput.addEventListener(
        "change",
        event => handleFiles(event.target.files),
        true
    );

    uploadZone.addEventListener("drop", event => {
        if (event.dataTransfer?.files.length) {
            handleFiles(event.dataTransfer.files);
        }
    });

    window.addEventListener("pagehide", () => {
        currentRequest?.abort();
    });
})();
