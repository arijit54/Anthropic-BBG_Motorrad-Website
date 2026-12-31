// Records a ride in the browser: about one GPS reading a second, written to the browser's own database every few
// seconds so a closed page loses next to nothing. Browsers stop the GPS when the screen goes off, so it is kept on.
const NAME = "bbg-ride-tape", EVERY = 10;
let db = null, info = null, fixes = null, saved = 0, watchId = null, lock = null, problem = null, ticks = 0;

const done = request => new Promise((ok, no) => { request.onsuccess = () => ok(request.result); request.onerror = () => no(request.error); });

async function open() {
    if (db) return db;
    const request = indexedDB.open(NAME, 1);
    request.onupgradeneeded = () => { request.result.createObjectStore("info"); request.result.createObjectStore("fixes", { autoIncrement: true }); };
    db = await done(request);
    db.onclose = () => { db = null; }; // iPhones close it now and then
    return db;
}

const store = async (name, mode) => (await open()).transaction(name, mode).objectStore(name);

async function load() {
    if (fixes) return;
    let kept = [];
    try {
        info = await done((await store("info", "readonly")).get("ride")) ?? null;
        kept = (await done((await store("fixes", "readonly")).getAll())).flat();
    } catch { /* private browsing: the ride lives as long as the page */ }
    fixes = kept;
    saved = kept.length;
}

async function save() {
    if (!fixes || saved === fixes.length) return;
    const from = saved, part = fixes.slice(from);
    saved = fixes.length;
    try { await done((await store("fixes", "readwrite")).add(part)); }
    catch { db = null; if (saved === from + part.length) saved = from; } // with the next ones
}

const number = v => (typeof v === "number" && Number.isFinite(v) ? v : null);

function onFix(p) {
    const c = p.coords, speed = number(c.speed), heading = number(c.heading), last = fixes[fixes.length - 1];
    problem = null;
    if (last && p.timestamp <= last[0]) return;
    fixes.push([Math.round(p.timestamp), c.latitude, c.longitude, speed === null || speed < 0 ? null : speed * 3.6,
        heading === null || heading < 0 ? null : heading % 360, number(c.accuracy), number(c.altitude)]);
    if (++ticks % EVERY === 0) save();
}

function onError(e) {
    problem = e.code === 1 ? "Location is switched off for BBG Motorrad. Allow it in your phone's settings to record."
        : e.code === 2 ? "No GPS right now. Check that location is switched on." : "Waiting for the GPS…";
}

async function keepScreenOn() {
    if (watchId === null || lock || !("wakeLock" in navigator) || document.visibilityState !== "visible") return;
    try {
        lock = await navigator.wakeLock.request("screen");
        lock.addEventListener("release", () => { lock = null; }, { once: true });
        if (watchId === null) lock.release();
    } catch { /* battery saver: the rider keeps it on */ }
}
document.addEventListener("visibilitychange", () => { save(); keepScreenOn(); });
addEventListener("pagehide", () => save());

export async function state() {
    await load();
    return info && { ...info, running: watchId !== null, problem };
}

export async function start(rideId, memberId) {
    if (!("geolocation" in navigator)) return "This browser has no GPS.";
    await load();
    if (info?.rideId !== rideId) {
        await clear();
        info = { rideId, memberId };
        fixes = [];
        try { await done((await store("info", "readwrite")).put(info, "ride")); } catch { /* as above */ }
    }
    if (watchId === null) {
        problem = null;
        watchId = navigator.geolocation.watchPosition(onFix, onError, { enableHighAccuracy: true, maximumAge: 0, timeout: 30000 });
        keepScreenOn();
    }
    return null;
}

export async function read(skip, most) {
    await load();
    return fixes.slice(skip, skip + most);
}

export async function stop() {
    if (watchId !== null) navigator.geolocation.clearWatch(watchId);
    watchId = null;
    lock?.release();
    await save();
}

export async function clear() {
    if (watchId !== null) await stop();
    [info, fixes, saved, problem, ticks] = [null, [], 0, null, 0];
    try {
        await done((await store("fixes", "readwrite")).clear());
        await done((await store("info", "readwrite")).clear());
    } catch { /* nothing was kept */ }
}
