// What riders can lay over the map: shaded hills, and places along the way. Works on the live map and on a ride's route map
// (each hands over its state, with the Leaflet map in it). Names are set with textContent, never as HTML.
import { kept } from "./offline-map.js";

const terrain = (z, x, y) => `https://s3.amazonaws.com/elevation-tiles-prod/terrarium/${z}/${x}/${y}.png`;

export function attach(state, rideId, icons) {
    const map = state.map;
    for (const [name, z] of [["hills", 220], ["places", 590]]) if (!map.getPane(name)) map.createPane(name).style.zIndex = z;
    map.getPane("hills").style.pointerEvents = "none";
    state.extras = { rideId, icons, places: [], kinds: new Set(), layer: L.layerGroup().addTo(map), hills: null };
    map.on("moveend", () => draw(state));
}

export function show(state, kinds, hills) {
    const extras = state.extras;
    extras.kinds = new Set(kinds);
    if (hills && !extras.hills) extras.hills = hillLayer(extras.rideId).addTo(state.map);
    if (!hills && extras.hills) { extras.hills.remove(); extras.hills = null; }
    draw(state);
}

export function places(state, list) {
    // The most needed first: they win where there is no room for all.
    const order = "FMRSE";
    state.extras.places = [...list].sort((a, b) => b.planned - a.planned || order.indexOf(a.kind) - order.indexOf(b.kind) || a.off - b.off);
    draw(state);
}

// ---- Places ----

const from = { F: 7, M: 9, R: 10, S: 11, E: 12 };

// Only what is in view, and no two on top of each other: zooming in shows more.
function draw(state) {
    const { places, kinds, layer, icons } = state.extras, map = state.map;
    if (layer.open) return; // a popup is open: moving the map to fit it must not close it
    layer.clearLayers();
    const zoom = map.getZoom(), view = map.getBounds().pad(0.1), taken = [];
    for (const place of places) {
        if (!kinds.has(place.kind) || zoom < from[place.kind] || !view.contains([place.latitude, place.longitude])) continue;
        const at = map.latLngToLayerPoint([place.latitude, place.longitude]);
        if (taken.some(t => Math.abs(t.x - at.x) < 30 && Math.abs(t.y - at.y) < 30)) continue;
        taken.push(at);
        const el = document.createElement("div");
        el.className = "place-pin kind-" + place.kind;
        el.innerHTML = `<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${icons[place.kind].path}</svg>`; // our own icon
        L.marker([place.latitude, place.longitude], {
            pane: "places", keyboard: false, title: place.name || icons[place.kind].label,
            icon: L.divIcon({ html: el, className: "place-pin-host", iconSize: [36, 36], iconAnchor: [18, 18], popupAnchor: [0, -12] })
        }).bindPopup(() => card(place, icons[place.kind].label), { className: "place-card", minWidth: 190 })
            .on("popupopen", () => { layer.open = true; }).on("popupclose", () => { layer.open = false; })
            .addTo(layer);
        if (taken.length >= 120) break;
    }
}

function card(place, label) {
    const el = document.createElement("div"), add = (tag, text, more) => el.appendChild(Object.assign(document.createElement(tag), { textContent: text }, more));
    add("strong", place.name || place.detail || label);
    add("span", [place.planned ? "Planned stop" : place.detail && place.name && place.detail !== place.name ? place.detail : label, place.off >= 0.3 ? `${place.off < 1 ? Math.round(place.off * 10) * 100 + " m" : place.off.toFixed(1) + " km"} off the route` : ""].filter(Boolean).join(" · "));
    const phone = (place.phone || "").replace(/[^\d+]/g, "");
    if (phone.length >= 3) add("a", "Call " + place.phone, { href: "tel:" + phone });
    add("a", "Google Maps", { href: `https://www.google.com/maps/dir/?api=1&destination=${place.latitude},${place.longitude}`, target: "_blank", rel: "noopener" });
    return el;
}

// ---- Hills ----

const size = 256, lowest = 8, finest = 12;

// Heights come as pictures: red × 256 + green + blue / 256 − 32768 metres.
async function heights(blob) {
    const image = new Image(), url = URL.createObjectURL(blob);
    try {
        image.src = url;
        await image.decode();
        const canvas = Object.assign(document.createElement("canvas"), { width: size, height: size }), at = canvas.getContext("2d", { willReadFrequently: true });
        at.drawImage(image, 0, 0);
        const { data } = at.getImageData(0, 0, size, size), metres = new Float32Array(size * size);
        for (let i = 0; i < metres.length; i++) metres[i] = Math.max(0, data[i * 4] * 256 + data[i * 4 + 1] + data[i * 4 + 2] / 256 - 32768);
        return metres;
    } finally { URL.revokeObjectURL(url); }
}

async function heightsAt(rideId, z, x, y) {
    const saved = async (sz, sx, sy) => { const data = rideId && await kept(rideId, `dem/${sz}/${sx}/${sy}`); return data ? heights(new Blob([data], { type: "image/png" })) : null; };
    const own = await saved(z, x, y);
    if (own) return own;
    if (navigator.onLine) {
        try {
            const answer = await fetch(terrain(z, x, y));
            if (answer.ok) return await heights(await answer.blob());
        } catch { /* the saved coarser ones then */ }
    }
    for (let up = 1; z - up >= lowest; up++) {
        const wide = await saved(z - up, x >> up, y >> up);
        if (!wide) continue;
        // The part of the coarser tile this one covers, smoothly enlarged.
        const n = 2 ** up, left = (x % n) * size / n, top = (y % n) * size / n, metres = new Float32Array(size * size);
        for (let j = 0; j < size; j++) for (let i = 0; i < size; i++) {
            const u = Math.min(size - 1, Math.max(0, left + (i + 0.5) / n - 0.5)), v = Math.min(size - 1, Math.max(0, top + (j + 0.5) / n - 0.5));
            const a = Math.floor(u), b = Math.floor(v), c = Math.min(a + 1, size - 1), d = Math.min(b + 1, size - 1), fu = u - a, fv = v - b;
            metres[j * size + i] = (wide[b * size + a] * (1 - fu) + wide[b * size + c] * fu) * (1 - fv) + (wide[d * size + a] * (1 - fu) + wide[d * size + c] * fu) * fv;
        }
        return metres;
    }
    return null;
}

// Light from the north-west, as on paper maps: slopes away from it get darker, slopes facing it lighter.
function shade(canvas, metres, z, y) {
    const lat = Math.atan(Math.sinh(Math.PI * (1 - 2 * (y + 0.5) / 2 ** z)));
    const steep = (1 + (finest - z) * 0.4) / (156543 * Math.cos(lat) / 2 ** z);
    const at = canvas.getContext("2d"), picture = at.createImageData(size, size), out = picture.data;
    for (let j = 0; j < size; j++) for (let i = 0; i < size; i++) {
        // The outermost pixels take their neighbours' slope, or the tiles would show their edges.
        const x = Math.min(size - 2, Math.max(1, i)), r = Math.min(size - 2, Math.max(1, j)) * size;
        const east = (metres[r + x + 1] - metres[r + x - 1]) / 2 * steep, south = (metres[r + size + x] - metres[r - size + x]) / 2 * steep;
        const light = (0.5 * east + 0.5 * south + 0.707) / Math.sqrt(east * east + south * south + 1) - 0.707, o = (j * size + i) * 4;
        if (light < 0) out[o + 3] = Math.min(165, -light * 235);
        else { out[o] = out[o + 1] = out[o + 2] = 255; out[o + 3] = Math.min(70, light * 230); }
    }
    at.putImageData(picture, 0, 0);
}

function hillLayer(rideId) {
    const Hills = L.GridLayer.extend({
        createTile(coords, done) {
            const canvas = Object.assign(document.createElement("canvas"), { width: size, height: size });
            heightsAt(rideId, coords.z, coords.x, coords.y)
                .then(metres => { if (metres) shade(canvas, metres, coords.z, coords.y); done(null, canvas); })
                .catch(e => done(e, canvas));
            return canvas;
        }
    });
    return new Hills({ pane: "hills", minZoom: lowest, maxNativeZoom: finest, maxZoom: 19, updateWhenZooming: false,
        attribution: 'Hills: <a href="https://github.com/tilezen/joerd/blob/master/docs/attribution.md" target="_blank" rel="noopener">Mapzen, SRTM</a>' });
}
