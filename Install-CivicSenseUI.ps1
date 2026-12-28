<#
    CivicSense AI - colours for light and dark mode (your original design stays)

    Install:  powershell -ExecutionPolicy Bypass -File .\Install-CivicSenseUI.ps1
    Undo:     powershell -ExecutionPolicy Bypass -File .\Install-CivicSenseUI.ps1 -Undo

    Adds     wwwroot\css\civicsense-colors.css
    Changes  Views\Shared\_Layout.cshtml   1 new line that loads the colours
             Views\Home\Index.cshtml       loads the colours, light/dark button
    Controllers, models, services, database and JavaScript files are not touched.
    Both views are first copied to <project>\ui-backups\<date>_colors.

    If the earlier redesign (civicsense-ui.css) is installed, your original
    design is put back first, from the backup that was made at that time.
#>
[CmdletBinding()]
param(
    # Folder that contains CivicSense.slnx
    [string]$Project = 'D:\universityproject',
    # Take the colours out again
    [switch]$Undo,
    # Accepted so that older commands keep working; nothing is asked
    [switch]$Yes
)

$ErrorActionPreference = 'Stop'
$web = 'src\CivicSense.Web.UI\'
$layout = $web + 'Views\Shared\_Layout.cshtml'
$front = $web + 'Views\Home\Index.cshtml'
$cssFile = $web + 'wwwroot\css\civicsense-colors.css'
$oldCss = $web + 'wwwroot\css\civicsense-ui.css'

$link = @'
    <link rel="stylesheet" href="~/css/civicsense-colors.css" asp-append-version="true" />
'@
$script = @'
    <script>
        (function () {
            var root = document.documentElement, key = 'civicsense.appearance';
            try { root.dataset.theme = localStorage.getItem(key) || 'dark'; } catch (_) { root.dataset.theme = 'dark'; }
            document.addEventListener('click', function (event) {
                if (!event.target.closest('[data-cc-theme]')) return;
                root.dataset.theme = root.dataset.theme === 'dark' ? 'light' : 'dark';
                try { localStorage.setItem(key, root.dataset.theme); } catch (_) { }
            });
        })();
    </script>
'@
$button = @'
                <button type="button" class="c-mode-button" data-cc-theme title="Change appearance" aria-label="Change appearance">
                    <svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="4"/><path d="M12 2v2M12 20v2M4 12H2M22 12h-2M5 5l2 2M17 17l2 2M19 5l-2 2M7 17l-2 2"/></svg>
                </button>

'@
$menuItem = @'
                    <button type="button" class="c-mode-item" data-cc-theme>Change appearance</button>
'@
$css = @'
/* ==========================================================================
   CivicSense AI - colours for light and dark mode

   1. PALETTE      Change a colour here and it changes on every page.
   2. OLD NAMES    The older style files take their colours from the palette.
   3. SITE PARTS   Sidebar, banners, dashboard boxes, forms, profile, map.
   4. PAGE CLASSES The colour classes used in the views.
   5. FRONT PAGE   Home/Index.

   This file changes colours only. Layout, sizes, texts and logic stay as they
   are. It must be the last stylesheet in _Layout.cshtml and Home/Index.cshtml.
   ========================================================================== */

/* 1. PALETTE --------------------------------------------------------------- */

/* Light mode: ivory paper, forest green, a little gold */
:root {
  color-scheme: light;
  /* Backgrounds: page, sidebar and top bar, boxes, quiet areas, mouse-over */
  --c-page: #f6f5f0;          --c-side: #fbfaf6;          --c-card: #ffffff;          --c-soft: #f3f2ec;          --c-hover: #ecebe3;
  /* Lines: boxes and tables, input fields */
  --c-line: #e2e0d6;          --c-field: #ffffff;         --c-fieldline: #8d978f;
  /* Text: titles, normal, small, links */
  --c-ink: #16241d;           --c-body: #3d4a43;          --c-muted: #5d6962;         --c-link: #1a5a44;
  /* Brand: buttons, mouse-over, light version, dots */
  --c-brand: #1c4f3f;         --c-brandhover: #143b2f;    --c-brandsoft: #e4ede7;     --c-mark: #2f7d61;
  /* Gold accent */
  --c-gold: #c3a25d;          --c-goldtext: #7d5f22;
  /* Second buttons and the selected tab */
  --c-button: #ffffff;        --c-buttonhover: #f1f0e9;   --c-tab: #ffffff;
  /* Other buttons: delete, back, edit */
  --c-danger: #a5352c;        --c-dangerhover: #862820;   --c-grey: #56635b;          --c-greyhover: #434f48;
  --c-amber: #e8bd58;         --c-amberhover: #dcae43;    --c-onamber: #2a2108;
  /* Status colours: box, text, line */
  --c-greensoft: #e5f1e9;     --c-greentext: #1b5e41;     --c-greenline: #bfdacb;
  --c-ambersoft: #fbf1dc;     --c-ambertext: #7a5011;     --c-amberline: #ead6a8;
  --c-redsoft: #fbebe8;       --c-redtext: #98302a;       --c-redline: #eec8c2;
  --c-bluesoft: #e8f0f6;      --c-bluetext: #24557a;      --c-blueline: #c3d6e5;
  --c-cyansoft: #e2f1f1;      --c-cyantext: #175d64;      --c-cyanline: #badadc;
  --c-violetsoft: #eeecf6;    --c-violettext: #54468f;    --c-violetline: #d4cee9;
  --c-greytag: #ecebe4;       --c-greytagtext: #4a564e;
  /* Dashboard number boxes */
  --c-tile1: #ecf2ec;         --c-tile2: #f7f0e4;         --c-tile3: #eaf1f2;         --c-tile4: #ffffff;
  /* Banners, footer, dark pop-ups */
  --c-banner1: #153f32;       --c-banner2: #23614b;       --c-bronze1: #3f3022;       --c-bronze2: #6a4d32;
  --c-onbanner: #ffffff;      --c-onbannersoft: #d9e7df;  --c-onbannergold: #f1e1b9;
  --c-bannerbtn: #fbf6e8;     --c-bannerbtnhover: #f2e9d0;--c-bannerbtntext: #17402f;
  --c-footer: #10231c;        --c-onfooter: #b4c6bc;      --c-toast: #1b2b24;
  /* Chart bars, focus ring, shadow */
  --c-bar1: #3f8a6e;          --c-bar2: #1c4f3f;
  --c-focus: rgba(28, 79, 63, .24);--c-shadow: rgba(22, 36, 29, .07);
}

/* Dark mode: night green, soft light text, a little gold */
html[data-theme="dark"] {
  color-scheme: dark;
  /* Backgrounds: page, sidebar and top bar, boxes, quiet areas, mouse-over */
  --c-page: #0f1513;          --c-side: #121a17;          --c-card: #18211d;          --c-soft: #1f2a25;          --c-hover: #26332d;
  /* Lines: boxes and tables, input fields */
  --c-line: #2d3a34;          --c-field: #121a17;         --c-fieldline: #6b7a72;
  /* Text: titles, normal, small, links */
  --c-ink: #f1f4ef;           --c-body: #ced7d0;          --c-muted: #a2afa7;         --c-link: #8fd0b1;
  /* Brand: buttons, mouse-over, light version, dots */
  --c-brand: #28745a;         --c-brandhover: #2f8367;    --c-brandsoft: #1d3229;     --c-mark: #62b592;
  /* Gold accent */
  --c-gold: #d3b373;          --c-goldtext: #dcc087;
  /* Second buttons and the selected tab */
  --c-button: #24302a;        --c-buttonhover: #2f3e36;   --c-tab: #3d4f45;
  /* Other buttons: delete, back, edit */
  --c-danger: #b5463c;        --c-dangerhover: #c1503f;   --c-grey: #4b5a52;          --c-greyhover: #586860;
  --c-amber: #dcb35a;         --c-amberhover: #e7c270;    --c-onamber: #241c06;
  /* Status colours: box, text, line */
  --c-greensoft: #1a3127;     --c-greentext: #9fdcbb;     --c-greenline: #315a47;
  --c-ambersoft: #2f2718;     --c-ambertext: #ecca86;     --c-amberline: #574828;
  --c-redsoft: #33211f;       --c-redtext: #f3b5ac;       --c-redline: #633a35;
  --c-bluesoft: #1c2b37;      --c-bluetext: #abcfe9;      --c-blueline: #365167;
  --c-cyansoft: #172b2e;      --c-cyantext: #9bd5dc;      --c-cyanline: #2f5359;
  --c-violetsoft: #282539;    --c-violettext: #c9c1f0;    --c-violetline: #4a4470;
  --c-greytag: #28342e;       --c-greytagtext: #c0cbc4;
  /* Dashboard number boxes */
  --c-tile1: #1b2822;         --c-tile2: #28231a;         --c-tile3: #1a272a;         --c-tile4: #18211d;
  /* Banners, footer, dark pop-ups */
  --c-banner1: #133529;       --c-banner2: #1f5744;       --c-bronze1: #33271c;       --c-bronze2: #5b4229;
  --c-onbanner: #ffffff;      --c-onbannersoft: #cfe0d6;  --c-onbannergold: #eedaa8;
  --c-bannerbtn: #fbf6e8;     --c-bannerbtnhover: #f2e9d0;--c-bannerbtntext: #17402f;
  --c-footer: #0b110e;        --c-onfooter: #a5b5ac;      --c-toast: #34443c;
  /* Chart bars, focus ring, shadow */
  --c-bar1: #6fbf9d;          --c-bar2: #2f8367;
  --c-focus: rgba(143, 208, 177, .30);--c-shadow: rgba(0, 0, 0, .32);
}

/* 2. OLD NAMES ------------------------------------------------------------- */

html:root,
html[data-theme="dark"] {
  --paper: var(--c-page);         --paper-deep: var(--c-hover);   --cream: var(--c-side);         --card: var(--c-card);
  --ink: var(--c-ink);            --ink-soft: var(--c-body);      --muted: var(--c-muted);        --line: var(--c-line);
  --green: var(--c-link);         --green-deep: var(--c-link);    --lime: var(--c-gold);          --coral: var(--c-redtext);
  --olive-card: var(--c-tile1);   --clay-card: var(--c-tile2);

  --cc-box-bg: var(--c-card);     --cc-box-bg-soft: var(--c-soft); --cc-box-border: var(--c-line);
  --cc-box-text-strong: var(--c-ink); --cc-box-text-soft: var(--c-muted); --cc-box-text-on-dark: var(--c-onbanner); --cc-box-text-muted-on-dark: var(--c-onbannersoft);
  --cc-box-shadow: 0 1px 2px var(--c-shadow), 0 10px 28px var(--c-shadow);
  --cc-box-green: linear-gradient(120deg, var(--c-banner1), var(--c-banner2));
  --cc-box-green-2: linear-gradient(120deg, var(--c-banner1), var(--c-banner2));
  --cc-box-dark: linear-gradient(120deg, var(--c-banner1), var(--c-banner2));
  --cc-box-brown: linear-gradient(120deg, var(--c-bronze1), var(--c-bronze2));

  --csct-surface: var(--c-card);  --csct-soft: var(--c-soft);     --csct-olive: var(--c-tile1);   --csct-brown: var(--c-tile2);
  --csct-ink: var(--c-ink);       --csct-body: var(--c-body);     --csct-muted: var(--c-muted);   --csct-border: var(--c-line);   --csct-link: var(--c-link);
  --csct-ok-bg: var(--c-greensoft);   --csct-ok-text: var(--c-greentext);   --csct-ok-border: var(--c-greenline);
  --csct-warn-bg: var(--c-ambersoft); --csct-warn-text: var(--c-ambertext); --csct-warn-border: var(--c-amberline);
  --csct-error-bg: var(--c-redsoft);  --csct-error-text: var(--c-redtext);  --csct-error-border: var(--c-redline);
  --csct-info-bg: var(--c-bluesoft);  --csct-info-text: var(--c-bluetext);  --csct-info-border: var(--c-blueline);

  --csd-surface: var(--c-tile4);  --csd-olive: var(--c-tile1);    --csd-brown: var(--c-tile2);    --csd-sage: var(--c-tile3);
  --csd-ink: var(--c-ink);        --csd-muted: var(--c-muted);    --csd-line: var(--c-line);      --csd-accent: var(--c-link);
  --csd-shadow: 0 1px 2px var(--c-shadow), 0 8px 22px var(--c-shadow);

  --cs-cream: var(--c-page);      --cs-stone: var(--c-soft);      --cs-white: var(--c-card);      --cs-border: var(--c-line);
  --cs-ink: var(--c-ink);         --cs-muted: var(--c-muted);     --cs-teal: var(--c-link);       --cs-forest: var(--c-link);
  --cs-forest-dark: var(--c-brandhover); --cs-forest-soft: var(--c-brandsoft); --cs-shadow: 0 14px 45px var(--c-shadow);
}

/* Everything below sits in the first style layer and is marked !important, so it
   wins over the older colour rules without changing those files. */
@layer theme {

  /* 3. SITE PARTS ---------------------------------------------------------- */

  /* Sidebar and top bar */
  .cc-avatar { background: var(--c-brand) !important; color: #fff !important; }
  .cc-nav-link svg, .cc-nav-summary svg { color: var(--c-muted) !important; }
  .cc-nav-link:hover svg, .cc-nav-summary:hover svg { color: var(--c-link) !important; }
  .cc-nav-link.is-active { background: var(--c-brand) !important; color: #fff !important; box-shadow: inset 3px 0 0 var(--c-gold) !important; }
  .cc-nav-link.is-active svg { color: var(--c-onbannergold) !important; }

  /* Banners */
  .bg-\[linear-gradient\(120deg\,\#173059\,\#2855a4\)\], .bg-\[radial-gradient\(circle_at_90\%_10\%\,rgba\(125\,211\,252\,\.2\)\,transparent_45\%\)\,linear-gradient\(115deg\,\#143657\,\#075985\)\], .bg-\[radial-gradient\(circle_at_92\%_7\%\,rgba\(80\,205\,153\,\.22\)\,transparent_44\%\)\,linear-gradient\(115deg\,\#123f35\,\#11674e\)\],
  .cs-resident-profile-banner {
    background: radial-gradient(circle at 92% 6%, rgba(143, 208, 177, .13), transparent 44%), linear-gradient(115deg, var(--c-banner1), var(--c-banner2)) !important;
    color: var(--c-onbanner) !important;
  }
  section[class*="bg-[radial-gradient"] .bg-white { background-color: var(--c-bannerbtn) !important; color: var(--c-bannerbtntext) !important; }
  section[class*="bg-[radial-gradient"] .bg-white:hover { background-color: var(--c-bannerbtnhover) !important; }

  /* Dashboard number boxes: green, sand, mist, plain */
  #main-content .cc-content:has([data-cs-campus-dashboard]) :is(.cs-campus-stat, section[aria-label*="statistic" i] .grid > article) { background: var(--c-tile1) !important; border-color: var(--c-line) !important; }
  #main-content .cc-content:has([data-cs-campus-dashboard]) :is(.cs-campus-stat, section[aria-label*="statistic" i] .grid > article):nth-child(4n+2) { background: var(--c-tile2) !important; }
  #main-content .cc-content:has([data-cs-campus-dashboard]) :is(.cs-campus-stat, section[aria-label*="statistic" i] .grid > article):nth-child(4n+3) { background: var(--c-tile3) !important; }
  #main-content .cc-content:has([data-cs-campus-dashboard]) :is(.cs-campus-stat, section[aria-label*="statistic" i] .grid > article):nth-child(4n) { background: var(--c-tile4) !important; }

  #main-content .cc-content:has([data-cs-campus-dashboard]) :is(.cs-campus-stat, section[aria-label*="statistic" i] .grid > article) span[class*="place-items-center"] { background: color-mix(in srgb, currentColor 10%, transparent) !important; }

  /* Chart */
  .bg-\[linear-gradient\(180deg\,\#78a7ff\,\#326ad6\)\] { background-image: linear-gradient(180deg, var(--c-bar1), var(--c-bar2)) !important; }
  .bg-\[repeating-linear-gradient\(to_top\,transparent_0\,transparent_39px\,\#f0f3f8_39px\,\#f0f3f8_40px\)\] { background-image: repeating-linear-gradient(to top, transparent 0, transparent 39px, var(--c-line) 39px, var(--c-line) 40px) !important; }

  /* Forms */
  #main-content :is(input, select, textarea):not([type="checkbox"], [type="radio"], [type="range"], [type="file"], [type="submit"], [type="button"]) { background-color: var(--c-field) !important; color: var(--c-ink) !important; border-color: var(--c-fieldline) !important; }
  #main-content :is(input, select, textarea):not([type="checkbox"], [type="radio"], [type="range"], [type="file"], [type="submit"], [type="button"]):focus { border-color: var(--c-link) !important; }
  #main-content :is(input, textarea)::placeholder { color: var(--c-muted) !important; opacity: 1 !important; }
  #main-content :is([type="checkbox"], [type="radio"]) { accent-color: var(--c-mark) !important; }
  .cc-language { border-color: var(--c-fieldline) !important; }
  option { background: var(--c-card) !important; color: var(--c-ink) !important; }

  /* Profile picture page */
  .cs-resident-profile-photo, .cs-resident-profile-fallback, .cs-profile-initial { background: var(--c-brandsoft) !important; color: var(--c-link) !important; }
  .cs-resident-profile-name a { color: var(--c-onbannergold) !important; }
  .cs-profile-card { background: var(--c-card) !important; border-color: var(--c-line) !important; color: var(--c-ink) !important; }
  .cs-profile-info h2 { color: var(--c-ink) !important; }
  .cs-profile-file-label { background: var(--c-soft) !important; border-color: var(--c-fieldline) !important; color: var(--c-ink) !important; }
  .cs-profile-primary { background: var(--c-brand) !important; color: #fff !important; }
  .cs-profile-primary:hover { background: var(--c-brandhover) !important; }
  .cs-profile-remove { border-color: var(--c-redtext) !important; color: var(--c-redtext) !important; }
  .cs-profile-message.success { background: var(--c-greensoft) !important; color: var(--c-greentext) !important; }
  .cs-profile-message.error { background: var(--c-redsoft) !important; color: var(--c-redtext) !important; }

  /* Voice buttons and messages */
  #cs-voice-feedback { background: var(--c-toast) !important; border-color: var(--c-fieldline) !important; color: #fff !important; }
  #cs-voice-feedback[data-error="true"] { border-color: var(--c-redtext) !important; }
  #cs-voice-commands-toggle[data-enabled] { background: var(--c-side) !important; border-color: var(--c-line) !important; color: var(--c-body) !important; }
  #cs-voice-commands-toggle[data-enabled="true"] { background: var(--c-greensoft) !important; border-color: var(--c-mark) !important; color: var(--c-greentext) !important; }
  #cs-voice-commands-toggle:hover { box-shadow: 0 0 0 4px var(--c-focus) !important; }
  #cs-voice-commands-toggle:focus-visible, .cs-inline-mic:focus-visible { outline-color: var(--c-link) !important; }
  .cs-inline-mic.cs-mic-listening { background: var(--c-redsoft) !important; border-color: var(--c-redtext) !important; color: var(--c-redtext) !important; }

  /* Issue photos and details */
  .issue-detail-photo { background: var(--c-soft) !important; border-color: var(--c-line) !important; }
  .issue-detail-photo p { color: var(--c-muted) !important; }
  .issue-detail-value { color: var(--c-ink) !important; }

  /* Map */
  .leaflet-container { background: var(--c-greytag) !important; }
  .leaflet-popup-content-wrapper, .leaflet-popup-tip { background: var(--c-card) !important; color: var(--c-ink) !important; }
  .leaflet-bar a { background: var(--c-card) !important; border-bottom-color: var(--c-line) !important; color: var(--c-ink) !important; }
  .leaflet-control-attribution { background: var(--c-card) !important; color: var(--c-muted) !important; }
  .leaflet-control-attribution a { color: var(--c-link) !important; }
  html[data-theme="dark"] .leaflet-tile-pane { filter: brightness(.82) contrast(1.05) saturate(.85); }

  /* 4. PAGE CLASSES -------------------------------------------------------- */

  /* White boxes */
  .bg-white, .before\:bg-white::before, .odd\:bg-white:nth-child(odd) { background-color: var(--c-card) !important; --c-onblue: initial; }
  .bg-white\/85 { background-color: color-mix(in srgb, var(--c-card) 85%, transparent) !important; }
  /* Page colour */
  .bg-\[\#faf8f5\] { background-color: var(--c-page) !important; }
  /* Quiet areas inside boxes: table heads, filter bars, notes */
  .bg-\[\#f2f2f2\], .bg-\[\#f3f0ea\], .bg-\[\#f6f9fc\], .bg-\[\#f8f9fa\], .bg-\[\#f9fafc\], .bg-\[\#f9fbfc\], .bg-\[\#f9fbfd\], .bg-\[\#fafcff\],
  .bg-\[\#fbfaf7\], .bg-\[\#fbfcfd\], .bg-\[\#fbfcfe\], .bg-\[\#fcfdfd\], .bg-slate-50, .even\:bg-\[\#f2f2f2\]:nth-child(even),
  .\[\&_th\]\:bg-\[\#f9fbfd\] th { background-color: var(--c-soft) !important; }
  /* Neutral labels, icon squares and quiet buttons */
  .bg-\[\#e7edf4\], .bg-\[\#e8eef5\], .bg-\[\#e8eff7\], .bg-\[\#edf1f7\], .bg-\[\#eef2f6\], .bg-\[\#eef2f7\], .bg-\[\#eff3f8\], .bg-\[\#f0eee8\],
  .bg-\[\#f0f2f5\], .bg-\[\#f0f3f7\], .bg-\[\#f0f4ef\], .bg-\[\#f1f4f8\], .bg-\[\#f1f5f9\], .bg-\[\#f4f7fa\], .bg-\[\#f4f7fb\], .bg-slate-100,
  .bg-slate-200 { background-color: var(--c-greytag) !important; }
  /* Thin divider lines */
  .bg-\[\#e9ede8\], .after\:bg-\[\#e3eaf1\]::after, .after\:bg-\[\#e4eaf0\]::after, .after\:bg-\[\#e5eaf1\]::after { background-color: var(--c-line) !important; }
  /* Green-tinted section */
  .bg-\[\#eef3ee\] { background-color: var(--c-tile1) !important; }
  /* Success and approved */
  .bg-\[\#d1e7dd\], .bg-\[\#d4e9da\], .bg-\[\#dbeee2\], .bg-\[\#dcf3e5\], .bg-\[\#e1f2e8\], .bg-\[\#e3f2e9\], .bg-\[\#e6f9ef\], .bg-\[\#e7f1e9\],
  .bg-\[\#e7f2e9\], .bg-\[\#e7f2eb\], .bg-\[\#e7f8ef\], .bg-\[\#e7f9ee\], .bg-\[\#e8f3e8\], .bg-\[\#e8f8ef\], .bg-\[\#e8f9ef\], .bg-\[\#e9f3eb\],
  .bg-\[\#e9f8ee\], .bg-\[\#e9f8ef\], .bg-\[\#e9f8f0\], .bg-\[\#e9f9f0\], .bg-\[\#e9faf1\], .bg-\[\#e9fbf1\], .bg-\[\#eaf3eb\], .bg-\[\#eaf7ef\],
  .bg-\[\#eaf8ef\], .bg-\[\#eaf8f0\], .bg-\[\#eaf8f1\], .bg-\[\#eaf9f0\], .bg-\[\#eafaf1\], .bg-\[\#edf7f1\], .bg-\[\#edf8f1\], .bg-\[\#edfaf2\],
  .bg-\[\#edfbf2\], .bg-\[\#edfbf3\], .bg-\[\#f0f9f3\], .bg-\[\#f1faf5\], .bg-\[\#f5faf7\], .bg-emerald-50, .bg-emerald-100, .bg-green-50,
  .has-\[\:checked\]\:bg-emerald-50:has(:is(:checked)), .aria-pressed\:bg-\[\#e9f8ef\][aria-pressed="true"] { background-color: var(--c-greensoft) !important; }
  .bg-emerald-50\/40 { background-color: color-mix(in srgb, var(--c-greensoft) 40%, transparent) !important; }
  .bg-emerald-50\/50 { background-color: color-mix(in srgb, var(--c-greensoft) 50%, transparent) !important; }
  /* Information and under review */
  .bg-\[\#dce9fd\], .bg-\[\#dceaff\], .bg-\[\#e5eef8\], .bg-\[\#e5f0ff\], .bg-\[\#e6f0fa\], .bg-\[\#e6f2fa\], .bg-\[\#e8effe\], .bg-\[\#e8f7ff\],
  .bg-\[\#e9effb\], .bg-\[\#e9f1ff\], .bg-\[\#eaf1ff\], .bg-\[\#eaf4fc\], .bg-\[\#eaf5ff\], .bg-\[\#eaf6ff\], .bg-\[\#ecf3ff\], .bg-\[\#edf3ff\],
  .bg-\[\#edf4ff\], .bg-\[\#edf5ff\], .bg-\[\#eef2ff\], .bg-\[\#eef5ff\], .bg-\[\#eff4ff\], .bg-\[\#eff6ff\], .bg-blue-50, .bg-blue-100 { background-color: var(--c-bluesoft) !important; --c-onblue: var(--c-bluetext); }
  /* In progress */
  .bg-\[\#cff4fc\], .bg-\[\#e4f5f7\], .bg-\[\#e8faff\], .bg-\[\#e9fbff\], .bg-\[\#eafaff\], .bg-\[\#ebfbff\], .bg-\[\#ecfeff\], .bg-cyan-50 { background-color: var(--c-cyansoft) !important; }
  /* Assigned */
  .bg-\[\#efedff\], .bg-\[\#f0edff\], .bg-\[\#f0efff\], .bg-\[\#f1eefa\], .bg-\[\#f1effa\], .bg-\[\#f1efff\], .bg-\[\#f2eff9\], .bg-\[\#f2f0ff\],
  .bg-\[\#f3efff\], .bg-indigo-50 { background-color: var(--c-violetsoft) !important; }
  /* Pending and warnings */
  .bg-\[\#fdf1df\], .bg-\[\#ffefd0\], .bg-\[\#fff0c8\], .bg-\[\#fff1d3\], .bg-\[\#fff2d5\], .bg-\[\#fff2d8\], .bg-\[\#fff3cd\], .bg-\[\#fff3da\],
  .bg-\[\#fff4dd\], .bg-\[\#fff4df\], .bg-\[\#fff4e0\], .bg-\[\#fff4e1\], .bg-\[\#fff5e2\], .bg-\[\#fff5e4\], .bg-\[\#fff5e5\], .bg-\[\#fff7e5\],
  .bg-\[\#fff7e6\], .bg-\[\#fff7e7\], .bg-\[\#fffae9\], .bg-\[\#fffaf0\], .bg-\[\#fffbeb\], .bg-\[\#fffcf1\], .bg-amber-50, .bg-amber-100 { background-color: var(--c-ambersoft) !important; }
  /* Errors and rejected */
  .bg-\[\#f8d7da\], .bg-\[\#fbe4e7\], .bg-\[\#fbe6dd\], .bg-\[\#fef2f2\], .bg-\[\#fff0f0\], .bg-\[\#fff0f1\], .bg-\[\#fff1f1\], .bg-\[\#fff1f2\],
  .bg-\[\#fff5f3\], .bg-\[\#fff6f6\], .bg-\[\#fff8f5\], .bg-\[\#fffafa\], .bg-red-50, .bg-red-100 { background-color: var(--c-redsoft) !important; }
  /* Light brand button */
  .bg-\[\#0dcaf0\] { background-color: var(--c-brandsoft) !important; }
  /* Small dots */
  .bg-\[\#0a9667\], .bg-\[\#28835e\], .before\:bg-\[\#8be4b8\]::before { background-color: var(--c-mark) !important; }
  /* Main buttons and finished steps */
  .bg-\[\#0d6efd\], .bg-\[\#2e7452\], .bg-\[\#245c87\], .bg-\[\#0369a1\], .bg-\[\#2459d3\], .bg-\[\#18805a\], .bg-\[\#28436a\], .bg-\[\#047857\],
  .bg-\[\#198754\], .bg-blue-700, .bg-emerald-700, .bg-green-700 { background-color: var(--c-brand) !important; }
  /* Delete and reject buttons */
  .bg-\[\#dc3545\], .bg-red-700 { background-color: var(--c-danger) !important; }
  /* Back and cancel buttons */
  .bg-\[\#6c757d\] { background-color: var(--c-grey) !important; }
  /* Edit buttons */
  .bg-\[\#ffc107\] { background-color: var(--c-amber) !important; }
  /* Dark pop-ups and photo windows */
  .bg-\[\#16253a\], .bg-slate-900, .bg-slate-950 { background-color: var(--c-toast) !important; }
  /* Front page footer */
  .bg-\[\#10241d\] { background-color: var(--c-footer) !important; }
  /* Small and secondary text */
  .text-\[\#5b6a61\], .text-\[\#5b6f84\], .text-\[\#5b7084\], .text-\[\#5b7087\], .text-\[\#5c7061\], .text-\[\#5c7085\], .text-\[\#5e7265\],
  .text-\[\#6c757d\], .text-\[\#6c757d\]\!, .text-\[\#6c786e\], .text-\[\#6c796f\], .text-\[\#6c7770\], .text-\[\#6f7f92\], .text-\[\#7b8a9b\],
  .text-\[\#7b8b9c\], .text-\[\#7c8b9d\], .text-\[\#7c9481\], .text-\[\#7e8da1\], .text-\[\#7f8e9d\], .text-\[\#7f94a9\], .text-\[\#8a9aab\],
  .text-\[\#8a98a6\], .text-\[\#8a99a8\], .text-\[\#8a978c\], .text-\[\#8b99a9\], .text-\[\#8b99aa\], .text-\[\#8c9aab\], .text-\[\#8c99aa\],
  .text-\[\#8d9cab\], .text-\[\#8d9eac\], .text-\[\#9aa6b6\], .text-\[\#9aa8b8\], .text-\[\#9ba7b5\], .text-\[\#9ba8b6\], .text-\[\#9daab8\],
  .text-\[\#9eaab7\], .text-\[\#91a0ac\], .text-\[\#91a0ae\], .text-\[\#92a0ad\], .text-\[\#92a79a\], .text-\[\#93a1ae\], .text-\[\#93a1af\],
  .text-\[\#94a2b0\], .text-\[\#95a2b0\], .text-\[\#95a2b2\], .text-\[\#95a3b0\], .text-\[\#96a3b3\], .text-\[\#466d7a\]\!, .text-\[\#566b82\],
  .text-\[\#566d89\], .text-\[\#617a6a\], .text-\[\#687d8b\], .text-\[\#708b79\], .text-\[\#929eac\], .text-\[\#8090a1\], .text-\[\#8091a3\],
  .text-\[\#8093a5\], .text-\[\#8190a1\], .text-\[\#8190a2\], .text-\[\#8191a3\], .text-\[\#8196b2\], .text-\[\#8290a0\], .text-\[\#8291a1\],
  .text-\[\#8291a2\], .text-\[\#8391a0\], .text-\[\#8491a3\], .text-\[\#8492a2\], .text-\[\#8591a2\], .text-\[\#8593a1\], .text-\[\#8792a0\],
  .text-\[\#8796a5\], .text-\[\#8995a1\], .text-\[\#8995a4\], .text-\[\#60728a\], .text-\[\#61758a\], .text-\[\#63758a\], .text-\[\#64748b\],
  .text-\[\#64778b\], .text-\[\#66746d\], .text-\[\#67788a\], .text-\[\#68786c\], .text-\[\#73849a\], .text-\[\#74849a\], .text-\[\#76857c\],
  .text-\[\#78899a\], .text-\[\#78899c\], .text-\[\#82909e\], .text-\[\#89948a\], .text-\[\#577160\], .text-\[\#607086\], .text-\[\#607289\],
  .text-\[\#708076\], .text-\[\#708274\], .text-\[\#708295\], .text-\[\#718195\], .text-\[\#728198\], .text-\[\#728297\], .text-\[\#738097\],
  .text-\[\#738197\], .text-\[\#738396\], .text-\[\#779084\], .text-\[\#819087\], .text-\[\#879288\], .text-\[\#a0aab6\], .text-\[\#a0acb8\],
  .text-\[\#a0adba\], .text-\[\#a3afbc\], .text-\[\#a7b0bc\], .text-\[\#a7b3aa\], .text-\[\#b8c8d9\]\!, .text-\[\#b9c1b9\], .text-\[\#bdc6d0\],
  .text-slate-400, .text-slate-500, .placeholder\:text-\[\#9daab8\]::placeholder, .placeholder\:text-\[\#a0adbb\]::placeholder,
  .\[\&_p\]\:text-\[\#8594a6\] p, .\[\&_p\]\:text-\[\#8795a7\] p, .\[\&_p\]\:text-\[\#728198\] p, .\[\&_th\]\:text-\[\#95a3b3\] th { color: var(--c-muted) !important; }
  /* Normal text */
  .text-\[\#4b5952\], .text-\[\#4d6278\], .text-\[\#364e64\], .text-\[\#48607a\], .text-\[\#52645a\], .text-\[\#52645b\], .text-\[\#56667b\],
  .text-\[\#405871\]\!, .text-\[\#475569\], .text-slate-600, .text-slate-700, .\[\&_strong\]\:text-\[\#435b70\] strong { color: var(--c-body) !important; }
  /* Titles, names and numbers */
  .text-\[\#1b3047\], .text-\[\#1b3048\], .text-\[\#1c3047\], .text-\[\#2a3e55\], .text-\[\#2b3c54\], .text-\[\#2c425c\], .text-\[\#2c4058\],
  .text-\[\#192d43\], .text-\[\#253b52\], .text-\[\#253c51\]\!, .text-\[\#263a52\], .text-\[\#263b50\], .text-\[\#263c50\], .text-\[\#273b50\],
  .text-\[\#283a4d\], .text-\[\#283a51\], .text-\[\#293b53\], .text-\[\#293c56\], .text-\[\#293e53\], .text-\[\#334b61\], .text-\[\#17263c\],
  .text-\[\#20334b\], .text-\[\#22344a\], .text-\[\#23384f\], .text-\[\#24384c\], .text-\[\#25374c\], .text-\[\#30465f\], .text-\[\#31435b\],
  .text-\[\#31465e\], .text-\[\#34465a\], .text-\[\#34495c\], .text-\[\#142238\], .text-\[\#203249\], .text-\[\#212529\], .text-\[\#294258\],
  .text-slate-800, .text-slate-900 { color: var(--c-ink) !important; }
  /* Links, small headings and green text */
  .text-\[\#0a8a5b\], .text-\[\#0a744c\], .text-\[\#0a7652\], .text-\[\#0a8055\], .text-\[\#0a8358\], .text-\[\#0a8759\], .text-\[\#0b7b52\],
  .text-\[\#0b7e54\], .text-\[\#0b8b5b\], .text-\[\#0b8b60\], .text-\[\#0b865a\], .text-\[\#0b8056\], .text-\[\#0b8157\], .text-\[\#0c7c55\],
  .text-\[\#0c8b5d\], .text-\[\#0c7651\], .text-\[\#0d8058\], .text-\[\#0d8659\], .text-\[\#0f5132\], .text-\[\#1b6b49\], .text-\[\#1c6d4c\],
  .text-\[\#1c6848\], .text-\[\#2a5943\], .text-\[\#2a7551\], .text-\[\#2a7759\], .text-\[\#10a977\], .text-\[\#13a46e\], .text-\[\#087b55\]\!,
  .text-\[\#087b58\], .text-\[\#087c55\], .text-\[\#087c59\], .text-\[\#087d53\], .text-\[\#087d59\], .text-\[\#087e51\], .text-\[\#087e54\],
  .text-\[\#087e56\], .text-\[\#087e57\], .text-\[\#126e4d\], .text-\[\#146a4a\], .text-\[\#166a4c\]\!, .text-\[\#166a4d\]\!, .text-\[\#186d54\],
  .text-\[\#245b43\], .text-\[\#254e36\], .text-\[\#09825d\], .text-\[\#09835c\], .text-\[\#10805c\], .text-\[\#13744d\], .text-\[\#14563c\]\!,
  .text-\[\#15543d\], .text-\[\#17754e\], .text-\[\#059669\], .text-\[\#087049\], .text-\[\#087750\], .text-\[\#087755\]\!, .text-\[\#087857\],
  .text-\[\#098569\], .text-\[\#147449\], .text-\[\#168158\], .text-\[\#176842\], .text-\[\#198754\], .text-\[\#274737\], .text-emerald-600,
  .text-emerald-700, .text-emerald-800, .text-emerald-900, .text-green-800, .text-green-900, .aria-pressed\:text-\[\#087750\][aria-pressed="true"] { color: var(--c-link) !important; }
  /* Old blue links and headings: the same green, or blue on a blue box */
  .text-\[\#0d6efd\], .text-\[\#0d6efd\]\!, .text-\[\#1d4ed8\], .text-\[\#2a62bd\], .text-\[\#2b69d6\], .text-\[\#3b82f6\], .text-\[\#5f7eac\],
  .text-\[\#174b72\]\!, .text-\[\#237bb3\], .text-\[\#244c92\], .text-\[\#245c87\], .text-\[\#245cc6\], .text-\[\#266ac5\], .text-\[\#275ecb\],
  .text-\[\#285ed0\], .text-\[\#295dbe\], .text-\[\#315daf\], .text-\[\#316fd2\], .text-\[\#355b9f\], .text-\[\#356bc7\], .text-\[\#0369a1\],
  .text-\[\#386f9c\], .text-\[\#2459c3\], .text-\[\#2468c2\], .text-\[\#2563a4\], .text-\[\#2563eb\], .text-\[\#2567c4\], .text-\[\#2865c6\],
  .text-\[\#2866be\], .text-\[\#2868ca\], .text-\[\#2965c8\], .text-\[\#3976d4\], .text-\[\#4775cb\], .text-\[\#31516f\], .text-\[\#32668b\],
  .text-blue-600, .text-blue-700, .text-blue-800, .text-blue-900 { color: var(--c-onblue, var(--c-link)) !important; }
  /* Pending and warnings */
  .text-\[\#8e742f\], .text-\[\#9b5b10\], .text-\[\#664d03\], .text-\[\#966b26\], .text-\[\#92400e\], .text-\[\#95661d\], .text-\[\#a16b16\],
  .text-\[\#a36d1a\], .text-\[\#a66b16\], .text-\[\#a66b17\], .text-\[\#a76b18\], .text-\[\#a85c0c\], .text-\[\#a96c15\], .text-\[\#a77420\],
  .text-\[\#a87220\], .text-\[\#a87520\], .text-\[\#a97420\], .text-\[\#a97921\], .text-\[\#aa6b16\], .text-\[\#aa7219\], .text-\[\#aa7422\],
  .text-\[\#ab6c18\], .text-\[\#ad761e\], .text-\[\#d6a24d\], .text-amber-600, .text-amber-700, .text-amber-800, .text-amber-900 { color: var(--c-ambertext) !important; }
  /* Errors and rejected */
  .text-\[\#8f5b50\], .text-\[\#8f625b\], .text-\[\#805d59\], .text-\[\#842029\], .text-\[\#a74f49\], .text-\[\#a93e49\], .text-\[\#a87969\],
  .text-\[\#aa4738\], .text-\[\#ad3131\], .text-\[\#ad3636\], .text-\[\#ae3f3f\], .text-\[\#ae3737\], .text-\[\#b34a3f\], .text-\[\#b74a40\],
  .text-\[\#b91c1c\], .text-\[\#b3483e\], .text-\[\#b55530\], .text-\[\#ba434c\], .text-\[\#bd4242\], .text-\[\#be573d\], .text-\[\#be4550\],
  .text-\[\#c54a55\], .text-\[\#c2414b\], .text-\[\#c4444c\], .text-\[\#c04955\], .text-\[\#ca4b4b\], .text-\[\#d3616b\], .text-\[\#d25454\],
  .text-\[\#d45555\], .text-\[\#dc3545\], .text-red-600, .text-red-700, .text-red-800, .text-red-900 { color: var(--c-redtext) !important; }
  /* In progress */
  .text-\[\#0b7c91\], .text-\[\#0e7490\], .text-\[\#087b93\], .text-\[\#097d96\], .text-\[\#03658c\], .text-\[\#055160\], .text-cyan-800 { color: var(--c-cyantext) !important; }
  /* Assigned */
  .text-\[\#6c628b\], .text-\[\#4338ca\], .text-\[\#6154be\], .text-\[\#6250af\], .text-\[\#6253b7\], .text-\[\#6351b6\], .text-\[\#6650b7\],
  .text-\[\#6754b4\], .text-\[\#7760b4\], .text-\[\#696080\], .text-indigo-800 { color: var(--c-violettext) !important; }
  /* Text on edit buttons */
  .text-black\! { color: var(--c-onamber) !important; }
  /* Text on dark banners */
  .text-\[\#b7e6fe\], .text-\[\#b8f0d3\], .text-\[\#b9f1d6\], .text-\[\#baddcc\], .text-\[\#c1ebff\], .text-\[\#c7e9fb\], .text-\[\#c8ded0\],
  .text-\[\#c9e5d9\], .text-\[\#d4ecfa\], .text-\[\#dce6f3\], .text-\[\#e5fff0\], .text-\[\#f0faff\], .text-\[\#f3fff8\]\!, .text-blue-100,
  .text-blue-200 { color: var(--c-onbannersoft) !important; }
  /* Highlight on dark banners */
  .text-\[\#a5e5ff\], .text-\[\#a6d7b8\], .text-\[\#a7eec8\], .text-\[\#add8b8\] { color: var(--c-onbannergold) !important; }
  /* Text in the front page footer */
  .text-\[\#9db6a7\], .text-\[\#86a99a\], .text-\[\#91ac9e\], .text-\[\#76988a\], .text-\[\#c0d1c6\] { color: var(--c-onfooter) !important; }
  /* Box and table lines */
  :where(.divide-slate-100 > :not(:last-child)), .\[border-color\:\#c8cec7\], .border-\[\#cbd5e1\], .border-\[\#ced4da\], .border-\[\#d4dfeb\],
  .border-\[\#dbe5ed\], .border-\[\#dce5ed\], .border-\[\#dee2e6\], .border-\[\#dee7ef\], .border-\[\#e0e6ef\], .border-\[\#e0e8ef\],
  .border-\[\#e1e5e9\], .border-\[\#e1e8f1\], .border-\[\#e1e9ef\], .border-\[\#e3e8ee\], .border-\[\#e3eaf1\], .border-\[\#e3eaf2\],
  .border-\[\#e5ebf2\], .border-\[\#e5ecf3\], .border-\[\#e6ecf5\], .border-\[\#e6edf3\], .border-\[\#e8edf2\], .border-\[\#e9eef4\],
  .border-\[\#eaf0f4\], .border-\[\#edf0f4\], .border-\[\#edf1f4\], .border-\[\#edf1f5\], .border-\[\#edf1f6\], .border-\[\#eef1f6\],
  .border-\[\#eef2f5\], .border-\[\#eef2f6\], .border-slate-100, .border-slate-200, .before\:border-\[\#dbe4ec\]::before,
  .\[\&_td\]\:border-\[\#dee2e6\] td, .\[\&_td\]\:border-\[\#edf1f5\] td, .\[\&_td\]\:border-\[\#edf1f6\] td, .\[\&_th\]\:border-\[\#dee2e6\] th,
  .\[\&_th\]\:border-\[\#eaf0f6\] th, .\[\&_th\]\:border-\[\#edf0f4\] th { border-color: var(--c-line) !important; }
  /* Success */
  .\[border-color\:\#c3e9d2\], .border-\[\#0dcaf0\], .border-\[\#a5dfbc\], .border-\[\#afe3c6\], .border-\[\#b7e5c9\], .border-\[\#b9e6cd\],
  .border-\[\#b9e8cd\], .border-\[\#badbcc\], .border-\[\#bce7ca\], .border-\[\#bce9cc\], .border-\[\#bde6ce\], .border-\[\#c9e2d3\],
  .border-\[\#c9ead7\], .border-\[\#d2e2d9\], .border-\[\#d3e2da\], .border-\[\#dce8e1\], .border-emerald-100, .border-emerald-200, .border-green-100,
  .border-green-200, .aria-pressed\:border-\[\#bfe3ce\][aria-pressed="true"] { border-color: var(--c-greenline) !important; }
  /* Information */
  .border-\[\#b6d4fe\], .border-\[\#bfdbfe\], .border-\[\#cee1fb\], .border-\[\#d0e1fb\], .border-\[\#d3e2fd\], .border-\[\#d5e4fb\], .border-blue-100,
  .border-blue-200 { border-color: var(--c-blueline) !important; }
  /* In progress */
  .border-\[\#a5f3fc\], .border-\[\#b5e8f3\], .border-\[\#c2e9f2\], .border-\[\#c3ebf5\], .border-cyan-200 { border-color: var(--c-cyanline) !important; }
  /* Assigned */
  .border-\[\#c7d2fe\], .border-\[\#ddd8fc\], .border-\[\#ded7fb\], .border-\[\#ded8fc\], .border-indigo-200 { border-color: var(--c-violetline) !important; }
  /* Pending and warnings */
  .\[border-color\:\#f6e4b8\], .border-\[\#f0dfb5\], .border-\[\#f1e0b6\], .border-\[\#f1e2bd\], .border-\[\#f2e0b9\], .border-\[\#f3e0b2\],
  .border-\[\#f4dfab\], .border-\[\#f5e3b0\], .border-\[\#fde68a\], .border-\[\#ffecb5\], .border-amber-100, .border-amber-200, .border-amber-300 { border-color: var(--c-amberline) !important; }
  /* Errors */
  .border-\[\#efb6b6\], .border-\[\#efc7cb\], .border-\[\#efd9d7\], .border-\[\#f0c3c3\], .border-\[\#f0c4c4\], .border-\[\#f0d2d5\],
  .border-\[\#f1c3c3\], .border-\[\#f1cbd0\], .border-\[\#f2d3c9\], .border-\[\#f4cbd0\], .border-\[\#f4cccc\], .border-\[\#f5c2c7\],
  .border-\[\#f7dcd5\], .border-\[\#fecaca\], .border-red-100, .border-red-200, .border-red-300 { border-color: var(--c-redline) !important; }
  /* Selected items and timeline dots */
  .border-emerald-600, .before\:border-\[\#10b981\]::before, .before\:border-\[\#27ae79\]::before,
  .has-\[\:checked\]\:border-emerald-600:has(:is(:checked)) { border-color: var(--c-mark) !important; }
  .before\:border-\[\#06b6d4\]::before { border-color: var(--c-cyantext) !important; }
  .before\:border-\[\#6366f1\]::before { border-color: var(--c-violettext) !important; }
  /* Main buttons and active fields */
  .border-\[\#0d6efd\], .border-\[\#245c87\], .border-\[\#198754\], .focus\:border-\[\#86b7fe\]:focus, .focus\:border-\[\#047857\]:focus,
  .focus\:border-blue-400:focus, .focus\:border-blue-600:focus, .focus\:border-emerald-600:focus { border-color: var(--c-brand) !important; }
  /* Delete buttons */
  .border-\[\#dc3545\], .focus\:border-red-600:focus { border-color: var(--c-danger) !important; }
  /* Back buttons */
  .border-\[\#6c757d\], .border-slate-600 { border-color: var(--c-grey) !important; }
  /* Edit buttons */
  .border-\[\#ffc107\] { border-color: var(--c-amber) !important; }
  /* Coloured left edge */
  .border-l-\[\#14a36f\] { border-left-color: var(--c-mark) !important; }
  .border-l-\[\#d2a04c\] { border-left-color: var(--c-gold) !important; }
  .border-l-\[\#d7636b\], .border-l-\[\#d16964\], .border-l-\[\#da6a55\] { border-left-color: var(--c-danger) !important; }

  /* Second buttons: a quiet box with a clear edge in the colour of the button text */
  .bg-white:where(a, button):where(:not(.cs-campus-card)) { background-color: var(--c-button) !important; }
  [class~="border"]:where(a, button):where(.bg-white, .bg-transparent, .bg-\[\#f4f7fb\], :not([class*=" bg-"])):where(:not(.cs-campus-card)),
  .cc-icon-button, .cc-icon-button.cs-voice-control, .cc-collapse, .bg-\[\#0dcaf0\],
  .\[border-color\:\#c8cec7\]:where(a, button) { border-color: color-mix(in srgb, currentColor 34%, transparent) !important; }
  .bg-slate-100 > .bg-white:where(button) { background-color: var(--c-tab) !important; }

  /* A few buttons and labels that need their own pair */
  .bg-white\/15, .bg-white\/\[\.07\], .bg-white\/\[\.08\], .bg-white\/\[\.13\] { color: var(--c-onbanner) !important; }
  .bg-\[\#eff3f8\].text-\[\#607086\] { color: var(--c-body) !important; }
  .bg-emerald-600.text-white { background-color: var(--c-brand) !important; }
  .bg-\[\#0dcaf0\].text-black\! { color: var(--c-link) !important; }
  .bg-\[\#ffc107\].text-\[\#212529\] { color: var(--c-onamber) !important; }

  /* Focus rings, tick boxes and soft shadows */
  .focus\:ring-blue-100:focus, .focus\:ring-blue-200:focus, .focus\:ring-emerald-100:focus, .focus\:ring-\[\#0d6efd\]\/20:focus { --tw-ring-color: var(--c-focus) !important; }
  .focus\:shadow-\[0_0_0_3px_rgba\(4\,120\,87\,\.1\)\]:focus { --tw-shadow-color: var(--c-focus) !important; }
  .accent-\[\#0d6efd\], .accent-\[\#245c87\], .accent-emerald-700 { accent-color: var(--c-mark) !important; }
  .accent-red-700 { accent-color: var(--c-danger) !important; }
  .shadow-\[0_0_0_2px_\#b9decb\], .shadow-\[0_0_0_4px_rgba\(10\,_150\,_103\,_\.12\)\] { --tw-shadow-color: var(--c-focus) !important; }
  .shadow-\[0_4px_17px_rgba\(25\,_44\,_29\,_\.035\)\], .shadow-\[0_5px_14px_rgba\(4\,120\,87\,\.13\)\], .shadow-\[0_5px_14px_rgba\(20\,_69\,_54\,_\.18\)\], .shadow-\[0_5px_20px_rgba\(22\,42\,61\,\.04\)\], .shadow-\[0_5px_21px_rgba\(24\,42\,62\,\.04\)\], .shadow-\[0_5px_23px_rgba\(22\,42\,61\,\.04\)\], .shadow-\[0_5px_24px_rgba\(20\,36\,60\,\.045\)\], .shadow-\[0_5px_25px_rgba\(24\,42\,62\,\.045\)\], .shadow-\[0_5px_26px_rgba\(18\,36\,63\,\.045\)\], .shadow-\[0_5px_26px_rgba\(22\,37\,62\,\.045\)\], .shadow-\[0_7px_17px_rgba\(36\,89\,211\,\.13\)\], .shadow-\[0_8px_20px_rgba\(20\,_69\,_54\,_\.16\)\], .shadow-\[0_10px_30px_rgba\(0\,_0\,_0\,_\.1\)\], .shadow-\[0_26px_60px_rgba\(18\,_47\,_36\,_\.13\)\], .shadow-sm, .hover\:shadow-\[0_8px_24px_rgba\(22\,45\,63\,\.045\)\]:hover, .hover\:shadow-\[0_8px_24px_rgba\(29\,55\,65\,\.06\)\]:hover, .hover\:shadow-\[0_12px_25px_rgba\(22\,37\,62\,\.08\)\]:hover { --tw-shadow-color: var(--c-shadow) !important; }

  /* Mouse over */
  @media (hover: hover) {
    .hover\:text-white:hover, .hover\:text-white\!:hover { color: #fff !important; }
    .hover\:bg-white:hover { background-color: var(--c-card) !important; --c-onblue: initial; }
    .hover\:bg-\[\#fff4f4\]:hover, .hover\:bg-red-50:hover, .hover\:bg-red-100:hover { background-color: var(--c-redsoft) !important; }
    .hover\:bg-\[\#dff3e8\]:hover, .hover\:bg-\[\#ecf8f0\]:hover, .hover\:bg-\[\#edf8f1\]:hover, .hover\:bg-\[\#eff5ff\]:hover,
    .hover\:bg-\[\#eff6ff\]:hover, .hover\:bg-\[\#f0f7f3\]:hover, .hover\:bg-blue-50:hover, .hover\:bg-blue-100:hover, .hover\:bg-emerald-50:hover,
    .hover\:bg-emerald-100:hover { background-color: var(--c-brandsoft) !important; }
    .hover\:bg-\[\#23364e\]:hover { background-color: var(--c-toast) !important; }
    .hover\:text-\[\#08815a\]:hover, .hover\:text-\[\#047857\]:hover, .hover\:text-\[\#047857\]\!:hover, .hover\:text-\[\#087854\]:hover,
    .hover\:text-emerald-700:hover { color: var(--c-link) !important; }
    .hover\:text-blue-700:hover { color: var(--c-onblue, var(--c-link)) !important; }
    .hover\:text-\[\#b94b4b\]:hover { color: var(--c-redtext) !important; }
    .hover\:border-\[\#f1c0c0\]:hover { border-color: var(--c-redline) !important; }
    .hover\:\[border-color\:\#b7d3bd\]:hover, .hover\:border-\[\#b9dbca\]:hover, .hover\:border-\[\#bfcfc8\]:hover, .hover\:border-\[\#c5ddce\]:hover,
    .hover\:border-blue-400:hover, .hover\:border-blue-500:hover, .hover\:border-emerald-500:hover, .hover\:border-emerald-600:hover { border-color: var(--c-fieldline) !important; }
    .hover\:border-\[\#0a58ca\]:hover, .hover\:border-\[\#146c43\]:hover, .hover\:border-\[\#245c87\]:hover { border-color: var(--c-brandhover) !important; }
    .hover\:border-\[\#b02a37\]:hover { border-color: var(--c-dangerhover) !important; }
    .hover\:bg-\[\#0a58ca\]:hover, .hover\:bg-\[\#0d6efd\]:hover, .hover\:bg-\[\#1d49b3\]:hover, .hover\:bg-\[\#065f46\]:hover,
    .hover\:bg-\[\#146c43\]:hover, .hover\:bg-\[\#194bb9\]:hover, .hover\:bg-\[\#1948b5\]:hover, .hover\:bg-\[\#19486d\]:hover,
    .hover\:bg-\[\#075985\]:hover, .hover\:bg-blue-800:hover, .hover\:bg-emerald-800:hover, .hover\:bg-green-800:hover { background-color: var(--c-brandhover) !important; }
    .hover\:bg-\[\#5c636a\]:hover, .hover\:bg-\[\#6c757d\]:hover { background-color: var(--c-greyhover) !important; }
    .hover\:bg-\[\#b02a37\]:hover, .hover\:bg-red-800:hover { background-color: var(--c-dangerhover) !important; }
    .hover\:bg-\[\#e9ecef\]:hover, .hover\:bg-\[\#e9f1f8\]:hover, .hover\:bg-\[\#edf3fb\]:hover, .hover\:bg-\[\#f0fbff\]:hover,
    .hover\:bg-\[\#f3f8f6\]:hover, .hover\:bg-\[\#f6fbf8\]:hover, .hover\:bg-\[\#fafcff\]:hover, .hover\:bg-\[\#fbfdfa\]:hover,
    .hover\:bg-\[\#fbfdff\]:hover, .hover\:bg-slate-50:hover, .hover\:bg-slate-100:hover, .hover\:bg-slate-200:hover { background-color: var(--c-hover) !important; }
    .hover\:bg-\[\#ffca2c\]:hover { background-color: var(--c-amberhover) !important; }
    .bg-white:where(a, button):where(:not(.cs-campus-card, [class*="hover:text-white"])):hover { background-color: var(--c-buttonhover) !important; }
  }

  /* Small screens */
  @media (width < 900px) {
    .max-\[900px\]\:bg-white { background-color: var(--c-card) !important; --c-onblue: initial; }
    .max-\[900px\]\:text-\[\#315342\] { color: var(--c-link) !important; }
  }
  @media (width < 900px) and (hover: hover) {
    .max-\[900px\]\:hover\:bg-\[\#edf4ed\]:hover { background-color: var(--c-brandsoft) !important; }
  }

  /* 5. FRONT PAGE ---------------------------------------------------------- */

  .\[background\:var\(--cs-forest\)\], .max-\[900px\]\:\[background\:var\(--cs-forest\)\] { background: var(--c-brand) !important; }
  .hover\:\[background\:var\(--cs-forest-dark\)\]:hover { background: var(--c-brandhover) !important; }
  .\[color\:var\(--cs-teal\)\] { color: var(--c-goldtext) !important; }
  .\[background\:rgba\(250\,_248\,_245\,_\.95\)\] { background: color-mix(in srgb, var(--c-side) 95%, transparent) !important; }
  .\[background\:radial-gradient\(_ellipse_at_83\%_29\%\,_rgba\(210\,_230\,_217\,_\.38\)\,_transparent_42\%_\)\,_linear-gradient\(_135deg\,_\#fcfaf7_0\%\,_\#f8f5ef_70\%\,_\#edf3ec_100\%_\)\] { background: radial-gradient(ellipse at 83% 29%, var(--c-brandsoft), transparent 46%), linear-gradient(135deg, var(--c-side), var(--c-page) 70%, var(--c-tile1)) !important; }
  .\[background\:linear-gradient\(135deg\,_\#d9eadd\,_\#e8eee4_65\%\,_\#d9eae1\)\] { background: linear-gradient(135deg, var(--c-greensoft), var(--c-tile2) 65%, var(--c-greensoft)) !important; }
  .\[background\:linear-gradient\(160deg\,_\#ffffff\,_\#f9fbf8\)\] { background: linear-gradient(160deg, var(--c-card), var(--c-soft)) !important; }
  .\[background\:rgba\(255\,_255\,_255\,_\.65\)\] { background: var(--c-card) !important; }
  .\[background\:radial-gradient\(_circle_at_85\%_20\%\,_rgba\(65\,_132\,_102\,_\.35\)\,_transparent_35\%_\)\,_\#123e30\] { background: radial-gradient(circle at 85% 20%, rgba(143, 208, 177, .13), transparent 38%), linear-gradient(115deg, var(--c-banner1), var(--c-banner2)) !important; }
  .\[background\:radial-gradient\(_circle_at_85\%_20\%\,_rgba\(65\,_132\,_102\,_\.35\)\,_transparent_35\%_\)\,_\#123e30\] .bg-white { background-color: var(--c-bannerbtn) !important; color: var(--c-bannerbtntext) !important; }
  .\[background\:radial-gradient\(_circle_at_85\%_20\%\,_rgba\(65\,_132\,_102\,_\.35\)\,_transparent_35\%_\)\,_\#123e30\] .bg-white:hover { background-color: var(--c-bannerbtnhover) !important; }
  .\[border\:1px_solid_\#d1dfd2\], .\[border\:1px_solid_\#dce5dc\], .\[border\:1px_solid_\#e2e9df\], .\[border\:1px_solid_\#e3e6df\], .\[border\:1px_solid_\#e4e0d7\], .\[border\:1px_solid_\#e7e3db\], .\[border\:1px_solid_\#e7e4dd\], .\[border-bottom\:1px_solid_\#dce6dc\], .\[border-bottom\:1px_solid_\#efede7\], .\[border-top\:1px_solid_\#e6e7df\], .\[border-top\:1px_solid_\#e9ede8\], .\[border-top\:1px_solid_\#eef0eb\], .\[border-top\:1px_solid_\#efede7\], .max-\[900px\]\:\[border\:1px_solid_\#e3e9e0\] { border-color: var(--c-line) !important; }
  .\[border\:1px_solid_\#d8e8dc\], .\[border-left\:2px_solid_\#d5e8dc\] { border-color: var(--c-greenline) !important; }
  .\[border\:3px_solid_\#fff\] { border-color: var(--c-card) !important; }
  .\[border-bottom\:1px_solid_\#14563c\] { border-color: var(--c-link) !important; }
  .\[border-top\:1px_solid_\#274138\] { border-color: rgba(255, 255, 255, .14) !important; }
  .c-mode-button { display: grid; place-items: center; flex: 0 0 auto; width: 40px; height: 40px; padding: 0; border: 1px solid var(--c-line); border-radius: 10px; background: var(--c-card); color: var(--c-body); cursor: pointer; }
  .c-mode-button:hover { background: var(--c-hover); }
  .c-mode-button:focus-visible { outline: 2px solid var(--c-link); outline-offset: 3px; }
  @media (width < 1101px) { .c-mode-button { width: 34px; height: 34px; margin: 0 -5px; } }
  @media (width < 1020px) { .c-mode-button { display: none; } }
  .c-mode-item { padding: 12px 13px; border: 0; border-radius: 8px; background: transparent; color: var(--c-link); font-family: inherit; font-size: 13px; font-weight: 600; text-align: left; cursor: pointer; }
  .c-mode-item:hover { background: var(--c-brandsoft); }
  .c-mode-button svg { width: 19px; height: 19px; fill: none; stroke: currentColor; stroke-width: 1.7; stroke-linecap: round; }
}
'@

function Test-ProjectFolder([string]$Path) {
    if (-not $Path) { return $false }
    return (Test-Path -LiteralPath (Join-Path $Path 'CivicSense.slnx')) -and
           (Test-Path -LiteralPath (Join-Path $Path $layout)) -and (Test-Path -LiteralPath (Join-Path $Path $front))
}

function Read-View([string]$Path) {
    $bytes = [IO.File]::ReadAllBytes($Path)
    $text = (New-Object Text.UTF8Encoding($false, $true)).GetString($bytes)
    $bom = $text.StartsWith([string][char]0xFEFF)
    if ($bom) { $text = $text.Substring(1) }
    $newLine = "`n"
    if ($text.Contains("`r`n")) { $newLine = "`r`n" }
    return @{ Text = $text; Bom = $bom; NewLine = $newLine }
}

function Save-View([string]$Path, $View) {
    [IO.File]::WriteAllText($Path, $View.Text, (New-Object Text.UTF8Encoding($View.Bom)))
}

# The block as whole lines, with the line endings of the file it goes into
function Get-Block([string]$Text, [string]$NewLine) {
    return $Text.Replace("`r`n", "`n").Replace("`n", $NewLine) + $NewLine
}

function Remove-Blocks($View, [string[]]$Blocks) {
    foreach ($block in $Blocks) { $View.Text = $View.Text.Replace((Get-Block $block $View.NewLine), '') }
}

# Puts the block on its own lines above the line that contains position $At
function Add-Block($View, [string]$Block, [int]$At) {
    $start = $View.Text.LastIndexOf("`n", $At) + 1
    $View.Text = $View.Text.Insert($start, (Get-Block $Block $View.NewLine))
}

function Find-Text($View, [string]$Text, [int]$From) {
    if ($From -lt 0) { return -1 }
    return $View.Text.IndexOf($Text, $From, [StringComparison]::Ordinal)
}

# --- Find the project -------------------------------------------------------
if (-not (Test-ProjectFolder $Project)) {
    $found = $null
    foreach ($start in @($PSScriptRoot, (Get-Location).ProviderPath)) {
        $folder = $start
        while ($folder -and -not $found) {
            if (Test-ProjectFolder $folder) { $found = $folder }
            $folder = Split-Path -Parent $folder
        }
    }
    if (-not $found) {
        throw "The CivicSense project was not found in '$Project'. Run the script again with -Project 'the folder that contains CivicSense.slnx'."
    }
    $Project = $found
}
$Project = (Resolve-Path -LiteralPath $Project).ProviderPath
$backups = Join-Path $Project 'ui-backups'
$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$layoutPath = Join-Path $Project $layout
$frontPath = Join-Path $Project $front
$cssPath = Join-Path $Project $cssFile
Write-Host "Project: $Project"

function Copy-ToBackup([string[]]$Files, [string]$Target) {
    foreach ($file in $Files) {
        $from = Join-Path $Project $file
        if (Test-Path -LiteralPath $from) {
            $to = Join-Path $Target $file
            New-Item -ItemType Directory -Path (Split-Path -Parent $to) -Force | Out-Null
            Copy-Item -LiteralPath $from -Destination $to -Force
        }
    }
}

# --- Undo -------------------------------------------------------------------
if ($Undo) {
    Copy-ToBackup @($layout, $front, $cssFile) (Join-Path $backups ($stamp + '_before-undo'))
    $view = Read-View $layoutPath
    Remove-Blocks $view @($link)
    Save-View $layoutPath $view
    $view = Read-View $frontPath
    Remove-Blocks $view @($link, $script, $button, $menuItem)
    Save-View $frontPath $view
    if (Test-Path -LiteralPath $cssPath) { Remove-Item -LiteralPath $cssPath -Force }
    Write-Host 'The new colours are removed. Your own design is as it was.' -ForegroundColor Green
    return
}

# --- Take out the earlier redesign, if it is there ----------------------------
if (Test-Path -LiteralPath (Join-Path $Project $oldCss)) {
    $folders = @()
    if (Test-Path -LiteralPath $backups) {
        $folders = @(Get-ChildItem -LiteralPath $backups -Directory |
            Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'files.txt') } |
            Sort-Object Name -Descending)
    }
    if ($folders.Count -eq 0) { throw "The earlier redesign is installed, but its backup was not found in $backups. Nothing was changed." }
    $old = @{}
    foreach ($folder in $folders) {
        foreach ($line in [IO.File]::ReadAllLines((Join-Path $folder.FullName 'files.txt'))) {
            if ($line.StartsWith('replaced ')) { $old[$line.Substring(9)] = Join-Path $folder.FullName $line.Substring(9) }
            if ($line.StartsWith('added ')) { $old[$line.Substring(6)] = '' }
        }
    }
    foreach ($file in $old.Keys) {
        if ($old[$file] -and -not (Test-Path -LiteralPath $old[$file])) { throw "A backup file is missing: $($old[$file]). Nothing was changed." }
    }
    Copy-ToBackup @($old.Keys) (Join-Path $backups ($stamp + '_redesign'))
    foreach ($file in $old.Keys) {
        $path = Join-Path $Project $file
        if ($old[$file]) { [IO.File]::WriteAllBytes($path, [IO.File]::ReadAllBytes($old[$file])) }
        elseif (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
    }
    foreach ($folder in $folders) { Rename-Item -LiteralPath (Join-Path $folder.FullName 'files.txt') -NewName 'files-restored.txt' }
    Write-Host 'The earlier redesign was removed and your original design is back.'
}

# --- Prepare both views in memory, so nothing is written if something is wrong --
$layoutView = Read-View $layoutPath
Remove-Blocks $layoutView @($link)
$frontView = Read-View $frontPath
Remove-Blocks $frontView @($link, $script, $button, $menuItem)
foreach ($pair in @(@($layoutView, $layout), @($frontView, $front))) {
    if ((Find-Text $pair[0] '</head>' 0) -lt 0) { throw "</head> was not found in $($pair[1]). Nothing was changed." }
    if ((Find-Text $pair[0] 'civicsense-colors.css' 0) -ge 0) { throw "$($pair[1]) already loads civicsense-colors.css in a line that was edited. Remove that line and run the script again. Nothing was changed." }
}
Add-Block $layoutView $link (Find-Text $layoutView '</head>' 0)
Add-Block $frontView ($link + "`n" + $script) (Find-Text $frontView '</head>' 0)

$at = Find-Text $frontView '@if (signedIn)' (Find-Text $frontView 'gap-[19px] ml-auto' 0)
if ($at -ge 0) { Add-Block $frontView $button $at } else { Write-Warning 'The front page header was changed, so its light/dark button was not added.' }
$at = Find-Text $frontView '</nav>' (Find-Text $frontView 'aria-label="Mobile navigation"' 0)
if ($at -ge 0) { Add-Block $frontView $menuItem $at } else { Write-Warning 'The phone menu was changed, so its light/dark item was not added.' }

# --- Save -------------------------------------------------------------------
$backup = Join-Path $backups ($stamp + '_colors')
Copy-ToBackup @($layout, $front, $cssFile) $backup
[IO.File]::WriteAllText($cssPath, $css.Replace("`r`n", "`n") + "`n", (New-Object Text.UTF8Encoding($false)))
Save-View $layoutPath $layoutView
Save-View $frontPath $frontView

Write-Host 'Done: the new light and dark colours are installed.' -ForegroundColor Green
Write-Host "Backup: $backup"
Write-Host 'Now build and start the project in Visual Studio, then press Ctrl+F5 in the browser.'
