// Live map: a thin wrapper over the vendored Leaflet (wwwroot/lib/leaflet, BSD-2).
// .NET owns the state; this only draws it. Names are set with textContent, never as HTML.
const leafletBase = new URL("../lib/leaflet/", import.meta.url).href;
let leafletLoading = null;

export function loadLeaflet() {
    if (window.L) return Promise.resolve();
    if (!leafletLoading) {
        leafletLoading = new Promise((resolve, reject) => {
            const css = document.createElement("link");
            css.rel = "stylesheet";
            css.href = leafletBase + "leaflet.css";
            document.head.appendChild(css);
            const script = document.createElement("script");
            script.src = leafletBase + "leaflet.js";
            script.onload = resolve;
            script.onerror = () => { leafletLoading = null; reject(new Error("The map could not be loaded.")); };
            document.head.appendChild(script);
        });
    }
    return leafletLoading;
}

// Google encoded polyline, precision 5 (what OSRM returns).
export function decodePolyline(encoded) {
    const points = [];
    let index = 0, lat = 0, lng = 0;
    while (index < encoded.length) {
        for (const axis of [0, 1]) {
            let result = 0, shift = 0, byte;
            do {
                byte = encoded.charCodeAt(index++) - 63;
                result |= (byte & 0x1f) << shift;
                shift += 5;
            } while (byte >= 0x20 && index < encoded.length);
            const delta = (result & 1) ? ~(result >> 1) : (result >> 1);
            if (axis === 0) lat += delta; else lng += delta;
        }
        points.push([lat / 1e5, lng / 1e5]);
    }
    return points;
}

function initials(name) {
    const parts = (name || "?").trim().split(/\s+/);
    return ((parts[0]?.[0] || "") + (parts.length > 1 ? parts[parts.length - 1][0] : "")).toUpperCase();
}

// Leaflet takes a string as HTML; an element with textContent stays text.
function plain(text) {
    const el = document.createElement("span");
    el.textContent = text;
    return el;
}

function pin(classes, text, heading) {
    const el = document.createElement("div");
    el.className = "map-pin " + classes;
    const label = document.createElement("span");
    label.textContent = text;
    el.appendChild(label);
    if (typeof heading === "number") {
        const arrow = document.createElement("i");
        arrow.className = "map-heading";
        arrow.style.transform = `rotate(${heading}deg)`;
        el.appendChild(arrow);
    }
    return L.divIcon({ html: el, className: "map-pin-host", iconSize: [40, 40], iconAnchor: [20, 20] });
}

export async function create(element, options) {
    await loadLeaflet();
    const map = L.map(element, { zoomControl: true, attributionControl: true, dragging: !options.still, scrollWheelZoom: !options.still })
        .setView([options.homeLatitude, options.homeLongitude], 11);
    const online = L.tileLayer(options.tileUrl, { maxZoom: options.maxZoom, attribution: options.attribution }).addTo(map);
    const state = { map, online, saved: null, attribution: options.attribution, trackLayer: L.layerGroup().addTo(map), backLayer: L.layerGroup().addTo(map), track: null, me: null, follow: false, riders: new Map(), alerts: new Map(), gaps: [], routeLayer: L.layerGroup().addTo(map), aheadLayer: L.layerGroup().addTo(map), gapLayer: L.layerGroup().addTo(map), userMoved: false, fitting: false };
    // Once the rider pans or zooms, stop moving the map under their fingers (an SOS still overrides).
    map.on("dragstart", () => { state.userMoved = true; state.follow = false; });
    map.on("zoomstart", () => { if (!state.fitting) state.userMoved = true; });
    map.on("zoomend", () => drawGaps(state));
    return state;
}

// The map downloaded for this ride (offline-map.js), if there is one. Returns whether there is.
export async function loadSaved(state, rideId) {
    if (state.saved) { state.saved.remove(); state.saved = null; }
    const { layers } = await import("./offline-map.js");
    state.saved = await layers(state.map, rideId, state.attribution);
    return state.saved !== null;
}

export function showSaved(state, on) {
    if (on && !state.saved) return;
    if (on) { state.online.remove(); state.saved.addTo(state.map); }
    else { state.saved?.remove(); state.online.addTo(state.map); }
}

// ---- Trail mode: this rider, straight from the phone's GPS ----

// fix: { latitude, longitude, headingDegrees, accuracyMetres } or null; back: [[lat, lng], [lat, lng]] from here to the route, or null
export function me(state, fix, back) {
    state.backLayer.clearLayers();
    if (back) L.polyline(back, { className: "trail-back", interactive: false }).addTo(state.backLayer);
    if (!fix) { state.me?.dot.remove(); state.me?.ring.remove(); state.me = null; return; }

    const at = [fix.latitude, fix.longitude];
    const moving = typeof fix.headingDegrees === "number";
    const first = !state.me;
    if (first) {
        const el = document.createElement("div");
        el.className = "trail-me";
        state.me = {
            el,
            ring: L.circle(at, { radius: 0, className: "trail-accuracy", interactive: false }).addTo(state.map),
            dot: L.marker(at, { icon: L.divIcon({ html: el, className: "map-pin-host", iconSize: [36, 36], iconAnchor: [18, 18] }), interactive: false, keyboard: false, zIndexOffset: 800 }).addTo(state.map)
        };
    }
    state.me.dot.setLatLng(at);
    state.me.ring.setLatLng(at).setRadius(fix.accuracyMetres > 25 ? Math.min(fix.accuracyMetres, 2000) : 0);
    state.me.el.classList.toggle("moving", moving);
    if (moving) state.me.el.style.transform = `rotate(${fix.headingDegrees}deg)`;
    if (state.follow && first) follow(state);
    else if (state.follow) programmatic(state, () => state.map.panTo(at, { animate: false }));
}

export function follow(state) {
    state.follow = state.userMoved = true;
    if (state.me) programmatic(state, () => state.map.setView(state.me.dot.getLatLng(), Math.max(state.map.getZoom(), 15)));
}

// The recorded track grows point by point; restart draws it anew.
export function track(state, points, restart) {
    if (restart) { state.trackLayer.clearLayers(); state.track = null; }
    if (!points.length) return;
    state.track ??= L.polyline([], { className: "trail-track", interactive: false }).addTo(state.trackLayer);
    for (const p of points) state.track.addLatLng(p);
}

// The planned road and its stops, under everything else. Without signal the background stays empty; this still shows the way.
export function route(state, geometry, stops) {
    state.routeLayer.clearLayers();
    stops = stops || [];
    const points = geometry ? decodePolyline(geometry) : stops.map(s => [s.latitude, s.longitude]);
    if (points.length < 2) return;
    L.polyline(points, { className: "live-route", interactive: false }).addTo(state.routeLayer);
    stops.forEach((s, i) => L.circleMarker([s.latitude, s.longitude], { radius: i === 0 || i === stops.length - 1 ? 7 : 5, className: "live-stop" })
        .bindTooltip(plain(s.name), { direction: "top" })
        .addTo(state.routeLayer));
    state.routeBounds = L.latLngBounds(points);
    if (!state.userMoved && state.riders.size + state.alerts.size === 0) fit(state, false);
}

// The distance between neighbouring riders. A label needs room, so riders close together on screen get only the line.
function drawGaps(state) {
    state.gapLayer.clearLayers();
    for (const gap of state.gaps) {
        L.polyline([gap.from, gap.to], { className: "gap-line" + (gap.isStale ? " stale" : ""), interactive: false }).addTo(state.gapLayer);
        const a = state.map.latLngToLayerPoint(gap.from), b = state.map.latLngToLayerPoint(gap.to);
        if (a.distanceTo(b) < 110) continue;
        const label = document.createElement("span");
        label.textContent = gap.text;
        L.marker(state.map.layerPointToLatLng(a.add(b).divideBy(2)), {
            icon: L.divIcon({ html: label, className: "gap-label" + (gap.isStale ? " stale" : ""), iconSize: [0, 0] }),
            interactive: false, keyboard: false, zIndexOffset: -500
        }).addTo(state.gapLayer);
    }
}

// Returns true when a marker was added.
function sync(layer, items, key, make, update) {
    const seen = new Set();
    let added = false;
    for (const item of items) {
        const id = key(item);
        seen.add(id);
        const existing = layer.markers.get(id);
        if (existing) update(existing, item);
        else { layer.markers.set(id, make(item).addTo(layer.map)); added = true; }
    }
    for (const [id, marker] of layer.markers) {
        if (!seen.has(id)) { marker.remove(); layer.markers.delete(id); }
    }
    return added;
}

// riders: [{ memberId, displayName, isLeader, latitude, longitude, headingDegrees, isMe, isStale, hasSos }]
// alerts: [{ id, memberName, latitude, longitude, status }]  (only alerts with a position)
// gaps: [{ from: [lat, lng], to: [lat, lng], text, isStale }]
// ahead: [[[lat, lng], …]] the stretch each silent rider may be on by now
export function update(state, riders, alerts, gaps, ahead) {
    const riderIcon = r => pin(
        [r.isLeader && "leader", r.isMe && "me", r.isStale && "stale", r.hasSos && "sos"].filter(Boolean).join(" "),
        initials(r.displayName), r.isStale ? null : r.headingDegrees);
    const riderTip = r => r.displayName + (r.isLeader ? " · leader" : "") + (r.isMe ? " (you)" : "");

    const newRider = sync({ map: state.map, markers: state.riders }, riders, r => r.memberId,
        r => L.marker([r.latitude, r.longitude], { icon: riderIcon(r), keyboard: false, zIndexOffset: r.isMe ? 500 : 0 })
                .bindTooltip(riderTip(r), { direction: "top", offset: [0, -18] }),
        (m, r) => { m.setLatLng([r.latitude, r.longitude]); m.setIcon(riderIcon(r)); m.setTooltipContent(riderTip(r)); });

    const alertIcon = a => pin("alert" + (a.status === "Acknowledged" ? " acknowledged" : ""), "SOS", null);
    const newAlert = sync({ map: state.map, markers: state.alerts }, alerts, a => a.id,
        a => L.marker([a.latitude, a.longitude], { icon: alertIcon(a), zIndexOffset: 1000, keyboard: false })
                .bindTooltip("SOS · " + a.memberName, { direction: "top", offset: [0, -18], permanent: true, className: "sos-tip" }),
        (m, a) => { m.setLatLng([a.latitude, a.longitude]); m.setIcon(alertIcon(a)); });

    state.gaps = gaps || [];
    drawGaps(state);
    state.aheadLayer.clearLayers();
    for (const points of ahead || []) L.polyline(points, { className: "live-ahead", interactive: false }).addTo(state.aheadLayer);

    // Keep everyone in view as riders join, until the user takes over. A new SOS is always brought into view.
    if (newAlert) fit(state, true);
    else if (newRider && !state.userMoved && !state.follow) fit(state, false);
}

function programmatic(state, move) {
    state.fitting = true;
    try { move(); } finally { setTimeout(() => { state.fitting = false; }, 400); }
}

export function fit(state, resetUserMove = true) {
    if (resetUserMove) { state.userMoved = false; state.follow = false; }
    const points = [...state.riders.values(), ...state.alerts.values(), ...(state.me ? [state.me.dot] : [])].map(m => m.getLatLng());
    if (points.length === 0 && state.routeBounds) programmatic(state, () => state.map.fitBounds(state.routeBounds, { padding: [32, 32] }));
    else if (points.length === 1) programmatic(state, () => state.map.setView(points[0], 15));
    else if (points.length > 1) programmatic(state, () => state.map.fitBounds(L.latLngBounds(points), { padding: [48, 48], maxZoom: 15 }));
}

export function focus(state, latitude, longitude) {
    state.follow = false;
    state.userMoved = true;
    programmatic(state, () => state.map.setView([latitude, longitude], Math.max(state.map.getZoom(), 15)));
}

export function resize(state, free = true) {
    for (const way of [state.map.dragging, state.map.scrollWheelZoom]) free ? way.enable() : way.disable();
    requestAnimationFrame(() => {
        state.map.invalidateSize({ animate: false });
        if (!free) fit(state); // can't be dragged back, so everyone is in view again
    });
}

export function dispose(state) {
    state.map._animatingZoom = false; // or Leaflet finishes a zoom under way on the map that is gone
    state.map.remove();
}
