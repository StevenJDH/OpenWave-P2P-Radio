---
layout: null
---
/**
 * A2HS Service Worker for a GitHub Pages Site
 *
 * Features:
 * - Pre-caches core assets listed in ASSETS during install to guarantee offline availability.
 * - Runtime caching restricted to predefined public URLs, excluding invitations and station names.
 * - Implements Stale-While-Revalidate pattern: serves cached responses immediately, and updates cache in background.
 * - Eager update strategy: skipWaiting() + clients.claim() ensures new SW activates and controls pages immediately.
 * - Automatically removes old project-specific caches during activation, keeping only the current CACHE version.
 * - Handles fetch safely: clones responses before caching, ignores non-HTTP(S) requests, provides offline fallback.
 */
 
const CACHE_PREFIX = "openwave-p2p-radio:";
const REVISION = {{ site.github.build_revision | default: site.time | jsonify }};
const CACHE = `${CACHE_PREFIX}${REVISION}`;

// Both pages and the QR encoder must work offline, even before the first QR request.
const ASSETS = [
  "./",
  "listen/",
  "assets/css/site.css",
  "assets/images/openwave-logo.png",
  "assets/icons/favicon.ico",
  "assets/icons/favicon-16.png",
  "assets/icons/favicon-32.png",
  "assets/icons/favicon-180.png",
  "assets/icons/favicon-192.png",
  "assets/icons/favicon-512.png",
  "assets/icons/site.webmanifest",
  "assets/icons/browserconfig.xml",
  "assets/js/home.mjs",
  "assets/js/listen.mjs",
  "assets/js/invitation.mjs",
  "assets/js/share-link.mjs",
  "assets/js/qr-code.mjs",
  "assets/js/lib/lean-qr.min.mjs",
  "assets/js/sw-register.mjs"
].map(path => new URL(path, self.registration.scope).href);

async function install() {
  const cache = await caches.open(CACHE);
  await cache.addAll(ASSETS.map(url => new Request(url, { cache: "reload" })));
  await self.skipWaiting();
}

async function activate() {
  const names = await caches.keys();
  const outdated = names.filter(name => name.startsWith(CACHE_PREFIX) && name !== CACHE);
  await Promise.all(outdated.map(name => caches.delete(name)));
  await self.clients.claim();
}

self.addEventListener("install", event => event.waitUntil(install()));
self.addEventListener("activate", event => event.waitUntil(activate()));

self.addEventListener("fetch", event => {
  const { request } = event;
  if (request.method !== "GET" || request.headers.has("range")) return;

  // Only store public site URLs. Never put invitations or station names into cache keys.
  const url = new URL(request.url);
  url.hash = "";
  url.pathname = url.pathname.replace(/\/index\.html$/, "/");
  if (!ASSETS.includes(url.href)) return;

  const cached = caches.match(url.href, { cacheName: CACHE });
  const refresh = fetchAndCache(url.href);
  event.waitUntil(refresh);
  event.respondWith(cached.then(response => response || refresh, () => refresh));
});

async function fetchAndCache(url) {
  let response;
  try {
    response = await fetch(url);
  } catch {
    return Response.error();
  }
  if (response.status === 200 && !response.redirected) {
    try {
      const cache = await caches.open(CACHE);
      await cache.put(url, response.clone());
    } catch (error) {
      console.warn("Could not update the offline cache", error);
    }
  }
  return response;
}
