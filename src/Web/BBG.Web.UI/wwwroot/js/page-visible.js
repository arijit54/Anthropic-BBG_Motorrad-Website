// Whether the page can be seen: nothing is asked for while the screen is off or another app is open.
export const visible = () => document.visibilityState === "visible";
