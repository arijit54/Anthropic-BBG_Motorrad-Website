// Lets the website (and the iPhone Home Screen app) open without signal. Push notifications have their own worker
// (_content/BBG.Web.UI/push-sw.js); this one only answers page loads and their files. API calls never pass through it.
//
// With signal the network always wins for anything that can change, so a new release shows at once. The copy of the
// site is replaced as a whole, once a page has fully loaded: a load cut off half-way never breaks the copy that works.
const SITE = "bbg-site-v1", TILES = "bbg-tiles-v1", FONTS = "bbg-fonts-v1";
const SHELL = new URL("index.html", self.registration.scope).href;
const patience = 4000;                                   // a signal too weak to answer by then counts as none
const tileDays = 7, maxTiles = 1500;

const fingerprinted = path => /\.[a-z0-9]{10}\.[a-z0-9.]+$/.test(path);
const siteFile = path => /\.(js|css|wasm|dat|json|webmanifest|woff2?|png|svg|ico)$/.test(path);
const tile = url => /\/\d+\/\d+\/\d+(@2x)?\.png$/.test(url.pathname);

self.addEventListener("install", () => self.skipWaiting());
self.addEventListener("activate", event => event.waitUntil(self.clients.claim()));

self.addEventListener("fetch", event => {
    const request = event.request, url = new URL(request.url);
    if (request.method !== "GET" || request.headers.has("range")) return;
    if (url.origin === self.location.origin) {
        if (request.mode === "navigate") event.respondWith(page(request));
        else if (siteFile(url.pathname)) event.respondWith(fingerprinted(url.pathname) ? cacheFirst(SITE, request) : networkFirst(request));
    } else if (url.host === "fonts.googleapis.com" || url.host === "fonts.gstatic.com") {
        event.respondWith(cacheFirst(FONTS, request));
    } else if (request.destination === "image" && tile(url)) {
        event.respondWith(mapTile(event));
    }
});

self.addEventListener("message", event => {
    if (event.data?.type === "bbg-keep-site") event.waitUntil(keepSite(event.data.files));
});

/** The network's answer, or a rejection once it takes too long. The request itself goes on. */
const inTime = answer => Promise.race([answer, new Promise((_, no) => setTimeout(() => no(new Error("too slow")), patience))]);

async function page(request) {
    const cache = await caches.open(SITE), saved = await cache.match(SHELL);
    if (!saved) return fetch(request);
    try { return await inTime(fetch(request)); }
    catch { return saved; }
}

async function networkFirst(request) {
    const cache = await caches.open(SITE), saved = await cache.match(request.url);
    const answer = fetch(request).then(async r => { if (r.ok && !r.redirected) await cache.put(request.url, r.clone()); return r; });
    if (!saved) return answer;
    try { return await inTime(answer); }
    catch { answer.catch(() => { }); return saved; }
}

async function cacheFirst(name, request) {
    const cache = await caches.open(name), saved = await cache.match(request.url);
    if (saved) return saved;
    // Fonts: asked for in the open, because a hidden ("opaque") answer can't be checked or kept sensibly.
    const answer = await (name === FONTS ? fetch(request.url, { credentials: "omit" }) : fetch(request));
    if (answer.ok) await cache.put(request.url, answer.clone());
    return answer;
}

/** Map pieces the rider has looked at, for a week. Nothing is fetched ahead: OpenStreetMap doesn't allow bulk downloads. */
async function mapTile(event) {
    const url = event.request.url, cache = await caches.open(TILES), saved = await cache.match(url);
    const age = saved ? Date.now() - Number(saved.headers.get("x-saved")) : Infinity;
    if (age < tileDays * 864e5) return saved;
    try {
        const answer = await fetch(url, { mode: "cors", credentials: "omit" });
        if (!answer.ok) return saved ?? answer;
        const headers = new Headers({ "content-type": answer.headers.get("content-type") ?? "image/png", "x-saved": Date.now() });
        const body = await answer.blob();
        event.waitUntil(cache.put(url, new Response(body, { headers })).then(() => trim(cache)).catch(() => { }));
        return new Response(body, { headers });
    } catch {
        return saved ?? fetch(event.request);
    }
}

async function trim(cache) {
    if (Math.random() > 0.02) return;
    const keys = await cache.keys();                     // oldest first
    for (const key of keys.slice(0, Math.max(0, keys.length - maxTiles))) await cache.delete(key);
}

/** A page has fully loaded: keep every file it used, then the page itself, then drop the previous release's files. */
async function keepSite(files) {
    const cache = await caches.open(SITE);
    const wanted = files.map(f => new URL(f)).filter(u => u.origin === self.location.origin && siteFile(u.pathname));
    const missing = [];
    for (const u of wanted) if (!await cache.match(u.href)) missing.push(u.href);
    for (let i = 0; i < missing.length; i += 8) await Promise.all(missing.slice(i, i + 8).map(async f => {
        const answer = await fetch(f);
        if (!answer.ok) throw new Error(f);
        await cache.put(f, answer);
    }));

    const shell = await fetch(SHELL, { cache: "no-cache" });
    const html = await shell.clone().text();
    const start = wanted.map(u => u.pathname).find(p => /\/blazor\.webassembly\.[^/]*js$/.test(p));
    // A release went out while this page was open: its files are not here yet. The next visit keeps it.
    if (!shell.ok || !start || !html.includes(start.replace(/^\//, ""))) return;
    await cache.put(SHELL, shell);

    const keep = new Set(wanted.map(u => u.href));
    for (const key of await cache.keys())
        if (fingerprinted(new URL(key.url).pathname) && !keep.has(key.url)) await cache.delete(key);
}
