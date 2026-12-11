/* =====================================================
   ExpenseTracker — Service worker
   Strategy:
     • navigations      → network first, offline.html fallback
                          (pages are private and never cached)
     • same-origin static → stale-while-revalidate
     • everything else  → network as usual (CDNs, POSTs, auth)
   Bump VERSION whenever PRECACHE changes so old caches are
   dropped on activate.
===================================================== */
'use strict';

var VERSION = 'v5';
var STATIC_CACHE = 'expense-tracker-static-' + VERSION;
var OFFLINE_URL = '/offline.html';

var PRECACHE = [
    OFFLINE_URL,
    '/css/themes.css',
    '/css/site.css',
    '/css/layout.css',
    '/js/themes.js',
    '/js/site.js',
    '/js/pwa.js',
    '/manifest.webmanifest',
    '/icons/icon-192.png',
    '/icons/icon-512.png',
    '/icons/favicon-32.png',
    '/logo/expense-tracker-logo.png',
    '/favicon.ico'
];

/* ---------- Install ---------- */
self.addEventListener('install', function (event) {
    event.waitUntil((async function () {
        var cache = await caches.open(STATIC_CACHE);
        // Best-effort: one missing file must not block the whole install.
        await Promise.all(PRECACHE.map(function (url) {
            return cache.add(url).catch(function () { /* ignore */ });
        }));
        await self.skipWaiting();
    })());
});

/* ---------- Activate ---------- */
self.addEventListener('activate', function (event) {
    event.waitUntil((async function () {
        var keys = await caches.keys();
        await Promise.all(keys.map(function (key) {
            if (key.indexOf('expense-tracker-static-') === 0 && key !== STATIC_CACHE) {
                return caches.delete(key);
            }
        }));
        await self.clients.claim();
    })());
});

/* ---------- Helpers ---------- */
function isStaticAsset(url) {
    if (/^\/(css|js|lib|icons)\//.test(url.pathname)) return true;
    return [
        '/manifest.webmanifest',
        '/favicon.ico',
        '/offline.html',
        '/logo/expense-tracker-logo.png'
    ].includes(url.pathname);
}

async function offlineFallback() {
    var cache = await caches.open(STATIC_CACHE);
    var cached = await cache.match(OFFLINE_URL);
    return cached || Response.error();
}

async function networkFirstNavigation(request) {
    try {
        return await fetch(request);
    } catch (err) {
        return offlineFallback();
    }
}

async function staleWhileRevalidate(request, event) {
    var cache = await caches.open(STATIC_CACHE);
    var cached = await cache.match(request);

    var network = fetch(request).then(function (response) {
        // 206 partials (range requests) cannot be cached; skip them safely.
        var cacheControl = response && response.headers.get('Cache-Control') || '';
        if (response && response.ok && response.status !== 206
            && !/private|no-store/i.test(cacheControl)) {
            cache.put(request, response.clone()).catch(function () { /* ignore */ });
        }
        return response;
    }).catch(function () { return null; });

    if (cached) {
        event.waitUntil(network);
        return cached;
    }
    var fresh = await network;
    return fresh || Response.error();
}

/* ---------- Fetch ---------- */
self.addEventListener('fetch', function (event) {
    var request = event.request;
    if (request.method !== 'GET') return;

    var url;
    try { url = new URL(request.url); } catch (e) { return; }

    // Third-party requests (fonts, CDNs) go straight to the network.
    if (url.origin !== self.location.origin) return;
    // Never let the worker cache itself or its update checks.
    if (url.pathname === '/sw.js') return;

    if (request.mode === 'navigate') {
        event.respondWith(networkFirstNavigation(request));
        return;
    }

    if (isStaticAsset(url)) {
        event.respondWith(staleWhileRevalidate(request, event));
    }
});

/* ---------- Update handshake ---------- */
self.addEventListener('message', function (event) {
    if (event.data && event.data.type === 'SKIP_WAITING') {
        self.skipWaiting();
    }
});
