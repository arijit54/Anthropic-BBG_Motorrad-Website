// The climb chart is a slider (touch, keys); with a mouse, pointing is enough.
export function attach(input) {
    input.addEventListener("pointermove", e => {
        if (e.pointerType !== "mouse") return;
        const box = input.getBoundingClientRect();
        input.value = Number(input.max) * Math.min(1, Math.max(0, (e.clientX - box.left) / box.width));
        input.dispatchEvent(new Event("input", { bubbles: true }));
    });
}
