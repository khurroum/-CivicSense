
(async () => {
    "use strict";

    // ==========================================
    // CIVICSENSE AUTHENTICATED SECURITY AUDIT
    // Non-destructive browser-based tests
    // ==========================================

    // CHANGE THIS FOR EACH ACCOUNT:
    // "Resident", "Staff", or "Admin"
    const role = "Resident";

    // Optional IDs from your test database.
    // Leave null to skip a test.
    const testData = {
        myIssueId: null,
        otherPrivateIssueId: null,
        otherPrivateEvidenceId: null,
        myRejectedIssueId: null,
        otherRejectedIssueId: null
    };

    const results = [];

    const add = (name, result, status, details) => {
        results.push({
            test: name,
            result,
            status,
            details
        });
    };

    const isLogin = response =>
        response.redirected &&
        /\/Account\/Login/i.test(response.url);

    const isDenied = response =>
        response.status === 401 ||
        response.status === 403 ||
        (
            response.redirected &&
            /\/Account\/AccessDenied/i.test(response.url)
        );

    // Some endpoints deliberately use 404 to avoid
    // revealing protected resources.
    const isNotAccessible = response =>
        isDenied(response) ||
        response.status === 404;

    async function request(path, options = {}) {
        try {
            const response = await fetch(path, {
                method: options.method || "GET",
                credentials: "same-origin",
                cache: "no-store",
                redirect: "follow",
                headers: {
                    Accept: options.accept || "text/html",
                    ...(options.headers || {})
                },
                ...(options.body
                    ? { body: options.body }
                    : {})
            });

            return response;
        } catch (error) {
            return {
                status: 0,
                redirected: false,
                url: path,
                networkError: error.message
            };
        }
    }

    async function check(
        name,
        path,
        expectation
    ) {
        const response = await request(path);

        let passed;

        if (expectation === "allow") {
            passed =
                response.status === 200 &&
                !isLogin(response);
        } else {
            passed = isNotAccessible(response);
        }

        add(
            name,
            passed ? "PASS" : "REVIEW",
            response.status,
            response.networkError ||
            response.url
        );
    }

    async function optionalCheck(
        name,
        id,
        path,
        expectation
    ) {
        if (
            !Number.isInteger(id) ||
            id <= 0
        ) {
            add(
                name,
                "SKIP",
                "-",
                "Test ID not configured"
            );
            return;
        }

        await check(
            name,
            path + encodeURIComponent(id),
            expectation
        );
    }

    console.log(
        "%cCivicSense Authenticated Security Audit",
        "font-size:18px;font-weight:bold;color:#047857"
    );

    console.log("Selected role:", role);
    console.log("Current origin:", location.origin);

    if (!["Resident", "Staff", "Admin"].includes(role)) {
        console.error(
            "Invalid role. Use Resident, Staff or Admin."
        );
        return;
    }

    // ==========================================
    // 1. AUTHENTICATION AND NOTIFICATIONS
    // ==========================================

    const preview = await request(
        "/Notification/Preview",
        { accept: "application/json" }
    );

    let previewIsJson = false;

    if (
        preview.status === 200 &&
        !isLogin(preview)
    ) {
        try {
            const contentType =
                preview.headers.get("content-type") || "";

            if (contentType.includes("application/json")) {
                const data = await preview.json();

                previewIsJson =
                    Array.isArray(data.items) &&
                    typeof data.unreadCount === "number";
            }
        } catch { }
    }

    add(
        "Notification preview returns valid JSON",
        previewIsJson ? "PASS" : "REVIEW",
        preview.status,
        preview.url
    );

    await check(
        "Notification Center",
        "/Notification/Index",
        "allow"
    );

    // ==========================================
    // 2. COMMUNITY VISIBILITY
    // ==========================================

    await check(
        "Community Feed",
        "/Community/Index",
        "allow"
    );

    // ==========================================
    // 3. ROLE-BASED MODERATION
    // ==========================================

    if (role === "Admin") {
        await check(
            "Admin moderation access",
            "/IssueModeration/Pending",
            "allow"
        );
    } else {
        await check(
            "Non-Admin moderation restriction",
            "/IssueModeration/Pending",
            "deny"
        );
    }

    // ==========================================
    // 4. ISSUE OWNERSHIP
    // ==========================================

    await optionalCheck(
        "My issue details",
        testData.myIssueId,
        "/Issue/Details/",
        "allow"
    );

    await optionalCheck(
        "Other Resident's private issue",
        testData.otherPrivateIssueId,
        "/Issue/Details/",
        "deny"
    );

    await optionalCheck(
        "Other Resident's private evidence",
        testData.otherPrivateEvidenceId,
        "/Issue/Evidence/",
        "deny"
    );

    // ==========================================
    // 5. REJECTED ISSUE OWNERSHIP
    // ==========================================

    if (role === "Resident") {
        await optionalCheck(
            "My rejected issue details",
            testData.myRejectedIssueId,
            "/Notification/RejectedIssue/",
            "allow"
        );

        await optionalCheck(
            "Other Resident's rejected issue",
            testData.otherRejectedIssueId,
            "/Notification/RejectedIssue/",
            "deny"
        );
    }

    // ==========================================
    // 6. ANTIFORGERY PROTECTION
    // ==========================================
    // No valid CSRF token is submitted.
    // ID 0 is deliberately invalid.
    // These requests should never change any data.

    const csrfTargets = [
        {
            name: "Notification MarkRead CSRF",
            path: "/Notification/MarkRead/0"
        },
        {
            name: "Community Confirm CSRF",
            path: "/Community/ToggleConfirmation/0"
        },
        {
            name: "Community Comment CSRF",
            path: "/Community/AddCommentAjax/0"
        }
    ];

    for (const target of csrfTargets) {
        const response = await request(
            target.path,
            {
                method: "POST",
                headers: {
                    "Content-Type":
                        "application/x-www-form-urlencoded"
                },
                body: "content=security-test"
            }
        );

        // ASP.NET Core antiforgery normally returns 400.
        // A redirect to login or access denied indicates
        // another protection ran first, not a proven
        // antiforgery success.
        const passed = response.status === 400;

        add(
            target.name,
            passed ? "PASS" : "REVIEW",
            response.status,
            response.url
        );
    }

    // ==========================================
    // RESULTS
    // ==========================================

    console.table(results);

    const passed = results.filter(
        x => x.result === "PASS"
    ).length;

    const review = results.filter(
        x => x.result === "REVIEW"
    ).length;

    const skipped = results.filter(
        x => x.result === "SKIP"
    ).length;

    console.log(
        `RESULTS — Passed: ${passed}, ` +
        `Review: ${review}, Skipped: ${skipped}`
    );

    const report = {
        project: "CivicSense AI",
        role,
        origin: location.origin,
        testedAt: new Date().toISOString(),
        summary: {
            passed,
            review,
            skipped
        },
        results
    };

    console.log(
        "AUDIT_REPORT_JSON:",
        JSON.stringify(report, null, 2)
    );

    // Report is available for manual copying.
    window.civicAuditReport = report;

    console.log(
        "Report saved in this browser tab as " +
        "window.civicAuditReport"
    );
})();
