// The dark screen: black, deaf to touches, and the phone stays unlocked underneath, so that the GPS goes on. iPhones
// stop a website's GPS the moment they are locked. Also notices how long the page was away.
const HOLD = 1200, AWAY = 20000;

// Websites on the Home Screen could not keep an iPhone awake before iOS 18.4, though they were told they could.
function forgetful() {
    const ios = /iPhone OS (\d+)_(\d+)/.exec(navigator.userAgent);
    return !!ios && navigator.standalone === true && (+ios[1] < 18 || (+ios[1] === 18 && +ios[2] < 4));
}

export function watch(dialog, button, page) {
    let lock = null, timer = null, hiddenAt = null;

    const stayAwake = async () => {
        if (!dialog.open || lock || document.visibilityState !== "visible") return !!lock;
        try {
            const mine = lock = await navigator.wakeLock.request("screen");
            mine.addEventListener("release", () => { if (lock === mine) lock = null; }, { once: true });
            if (!dialog.open) mine.release();
        } catch { return false; } // battery saver
        return true;
    };
    const release = () => { clearTimeout(timer); button.classList.remove("holding"); };
    const close = () => { release(); if (dialog.open) dialog.close(); };

    button.addEventListener("pointerdown", e => {
        try { button.setPointerCapture(e.pointerId); } catch { /* gone again */ }
        release();
        button.classList.add("holding");
        timer = setTimeout(close, HOLD);
    });
    for (const name of ["pointerup", "pointercancel"]) button.addEventListener(name, release);
    button.addEventListener("keydown", e => { if (e.key === "Enter" || e.key === " ") close(); });
    dialog.addEventListener("contextmenu", e => e.preventDefault());
    dialog.addEventListener("close", () => { release(); lock?.release(); lock = null; page.invokeMethodAsync("Closed"); });

    const seen = () => {
        if (document.visibilityState !== "visible") { hiddenAt ??= Date.now(); return; }
        stayAwake();
        if (hiddenAt && Date.now() - hiddenAt >= AWAY) page.invokeMethodAsync("WasAway", hiddenAt, Date.now());
        hiddenAt = null;
    };
    document.addEventListener("visibilitychange", seen);

    return {
        /** False when the phone may lock by itself. */
        async open() {
            if (!dialog.open) dialog.showModal();
            return await stayAwake() && !forgetful();
        },
        close,
        dispose() { document.removeEventListener("visibilitychange", seen); lock?.release(); lock = null; }
    };
}
