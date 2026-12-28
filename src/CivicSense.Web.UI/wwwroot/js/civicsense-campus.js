(() => {
  "use strict";
  const root = document.documentElement;
  const shell = document.getElementById("cc-shell");
  const read = (storage, key, fallback) => { try { return storage.getItem(key) ?? fallback; } catch { return fallback; } };
  const save = (storage, key, value) => { try { storage.setItem(key, value); } catch {} };
  const themeKey = "civicsense.appearance";
  const languageKey = "civicsense.language";
  const role = shell?.dataset.role || "Public";
  const scrollKey = "civicsense.sidebar.scroll." + role;

  const bn = {
    "WORKSPACE":"ওয়ার্কস্পেস", "Dashboard":"ড্যাশবোর্ড", "Admin workspace":"অ্যাডমিন ওয়ার্কস্পেস",
    "Resident workspace":"বাসিন্দা ওয়ার্কস্পেস", "Staff workspace":"কর্মী ওয়ার্কস্পেস",
    "My Reports":"আমার অভিযোগ", "Report New Issue":"নতুন অভিযোগ জানান", "My Issues":"আমার সমস্যাসমূহ",
    "Submission Status":"জমার অবস্থা", "Private Services":"ব্যক্তিগত সেবা", "My Private Issues":"আমার ব্যক্তিগত সমস্যা",
    "Service Requests":"সেবার অনুরোধ", "My Payments":"আমার পেমেন্ট", "Become a Provider":"সেবাদাতা হোন",
    "Provider Directory":"সেবাদাতা তালিকা", "My Provider Work":"আমার সেবাদানের কাজ",
    "Civic Operations":"নাগরিক কার্যক্রম", "Submission Approval":"জমার অনুমোদন", "Work Records":"কাজের রেকর্ড", "Normal Review Queue":"পর্যালোচনার তালিকা",
    "Manage Categories":"ক্যাটাগরি পরিচালনা", "Delegated Operations":"অর্পিত কার্যক্রম",
    "Provider Applications":"সেবাদাতার আবেদন", "Application Decisions":"আবেদনের সিদ্ধান্ত",
    "Private Issue Review":"ব্যক্তিগত সমস্যার পর্যালোচনা", "Provider Offboarding":"সেবাদাতা অপসারণ",
    "Access Control":"অ্যাক্সেস নিয়ন্ত্রণ", "Manage Users":"ব্যবহারকারী পরিচালনা", "Manage Roles":"ভূমিকা পরিচালনা",
    "Permission Groups":"অনুমতি গ্রুপ", "Payments":"পেমেন্ট", "Payment Monitoring":"পেমেন্ট পর্যবেক্ষণ",
    "Verification Queue":"যাচাইয়ের তালিকা", "Field Operations":"মাঠ পর্যায়ের কার্যক্রম",
    "My Assignments":"আমার দায়িত্ব", "Work Activity":"কাজের অগ্রগতি", "Delegated Access":"অর্পিত অ্যাক্সেস",
    "Community":"কমিউনিটি", "Community Feed":"কমিউনিটি ফিড", "Browse Categories":"ক্যাটাগরি দেখুন",
    "Feedback & Ratings":"মতামত ও রেটিং", "Account":"অ্যাকাউন্ট", "Notifications":"বিজ্ঞপ্তি",
    "Privacy & Safety":"গোপনীয়তা ও নিরাপত্তা", "Public Landing Page":"মূল পাতা",
    "Sign out":"সাইন আউট", "Sign in":"সাইন ইন", "Register":"নিবন্ধন", "Home":"হোম",
    "Better communities, together.":"একসাথে আরও সুন্দর কমিউনিটি।",
    "Admin Dashboard":"অ্যাডমিন ড্যাশবোর্ড", "Resident Dashboard":"বাসিন্দার ড্যাশবোর্ড",
    "Staff Dashboard":"কর্মী ড্যাশবোর্ড", "Community overview":"কমিউনিটির সারসংক্ষেপ",
    "Your impact so far":"আপনার অবদান", "Recent reports":"সাম্প্রতিক অভিযোগ",
    "Approval updates":"অনুমোদনের খবর", "Work overview":"কাজের সারসংক্ষেপ",
    "Current assignments":"বর্তমান দায়িত্ব", "Priority assignments":"জরুরি দায়িত্ব",
    "Recent activity":"সাম্প্রতিক কার্যক্রম", "Recently resolved":"সম্প্রতি সমাধানকৃত",
    "Quick access":"দ্রুত প্রবেশ", "Total Issues":"মোট সমস্যা", "Total Reports":"মোট অভিযোগ",
    "Pending Approval":"অনুমোদনের অপেক্ষায়", "Review Queue":"পর্যালোচনার তালিকা",
    "Active Work":"চলমান কাজ", "Resolved":"সমাধান হয়েছে", "Rejected":"বাতিল হয়েছে",
    "Under Review":"পর্যালোচনাধীন", "Awaiting Start":"শুরুর অপেক্ষায়", "In Progress":"চলমান",
    "Urgent":"জরুরি", "Payment History":"পেমেন্টের ইতিহাস", "Pay online":"অনলাইনে পেমেন্ট করুন", "Check payment":"পেমেন্ট যাচাই করুন", "My contributions":"আমার অবদান",
    "View Payment History":"পেমেন্টের ইতিহাস দেখুন", "Submit Payment Reference":"পেমেন্ট রেফারেন্স জমা দিন",
    "Review Pending Payments":"অপেক্ষমান পেমেন্ট যাচাই", "Review Notes":"পর্যালোচনার মন্তব্য",
    "Transaction Records":"লেনদেনের রেকর্ড", "No payment records found.":"কোনো পেমেন্ট রেকর্ড পাওয়া যায়নি।",
    "Start Work":"কাজ শুরু করুন", "Mark Resolved":"সমাধান হিসেবে চিহ্নিত করুন",
    "View Details":"বিস্তারিত দেখুন", "View all":"সব দেখুন", "Details":"বিস্তারিত",
    "Status":"অবস্থা", "Actions":"পদক্ষেপ", "Amount":"পরিমাণ", "Date":"তারিখ"
  };

  const textNodes = () => document.querySelectorAll(
    '#main-content h1, #main-content h2, #main-content h3, #main-content p, #main-content span, #main-content label, #main-content button, #main-content a, #main-content th, #main-content small'
  );
  function applyLanguage(lang) {
    const code = lang === "bn" ? "bn" : "en";
    root.lang = code;
    document.querySelectorAll("[data-cc-language]").forEach(sel => { sel.value = code; });
    document.querySelectorAll("[data-cc-i18n]").forEach(el => {
      const english = el.dataset.ccI18n;
      el.textContent = code === "bn" ? (bn[english] || english) : english;
    });
    textNodes().forEach(el => {
      if (el.children.length || el.closest("[data-cc-i18n], script, style")) return;
      const current = el.textContent.trim();
      const original = el.dataset.ccEnglish || current;
      if (!Object.prototype.hasOwnProperty.call(bn, original)) return;
      el.dataset.ccEnglish = original;
      const before = /^\s*/.exec(el.textContent)?.[0] || "";
      const after = /\s*$/.exec(el.textContent)?.[0] || "";
      el.textContent = before + (code === "bn" ? bn[original] : original) + after;
    });
    document.querySelectorAll("[data-cc-theme-label]").forEach(el => {
      el.textContent = root.dataset.theme === "dark" ? (code === "bn" ? "লাইট মোড" : "Light appearance") : (code === "bn" ? "ডার্ক মোড" : "Dark appearance");
    });
  }
  function applyTheme(theme) {
    const next = theme === "light" ? "light" : "dark";
    root.dataset.theme = next;
    document.querySelectorAll("[data-cc-theme]").forEach(el => {
      el.setAttribute("aria-pressed", String(next === "dark"));
      el.setAttribute("aria-label", next === "dark" ? "Switch to light mode" : "Switch to dark mode");
    });
    applyLanguage(read(localStorage, languageKey, "en"));
  }
  applyTheme(read(localStorage, themeKey, "dark"));
  document.querySelectorAll("[data-cc-theme]").forEach(button => button.addEventListener("click", () => {
    const next = root.dataset.theme === "dark" ? "light" : "dark";
    save(localStorage, themeKey, next);
    applyTheme(next);
  }));
  document.querySelectorAll("[data-cc-language]").forEach(select => select.addEventListener("change", () => {
    save(localStorage, languageKey, select.value);
    applyLanguage(select.value);
  }));
  if (!shell) return;

  const nav = document.getElementById("cc-nav");
  const collapse = shell.querySelector("[data-cc-collapse]");
  const mobile = shell.querySelector("[data-cc-mobile]");
  function setCollapsed(collapsed) {
    shell.dataset.sidebarCollapsed = String(collapsed);
    collapse?.setAttribute("aria-expanded", String(!collapsed));
    collapse?.setAttribute("aria-label", collapsed ? "Expand sidebar" : "Collapse sidebar");
    save(localStorage, "civicsense.sidebar.collapsed", String(collapsed));
  }
  setCollapsed(read(localStorage, "civicsense.sidebar.collapsed", "false") === "true");
  collapse?.addEventListener("click", () => setCollapsed(shell.dataset.sidebarCollapsed !== "true"));
  function setMobile(open) {
    shell.dataset.sidebarOpen = String(open);
    mobile?.setAttribute("aria-expanded", String(open));
  }
  mobile?.addEventListener("click", () => setMobile(shell.dataset.sidebarOpen !== "true"));
  shell.querySelector("[data-cc-backdrop]")?.addEventListener("click", () => setMobile(false));
  document.addEventListener("keydown", e => { if (e.key === "Escape") { setMobile(false); document.querySelectorAll(".cc-profile[open]").forEach(m => m.open = false); } });
  document.addEventListener("click", e => { document.querySelectorAll(".cc-profile[open]").forEach(m => { if (!m.contains(e.target)) m.open = false; }); });
  const groups = [...nav.querySelectorAll("[data-cc-group]")];
  groups.forEach(group => {
    const key = "civicsense.sidebar.group." + role + "." + group.dataset.ccGroup;
    const old = read(sessionStorage, key, "");
    group.open = group.dataset.active === "true" || old === "true";
    group.addEventListener("toggle", () => save(sessionStorage, key, String(group.open)));
  });
  const rememberScroll = () => save(sessionStorage, scrollKey, String(nav.scrollTop));
  requestAnimationFrame(() => requestAnimationFrame(() => { nav.scrollTop = Number(read(sessionStorage, scrollKey, "0")) || 0; }));
  nav.addEventListener("scroll", rememberScroll, {passive:true});
  nav.addEventListener("click", e => { if (e.target.closest("a[href]")) rememberScroll(); }, true);
  window.addEventListener("pagehide", rememberScroll);

  // CIVICSENSE_AJAX_MAIN_ONLY_V1
  // Keep the shared sidebar mounted during internal navigation.

  const clean = pathname =>
    pathname.toLowerCase()
      .replace(/\/+$/, "")
      .replace(/\/index$/, "") || "/";

  let currentRequest = null;
  let requestSerial = 0;

  const main = document.getElementById("main-content");

  function updateActive(url) {
    const destination = new URL(url, location.href);
    const pathname = clean(destination.pathname);

    nav.querySelectorAll("a[href]").forEach(link => {
      let matches = false;

      try {
        const linkUrl = new URL(link.href);

        matches =
          linkUrl.origin === destination.origin &&
          clean(linkUrl.pathname) === pathname;
      }
      catch {
        return;
      }

      link.classList.toggle("is-active", matches);

      if (matches) {
        link.setAttribute("aria-current", "page");

        const group = link.closest(
          "details[data-cc-group]"
        );

        if (group) group.open = true;
      }
      else {
        link.removeAttribute("aria-current");
      }
    });
  }

  function collectPageStyles(doc) {
    const start = doc.head.querySelector(
      'meta[name="cc-page-styles-start"]'
    );

    const end = doc.head.querySelector(
      'meta[name="cc-page-styles-end"]'
    );

    if (!start || !end) return null;

    const elements = [];
    let node = start.nextSibling;

    while (node && node !== end) {
      if (
        node.nodeType === 1 &&
        node.matches("style, link[rel=stylesheet]")
      ) {
        elements.push(node);
      }

      node = node.nextSibling;
    }

    return elements;
  }

  function applyPageStyles(styles) {
    if (styles === null) return;

    document.head
      .querySelectorAll("[data-cc-ajax-page-style]")
      .forEach(node => node.remove());

    for (const style of styles) {
      const element = document.importNode(style, true);

      element.setAttribute(
        "data-cc-ajax-page-style", ""
      );

      document.head.appendChild(element);
    }
  }

  async function initializePageScripts(
    scriptNodes,
    serial
  ) {
    for (const oldScript of scriptNodes) {
      if (serial !== requestSerial) return;

      const type = (
        oldScript.getAttribute("type") || ""
      ).toLowerCase();

      if (
        type &&
        ![
          "text/javascript",
          "application/javascript",
          "module"
        ].includes(type)
      ) {
        continue;
      }

      const fresh = document.createElement("script");

      for (const attribute of oldScript.attributes) {
        fresh.setAttribute(
          attribute.name,
          attribute.value
        );
      }

      if (oldScript.src) {
        await new Promise((resolve, reject) => {
          fresh.onload = resolve;

          fresh.onerror = () => reject(
            new Error("Page script could not load")
          );

          document.body.appendChild(fresh);
        });

        fresh.remove();
      }
      else {
        fresh.textContent = oldScript.textContent;

        document.body.appendChild(fresh);
        fresh.remove();
      }
    }
  }

  async function loadMainOnly(address, addHistory) {
    const destination = new URL(
      address,
      location.href
    );

    if (currentRequest) {
      currentRequest.abort();
    }

    const controller = new AbortController();

    currentRequest = controller;

    const serial = ++requestSerial;

    shell.dataset.loading = "true";

    try {
      const response = await fetch(
        destination.href,
        {
          method: "GET",
          credentials: "same-origin",
          cache: "no-store",
          redirect: "follow",
          signal: controller.signal,
          headers: {
            "Accept": "text/html",
            "X-Requested-With": "XMLHttpRequest"
          }
        }
      );

      if (
        !response.ok ||
        response.redirected ||
        !(response.headers.get("content-type") || "")
          .includes("text/html")
      ) {
        throw new Error(
          "Server requested normal navigation"
        );
      }

      const html = await response.text();

      const doc = new DOMParser().parseFromString(
        html,
        "text/html"
      );

      if (serial !== requestSerial) return;

      const incomingShell =
        doc.getElementById("cc-shell");

      const incomingMain =
        doc.querySelector("#main-content .cc-content");

      const currentMain =
        main?.querySelector(".cc-content");

      if (
        !incomingShell ||
        incomingShell.dataset.role !== role ||
        !incomingMain ||
        !currentMain ||
        !doc.getElementById("cc-page-scripts")
      ) {
        throw new Error(
          "Incompatible view or authentication changed"
        );
      }

      const before = new CustomEvent(
        "civicsense:before-navigate",
        {
          cancelable: true,
          detail: {
            url: destination.href
          }
        }
      );

      if (!document.dispatchEvent(before)) {
        return;
      }

      const styles = collectPageStyles(doc);

      const inlineScripts = Array.from(
        incomingMain.querySelectorAll("script")
      );

      const sectionScripts = Array.from(
        doc.querySelectorAll(
          "#cc-page-scripts script"
        )
      );

      rememberScroll();

      applyPageStyles(styles);

      // Only replace the content.
      // Do not replace the sidebar or topbar.

      const content = Array.from(
        incomingMain.childNodes,
        node => document.importNode(node, true)
      );

      currentMain.replaceChildren(...content);

      // Re-run scripts that DOMParser does not execute.

      currentMain
        .querySelectorAll("script")
        .forEach(script => script.remove());

      document.title = doc.title;

      const nextTitle =
        doc.getElementById("cc-current-title");

      const currentTitle =
        document.getElementById("cc-current-title");

      if (nextTitle && currentTitle) {
        currentTitle.textContent =
          nextTitle.textContent;
      }

      if (addHistory) {
        history.pushState(
          { ccAjax: true },
          "",
          destination.href
        );
      }

      updateActive(destination.href);
      setMobile(false);

      window.scrollTo(0, 0);

      await initializePageScripts(
        inlineScripts.concat(sectionScripts),
        serial
      );

      if (serial !== requestSerial) return;

      // Reapply selected language to new content.

      document.querySelector(
        "[data-cc-language]"
      )?.dispatchEvent(
        new Event("change", {
          bubbles: true
        })
      );

      // Reinitialize compatible MVC form validation.

      try {
        if (
          window.jQuery?.validator?.unobtrusive
        ) {
          window.jQuery.validator.unobtrusive.parse(
            currentMain
          );
        }
      }
      catch {
        // Server-side validation remains authoritative.
      }

      main.focus({
        preventScroll: true
      });

      document.dispatchEvent(
        new CustomEvent("civicsense:navigated", {
          detail: {
            url: destination.href
          }
        })
      );

      if (destination.hash) {
        document.getElementById(
          decodeURIComponent(
            destination.hash.slice(1)
          )
        )?.scrollIntoView();
      }
    }
    catch (error) {
      if (
        error.name !== "AbortError" &&
        serial === requestSerial
      ) {
        // Safe fallback for incompatible MVC pages.

        location.assign(destination.href);
      }
    }
    finally {
      if (serial === requestSerial) {
        shell.dataset.loading = "false";
        currentRequest = null;
      }
    }
  }

  // Intercept internal sidebar links only.

  nav.addEventListener("click", event => {
    const link = event.target.closest?.(
      "a[href]"
    );

    if (
      !link ||
      event.defaultPrevented ||
      event.button !== 0 ||
      event.ctrlKey ||
      event.altKey ||
      event.shiftKey ||
      event.metaKey ||
      link.target ||
      link.hasAttribute("download") ||
      link.dataset.ccHardNav === "true"
    ) {
      return;
    }

    const url = new URL(
      link.href,
      location.href
    );

    if (
      url.origin !== location.origin ||
      !["http:", "https:"].includes(url.protocol)
    ) {
      return;
    }

    if (
      url.pathname === location.pathname &&
      url.search === location.search &&
      url.hash
    ) {
      return;
    }

    event.preventDefault();

    loadMainOnly(url.href, true);
  });

  // Browser Back / Forward support.

  if (!history.state?.ccAjax) {
    history.replaceState(
      {
        ...(history.state || {}),
        ccAjax: true
      },
      "",
      location.href
    );
  }

  window.addEventListener("popstate", () => {
    loadMainOnly(location.href, false);
  });

  updateActive(location.href);
})();
