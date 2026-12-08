
(() => {
    "use strict";

    const page = document.querySelector(
        "[data-community-page]"
    );

    if (!page) return;

    const canComment =
        page.dataset.canComment === "true";

    const token = page.querySelector(
        'input[name="__RequestVerificationToken"]'
    )?.value || "";

    const dialog = document.getElementById(
        "civicDiscussionDialog"
    );

    const list = document.getElementById(
        "civicDiscussionList"
    );

    const form = document.getElementById(
        "civicDiscussionForm"
    );

    const textarea = document.getElementById(
        "civicCommentContent"
    );

    const submit = document.getElementById(
        "civicCommentSubmit"
    );

    const errorBox = document.getElementById(
        "civicDiscussionError"
    );

    const pagination = document.getElementById(
        "civicDiscussionPagination"
    );

    let activeCard = null;
    let currentPage = 1;
    let totalPages = 1;
    let requestVersion = 0;
    let mode = "comment";
    let targetCommentId = null;
    let highlightedCommentId = null;
    let pendingEditText = "";

    const create = (tag, classes = "", text) => {
        const element = document.createElement(tag);
        element.className = classes;

        if (text !== undefined)
            element.textContent = text;

        return element;
    };

    function toast(message) {
        const element = document.getElementById(
            "civicCommunityToast"
        );

        element.textContent = message;
        element.classList.remove("hidden");

        setTimeout(() => {
            element.classList.add("hidden");
        }, 2600);
    }

    function showError(message) {
        errorBox.textContent = message;
        errorBox.classList.remove("hidden");
    }

    function clearError() {
        errorBox.textContent = "";
        errorBox.classList.add("hidden");
    }

    function issueId() {
        return activeCard?.dataset.issueId;
    }

    function resetComposer() {
        mode = "comment";
        targetCommentId = null;
        pendingEditText = "";

        textarea.value = "";

        document.getElementById(
            "civicComposerMode"
        ).classList.add("hidden");

        document.getElementById(
            "civicComposerMode"
        ).classList.remove("flex");

        document.getElementById(
            "civicCommentLabel"
        ).textContent = "Write a comment";

        submit.textContent = "Post Comment";
        textarea.placeholder =
            "Share a helpful observation...";

        clearError();
    }

    function setComposer(nextMode, comment) {
        if (!canComment) return;

        mode = nextMode;
        targetCommentId = comment.id;

        pendingEditText =
            nextMode === "edit" ? comment.content : "";

        textarea.value = pendingEditText;

        const indicator = document.getElementById(
            "civicComposerMode"
        );

        indicator.classList.remove("hidden");
        indicator.classList.add("flex");

        const label =
            nextMode === "edit"
                ? "Editing your comment"
                : "Replying to comment #" + comment.id;

        document.getElementById(
            "civicComposerModeText"
        ).textContent = label;

        document.getElementById(
            "civicCommentLabel"
        ).textContent =
            nextMode === "edit"
                ? "Edit your comment"
                : "Write a reply";

        submit.textContent =
            nextMode === "edit"
                ? "Save Changes"
                : "Post Reply";

        textarea.placeholder =
            nextMode === "edit"
                ? "Update your comment..."
                : "Write a reply...";

        textarea.focus();
    }

    async function send(url, fields) {
        const body = new URLSearchParams();

        body.set(
            "__RequestVerificationToken",
            token
        );

        Object.entries(fields).forEach(([key, value]) => {
            body.set(key, String(value));
        });

        const response = await fetch(url, {
            method: "POST",
            credentials: "same-origin",
            headers: {
                "Content-Type":
                    "application/x-www-form-urlencoded",
                Accept: "application/json"
            },
            body: body.toString()
        });

        if (!response.ok) {
            let message = "Request failed.";

            if (response.status === 403)
                message = "You do not have permission.";

            if (response.status === 404)
                message = "This comment is unavailable.";

            try {
                const data = await response.json();
                if (data.error) message = data.error;
            } catch { }

            throw new Error(message);
        }

        return response.json();
    }

    function timeText(value) {
        const date = new Date(value);
        return Number.isNaN(date.getTime())
            ? ""
            : date.toLocaleString();
    }

    function actionButton(label, handler, danger = false) {
        const button = create(
            "button",
            "text-xs font-bold hover:underline " +
            (danger
                ? "text-red-600"
                : "text-emerald-700"),
            label
        );

        button.type = "button";
        button.addEventListener("click", handler);

        return button;
    }

    function renderComment(comment, rootId, isReply) {
        const row = create(
            "article",
            "flex items-start gap-3 rounded-xl transition-colors"
        );

        row.id = "community-comment-" + comment.id;
        row.dataset.commentId = comment.id;

        const avatar = create(
            "div",
            "grid h-9 w-9 shrink-0 place-items-center " +
            "rounded-full bg-emerald-100 text-xs " +
            "font-extrabold text-emerald-700",
            isReply ? "↳" : "C"
        );

        const contentArea = create(
            "div",
            "min-w-0 flex-1"
        );

        const bubble = create(
            "div",
            "rounded-2xl bg-white px-4 py-3 shadow-sm"
        );

        bubble.append(
            create(
                "p",
                "text-xs font-extrabold text-slate-900",
                comment.isMine ? "You" : "Community Member"
            )
        );

        if (comment.isDeleted) {
            bubble.append(
                create(
                    "p",
                    "mt-2 text-sm italic text-slate-400",
                    "Comment deleted"
                )
            );
        } else {
            bubble.append(
                create(
                    "p",
                    "mt-2 whitespace-pre-wrap break-words " +
                    "text-sm leading-6 text-slate-700",
                    comment.content || ""
                )
            );
        }

        const actions = create(
            "div",
            "mt-2 flex flex-wrap items-center gap-3 px-2"
        );

        actions.append(
            create(
                "time",
                "text-[11px] text-slate-400",
                timeText(comment.createdAt)
            )
        );

        if (comment.updatedAt && !comment.isDeleted) {
            actions.append(
                create(
                    "span",
                    "text-[11px] italic text-slate-400",
                    "Edited"
                )
            );
        }

        if (canComment && !comment.isDeleted) {
            actions.append(
                actionButton("Reply", () =>
                    setComposer("reply", {
                        id: rootId,
                        content: ""
                    })
                )
            );

            if (comment.isMine) {
                actions.append(
                    actionButton("Edit", () =>
                        setComposer("edit", comment)
                    )
                );

                actions.append(
                    actionButton("Delete", () =>
                        deleteComment(comment)
                        , true)
                );
            }
        }

        contentArea.append(bubble, actions);
        row.append(avatar, contentArea);

        if (Number(comment.id) ===
            Number(highlightedCommentId)) {

            row.classList.add(
                "bg-amber-100",
                "ring-2",
                "ring-amber-300",
                "p-2"
            );
        }

        return row;
    }

    function renderDiscussion(data) {
        list.replaceChildren();

        currentPage = Number(data.page) || 1;
        totalPages = Number(data.totalPages) || 1;

        const total = Number(
            data.publicCommentCount || 0
        );

        document.getElementById(
            "civicDiscussionCount"
        ).textContent =
            total + " comments and replies";

        document.getElementById(
            "civicDiscussionPage"
        ).textContent =
            "Page " + currentPage + " of " + totalPages;

        document.getElementById(
            "civicCommentsPrevious"
        ).disabled = currentPage <= 1;

        document.getElementById(
            "civicCommentsNext"
        ).disabled = currentPage >= totalPages;

        pagination.classList.toggle(
            "hidden",
            totalPages <= 1
        );

        activeCard?.querySelectorAll(
            "[data-comment-count]"
        ).forEach(element => {
            element.textContent = total;
        });

        const comments = data.comments || [];

        if (comments.length === 0) {
            list.append(
                create(
                    "p",
                    "rounded-xl bg-white p-8 text-center " +
                    "text-sm text-slate-500",
                    "No comments yet. Start the discussion."
                )
            );
            return;
        }

        const roots = comments.filter(
            item => item.parentCommentId == null
        );

        const repliesByRoot = new Map();

        comments.filter(
            item => item.parentCommentId != null
        ).forEach(reply => {
            const key = Number(reply.parentCommentId);

            if (!repliesByRoot.has(key))
                repliesByRoot.set(key, []);

            repliesByRoot.get(key).push(reply);
        });

        roots.sort((a, b) =>
            new Date(b.createdAt) - new Date(a.createdAt) ||
            Number(b.id) - Number(a.id)
        );

        roots.forEach(root => {
            const thread = create(
                "section",
                "space-y-3"
            );

            thread.append(
                renderComment(root, root.id, false)
            );

            const replies =
                repliesByRoot.get(Number(root.id)) || [];

            if (replies.length > 0) {
                const nested = create(
                    "div",
                    "ml-8 space-y-3 border-l-2 " +
                    "border-emerald-100 pl-4"
                );

                replies.forEach(reply => {
                    nested.append(
                        renderComment(reply, root.id, true)
                    );
                });

                thread.append(nested);
            }

            list.append(thread);
        });

        if (highlightedCommentId) {
            const target = document.getElementById(
                "community-comment-" + highlightedCommentId
            );

            if (target) {
                target.scrollIntoView({
                    block: "center",
                    behavior: "smooth"
                });
            }
        }
    }

    async function loadDiscussion(pageNumber = 1, focusId = null) {
        const version = ++requestVersion;

        list.replaceChildren(
            create(
                "p",
                "p-8 text-center text-sm text-slate-500",
                "Loading discussion..."
            )
        );

        const query = new URLSearchParams();
        query.set("page", String(pageNumber));

        if (focusId)
            query.set("focusCommentId", String(focusId));

        try {
            const response = await fetch(
                "/Community/Engagement/" +
                encodeURIComponent(issueId()) +
                "?" + query,
                {
                    credentials: "same-origin",
                    cache: "no-store"
                }
            );

            if (!response.ok)
                throw new Error("Unable to load comments.");

            const data = await response.json();

            if (version !== requestVersion)
                return;

            renderDiscussion(data);
        } catch (error) {
            if (version !== requestVersion)
                return;

            list.replaceChildren(
                create(
                    "p",
                    "p-6 text-sm text-red-600",
                    error.message
                )
            );
        }
    }

    function openComments(card, focusId = null) {
        activeCard = card;
        highlightedCommentId = focusId;

        document.getElementById(
            "civicDiscussionTitle"
        ).textContent =
            "Issue #" + issueId() + " Discussion";

        resetComposer();

        textarea.disabled = !canComment;
        submit.disabled = !canComment;
        form.classList.toggle("hidden", !canComment);

        if (!dialog.open)
            dialog.showModal();

        loadDiscussion(1, focusId);
    }

    async function deleteComment(comment) {
        if (!canComment || !activeCard) return;

        const accepted = window.confirm(
            "Delete this comment? This action cannot be undone."
        );

        if (!accepted) return;

        try {
            const data = await send(
                "/Community/DeleteCommentAjax/" +
                encodeURIComponent(issueId()),
                { commentId: comment.id }
            );

            highlightedCommentId = null;
            renderDiscussion(data);
            resetComposer();

            toast("Comment deleted.");
        } catch (error) {
            toast(error.message);
        }
    }

    document.getElementById(
        "civicComposerCancel"
    ).addEventListener("click", resetComposer);

    document.getElementById(
        "civicDiscussionClose"
    ).addEventListener("click", () => {
        dialog.close();
    });

    dialog.addEventListener("close", () => {
        ++requestVersion;
        activeCard = null;
        resetComposer();
    });

    document.getElementById(
        "civicCommentsPrevious"
    ).addEventListener("click", () => {
        highlightedCommentId = null;
        loadDiscussion(currentPage - 1);
    });

    document.getElementById(
        "civicCommentsNext"
    ).addEventListener("click", () => {
        highlightedCommentId = null;
        loadDiscussion(currentPage + 1);
    });

    form.addEventListener("submit", async event => {
        event.preventDefault();

        if (!activeCard || !canComment) return;

        const text = textarea.value.trim();

        if (!text) {
            showError("Please write a comment.");
            return;
        }

        let url;
        let fields;

        if (mode === "edit") {
            url = "/Community/EditCommentAjax/";
            fields = {
                commentId: targetCommentId,
                content: text
            };
        } else if (mode === "reply") {
            url = "/Community/AddReplyAjax/";
            fields = {
                parentCommentId: targetCommentId,
                content: text
            };
        } else {
            url = "/Community/AddCommentAjax/";
            fields = { content: text };
        }

        submit.disabled = true;
        clearError();

        const activeVersion = requestVersion;
        const completedMode = mode;

        try {
            const data = await send(
                url + encodeURIComponent(issueId()),
                fields
            );

            if (activeVersion !== requestVersion)
                return;

            highlightedCommentId = null;
            renderDiscussion(data);
            resetComposer();

            toast(
                completedMode === "edit"
                    ? "Changes saved."
                    : completedMode === "reply"
                        ? "Reply posted."
                        : "Comment posted."
            );
        } catch (error) {
            showError(error.message);
        } finally {
            submit.disabled = !canComment;
        }
    });

    // Event delegation handles both pages.
    document.addEventListener("click", async event => {
        const openButton = event.target.closest(
            "[data-open-comments]"
        );

        if (openButton) {
            const card = openButton.closest(
                "[data-community-post]"
            );

            if (card) openComments(card);
            return;
        }

        const confirm = event.target.closest(
            "[data-toggle-confirm]"
        );

        if (confirm && canComment) {
            const card = confirm.closest(
                "[data-community-post]"
            );

            if (!card) return;

            confirm.disabled = true;

            try {
                const data = await send(
                    "/Community/ToggleConfirmation/" +
                    encodeURIComponent(card.dataset.issueId),
                    {}
                );

                confirm.dataset.confirmed =
                    String(data.confirmed);

                confirm.textContent =
                    data.confirmed
                        ? "✓ Confirmed"
                        : "✓ Confirm";

                confirm.classList.toggle(
                    "text-emerald-700",
                    data.confirmed
                );

                confirm.classList.toggle(
                    "text-slate-600",
                    !data.confirmed
                );

                card.querySelectorAll(
                    "[data-confirm-count]"
                ).forEach(node => {
                    node.textContent = data.count;
                });
            } catch (error) {
                toast(error.message);
            } finally {
                confirm.disabled = false;
            }
            return;
        }

        const share = event.target.closest(
            "[data-share-post]"
        );

        if (share) {
            const url = share.dataset.shareUrl;
            const title = share.dataset.shareTitle;

            if (navigator.share) {
                try {
                    await navigator.share({ title, url });
                } catch (error) {
                    if (error.name !== "AbortError")
                        toast("Unable to share.");
                }
            } else {
                try {
                    await navigator.clipboard.writeText(url);
                    toast("Post link copied.");
                } catch {
                    toast("Unable to copy link.");
                }
            }
            return;
        }

        const photo = event.target.closest(
            ".community-photo-trigger"
        );

        if (photo) {
            const viewer = document.getElementById(
                "civicCommunityPhotoDialog"
            );

            const image = document.getElementById(
                "civicCommunityPhotoLarge"
            );

            image.src = photo.dataset.photoUrl;

            if (!viewer.open)
                viewer.showModal();
        }
    });

    const photoDialog = document.getElementById(
        "civicCommunityPhotoDialog"
    );

    document.getElementById(
        "civicCommunityPhotoClose"
    ).addEventListener("click", () => {
        photoDialog.close();
    });

    photoDialog.addEventListener("close", () => {
        document.getElementById(
            "civicCommunityPhotoLarge"
        ).removeAttribute("src");
    });

    // Notification deep link:
    // /Community/Details/12?discussion=true&commentId=45
    const parameters = new URLSearchParams(
        window.location.search
    );

    if (
        parameters.get("discussion")?.toLowerCase() === "true"
    ) {
        const card = document.querySelector(
            "[data-community-post]"
        );

        const candidate = Number(
            parameters.get("commentId")
        );

        const focus = Number.isSafeInteger(candidate) &&
            candidate > 0
            ? candidate
            : null;

        if (card)
            openComments(card, focus);

        // Avoid reopening on refresh.
        parameters.delete("discussion");
        parameters.delete("commentId");

        const remaining = parameters.toString();

        window.history.replaceState(
            null,
            "",
            window.location.pathname +
            (remaining ? "?" + remaining : "") +
            "#discussion"
        );
    }
})();
