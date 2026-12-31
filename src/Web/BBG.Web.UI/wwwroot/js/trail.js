// Trail mode's warning when the rider leaves the route: a sound, and a buzz where the phone allows it (iPhones don't, for web apps).
let audio = null;

// Browsers allow sound only after a touch: called when trail mode is switched on, and again at the next touch after a restart.
export function prepare() {
    const Audio = window.AudioContext || window.webkitAudioContext;
    if (!Audio) return;
    audio ??= new Audio();
    if (audio.state === "running") return;
    audio.resume().catch(() => { });
    addEventListener("pointerdown", () => audio.resume().catch(() => { }), { once: true });
}

// Two falling tones: off the route. Two rising ones: back on it.
export function signal(offRoute) {
    try { navigator.vibrate?.(offRoute ? [400, 150, 400] : [150]); } catch { /* sound only */ }
    if (audio?.state !== "running") return;
    (offRoute ? [880, 587] : [587, 880]).forEach((pitch, i) => {
        const at = audio.currentTime + i * 0.28, tone = audio.createOscillator(), volume = audio.createGain();
        tone.frequency.value = pitch;
        volume.gain.setValueAtTime(0.0001, at);
        volume.gain.exponentialRampToValueAtTime(0.8, at + 0.02);
        volume.gain.exponentialRampToValueAtTime(0.0001, at + 0.25);
        tone.connect(volume).connect(audio.destination);
        tone.start(at);
        tone.stop(at + 0.26);
    });
}
