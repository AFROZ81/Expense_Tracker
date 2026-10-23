/* =====================================================
   themes.js — Theme controller
   The ONE home for the theme list. Components never read
   a theme id to choose a colour; they consume tokens that
   the active [data-theme] block sets.

   Mirrors wwwroot/Views/Shared/_ThemePrePaint.cshtml —
   keep both in sync (THEMES below vs. the pre-paint map).

   Identity colours are the exact split-circle pairs:
       light      #F4F8FA / #0F6B76
       parchment  #F0E9D8 / #8A5A2B
       dark       #2E3949 / #5B9CF5
       onyx       #000000 / #4DB8F5
===================================================== */
(function (window, document) {
    'use strict';

    /* ---------- Registry (single source of truth) ---------- */
    var THEMES = {
        light: {
            id: 'light', label: 'Light', family: 'light',
            blurb: 'Cool daylight with a teal accent',
            swatch: ['#F4F8FA', '#0F6B76'], themeColor: '#F4F8FA'
        },
        parchment: {
            id: 'parchment', label: 'Parchment', family: 'light',
            blurb: 'Warm paper, flat and easy on the eyes',
            swatch: ['#F0E9D8', '#8A5A2B'], themeColor: '#F0E9D8'
        },
        dark: {
            id: 'dark', label: 'Dark', family: 'dark',
            blurb: 'Slate navy with a cornflower accent',
            swatch: ['#2E3949', '#5B9CF5'], themeColor: '#232C37'
        },
        onyx: {
            id: 'onyx', label: 'Onyx', family: 'dark',
            blurb: 'Pure black, maximum contrast (AAA)',
            swatch: ['#000000', '#4DB8F5'], themeColor: '#000000'
        }
    };
    var THEME_IDS = Object.keys(THEMES);
    var DEFAULT_BY_FAMILY = { light: 'light', dark: 'dark' };
    var STORAGE_KEY = 'theme';
    var LEGACY_MAP = { daylight: 'light', midnight: 'dark' }; // pre-existing user choices

    /* ---------- Storage (defensive) ---------- */
    function normalize(raw) {
        if (!raw) return null;
        if (THEMES[raw]) return raw;
        if (LEGACY_MAP[raw]) return LEGACY_MAP[raw];
        return null;
    }
    function readStored() {
        try { return normalize(localStorage.getItem(STORAGE_KEY)); }
        catch (e) { return null; }
    }
    function writeStored(id) { try { localStorage.setItem(STORAGE_KEY, id); } catch (e) {} }
    function clearStored() { try { localStorage.removeItem(STORAGE_KEY); } catch (e) {} }

    /* ---------- Media queries ---------- */
    var mqDark = window.matchMedia ? window.matchMedia('(prefers-color-scheme: dark)') : null;
    var mqContrast = window.matchMedia ? window.matchMedia('(prefers-contrast: more)') : null;
    var mqReduce = window.matchMedia ? window.matchMedia('(prefers-reduced-motion: reduce)') : null;

    function systemFamily() { return (mqDark && mqDark.matches) ? 'dark' : 'light'; }
    function systemTheme() {
        if (mqContrast && mqContrast.matches) return 'onyx';
        return DEFAULT_BY_FAMILY[systemFamily()];
    }

    /* ---------- Apply ---------- */
    function apply(id, silent) {
        var theme = THEMES[id] || THEMES.light;
        var root = document.documentElement;

        if (!silent && (!mqReduce || !mqReduce.matches)) {
            root.classList.add('theme-transition');
            window.clearTimeout(apply._t);
            apply._t = window.setTimeout(function () {
                root.classList.remove('theme-transition');
            }, 320);
        }

        root.dataset.theme = theme.id;                            // identity → token overrides
        root.classList.toggle('dark', theme.family === 'dark');   // family hook
        root.classList.toggle('light', theme.family === 'light');
        root.setAttribute('data-bs-theme', theme.family);         // Bootstrap colour mode

        var meta = document.querySelector('meta[name="theme-color"]');
        if (!meta) {
            meta = document.createElement('meta');
            meta.name = 'theme-color';
            document.head.appendChild(meta);
        }
        meta.setAttribute('content', theme.themeColor);

        window.dispatchEvent(new CustomEvent('themechange', { detail: { id: theme.id } }));
    }

    /* ---------- Public resolution ---------- */
    function currentId() {
        var s = readStored();
        return s || systemTheme();
    }
    function isExplicit() { return readStored() !== null; }

    function select(id) {
        if (THEME_IDS.indexOf(id) === -1) return;
        writeStored(id);
        apply(id);
        syncAll();
    }
    function useSystem() {
        clearStored();
        apply(systemTheme());
        syncAll();
    }

    /* ---------- Live OS tracking (only while no explicit choice) ---------- */
    function onSystemChange() {
        if (isExplicit()) return;
        apply(systemTheme());
        syncAll();
    }
    if (mqDark) { mqDark.addEventListener ? mqDark.addEventListener('change', onSystemChange) : mqDark.addListener(onSystemChange); }
    if (mqContrast) { mqContrast.addEventListener ? mqContrast.addEventListener('change', onSystemChange) : mqContrast.addListener(onSystemChange); }

    /* =====================================================
       Picker UI — one styled pill for the whole app
       mount point: <div data-theme-swatches></div>
       optional:    data-theme-open  → starts expanded and
                    stays expanded after a pick (settings)
    ===================================================== */
    var uid = 0;
    var CHECK_SVG =
        '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="3.6" ' +
        'stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M20 6 9 17l-5-5"/></svg>';

    function setOpen(el, open) {
        el.classList.toggle('open', open);
        var trigger = el.querySelector('.theme-picker__trigger');
        if (trigger) trigger.setAttribute('aria-expanded', String(open));
    }
    function closeAll(except) {
        document.querySelectorAll('.theme-picker.open').forEach(function (el) {
            if (el !== except && !el.hasAttribute('data-theme-open')) setOpen(el, false);
        });
    }

    function buildPicker(container) {
        if (!container || container.dataset.themeReady === 'true') return;
        container.dataset.themeReady = 'true';
        container.classList.add('theme-picker');
        container.innerHTML = '';

        var persistent = container.hasAttribute('data-theme-open');
        var panelId = 'theme-picker-panel-' + (++uid);

        var panel = document.createElement('div');
        panel.className = 'theme-picker__panel';
        panel.id = panelId;
        panel.setAttribute('role', 'group');
        panel.setAttribute('aria-label', 'Colour theme');

        THEME_IDS.forEach(function (id) {
            var t = THEMES[id];
            var b = document.createElement('button');
            b.type = 'button';
            b.className = 'theme-picker__dot';
            b.dataset.themeId = id;
            b.style.setProperty('--sw-surface', t.swatch[0]);
            b.style.setProperty('--sw-accent', t.swatch[1]);
            b.setAttribute('aria-label', t.label);
            b.setAttribute('title', t.label + ' — ' + t.blurb);
            b.setAttribute('aria-pressed', 'false');
            b.innerHTML = '<span class="theme-picker__check" aria-hidden="true">' + CHECK_SVG + '</span>';
            b.addEventListener('click', function () {
                select(id);
                closeAll(persistent ? container : null);
            });
            panel.appendChild(b);
        });

        var auto = document.createElement('button');
        auto.type = 'button';
        auto.className = 'theme-picker__dot theme-picker__dot--system';
        auto.dataset.action = 'system';
        auto.setAttribute('aria-label', 'Use system setting');
        auto.setAttribute('title', 'Follow my system appearance');
        auto.setAttribute('aria-pressed', 'false');
        auto.innerHTML = '<i data-lucide="monitor" aria-hidden="true"></i>';
        auto.addEventListener('click', function () {
            useSystem();
            closeAll(persistent ? container : null);
        });
        panel.appendChild(auto);

        var trigger = document.createElement('button');
        trigger.type = 'button';
        trigger.className = 'theme-picker__trigger';
        trigger.setAttribute('aria-label', 'Choose theme');
        trigger.setAttribute('aria-haspopup', 'true');
        trigger.setAttribute('aria-controls', panelId);
        trigger.setAttribute('aria-expanded', 'false');
        trigger.innerHTML = '<i data-lucide="palette" aria-hidden="true"></i>';
        trigger.addEventListener('click', function (e) {
            e.stopPropagation();
            var open = !container.classList.contains('open');
            closeAll(container);
            setOpen(container, open);
        });

        // Panel first, trigger second → the row expands leftward (right-anchored).
        container.appendChild(panel);
        container.appendChild(trigger);

        if (persistent) setOpen(container, true);
        syncPickers();
        if (window.lucide) window.lucide.createIcons();
    }

    function syncPickers() {
        var active = currentId();
        var explicit = isExplicit();

        document.querySelectorAll('.theme-picker').forEach(function (el) {
            el.querySelectorAll('.theme-picker__dot[data-theme-id]').forEach(function (dot) {
                var on = explicit && dot.dataset.themeId === active;
                dot.setAttribute('aria-pressed', String(on));
            });
            var sys = el.querySelector('.theme-picker__dot[data-action="system"]');
            if (sys) sys.setAttribute('aria-pressed', String(!explicit));
        });
    }

    function syncAll() { syncPickers(); }

    /* ---------- Drift guard (dev only)
       Confirms the pre-paint script set the same family the registry would. */
    function driftGuard() {
        try {
            var preloaded = document.documentElement.dataset.theme;
            if (preloaded && !normalize(preloaded)) {
                console.warn('[themes] pre-paint set unknown theme "' + preloaded + '" — registry and _ThemePrePaint are out of sync.');
            }
        } catch (e) {}
    }

    /* ---------- Init ---------- */
    function init() {
        driftGuard();
        document.querySelectorAll('[data-theme-swatches]').forEach(buildPicker);
        // Collapse any open picker on outside click or Escape.
        document.addEventListener('click', function (e) {
            var inside = e.target.closest ? e.target.closest('.theme-picker') : null;
            if (!inside) closeAll(null);
        });
        document.addEventListener('keydown', function (e) {
            if (e.key === 'Escape') closeAll(null);
        });
        apply(currentId(), true); // reconcile Bootstrap attrs + meta (no first-paint fade)
    }

    window.ThemeController = {
        init: init,
        select: select,
        useSystem: useSystem,
        current: currentId,
        THEMES: THEMES,
        THEME_IDS: THEME_IDS
    };

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
    } else {
        init();
    }
})(window, document);
