// The map without signal. A ride's surroundings are downloaded once as vector tiles (OpenStreetMap data, cut from the
// club's own map file; see deploy/offline-map) into IndexedDB, and drawn on the phone by the vendored protomaps-leaflet.
//
// The club's file covers all of India in one archive. Only the byte ranges with this ride's tiles are read from it.
const lib = new URL("../lib/protomaps/", import.meta.url).href;
const loading = {};
function script(name, global) {
    if (window[global]) return Promise.resolve();
    return loading[name] ??= new Promise((resolve, reject) => {
        const s = document.createElement("script");
        s.src = lib + name;
        s.onload = resolve;
        s.onerror = () => { delete loading[name]; reject(new Error("Could not load " + name)); };
        document.head.appendChild(s);
    });
}
const loadArchive = () => script("pmtiles.js", "pmtiles");
const loadPainter = () => Promise.all([loadArchive(), script("protomaps-leaflet.js", "protomapsL")]);

/** Reading the saved map later needs these files: fetch them while there is signal. */
export async function prepare() { try { await loadPainter(); } catch { /* next time */ } }

// ---- What is kept on the phone ----

let opening = null;
function database() {
    return opening ??= new Promise((resolve, reject) => {
        const request = indexedDB.open("bbg-offline-map", 1);
        request.onupgradeneeded = () => {
            request.result.createObjectStore("maps", { keyPath: "rideId" });
            request.result.createObjectStore("tiles"); // key [ride, tile id], value the compressed tile; and [ride, name] for the rest
        };
        request.onsuccess = () => { request.result.onclose = () => { opening = null; }; resolve(request.result); };
        request.onerror = () => { opening = null; reject(request.error); };
    });
}
async function run(stores, mode, work) {
    const db = await database();
    return new Promise((resolve, reject) => {
        const tx = db.transaction(stores, mode);
        const request = work(tx);
        tx.oncomplete = () => resolve(request?.result);
        tx.onerror = tx.onabort = () => reject(tx.error ?? new Error("The phone's storage refused."));
    });
}
const tilesOf = rideId => IDBKeyRange.bound([rideId], [rideId, []]);
const record = rideId => run(["maps"], "readonly", tx => tx.objectStore("maps").get(rideId));

/** The ride's saved map: { bytes, tiles, route, savedAt, complete } or null. */
export async function saved(rideId) {
    try { return await record(rideId) ?? null; } catch { return null; }
}

export async function remove(rideId) {
    await run(["maps", "tiles"], "readwrite", tx => { tx.objectStore("maps").delete(rideId); tx.objectStore("tiles").delete(tilesOf(rideId)); });
}

/** Other things a ride needs without signal: its hills ("dem/z/x/y", "climb") and the places along it ("places"). */
export async function kept(rideId, name) {
    try { return await run(["tiles"], "readonly", tx => tx.objectStore("tiles").get([rideId, name])) ?? null; } catch { return null; }
}
export async function keep(rideId, name, value) {
    try { await run(["tiles"], "readwrite", tx => tx.objectStore("tiles").put(value, [rideId, name])); } catch { /* next time */ }
}

// ---- Which tiles a ride needs ----

// Kilometres to each side of the route, by zoom: the wider area coarsely, trails and paths near the route.
const widths = [
    { wide: 25, near: 6, close: 2 },
    { wide: 15, near: 3, close: 1.2 }, // long rides
    { wide: 10, near: 1.5, close: 0.8 }
];
const roomy = 150e6;

/** route: [[lat, lng], …]. Returns [[z, x, y], …]. */
export function tilesAlong(route, width, maxZoom) {
    const points = [];
    for (let i = 0; i < route.length; i++) {
        if (i > 0) {
            const [a, b] = [route[i - 1], route[i]];
            const steps = Math.ceil(Math.hypot(b[0] - a[0], (b[1] - a[1]) * Math.cos(a[0] * Math.PI / 180)) * 111 / 0.5);
            for (let s = 1; s < steps; s++) points.push([a[0] + (b[0] - a[0]) * s / steps, a[1] + (b[1] - a[1]) * s / steps]);
        }
        points.push(route[i]);
    }
    const tiles = [];
    for (let z = 0; z <= maxZoom; z++) {
        const n = 2 ** z, seen = new Set(), at = new Set();
        const km = z <= 12 ? width.wide : z <= 14 ? width.near : width.close;
        for (const [lat, lng] of points) {
            const rad = lat * Math.PI / 180;
            const x = (lng + 180) / 360 * n, y = (1 - Math.asinh(Math.tan(rad)) / Math.PI) / 2 * n;
            const cell = Math.floor(x * 4) + "/" + Math.floor(y * 4);
            if (at.has(cell)) continue;
            at.add(cell);
            const r = km / (40075 * Math.cos(rad) / n);
            for (let tx = Math.max(0, Math.floor(x - r)); tx <= Math.min(n - 1, Math.floor(x + r)); tx++)
                for (let ty = Math.max(0, Math.floor(y - r)); ty <= Math.min(n - 1, Math.floor(y + r)); ty++) {
                    const key = tx * n + ty;
                    if (!seen.has(key)) { seen.add(key); tiles.push([z, tx, ty]); }
                }
        }
    }
    return tiles;
}

async function openArchive(url) {
    await loadArchive();
    const answer = await fetch(url, { cache: "no-store" });
    if (!answer.ok) return null;
    const current = await answer.json();
    const archive = new pmtiles.PMTiles(new URL(current.file, url).href);
    return { archive, header: await archive.getHeader(), file: current.file };
}

async function locate({ archive, header }, tiles) {
    const found = [];
    for (const [z, x, y] of tiles) {
        const id = pmtiles.zxyToTileId(z, x, y);
        let offset = header.rootDirectoryOffset, length = header.rootDirectoryLength;
        for (let depth = 0; depth < 4; depth++) {
            const entry = pmtiles.findTile(await archive.cache.getDirectory(archive.source, offset, length, header), id);
            if (!entry) break;
            if (entry.runLength > 0) { found.push({ id, offset: entry.offset, length: entry.length }); break; }
            offset = header.leafDirectoryOffset + entry.offset;
            length = entry.length;
        }
    }
    return found;
}

async function plan(open, route) {
    for (const width of widths) {
        const tiles = await locate(open, tilesAlong(route, width, open.header.maxZoom));
        const bytes = [...new Map(tiles.map(t => [t.offset, t.length])).values()].reduce((a, b) => a + b, 0);
        if (bytes <= roomy || width === widths[widths.length - 1]) return { tiles, bytes };
    }
}

// Heights for the shaded hills, from the Terrain Tiles open data set: the wide area coarsely, finer near the route.
const terrain = "https://s3.amazonaws.com/elevation-tiles-prod/terrarium/", terrainTile = 65e3; // about, in bytes
function terrainAlong(route) {
    for (const fine of [12, 11, 10]) {
        const tiles = tilesAlong(route, { wide: 6, near: 6, close: 6 }, 12).filter(t => t[0] === fine)
            .concat(tilesAlong(route, { wide: 25, near: 25, close: 25 }, 10).filter(t => t[0] === 8 || t[0] === 10 && fine > 10));
        if (tiles.length < 300 || fine === 10) return tiles.map(t => t.join("/"));
    }
}

/** How large this ride's map is, in bytes; 0 when the club has no map file yet or it doesn't cover the ride. */
export async function measure(url, route) {
    const open = await openArchive(url);
    if (!open) return 0;
    const { bytes } = await plan(open, route);
    return bytes && bytes + terrainAlong(route).length * terrainTile;
}

// ---- Downloading ----

const downloads = new Map();
export function cancel(rideId) { downloads.get(rideId)?.abort(); }

/** Downloads the ride's map; what an earlier, interrupted download brought is kept. Returns { status: "saved" | "cancelled" | "failed" | "full" }. */
export async function download(url, rideId, route, routeKey, dotnet) {
    if (downloads.has(rideId)) return { status: "failed" };
    const stop = new AbortController();
    downloads.set(rideId, stop);
    try {
        const open = await openArchive(url);
        if (!open) return { status: "failed" };
        const { tiles, bytes: mapBytes } = await plan(open, route);
        const hills = terrainAlong(route), bytes = mapBytes + hills.length * terrainTile;
        // Asks the browser not to clear the map when the phone runs low on space.
        try { await navigator.storage?.persist?.(); } catch { /* it may still keep it */ }
        await prune();
        const before = await saved(rideId);
        const about = { rideId, bytes, tiles: tiles.length, route: routeKey, file: open.file, savedAt: Date.now() };
        await run(["maps"], "readwrite", tx => tx.objectStore("maps").put({ ...about, complete: false, usable: before?.complete || before?.usable || false }));

        const have = new Set((await run(["tiles"], "readonly", tx => tx.objectStore("tiles").getAllKeys(tilesOf(rideId)))).map(k => k[1]).filter(k => typeof k === "number" || k.startsWith("dem/")));
        const missingHills = hills.filter(t => !have.has("dem/" + t));
        const missing = tiles.filter(t => !have.has(t.id)).sort((a, b) => a.offset - b.offset);
        let done = bytes - missingHills.length * terrainTile - missing.reduce((a, t) => a + t.length, 0), told = 0;
        const tell = force => {
            if (!force && Date.now() - told < 400) return;
            told = Date.now();
            dotnet?.invokeMethodAsync("OnProgress", Math.max(0, Math.min(1, bytes ? done / bytes : 1)));
        };
        tell(true);

        // Neighbouring tiles lie side by side in the file: one request brings many.
        const pieces = [];
        for (const t of missing) {
            const last = pieces[pieces.length - 1];
            if (last && t.offset - last.end < 65536 && t.offset + t.length - last.start < 2e6) { last.tiles.push(t); last.end = Math.max(last.end, t.offset + t.length); }
            else pieces.push({ start: t.offset, end: t.offset + t.length, tiles: [t] });
        }
        const source = open.archive.source.url;
        await Promise.all([0, 1, 2, 3].map(async () => {
            for (let piece; (piece = pieces.shift());) {
                const data = await range(source, open.header.tileDataOffset + piece.start, piece.end - piece.start, stop.signal);
                await run(["tiles"], "readwrite", tx => {
                    const store = tx.objectStore("tiles");
                    for (const t of piece.tiles) store.put(data.slice(t.offset - piece.start, t.offset - piece.start + t.length), [rideId, t.id]);
                });
                for (const t of piece.tiles) done += t.length;
                tell(false);
            }
        }));
        await Promise.all([0, 1, 2, 3].map(async () => {
            for (let tile; (tile = missingHills.shift());) {
                const data = await hill(tile, stop.signal);
                if (data) await run(["tiles"], "readwrite", tx => tx.objectStore("tiles").put(data, [rideId, "dem/" + tile]));
                done += terrainTile;
                tell(false);
            }
        }));

        // A changed route leaves tiles behind that this ride no longer needs.
        const wanted = new Set([...tiles.map(t => t.id), ...hills.map(t => "dem/" + t)]), extra = [...have].filter(id => !wanted.has(id));
        if (extra.length) await run(["tiles"], "readwrite", tx => { for (const id of extra) tx.objectStore("tiles").delete([rideId, id]); });
        await run(["maps"], "readwrite", tx => tx.objectStore("maps").put({ ...about, complete: true, usable: true }));
        await prepare();
        tell(true);
        return { status: "saved" };
    } catch (e) {
        const cancelled = stop.signal.aborted;
        stop.abort();
        if (!cancelled) console.warn("Offline map:", e);
        return { status: cancelled ? "cancelled" : e?.name === "QuotaExceededError" ? "full" : "failed" };
    } finally {
        downloads.delete(rideId);
    }
}

async function range(url, start, length, signal) {
    for (let attempt = 1; ; attempt++) {
        try {
            const answer = await fetch(url, { headers: { range: `bytes=${start}-${start + length - 1}` }, signal });
            if (answer.status !== 206) throw new Error("The map server answered " + answer.status);
            const data = await answer.arrayBuffer();
            if (data.byteLength !== length) throw new Error("The map came incomplete");
            return data;
        } catch (e) {
            if (signal.aborted || attempt === 4) throw e;
            await new Promise(r => setTimeout(r, attempt * 1500));
        }
    }
}

/** One tile of heights, or null: a map without some shading is still a map. */
async function hill(tile, signal) {
    for (let attempt = 1; attempt <= 3; attempt++) {
        try {
            const answer = await fetch(`${terrain}${tile}.png`, { signal });
            if (answer.ok) return await answer.arrayBuffer();
            if (answer.status === 403 || answer.status === 404) return null;
        } catch (e) { if (signal.aborted) throw e; }
        await new Promise(r => setTimeout(r, attempt * 1000));
    }
    return null;
}

/** Maps of rides long gone make room for new ones. */
async function prune() {
    const maps = await run(["maps"], "readonly", tx => tx.objectStore("maps").getAll());
    for (const m of maps) if (Date.now() - m.savedAt > 60 * 864e5) await remove(m.rideId);
}

// ---- Drawing ----

/** The ride's saved map as Leaflet layers, or null when there is none. */
export async function layers(map, rideId, attribution) {
    const about = await saved(rideId);
    if (!about?.complete && !about?.usable) return null;
    await loadPainter();

    // Our dark style turns the online map's colours around (app.css); this one is dark already, so it has its own pane.
    if (!map.getPane("saved-map")) map.createPane("saved-map").style.zIndex = 210;
    const unzip = new pmtiles.PMTiles({ getKey: () => "", getBytes: () => { throw new Error("unused"); } }).decompress;
    const source = {
        async getZxy(z, x, y) {
            const data = await run(["tiles"], "readonly", tx => tx.objectStore("tiles").get([rideId, pmtiles.zxyToTileId(z, x, y)]));
            return data ? { data: await unzip(data, 2) } : undefined; // nothing drawn: the coarser layer below shows
        }
    };
    const layer = (minZoom, maxDataZoom, zIndex, background) => protomapsL.leafletLayer({
        url: source, pane: "saved-map", minZoom, maxZoom: 19, maxDataZoom, zIndex, backgroundColor: background, attribution,
        paintRules: paint(), labelRules: labels(), devicePixelRatio: Math.min(2, window.devicePixelRatio || 1)
    });
    // From the wide area in few details to the trails near the route.
    return L.layerGroup([layer(0, 12, 1, "#121517"), layer(14, 14, 2), layer(16, 15, 3)]);
}

// Few, clear colours for a screen in the sun. Borders are left out: maps disagree on them, and riders don't need them.
function paint() {
    const { LineSymbolizer, PolygonSymbolizer, exp } = protomapsL;
    const kind = (...k) => (z, f) => k.includes(f.props.kind);
    const area = (dataLayer, fill, filter) => ({ dataLayer, symbolizer: new PolygonSymbolizer({ fill }), filter });
    const line = (color, stops, filter, more) => ({ dataLayer: "roads", symbolizer: new LineSymbolizer({ color, width: exp(1.6, stops), ...more }), filter });
    const isPath = kind("path"), small = kind("minor_road", "other"), major = kind("major_road"), highway = kind("highway");
    return [
        area("earth", "#1a1e20"),
        area("landuse", "#18261d", kind("forest", "wood", "nature_reserve", "national_park", "protected_area", "park", "grass", "grassland", "scrub", "meadow")),
        area("landuse", "#222629", kind("residential", "industrial", "commercial", "military")),
        area("landuse", "#2b3337", kind("glacier", "sand", "beach", "bare_rock")),
        area("water", "#17394f", (z, f) => f.geomType === 3),
        { dataLayer: "water", symbolizer: new LineSymbolizer({ color: "#245a7c", width: exp(1.6, [[9, 0.6], [14, 1.4], [18, 6]]) }), filter: (z, f) => f.geomType === 2 },
        area("buildings", "#333a3f"),
        line("#0c0e0f", [[12, 2.5], [15, 5], [18, 14]], small),
        line("#0c0e0f", [[7, 2], [12, 4], [15, 7], [18, 19]], (z, f) => major(z, f) || highway(z, f)),
        line("#d09a55", [[12, 1], [15, 2], [18, 4]], isPath, { dash: [5, 4] }),
        line("#8d979d", [[11, 0.6], [13, 1.2], [15, 2.6], [18, 10]], small),
        line("#b9c0c4", [[7, 0.8], [12, 2], [15, 4], [18, 14]], major),
        line("#dfe3e5", [[6, 1], [12, 2.6], [15, 5], [18, 16]], highway),
        line("#6b7276", [[10, 0.5], [15, 1.4], [18, 3]], kind("rail"), { dash: [8, 3] })
    ];
}

function labels() {
    const { CenteredTextSymbolizer, CircleSymbolizer, GroupSymbolizer, LineLabelSymbolizer, OffsetTextSymbolizer } = protomapsL;
    const names = ["name:en", "pgf:name:en", "name"];
    const halo = { stroke: "#0c0e0f", width: 3 };
    const text = (fill, font) => ({ labelProps: names, fill, font, ...halo });
    const dot = (color, fill, font) => new GroupSymbolizer([
        new CircleSymbolizer({ radius: 3, fill: color, stroke: "#0c0e0f", width: 1 }),
        new OffsetTextSymbolizer({ ...text(fill, font), offsetX: 7, offsetY: 5 })
    ]);
    const where = (...k) => (z, f) => k.includes(f.props.kind);
    const town = (z, f) => f.props.kind === "locality" && (f.props.min_zoom ?? 0) <= z;
    return [
        { dataLayer: "places", symbolizer: new CenteredTextSymbolizer({ ...text("#ffffff"), font: (z, f) => (f?.props.population_rank > 8 ? "600 16px" : "600 13px") + " sans-serif" }),
            filter: town, sort: (a, b) => (b.population_rank ?? 0) - (a.population_rank ?? 0) },
        { dataLayer: "pois", minzoom: 12, symbolizer: dot("#d09a55", "#e8c79c", "500 12px sans-serif"), filter: where("peak", "saddle", "viewpoint", "mountain_pass") },
        { dataLayer: "pois", minzoom: 13, symbolizer: dot("#5cc8ff", "#bfe6ff", "500 12px sans-serif"), filter: where("police", "drinking_water") },
        { dataLayer: "water", minzoom: 12, symbolizer: new CenteredTextSymbolizer(text("#7fb9dc", "italic 500 12px sans-serif")), filter: where("lake", "water", "reservoir") },
        { dataLayer: "roads", minzoom: 13, symbolizer: new LineLabelSymbolizer(text("#d5dadd", "500 11px sans-serif")), filter: where("highway", "major_road") },
        { dataLayer: "roads", minzoom: 15, symbolizer: new LineLabelSymbolizer(text("#e0b27a", "500 11px sans-serif")), filter: where("path", "minor_road") },
        { dataLayer: "places", minzoom: 14, symbolizer: new CenteredTextSymbolizer(text("#aeb6ba", "500 11px sans-serif")), filter: where("neighbourhood") }
    ];
}
