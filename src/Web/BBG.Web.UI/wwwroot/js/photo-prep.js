// Prepares a photo in the browser before it is shared: a 640 px copy for the grid and a 1920 px copy for
// full-screen viewing, re-encoded as WebP (JPEG where the browser cannot write WebP). Re-encoding also
// drops the camera's metadata, including the GPS position of where the photo was taken.
const held = new Map();

const THUMB = 640, LARGE = 1920, QUALITY = 0.82;

function fit(w, h, max) {
    const scale = Math.min(1, max / Math.max(w, h));
    return [Math.max(1, Math.round(w * scale)), Math.max(1, Math.round(h * scale))];
}

function encode(bitmap, max, type) {
    const [w, h] = fit(bitmap.width, bitmap.height, max);
    const canvas = document.createElement('canvas');
    canvas.width = w; canvas.height = h;
    const ctx = canvas.getContext('2d');
    ctx.imageSmoothingQuality = 'high';
    ctx.drawImage(bitmap, 0, 0, w, h);
    return new Promise((resolve, reject) =>
        canvas.toBlob(b => b ? resolve({ blob: b, w, h }) : reject(new Error('This photo could not be prepared.')), type, QUALITY));
}

/** Reads the chosen file and keeps both sizes. Returns what the page shows, plus a key to send them later. */
export async function prepare(input) {
    const file = input?.files?.[0];
    if (!file) return null;
    const photo = await prepareFile(file);
    input.value = '';
    return photo;
}

/** The same for a picture the site drew itself. */
export async function prepareFile(file) {
    if (!file.type.startsWith('image/')) throw new Error('Choose a photo (JPEG, PNG, WebP or HEIC).');

    let bitmap;
    try { bitmap = await createImageBitmap(file, { imageOrientation: 'from-image' }); }
    catch { throw new Error('This photo format can\'t be read here. Try a JPEG.'); }

    try {
        let large = await encode(bitmap, LARGE, 'image/webp');
        let type = 'image/webp';
        if (large.blob.type !== 'image/webp') { // Safari writes PNG when asked for WebP
            type = 'image/jpeg';
            large = await encode(bitmap, LARGE, type);
        }
        const thumb = await encode(bitmap, THUMB, type);
        const key = crypto.randomUUID ? crypto.randomUUID() : String(Date.now() + Math.random());
        const previewUrl = URL.createObjectURL(thumb.blob);
        held.set(key, { thumb: thumb.blob, large: large.blob, previewUrl });
        return { key, width: large.w, height: large.h, type, thumbBytes: thumb.blob.size, largeBytes: large.blob.size, previewUrl };
    } finally {
        bitmap.close?.();
    }
}

/** One prepared size, streamed to .NET for the upload. */
export function blob(key, size) {
    const entry = held.get(key);
    if (!entry) throw new Error('Choose the photo again.');
    return entry[size];
}

export function discard(key) {
    const entry = held.get(key);
    if (entry) URL.revokeObjectURL(entry.previewUrl);
    held.delete(key);
}

/** The same, for a file input found by its id (when .NET holds no reference to it, as in a list). */
export function prepareById(id) {
    return prepare(document.getElementById(id));
}
