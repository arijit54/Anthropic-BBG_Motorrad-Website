// A ride as a picture to share: its route on the map (without its ends, so it leads to nobody's home) and its numbers.
import { prepareFile } from "./photo-prep.js";

const W = 1080, H = 1350, EDGE = 72, ROW = 98, YELLOW = "#FFD400", WHITE = "#FFFFFF", SOFT = "#D0D0D0", MUTED = "#A6A6A6";
const DISPLAY = "'Inter Tight','Inter',system-ui,sans-serif", TEXT = "'Inter',system-ui,sans-serif";
const held = new Map();

const loadImage = src => new Promise(ok => { const i = new Image(); i.onload = () => ok(i); i.onerror = () => ok(null); i.src = src; });

// The largest size at which the text fits.
function fit(g, text, weight, size, family, width) {
    for (; size > 24; size -= 2) {
        g.font = `${weight} ${size}px ${family}`;
        if (g.measureText(text).width <= width) break;
    }
    return size;
}

// Web Mercator, the whole world as a square of 1 by 1: the map's own projection, so the route lies on its roads.
const project = ([lat, lon]) => [(lon + 180) / 360, (1 - Math.asinh(Math.tan(lat * Math.PI / 180)) / Math.PI) / 2];

/** Places the route in the box. Returns where a point goes, and how large the world is in pixels. */
function place(pieces, box) {
    const all = pieces.flat().map(project);
    if (all.length < 2) return null;
    const xs = all.map(p => p[0]), ys = all.map(p => p[1]);
    const [left, right, top, bottom] = [Math.min(...xs), Math.max(...xs), Math.min(...ys), Math.max(...ys)];
    const world = Math.min(box.w / Math.max(right - left, 1e-9), box.h / Math.max(bottom - top, 1e-9), 256 * 2 ** 16);
    const x0 = box.x + box.w / 2 - (left + right) / 2 * world, y0 = box.y + box.h / 2 - (top + bottom) / 2 * world;
    return { world, x0, y0, at: p => { const [x, y] = project(p); return [x0 + x * world, y0 + y * world]; } };
}

const loadTile = src => new Promise((ok, no) => {
    const i = new Image(), late = setTimeout(() => no(new Error("too slow")), 10000);
    i.crossOrigin = "anonymous"; // or the finished picture can't be read back
    i.onload = () => { clearTimeout(late); ok(i); };
    i.onerror = () => { clearTimeout(late); no(new Error("no tile")); };
    i.src = src;
});

/** The map around the route, in the club's dark colours. False without signal. */
async function paintMap(g, view, map, height) {
    // Each piece is drawn about twice its size, so that place names can be read on a phone.
    const z = Math.max(0, Math.min(map.maxZoom, Math.round(Math.log2(view.world / 512)))), n = 2 ** z, size = view.world / n;
    const wanted = [];
    for (let x = Math.floor(-view.x0 / size); x * size + view.x0 < W; x++)
        for (let y = Math.max(0, Math.floor(-view.y0 / size)); y < n && y * size + view.y0 < height; y++) wanted.push([x, y]);
    let tiles;
    try {
        tiles = await Promise.all(wanted.map(async ([x, y]) =>
            [x, y, await loadTile(map.tileUrl.replace("{z}", z).replace("{x}", (x % n + n) % n).replace("{y}", y))]));
    } catch { return false; }

    const layer = document.createElement("canvas");
    layer.width = W; layer.height = height;
    const m = layer.getContext("2d", { willReadFrequently: true });
    m.imageSmoothingQuality = "high";
    for (const [x, y, image] of tiles) {
        const left = Math.round(view.x0 + x * size), top = Math.round(view.y0 + y * size);
        m.drawImage(image, left, top, Math.round(view.x0 + (x + 1) * size) - left, Math.round(view.y0 + (y + 1) * size) - top);
    }
    try {
        // By hand: iPhones have no filters on a canvas. Light turns dark, and colours keep a hint of themselves.
        const pixels = m.getImageData(0, 0, W, height), d = pixels.data;
        for (let i = 0; i < d.length; i += 4) {
            const light = .2126 * d[i] + .7152 * d[i + 1] + .0722 * d[i + 2], grey = 22 + (255 - light) * .88;
            for (let c = 0; c < 3; c++) d[i + c] = grey + (d[i + c] - light) * .5;
        }
        m.putImageData(pixels, 0, 0);
    } catch { return false; }
    g.drawImage(layer, 0, 0);
    return true;
}

function paintRoute(g, pieces, at) {
    g.lineJoin = g.lineCap = "round";
    for (const [width, colour] of [[36, "rgb(255 212 0 / .10)"], [22, "rgb(255 212 0 / .18)"], [15, "rgb(10 10 10 / .85)"], [9, YELLOW]]) {
        g.lineWidth = width;
        g.strokeStyle = colour;
        g.beginPath();
        for (const piece of pieces) piece.forEach((p, i) => (i ? g.lineTo(...at(p)) : g.moveTo(...at(p))));
        g.stroke();
    }
    for (const p of [pieces[0][0], pieces.at(-1).at(-1)]) {
        g.beginPath();
        g.arc(...at(p), 13, 0, 2 * Math.PI);
        g.fillStyle = "#0A0A0A";
        g.fill();
        g.lineWidth = 7;
        g.strokeStyle = WHITE;
        g.stroke();
    }
}

function fade(g, from, to, stops) {
    const shade = g.createLinearGradient(0, from, 0, to);
    for (const [at, strength] of stops) shade.addColorStop(at, `rgb(10 10 10 / ${strength})`);
    g.fillStyle = shade;
    g.fillRect(0, Math.min(from, to), W, Math.abs(to - from));
}

export async function draw(ride) {
    const logo = await loadImage(new URL("../brand/bbg-motorrad-patch.png", import.meta.url).href);
    try { await Promise.all([document.fonts.load(`700 40px ${DISPLAY}`), document.fonts.load(`500 30px ${TEXT}`)]); } catch { /* the phone's own font */ }

    const canvas = document.createElement("canvas");
    canvas.width = W; canvas.height = H;
    const g = canvas.getContext("2d");
    g.fillStyle = "#0A0A0A";
    g.fillRect(0, 0, W, H);

    // Fewer numbers leave more room for the map.
    const rows = Math.ceil(ride.numbers.length / 3), down = (3 - rows) * ROW, sky = 690 + down;
    const view = place(ride.track, { x: 130, y: 220, w: W - 260, h: 390 + down });
    const mapped = !!view && !!ride.map && await paintMap(g, view, ride.map, sky);
    if (mapped) {
        fade(g, 0, 260, [[0, .92], [.6, .6], [1, 0]]);
        fade(g, sky - 170, sky, [[0, 0], [1, 1]]);
    } else {
        const glow = g.createRadialGradient(W * .8, 0, 0, W * .8, 0, 900);
        glow.addColorStop(0, "rgb(255 212 0 / .16)");
        glow.addColorStop(1, "rgb(255 212 0 / 0)");
        g.fillStyle = glow;
        g.fillRect(0, 0, W, H);
    }
    if (view) paintRoute(g, ride.track, view.at);

    // The official logo as it is, in its own proportions, and the name in its own colours.
    const size = 124;
    if (logo) g.drawImage(logo, EDGE, 56, size, size * logo.naturalHeight / logo.naturalWidth);
    g.textBaseline = "alphabetic";
    g.font = `700 42px ${DISPLAY}`;
    g.fillStyle = WHITE;
    g.fillText("BBG ", EDGE + size + 28, 112);
    const bbg = g.measureText("BBG ").width;
    g.fillStyle = YELLOW;
    g.fillText("MOTORRAD", EDGE + size + 28 + bbg, 112);
    g.fillStyle = SOFT;
    g.font = `500 28px ${TEXT}`;
    g.fillText(ride.date, EDGE + size + 28, 156);

    const base = view ? down : -150; // no track: the numbers move towards the middle
    g.fillStyle = WHITE;
    fit(g, ride.name, 700, 56, DISPLAY, W - 2 * EDGE);
    g.fillText(ride.name, EDGE, 740 + base);
    if (ride.rider) {
        g.fillStyle = SOFT;
        fit(g, ride.rider, 500, 29, TEXT, W - 2 * EDGE);
        g.fillText(ride.rider, EDGE, 783 + base);
    }

    g.fillStyle = YELLOW;
    g.font = `700 150px ${DISPLAY}`;
    g.fillText(ride.km, EDGE - 5, 936 + base);
    const width = g.measureText(ride.km).width;
    g.font = `700 56px ${DISPLAY}`;
    g.fillText("km", EDGE + width + 12, 936 + base);

    const column = (W - 2 * EDGE) / 3;
    g.fillStyle = "rgb(255 255 255 / .18)";
    g.fillRect(EDGE, 970 + base, W - 2 * EDGE, 2);
    ride.numbers.forEach(([label, value], i) => {
        const x = EDGE + i % 3 * column, y = 1014 + base + Math.floor(i / 3) * ROW;
        g.fillStyle = MUTED;
        fit(g, label, 500, 26, TEXT, column - 20);
        g.fillText(label, x, y);
        g.fillStyle = WHITE;
        fit(g, value, 700, 44, DISPLAY, column - 24);
        g.fillText(value, x, y + 46);
    });

    g.fillStyle = MUTED;
    g.font = `500 24px ${TEXT}`;
    g.fillText("Ride beyond the ordinary.", EDGE, 1310);
    if (mapped) {
        // The map's makers ask to be named wherever it is shown.
        const credit = new DOMParser().parseFromString(ride.map.attribution, "text/html").body.textContent;
        g.font = `500 20px ${TEXT}`;
        g.textAlign = "right";
        g.fillText("Map " + credit, W - EDGE, 1310);
    }

    const blob = await new Promise(ok => canvas.toBlob(ok, "image/jpeg", 0.92));
    if (!blob) return null;
    const key = String(Date.now() + Math.random()), previewUrl = URL.createObjectURL(blob);
    held.set(key, { blob, previewUrl });
    return { key, previewUrl, mapped };
}

export const bytes = key => held.get(key).blob;
export const forGallery = key => prepareFile(held.get(key).blob);

export async function share(key, title) {
    const file = new File([held.get(key).blob], "bbg-ride.jpg", { type: "image/jpeg" });
    if (navigator.canShare?.({ files: [file] })) {
        try { await navigator.share({ files: [file], title }); return true; }
        catch (e) { if (e.name === "AbortError") return true; } // closed without choosing
    }
    save(key);
    return false;
}

export function save(key) {
    const link = document.createElement("a");
    link.href = held.get(key).previewUrl;
    link.download = "bbg-ride.jpg";
    link.click();
}

export function discard(key) {
    const picture = held.get(key);
    if (picture) URL.revokeObjectURL(picture.previewUrl);
    held.delete(key);
}
