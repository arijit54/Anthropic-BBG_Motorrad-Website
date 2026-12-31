// A ride as a picture to share: its track (without its ends, and without a map, so it leads nowhere) and its numbers.
import { prepareFile } from "./photo-prep.js";

const W = 1080, H = 1350, EDGE = 84, YELLOW = "#FFD400", WHITE = "#FFFFFF", MUTED = "#A6A6A6";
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

function track(g, pieces, box) {
    const all = pieces.flat();
    if (all.length < 2) return false;
    const middle = all.reduce((sum, p) => sum + p[0], 0) / all.length, squeeze = Math.cos(middle * Math.PI / 180);
    const xs = all.map(p => p[1] * squeeze), ys = all.map(p => -p[0]);
    const [left, right, top, bottom] = [Math.min(...xs), Math.max(...xs), Math.min(...ys), Math.max(...ys)];
    const scale = Math.min(box.w / Math.max(right - left, 1e-6), box.h / Math.max(bottom - top, 1e-6));
    const x = p => box.x + (box.w - (right - left) * scale) / 2 + (p[1] * squeeze - left) * scale;
    const y = p => box.y + (box.h - (bottom - top) * scale) / 2 + (-p[0] - top) * scale;

    g.lineJoin = g.lineCap = "round";
    for (const [width, colour] of [[34, "rgb(255 212 0 / .08)"], [20, "rgb(255 212 0 / .16)"], [9, YELLOW]]) {
        g.lineWidth = width;
        g.strokeStyle = colour;
        g.beginPath();
        for (const piece of pieces) piece.forEach((p, i) => (i ? g.lineTo(x(p), y(p)) : g.moveTo(x(p), y(p))));
        g.stroke();
    }
    return true;
}

export async function draw(ride) {
    const logo = await loadImage(new URL("../brand/bbg-motorrad-patch.png", import.meta.url).href);
    try { await Promise.all([document.fonts.load(`700 40px ${DISPLAY}`), document.fonts.load(`500 30px ${TEXT}`)]); } catch { /* the phone's own font */ }

    const canvas = document.createElement("canvas");
    canvas.width = W; canvas.height = H;
    const g = canvas.getContext("2d");
    g.fillStyle = "#0A0A0A";
    g.fillRect(0, 0, W, H);
    const glow = g.createRadialGradient(W * .8, 0, 0, W * .8, 0, 900);
    glow.addColorStop(0, "rgb(255 212 0 / .16)");
    glow.addColorStop(1, "rgb(255 212 0 / 0)");
    g.fillStyle = glow;
    g.fillRect(0, 0, W, H);

    // The official logo as it is, in its own proportions.
    const size = 124;
    if (logo) g.drawImage(logo, EDGE, 72, size, size * logo.naturalHeight / logo.naturalWidth);
    g.textBaseline = "alphabetic";
    g.fillStyle = WHITE;
    g.font = `700 40px ${DISPLAY}`;
    g.fillText("BBG MOTORRAD", EDGE + size + 28, 130);
    g.fillStyle = MUTED;
    g.font = `500 28px ${TEXT}`;
    g.fillText(ride.date, EDGE + size + 28, 172);

    const drawn = track(g, ride.track, { x: EDGE + 30, y: 270, w: W - 2 * EDGE - 60, h: 430 });
    const base = drawn ? 0 : -200; // no track: the numbers move to the middle

    g.fillStyle = WHITE;
    fit(g, ride.name, 700, 58, DISPLAY, W - 2 * EDGE);
    g.fillText(ride.name, EDGE, 850 + base);
    if (ride.rider) {
        g.fillStyle = MUTED;
        fit(g, ride.rider, 500, 30, TEXT, W - 2 * EDGE);
        g.fillText(ride.rider, EDGE, 896 + base);
    }

    g.fillStyle = YELLOW;
    g.font = `700 190px ${DISPLAY}`;
    g.fillText(ride.km, EDGE - 6, 1086 + base);
    const width = g.measureText(ride.km).width;
    g.font = `700 64px ${DISPLAY}`;
    g.fillText("km", EDGE + width + 14, 1086 + base);

    const column = (W - 2 * EDGE) / 3;
    g.fillStyle = "rgb(255 255 255 / .16)";
    g.fillRect(EDGE, 1134 + base, W - 2 * EDGE, 2);
    ride.numbers.forEach(([label, value], i) => {
        g.fillStyle = MUTED;
        g.font = `500 26px ${TEXT}`;
        g.fillText(label, EDGE + i * column, 1186 + base);
        g.fillStyle = WHITE;
        fit(g, value, 700, 46, DISPLAY, column - 24);
        g.fillText(value, EDGE + i * column, 1240 + base);
    });
    g.fillStyle = MUTED;
    g.font = `500 26px ${TEXT}`;
    g.fillText("Ride beyond the ordinary.", EDGE, 1300);

    const blob = await new Promise(ok => canvas.toBlob(ok, "image/jpeg", 0.92));
    if (!blob) return null;
    const key = String(Date.now() + Math.random()), previewUrl = URL.createObjectURL(blob);
    held.set(key, { blob, previewUrl });
    return { key, previewUrl };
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
