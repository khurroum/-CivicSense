
(() => {
    "use strict";

    const ready = callback => {
        if (document.readyState === "loading") {
            document.addEventListener(
                "DOMContentLoaded",
                callback,
                { once: true }
            );
        } else {
            callback();
        }
    };

    function create(tag, classes = "", text) {
        const node = document.createElement(tag);
        node.className = classes;

        if (text !== undefined) {
            node.textContent = text;
        }

        return node;
    }

    function formatDate(value) {
        if (!value) return "";

        const date = new Date(value);

        return Number.isNaN(date.getTime())
            ? ""
            : date.toLocaleString();
    }

    // ======================================
    // SHARED ISSUE IMAGE VIEWER
    // ======================================

    function photoViewer() {
        let dialog = document.getElementById(
            "civicSharedPhotoDialog"
        );

        if (dialog) return dialog;

        dialog = create(
            "dialog",
            "m-auto w-[96vw] max-w-6xl rounded-2xl " +
            "border-0 bg-slate-950 p-4 text-white " +
            "shadow-2xl backdrop:bg-black/85"
        );

        dialog.id = "civicSharedPhotoDialog";

        const header = create(
            "div",
            "mb-3 flex items-center justify-between gap-3"
        );

        const heading = create(
            "p",
            "text-sm font-bold",
            "Issue Evidence"
        );

        const close = create(
            "button",
            "rounded-xl bg-white/15 px-4 py-2 " +
            "text-sm font-bold",
            "Close ✕"
        );

        close.type = "button";

        const image = create(
            "img",
            "mx-auto max-h-[80vh] max-w-full object-contain"
        );

        image.alt = "Full-size issue photograph";

        header.append(heading, close);
        dialog.append(header, image);

        document.body.append(dialog);

        close.addEventListener("click", () => {
            dialog.close();
        });

        dialog.addEventListener("close", () => {
            image.removeAttribute("src");
        });

        dialog.openPhoto = (url, caption) => {
            image.src = url;
            heading.textContent = caption || "Issue Evidence";
            dialog.showModal();
        };

        return dialog;
    }

    // ======================================
    // MY ISSUES — EVIDENCE PHOTOS
    // ======================================

    async function enhanceIssueCards() {
        const list = document.getElementById(
            "miReportList"
        );

        if (!list) return;

        const cards = Array.from(
            list.querySelectorAll("[data-report-card]")
        );

        if (cards.length === 0) return;

        try {
            const response = await fetch(
                "/MyIssuePhotos/Index",
                {
                    credentials: "same-origin",
                    cache: "no-store",
                    headers: {
                        Accept: "application/json"
                    }
                }
            );

            if (!response.ok) return;

            const groups = await response.json();

            const photosByIssue = new Map(
                groups.map(item => [
                    String(item.issueId),
                    item.photoIds || []
                ])
            );

            for (const card of cards) {
                if (card.querySelector(
                    ".civic-my-issue-gallery"
                )) continue;

                const link = card.querySelector(
                    'a[href*="/Issue/Details/"]'
                );

                if (!link) continue;

                const match = link.getAttribute("href")
                    ?.match(/\/Issue\/Details\/(\d+)/i);

                if (!match) continue;

                const issueId = match[1];
                const photoIds = photosByIssue.get(issueId);

                if (!photoIds?.length) continue;

                const gallery = create(
                    "div",
                    "civic-my-issue-gallery mx-4 mb-4 " +
                    "overflow-hidden rounded-xl bg-slate-100"
                );

                const grid = create(
                    "div",
                    photoIds.length === 1
                        ? "grid grid-cols-1"
                        : "grid grid-cols-2 gap-1"
                );

                photoIds.forEach((id, index) => {
                    const url =
                        "/Issue/Evidence/" +
                        encodeURIComponent(id);

                    const button = create(
                        "button",
                        "relative flex min-h-32 items-center " +
                        "justify-center overflow-hidden bg-slate-100"
                    );

                    button.type = "button";

                    const image = create(
                        "img",
                        photoIds.length === 1
                            ? "block max-h-[420px] w-full object-contain"
                            : "block h-44 w-full object-cover sm:h-56"
                    );

                    image.src = url;
                    image.alt = "Evidence " + (index + 1);
                    image.loading = "lazy";
                    image.decoding = "async";

                    image.addEventListener("error", () => {
                        button.remove();
                    });

                    button.append(image);

                    button.addEventListener("click", () => {
                        photoViewer().openPhoto(
                            url,
                            "Issue #" + issueId +
                            " — Photo " + (index + 1)
                        );
                    });

                    grid.append(button);
                });

                gallery.append(grid);
                card.append(gallery);
            }
        } catch (error) {
            console.warn(
                "Issue pictures could not be loaded:",
                error
            );
        }
    }

    // ======================================
    // NOTIFICATION DROPDOWN
    // ======================================

    function enhanceNotificationBells() {
        const bells = Array.from(
            document.querySelectorAll(
                'a[aria-label="View notifications"],' +
                'a[aria-label="Notifications"],' +
                'a[aria-label="Open notifications"]'
            )
        ).filter(bell => {
            return !bell.closest(
                "aside nav, [data-sidebar]"
            );
        });

        if (!bells.length) return;

        // Prevent running twice if the script
        // was accidentally loaded more than once.
        if (document.getElementById(
            "civicNotificationDropdown"
        )) return;

        const dropdown = create(
            "section",
            "fixed z-[99999] hidden overflow-hidden " +
            "rounded-2xl border border-slate-200 " +
            "bg-white text-slate-800 shadow-2xl"
        );

        dropdown.id = "civicNotificationDropdown";

        dropdown.style.width =
            "min(380px, calc(100vw - 24px))";

        dropdown.setAttribute(
            "aria-label",
            "Recent notifications"
        );

        const header = create(
            "div",
            "flex items-center justify-between " +
            "border-b border-slate-100 px-5 py-4"
        );

        const title = create(
            "h2",
            "text-base font-extrabold text-slate-900",
            "Notifications"
        );

        const unreadLabel = create(
            "span",
            "rounded-full bg-emerald-50 px-3 py-1 " +
            "text-xs font-bold text-emerald-700",
            ""
        );

        header.append(title, unreadLabel);

        const list = create(
            "div",
            "max-h-[380px] overflow-y-auto"
        );

        const footer = create(
            "a",
            "block border-t border-slate-100 " +
            "bg-slate-50 px-5 py-4 text-center " +
            "text-sm font-bold text-emerald-700 " +
            "no-underline hover:bg-emerald-50",
            "See all notifications"
        );

        footer.href = "/Notification/Index";

        dropdown.append(header, list, footer);
        document.body.append(dropdown);

        let activeBell = null;
        let requestToken = "";
        let requestSerial = 0;

        bells.forEach(bell => {
            bell.setAttribute(
                "aria-haspopup",
                "true"
            );

            bell.setAttribute(
                "aria-expanded",
                "false"
            );

            bell.setAttribute(
                "aria-controls",
                "civicNotificationDropdown"
            );

            bell.addEventListener("click", event => {
                event.preventDefault();
                event.stopPropagation();

                if (
                    activeBell === bell &&
                    !dropdown.classList.contains("hidden")
                ) {
                    closeDropdown();
                    return;
                }

                openDropdown(bell);
            });
        });

        function position() {
            if (!activeBell) return;

            const bounds =
                activeBell.getBoundingClientRect();

            const vw = window.innerWidth;
            const vh = window.innerHeight;

            const width = Math.min(
                380, Math.max(240, vw - 24)
            );

            const left = Math.max(
                12,
                Math.min(
                    bounds.right - width,
                    vw - width - 12
                )
            );

            dropdown.style.left = left + "px";
            dropdown.style.width = width + "px";

            const below = vh - bounds.bottom;
            const above = bounds.top;

            if (below < 280 && above > below) {
                dropdown.style.top = "auto";
                dropdown.style.bottom =
                    (vh - bounds.top + 8) + "px";
                dropdown.style.maxHeight =
                    Math.max(120, above - 20) + "px";
            } else {
                dropdown.style.bottom = "auto";
                dropdown.style.top =
                    (bounds.bottom + 8) + "px";
                dropdown.style.maxHeight =
                    Math.max(120, below - 20) + "px";
            }
        }

        function closeDropdown() {
            dropdown.classList.add("hidden");

            bells.forEach(bell => {
                bell.setAttribute(
                    "aria-expanded", "false"
                );
            });

            activeBell = null;
        }

        function openDropdown(bell) {
            activeBell = bell;

            dropdown.classList.remove("hidden");

            bells.forEach(item => {
                item.setAttribute(
                    "aria-expanded",
                    String(item === bell)
                );
            });

            position();
            loadPreview();
        }

        function updateBadges(count) {
            const unread = Math.max(
                0, Number(count) || 0
            );

            unreadLabel.textContent =
                unread + " unread";

            bells.forEach(bell => {
                const badge = bell.querySelector(
                    "[data-notification-count]"
                );

                if (!badge) return;

                badge.textContent =
                    unread > 99 ? "99+" : String(unread);

                badge.classList.toggle(
                    "hidden", unread === 0
                );
            });
        }

        function appendNotification(notification) {
            const form = create(
                "form",
                "block border-b border-slate-100 " +
                (notification.isRead
                    ? "bg-white"
                    : "bg-emerald-50/50")
            );

            form.method = "post";

            form.action =
                "/Notification/Open/" +
                encodeURIComponent(notification.id);

            const hidden = create("input");
            hidden.type = "hidden";
            hidden.name = "__RequestVerificationToken";
            hidden.value = requestToken;

            const button = create(
                "button",
                "block w-full px-5 py-4 text-left " +
                "transition-colors hover:bg-emerald-50"
            );

            button.type = "submit";

            const top = create(
                "div",
                "flex items-start justify-between gap-3"
            );

            const heading = create(
                "p",
                "break-words text-sm font-extrabold " +
                "text-slate-900",
                notification.title || "Notification"
            );

            top.append(heading);

            if (!notification.isRead) {
                const dot = create(
                    "span",
                    "mt-1 h-2.5 w-2.5 shrink-0 " +
                    "rounded-full bg-emerald-600"
                );

                dot.setAttribute(
                    "aria-label", "Unread"
                );

                top.append(dot);
            }

            const message = create(
                "p",
                "mt-2 line-clamp-3 break-words " +
                "text-xs leading-5 text-slate-600",
                notification.message || ""
            );

            const bottom = create(
                "div",
                "mt-3 flex items-center justify-between gap-3"
            );

            const time = create(
                "time",
                "text-[11px] text-slate-400",
                formatDate(notification.createdAt)
            );

            bottom.append(time);

            if (Number(notification.issueId) > 0) {
                bottom.append(
                    create(
                        "span",
                        "text-xs font-bold text-emerald-700",
                        "View Issue ›"
                    )
                );
            } else {
                bottom.append(
                    create(
                        "span",
                        "text-xs font-bold text-emerald-700",
                        "Open ›"
                    )
                );
            }

            button.append(top, message, bottom);
            form.append(hidden, button);
            list.append(form);
        }

        function render(data) {
            updateBadges(data.unreadCount);

            requestToken =
                data.requestVerificationToken || "";

            list.replaceChildren();

            if (!data.items?.length) {
                list.append(
                    create(
                        "p",
                        "px-6 py-12 text-center text-sm " +
                        "text-slate-500",
                        "You're all caught up!"
                    )
                );
                return;
            }

            data.items.forEach(
                appendNotification
            );
        }

        async function getPreview() {
            const response = await fetch(
                "/Notification/Preview",
                {
                    credentials: "same-origin",
                    cache: "no-store",
                    headers: {
                        Accept: "application/json"
                    }
                }
            );

            if (!response.ok) {
                throw new Error(
                    "Unable to load notifications."
                );
            }

            return response.json();
        }

        async function loadPreview() {
            const serial = ++requestSerial;

            list.replaceChildren(
                create(
                    "p",
                    "px-5 py-10 text-center text-sm " +
                    "text-slate-500",
                    "Loading notifications..."
                )
            );

            try {
                const data = await getPreview();

                if (serial === requestSerial) {
                    render(data);
                }
            } catch (error) {
                if (serial !== requestSerial) return;

                list.replaceChildren(
                    create(
                        "p",
                        "px-5 py-8 text-center text-sm " +
                        "text-red-600",
                        "Unable to load notifications. " +
                        "Use See all notifications."
                    )
                );
            }
        }

        async function refreshBadge() {
            try {
                const data = await getPreview();

                updateBadges(data.unreadCount);
            } catch {
                // Keep the bell functional.
            }
        }

        document.addEventListener("click", event => {
            if (dropdown.classList.contains("hidden")) {
                return;
            }

            if (
                !dropdown.contains(event.target) &&
                !bells.some(bell =>
                    bell.contains(event.target)
                )
            ) {
                closeDropdown();
            }
        });

        document.addEventListener("keydown", event => {
            if (
                event.key === "Escape" &&
                !dropdown.classList.contains("hidden")
            ) {
                const previous = activeBell;
                closeDropdown();
                previous?.focus();
            }
        });

        window.addEventListener("resize", () => {
            if (!dropdown.classList.contains("hidden")) {
                position();
            }
        });

        window.addEventListener(
            "scroll",
            () => {
                if (!dropdown.classList.contains("hidden")) {
                    position();
                }
            },
            true
        );

        document.addEventListener(
            "visibilitychange",
            () => {
                if (!document.hidden) {
                    refreshBadge();

                    if (!dropdown.classList.contains("hidden")) {
                        loadPreview();
                    }
                }
            }
        );

        refreshBadge();
    }

    ready(() => {
        enhanceIssueCards();
        enhanceNotificationBells();
    });
})();
