// BBG MOTORRAD service worker: shows push notifications (SOS alerts) and opens the live map on tap.
// It lives at _content/BBG.Web.UI/ and controls no pages; push needs no page scope.
const siteRoot = new URL("../../", self.location).href;
const icon = new URL("brand/bbg-motorrad-patch.png", self.location).href;

self.addEventListener("install", () => self.skipWaiting());
self.addEventListener("activate", event => event.waitUntil(self.clients.claim()));

// An unanswered SOS (data.ring) sounds every 2 seconds. A web page can't play an alarm while it is closed, so each
// sound is the notification shown afresh; the server pushes again every 10 seconds until someone responds.
const ringEvery = 2000, ringsPerPush = 5;
const latest = new Map(); // tag -> the newest push for that alert; an older one stops ringing

const wait = ms => new Promise(resolve => setTimeout(resolve, ms));
const shown = tag => self.registration.getNotifications({ tag });

/** The rider already has this alert's page open in front of them. */
async function looking(link) {
    const windows = await self.clients.matchAll({ type: "window", includeUncontrolled: true });
    return windows.some(w => w.focused && w.url === new URL(link, siteRoot).href);
}

async function alertRider(data) {
    const sos = data.category === "SosRaised", tag = data.tag, link = data.link || "";
    const turn = {};
    if (tag) latest.set(tag, turn);
    const ring = data.ring === true && !!tag;
    const seen = ring && await looking(link);

    for (let i = 0; i < (ring && !seen ? ringsPerPush : 1); i++) {
        if (i > 0) {
            await wait(ringEvery);
            // A newer push took over (someone responded), or the rider tapped or dismissed it: this round is done.
            if (latest.get(tag) !== turn || (await shown(tag)).length === 0) return;
        }
        // Closed first: a replaced notification may stay silent, a new one never does.
        if (ring && !seen) for (const old of await shown(tag)) old.close();
        await self.registration.showNotification(data.title || "BBG MOTORRAD", {
            body: data.body || "",
            icon,
            tag,                           // a later message for the same alert replaces this one
            renotify: sos && !seen && !!tag,
            silent: seen || undefined,
            requireInteraction: sos,       // an SOS stays on screen until dismissed
            vibrate: sos && !seen ? [500, 200, 500] : undefined,
            data: { link }
        });
    }
}

self.addEventListener("push", event => {
    let data;
    try { data = event.data.json(); } catch { data = { title: "BBG MOTORRAD", body: event.data ? event.data.text() : "" }; }
    event.waitUntil(alertRider(data));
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
