// Fuel, medical help, repair, food and stays along a ride's route, from the club's own files (deploy/offline-map/places.py).
// They come in half-degree squares; what lies along the route is kept on the phone, so it is there without signal.
import { keep, kept } from "./offline-map.js";

// How far from the road still helps, in km. Fuel and a hospital are worth a detour, a restaurant isn't.
const reach = { F: 10, M: 10, R: 5, E: 1, S: 2 };
const perStretch = 15; // per kind and 10 km of road: a city has hundreds
const earth = 111.195; // km per degree

/** What the phone kept for this ride and route: { places, at } or null. */
export async function saved(rideId, key) {
    const value = await kept(rideId, "places");
    return value?.key === key ? { places: value.places, at: value.at } : null;
}

/** line: [[lat, lng], …]; stops: the ride's own [kind, lat, lng, name, detail, phone]. Null when the club has no places yet. */
export async function load(url, rideId, key, line, stops) {
    const answer = await fetch(url, { cache: "no-store" });
    if (!answer.ok) return null;
    const folder = (await answer.json()).places;
    if (!folder) return null;
    const base = new URL(folder, url).href;
    const there = new Set(await json(base + "index.json"));
    const files = squares(line).flatMap(s => [s + "_a", s + "_b"]).filter(s => there.has(s));
    const all = [];
    await Promise.all([0, 1, 2, 3, 4, 5].map(async () => {
        for (let file; (file = files.pop());) all.push(...await json(`${base}${file}.json`));
    }));
    const places = along(line, all, stops);
    await keep(rideId, "places", { key, places, at: Date.now() });
    return places;
}

async function json(url) {
    const answer = await fetch(url);
    if (!answer.ok) throw new Error(`${url} answered ${answer.status}`);
    return answer.json();
}

export function squares(line) {
    const found = new Set();
    for (const [lat, lng] of dense(line, 5))
        for (const a of [-0.1, 0, 0.1]) for (const b of [-0.12, 0, 0.12]) found.add(`${Math.floor((lat + a) * 2)}_${Math.floor((lng + b) * 2)}`);
    return [...found];
}

// A straight stretch may cross a whole square without a point in it.
function dense(line, km) {
    const points = [];
    line.forEach((p, i) => {
        if (i > 0) {
            const q = line[i - 1], steps = Math.ceil(distance(q, p) / km);
            for (let s = 1; s < steps; s++) points.push([q[0] + (p[0] - q[0]) * s / steps, q[1] + (p[1] - q[1]) * s / steps]);
        }
        points.push(p);
    });
    return points;
}

function distance(a, b) {
    const rad = Math.PI / 180, h = Math.sin((b[0] - a[0]) * rad / 2) ** 2 + Math.cos(a[0] * rad) * Math.cos(b[0] * rad) * Math.sin((b[1] - a[1]) * rad / 2) ** 2;
    return 2 * 6371 * Math.asin(Math.min(1, Math.sqrt(h)));
}

/**
 * The places near the line, each with its distance from it (off) and where along it the ride passes (passes, km from
 * the start): twice on a road ridden out and back.
 */
export function along(line, all, stops) {
    const cell = 0.1, key = (y, x) => y * 10000 + x, road = new Map(), km = [0];
    for (let i = 1; i < line.length; i++) {
        const a = line[i - 1], b = line[i];
        km.push(km[i - 1] + distance(a, b));
        for (let y = Math.floor((Math.min(a[0], b[0]) - 0.1) / cell); y <= Math.floor((Math.max(a[0], b[0]) + 0.1) / cell); y++)
            for (let x = Math.floor((Math.min(a[1], b[1]) - 0.12) / cell); x <= Math.floor((Math.max(a[1], b[1]) + 0.12) / cell); x++) {
                const k = key(y, x);
                if (road.has(k)) road.get(k).push(i); else road.set(k, [i]);
            }
    }

    const place = ([kind, lat, lng, name, detail, phone], planned) => {
        const near = [], cos = Math.cos(lat * Math.PI / 180);
        for (const i of road.get(key(Math.floor(lat / cell), Math.floor(lng / cell))) ?? []) {
            const ax = (line[i - 1][1] - lng) * cos * earth, ay = (line[i - 1][0] - lat) * earth;
            const dx = (line[i][1] - line[i - 1][1]) * cos * earth, dy = (line[i][0] - line[i - 1][0]) * earth;
            const length = dx * dx + dy * dy, t = length ? Math.min(1, Math.max(0, -(ax * dx + ay * dy) / length)) : 0;
            near.push([Math.hypot(ax + t * dx, ay + t * dy), km[i - 1] + t * (km[i] - km[i - 1])]);
        }
        if (!near.length) return null;
        const off = near.reduce((m, n) => Math.min(m, n[0]), Infinity);
        if (!planned && off > reach[kind]) return null;
        const passes = [];
        let last = null;
        for (const [d, at] of near.filter(n => n[0] <= off + 0.25).sort((a, b) => a[1] - b[1])) {
            if (last && at - last.end < 1.5) { last.end = at; if (d < last.d) { last.d = d; last.at = at; } }
            else passes.push(last = { d, at, end: at });
        }
        return { kind, latitude: lat, longitude: lng, name, detail, phone, planned, off: round(off), passes: passes.map(p => round(p.at)) };
    };

    const found = all.map(p => place(p, false)).filter(p => p).sort((a, b) => a.off - b.off);
    const count = {};
    const kept = found.filter(p => {
        const stretch = p.kind + Math.floor(p.passes[0] / 10);
        return (count[stretch] = (count[stretch] ?? 0) + 1) <= perStretch;
    });
    return [...stops.map(p => place(p, true)).filter(p => p), ...kept].sort((a, b) => a.passes[0] - b.passes[0]);
}

const round = x => Math.round(x * 100) / 100;
