/* =====================================================
   pwa.js — Service worker registration + install prompt
   Included by Views/Shared/_PwaHead.cshtml on every page.
   Install buttons use [data-pwa-install] and start hidden;
   they appear only when the browser offers an install.
===================================================== */
(function (window, document) {
    'use strict';

    /* ---------- Service worker ---------- */
    if ('serviceWorker' in navigator) {
        window.addEventListener('load', function () {
            navigator.serviceWorker.register('/sw.js', { scope: '/' }).catch(function (err) {
                // Registration is an enhancement; never let it break the app.
                console.warn('[pwa] Service worker registration failed:', err);
            });
        });
    }

    /* ---------- Install prompt ---------- */
    var promptEvent = null;

    function installButtons() {
        return document.querySelectorAll('[data-pwa-install]');
    }
    function showInstall(show) {
        installButtons().forEach(function (btn) { btn.hidden = !show; });
    }

    window.addEventListener('beforeinstallprompt', function (event) {
        event.preventDefault();
        promptEvent = event;
        showInstall(true);
    });

    window.addEventListener('appinstalled', function () {
        promptEvent = null;
        showInstall(false);
    });

    document.addEventListener('click', function (event) {
        var btn = event.target.closest ? event.target.closest('[data-pwa-install]') : null;
        if (!btn || !promptEvent) return;

        promptEvent.prompt();
        promptEvent.userChoice.then(function () {
            promptEvent = null;
            showInstall(false);
        }).catch(function () {
            promptEvent = null;
            showInstall(false);
        });
    });

    /* Already running as an installed app → never offer the button. */
    var standalone = (window.matchMedia && window.matchMedia('(display-mode: standalone)').matches)
        || window.navigator.standalone === true;
    if (standalone) showInstall(false);
})(window, document);
