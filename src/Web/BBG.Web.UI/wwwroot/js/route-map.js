// Route map: the captain's planner and the read-only route on a ride's page.
// .NET owns the stops; this draws them and reports taps and drags. Names are set with textContent, never as HTML.
import { loadLeaflet } from "./live-map.js";

const reducedMotion = () => window.matchMedia?.("(prefers-reduced-motion: reduce)").matches;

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

// The icon markup comes from the app's own icon set (Icon.razor), never from user input.
function svgIcon(markup, size) {
    const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
    svg.setAttribute("viewBox", "0 0 24 24");
    svg.setAttribute("width", size); svg.setAttribute("height", size);
    svg.setAttribute("fill", "none"); svg.setAttribute("stroke", "currentColor");
    svg.setAttribute("stroke-width", "2"); svg.setAttribute("stroke-linecap", "round"); svg.setAttribute("stroke-linejoin", "round");
    svg.setAttribute("aria-hidden", "true");
    svg.innerHTML = markup;
    return svg;
}

// Start in yellow, finish chequered, stops numbered. A stop with a kind (fuel, food…) shows its icon instead of its
// number; a start or finish with a kind keeps S/F and wears the icon as a small badge.
function stopIcon(stop, index, count, selected) {
    const role = index === 0 ? "start" : index === count - 1 && count > 1 ? "finish" : "via";
    const el = document.createElement("div");
    el.className = `route-pin ${role}${stop.kind ? " typed kind-" + stop.kind.toLowerCase() : ""}${selected ? " selected" : ""}`;
    const label = document.createElement("span");
    if (role === "via" && stop.icon) label.appendChild(svgIcon(stop.icon, 17));
    else label.textContent = role === "start" ? "S" : role === "finish" ? "F" : String(index);
    el.appendChild(label);
    if (role !== "via" && stop.icon) {
        const badge = document.createElement("i");
        badge.className = "route-pin-badge";
        badge.appendChild(svgIcon(stop.icon, 11));
        el.appendChild(badge);
    }
    return L.divIcon({ html: el, className: "route-pin-host", iconSize: [36, 44], iconAnchor: [18, 42], tooltipAnchor: [0, -40] });
}

function tooltipFor(stop, index, count) {
    const role = index === 0 ? "Start" : index === count - 1 && count > 1 ? "Finish" : `Stop ${index}`;
    const el = document.createElement("div");
    const kicker = document.createElement("small");
    kicker.textContent = stop.kindLabel ? `${role} · ${stop.kindLabel}` : role;
    const name = document.createElement("strong");
    name.textContent = stop.name;
    el.append(kicker, name);
    return el;
}

export async function create(element, options, dotnet) {
    await loadLeaflet();
    const map = L.map(element, { zoomControl: true, attributionControl: true, tap: true })
        .setView([options.homeLatitude, options.homeLongitude], options.editable ? 9 : 8);
    L.tileLayer(options.tileUrl, { maxZoom: options.maxZoom, attribution: options.attribution }).addTo(map);

    const state = { map, dotnet, editable: !!options.editable, markers: [], lines: [], pending: null, selected: -1, lastKey: "" };
    if (state.editable) {
        map.on("click", e => {
            // A short ghost pin shows the tap landed while .NET names the place.
            showPending(state, e.latlng);
            dotnet.invokeMethodAsync("MapTapped", e.latlng.lat, e.latlng.lng);
        });
    }
    return state;
}

function showPending(state, latlng) {
    clearPending(state);
    const el = document.createElement("div");
    el.className = "route-pin pending";
    el.appendChild(document.createElement("span"));
    state.pending = L.marker(latlng, {
        icon: L.divIcon({ html: el, className: "route-pin-host", iconSize: [36, 44], iconAnchor: [18, 42] }),
        interactive: false, keyboard: false
    }).addTo(state.map);
}

function clearPending(state) {
    state.pending?.remove();
    state.pending = null;
}

// stops: [{ name, latitude, longitude, kind, kindLabel, icon }]; geometry: encoded polyline or null (then straight lines are drawn).
export function render(state, stops, geometry, selected, fitView) {
    clearPending(state);
    state.selected = selected;
    for (const m of state.markers) m.remove();
    state.markers = stops.map((s, i) => {
        const marker = L.marker([s.latitude, s.longitude], {
            icon: stopIcon(s, i, stops.length, i === selected),
            draggable: state.editable, autoPan: true, keyboard: false,
            zIndexOffset: i === selected ? 800 : (i === 0 || i === stops.length - 1 ? 400 : 0),
            title: s.name
        }).addTo(state.map);
        marker.bindTooltip(tooltipFor(s, i, stops.length), { direction: "top", className: "route-tip" });
        if (state.editable) {
            marker.on("dragstart", () => marker.closeTooltip());
            marker.on("dragend", () => {
                const p = marker.getLatLng();
                state.dotnet.invokeMethodAsync("StopDragged", i, p.lat, p.lng);
            });
            marker.on("click", () => state.dotnet.invokeMethodAsync("StopSelected", i));
        }
        return marker;
    });

    drawLine(state, stops, geometry);
    if (fitView) fit(state);
}

function drawLine(state, stops, geometry) {
    const key = (geometry ?? "") + "|" + stops.map(s => `${s.latitude},${s.longitude}`).join(";");
    const changed = key !== state.lastKey;
    state.lastKey = key;
    if (!changed && state.lines.length) return;

    for (const l of state.lines) l.remove();
    state.lines = [];
    if (stops.length < 2) return;

    const road = !!geometry;
    const points = road ? decodePolyline(geometry) : stops.map(s => [s.latitude, s.longitude]);
    // A soft glow under a bright core: the route reads at a glance on the dark map.
    const glow = L.polyline(points, { className: "route-glow", weight: 14, opacity: 1, interactive: false, lineCap: "round", lineJoin: "round" });
    const casing = L.polyline(points, { className: "route-casing", weight: 7, opacity: 1, interactive: false, lineCap: "round", lineJoin: "round" });
    const core = L.polyline(points, {
        className: road ? "route-core" : "route-core straight", weight: road ? 4 : 3, opacity: 1, interactive: false,
        lineCap: "round", lineJoin: "round", dashArray: road ? null : "1 9"
    });
    state.lines = [glow, casing, core];
    for (const l of state.lines) l.addTo(state.map);
    for (const m of state.markers) m.setZIndexOffset(m.options.zIndexOffset); // keep pins above the line
    if (road && !reducedMotion()) animateDraw(core);
}

// The route draws itself from start to finish whenever it changes.
function animateDraw(line) {
    const path = line.getElement?.();
    if (!path?.getTotalLength) return;
    const length = path.getTotalLength();
    path.style.transition = "none";
    path.style.strokeDasharray = `${length}`;
    path.style.strokeDashoffset = `${length}`;
    path.getBoundingClientRect();
    path.style.transition = "stroke-dashoffset 900ms cubic-bezier(.2,.7,.2,1)";
    path.style.strokeDashoffset = "0";
    const done = () => { path.style.strokeDasharray = ""; path.style.strokeDashoffset = ""; path.style.transition = ""; };
    path.addEventListener("transitionend", done, { once: true });
    setTimeout(done, 1200);
}

export function fit(state) {
    const points = state.markers.map(m => m.getLatLng());
    for (const l of state.lines) points.push(...l.getLatLngs());
    if (points.length === 1) state.map.setView(points[0], Math.max(state.map.getZoom(), 12));
    // Leave room for the search box above and the distance card below, so no pin hides behind them.
    else if (points.length > 1) state.map.fitBounds(L.latLngBounds(points), state.editable
        ? { paddingTopLeft: [48, 96], paddingBottomRight: [72, 150], maxZoom: 14 }
        : { padding: [48, 48], maxZoom: 14 });
}

export function focus(state, latitude, longitude) {
    state.map.setView([latitude, longitude], Math.max(state.map.getZoom(), 12), { animate: !reducedMotion() });
}

export function cancelPending(state) { clearPending(state); }

export function center(state) {
    const c = state.map.getCenter();
    return { latitude: c.lat, longitude: c.lng };
}

/** The device's position, or null when it is unavailable or refused. */
export function locate() {
    return new Promise(resolve => {
        if (!navigator.geolocation) return resolve(null);
        navigator.geolocation.getCurrentPosition(
            p => resolve({ latitude: p.coords.latitude, longitude: p.coords.longitude }),
            () => resolve(null),
            { enableHighAccuracy: true, timeout: 10000, maximumAge: 60000 });
    });
}

export function scrollToElement(id) {
    document.getElementById(id)?.scrollIntoView({ block: "nearest", behavior: reducedMotion() ? "auto" : "smooth" });
}

export function resize(state) { state.map.invalidateSize(); }

export function dispose(state) { state.map.remove(); }
