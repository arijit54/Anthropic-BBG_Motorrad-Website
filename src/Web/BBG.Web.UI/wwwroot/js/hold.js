// Press-and-hold support: keep receiving the pointer until it is released, wherever it drifts,
// so a thumb that slips on a bumpy road neither cancels the hold nor leaves it running.
export function capture(element, pointerId) {
    try { element.setPointerCapture(pointerId); } catch { /* pointer already gone */ }
}
