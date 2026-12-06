// Browser GPS for the live map. Positions go to .NET as GeoFix objects.
const options = { enableHighAccuracy: true, maximumAge: 5000, timeout: 30000 };
let wakeLock = null;
let watching = 0;

function toFix(p) {
    const c = p.coords;
    const finite = v => (typeof v === "number" && Number.isFinite(v) ? v : null);
    const speed = finite(c.speed);
    return {
        latitude: c.latitude,
        longitude: c.longitude,
        speedKmh: speed === null ? null : Math.min(speed * 3.6, 400),
        headingDegrees: finite(c.heading) === null ? null : c.heading % 360,
        accuracyMetres: finite(c.accuracy),
        recordedAt: new Date(p.timestamp).toISOString()
    };
}

function describe(error) {
    switch (error.code) {
        case 1: return "Location permission was denied. Allow it in your browser's site settings to share your position.";
        case 2: return "Your position is unavailable right now. Check that location is switched on.";
        default: return "Still waiting for a GPS fix…";
    }
}

// Keep the screen on while sharing (phone on the handlebar). Browsers drop the lock when the tab is hidden.
async function holdScreen() {
    try { if (watching > 0 && "wakeLock" in navigator && !wakeLock) wakeLock = await navigator.wakeLock.request("screen"); }
    catch { /* not allowed now: fine */ }
    if (wakeLock) wakeLock.addEventListener("release", () => { wakeLock = null; }, { once: true });
}
document.addEventListener("visibilitychange", () => { if (document.visibilityState === "visible") holdScreen(); });

export function current(timeoutMs) {
    return new Promise(resolve => {
        if (!("geolocation" in navigator)) return resolve(null);
        navigator.geolocation.getCurrentPosition(p => resolve(toFix(p)), () => resolve(null),
            { enableHighAccuracy: true, maximumAge: 30000, timeout: timeoutMs });
    });
}

export function watch(callbacks) {
    if (!("geolocation" in navigator)) {
        callbacks.invokeMethodAsync("OnError", "This browser cannot share its location.");
        return -1;
    }
    watching++;
    holdScreen();
    return navigator.geolocation.watchPosition(
        p => callbacks.invokeMethodAsync("OnFix", toFix(p)),
        e => callbacks.invokeMethodAsync("OnError", describe(e)),
        options);
}

export function clear(id) {
    if (id < 0) return;
    navigator.geolocation.clearWatch(id);
    watching = Math.max(0, watching - 1);
    if (watching === 0 && wakeLock) { wakeLock.release(); wakeLock = null; }
}
