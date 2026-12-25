const CACHE = "lisp-lab-shell-v12";
const SCOPE = new URL(self.registration.scope);
const ASSETS = [
  "./", "./app.css?v=10", "./app.mjs?v=10", "./connection.mjs", "./docs.mjs", "./primary-editor.mjs",
  "./editor.mjs?v=7", "./session-api.mjs?v=3", "./ui.mjs", "./workspace.mjs?v=5",
  "./vendor/editor.css?v=2", "./vendor/editor.js?v=2", "./manifest.webmanifest",
  "./icon-192.png", "./icon-512.png",
].map(path => new URL(path, SCOPE).href);
const ASSET_URLS = new Set(ASSETS);

self.addEventListener("install", event => {
  event.waitUntil(caches.open(CACHE).then(cache => cache.addAll(ASSETS)));
});

self.addEventListener("activate", event => {
  event.waitUntil((async () => {
    const names = await caches.keys();
    await Promise.all(names.filter(name => name.startsWith("lisp-lab-shell-") && name !== CACHE)
      .map(name => caches.delete(name)));
    await self.clients.claim();
  })());
});

self.addEventListener("fetch", event => {
  if (event.request.method !== "GET") return;
  const url = new URL(event.request.url);
  const navigation = event.request.mode === "navigate"
    && (url.href === SCOPE.href || url.href === new URL("index.html", SCOPE).href);
  if (!navigation && !ASSET_URLS.has(url.href)) return;
  event.respondWith((async () => {
    const cache = await caches.open(CACHE);
    let response;
    try {
      response = await fetch(event.request, { cache: "no-cache" });
    } catch (error) {
      const cached = await cache.match(navigation ? SCOPE.href : event.request);
      if (cached) return cached;
      throw error;
    }
    if (response.ok) {
      try {
        await cache.put(navigation ? SCOPE.href : event.request, response.clone());
      } catch (error) {
        console.error("Could not update the offline shell cache:", error);
      }
    }
    return response;
  })());
});
