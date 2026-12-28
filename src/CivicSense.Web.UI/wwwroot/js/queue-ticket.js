// Shows the latest serial number when the person returns to this tab.
(() => {
    const selector = "[data-queue-ticket]";
    let checkedAt = Date.now();

    document.addEventListener("visibilitychange", async () => {
        if (document.hidden || Date.now() - checkedAt < 10000)
            return;

        checkedAt = Date.now();

        try {
            const response = await fetch(location.href, { cache: "no-store" });
            if (!response.ok || response.redirected)
                return;

            const page = new DOMParser().parseFromString(
                await response.text(), "text/html");
            const latest = page.querySelectorAll(selector);
            const current = document.querySelectorAll(selector);

            if (latest.length !== current.length) {
                location.reload();
                return;
            }

            current.forEach((item, i) => item.replaceWith(latest[i]));
        } catch {
            // Offline: the number shown before stays on the page.
        }
    });
})();
