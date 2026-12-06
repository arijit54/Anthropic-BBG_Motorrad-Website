// BBG MOTORRAD service worker: shows push notifications (SOS alerts) and opens the live map on tap.
// It lives at _content/BBG.Web.UI/ and controls no pages; push needs no page scope.
const siteRoot = new URL("../../", self.location).href;
const icon = new URL("brand/bbg-motorrad-patch.png", self.location).href;

self.addEventListener("install", () => self.skipWaiting());
self.addEventListener("activate", event => event.waitUntil(self.clients.claim()));

self.addEventListener("push", event => {
    let data;
    try { data = event.data.json(); } catch { data = { title: "BBG MOTORRAD", body: event.data ? event.data.text() : "" }; }
    const sos = data.category === "SosRaised";
    event.waitUntil(self.registration.showNotification(data.title || "BBG MOTORRAD", {
        body: data.body || "",
        icon,
        tag: data.tag,                 // a later message for the same alert replaces this one
        renotify: sos,                 // ...and an SOS alerts again even when it replaces
        requireInteraction: sos,       // an SOS stays on screen until dismissed
        vibrate: sos ? [500, 200, 500, 200, 900] : undefined,
        data: { link: data.link || "" }
    }));
});

self.addEventListener("notificationclick", event => {
    event.notification.close();
    const link = (event.notification.data && event.notification.data.link) || "";
    const url = new URL(link, siteRoot).href;
    event.waitUntil((async () => {
        const windows = await self.clients.matchAll({ type: "window", includeUncontrolled: true });
        const open = windows.find(w => w.url.startsWith(siteRoot));
        if (open) {
            open.postMessage({ type: "bbg-open", link });   // the page navigates inside the app
            try { await open.focus(); } catch { /* focusing can be refused; the page has navigated anyway */ }
        } else {
            await self.clients.openWindow(url);
        }
    })());
});
