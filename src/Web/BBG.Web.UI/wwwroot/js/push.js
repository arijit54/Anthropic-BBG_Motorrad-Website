// Web Push for the website (Notifications API + Push API + our service worker).
const workerUrl = new URL("../push-sw.js", import.meta.url);
const scope = new URL("./", workerUrl).pathname;

const supported = () => "serviceWorker" in navigator && "PushManager" in window && "Notification" in window && window.isSecureContext;

const base64url = buffer => btoa(String.fromCharCode(...new Uint8Array(buffer))).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
function keyBytes(base64) {
    const padded = (base64 + "===".slice((base64.length + 3) % 4)).replace(/-/g, "+").replace(/_/g, "/");
    return Uint8Array.from(atob(padded), c => c.charCodeAt(0));
}
const toRegistration = s => ({ platform: "webpush", token: s.endpoint, p256dh: base64url(s.getKey("p256dh")), auth: base64url(s.getKey("auth")) });

async function existingSubscription() {
    const registration = await navigator.serviceWorker.getRegistration(scope);
    registration?.update().catch(() => { }); // phones that turned alerts on earlier get the newest worker
    return registration ? await registration.pushManager.getSubscription() : null;
}

// navigator.serviceWorker.ready never resolves here (the worker controls no page), so wait for activation ourselves.
async function activeRegistration() {
    const registration = await navigator.serviceWorker.register(workerUrl.href, { scope });
    const worker = registration.installing || registration.waiting;
    if (!registration.active && worker) {
        await new Promise(resolve => worker.addEventListener("statechange", () => { if (worker.state === "activated") resolve(); }));
    }
    return registration;
}

// iPhone and iPad only receive web push in a web app opened from the Home Screen (iOS 16.4 and later).
const iosBrowserTab = () => document.documentElement.classList.contains("ios") && !document.documentElement.classList.contains("home-screen");

export function permission() {
    if (!supported()) return iosBrowserTab() ? "home-screen" : "unsupported";
    return Notification.permission === "default" ? "prompt" : Notification.permission; // granted | denied
}

export async function current() {
    if (!supported()) return null;
    const subscription = await existingSubscription();
    return subscription ? toRegistration(subscription) : null;
}

export async function subscribe(publicKey) {
    if (!supported()) return { problem: "This browser can't receive alerts." };
    if (!publicKey) return { problem: "SOS alerts aren't switched on for the club yet." };
    const answer = Notification.permission === "granted" ? "granted" : await Notification.requestPermission();
    if (answer !== "granted") return { problem: answer === "denied" ? "Notifications are blocked for this site." : "Alerts stay off until you allow notifications." };
    try {
        const registration = await activeRegistration();
        const key = keyBytes(publicKey);
        let subscription = await registration.pushManager.getSubscription();
        if (subscription && subscription.options.applicationServerKey
            && base64url(subscription.options.applicationServerKey) !== base64url(key)) {
            await subscription.unsubscribe(); // the server's key changed
            subscription = null;
        }
        subscription ??= await registration.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: key });
        return { registration: toRegistration(subscription) };
    } catch (e) {
        return { problem: "Alerts could not be turned on in this browser (" + (e && e.message || e) + ")." };
    }
}

export async function unsubscribe() {
    const subscription = supported() ? await existingSubscription() : null;
    if (subscription) await subscription.unsubscribe();
}

export function listen(callbacks) {
    if (!("serviceWorker" in navigator)) return;
    navigator.serviceWorker.addEventListener("message", e => {
        if (e.data && e.data.type === "bbg-open") callbacks.invokeMethodAsync("Open", e.data.link || "");
    });
    navigator.serviceWorker.startMessages();
}
