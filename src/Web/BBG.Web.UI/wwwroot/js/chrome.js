// Page chrome for the website and the app: compact navbar on scroll, scroll reveals, a light hero parallax.
// Plain script (no framework), loaded once from index.html. Blazor swaps the page content, so everything
// here re-checks the DOM after each change instead of binding to elements once.
(function () {
    const root = document.documentElement;
    root.classList.add("js");

    // What index.html found out about the device (html.ios / html.android / html.home-screen), for components.
    window.bbgDevice = () => ({
        ios: root.classList.contains("ios"),
        android: root.classList.contains("android"),
        homeScreen: root.classList.contains("home-screen"),
    });
    window.bbgHint = {
        seen: key => { try { return localStorage.getItem("bbg-hint-" + key) === "1"; } catch { return false; } },
        dismiss: key => { try { localStorage.setItem("bbg-hint-" + key, "1"); } catch { } },
    };
    const reduce = window.matchMedia("(prefers-reduced-motion: reduce)");

    let ticking = false;
    function onScroll() {
        if (ticking) return;
        ticking = true;
        requestAnimationFrame(() => {
            ticking = false;
            const y = window.scrollY;
            root.classList.toggle("scrolled", y > 24);
            if (!reduce.matches) {
                const media = document.querySelector(".hero .hero-media");
                if (media && y < window.innerHeight * 1.2) media.style.setProperty("--parallax", (y * 0.28).toFixed(1) + "px");
            }
        });
    }
    window.addEventListener("scroll", onScroll, { passive: true });

    const io = "IntersectionObserver" in window
        ? new IntersectionObserver(entries => {
            for (const e of entries) if (e.isIntersecting) { e.target.classList.add("in"); io.unobserve(e.target); }
        }, { rootMargin: "0px 0px -8% 0px", threshold: 0.08 })
        : null;

    function scan() {
        // A page whose first block is a full-bleed hero gets the transparent navbar over it.
        const main = document.querySelector("main.shell");
        const first = main && main.firstElementChild;
        root.classList.toggle("over-hero", !!(first && first.classList.contains("hero")));
        for (const el of document.querySelectorAll("[data-reveal]:not(.in):not([data-watched])")) {
            el.setAttribute("data-watched", "");
            if (io && !reduce.matches) io.observe(el); else el.classList.add("in");
        }
        onScroll();
    }

    let pending = false;
    new MutationObserver(() => {
        if (pending) return;
        pending = true;
        requestAnimationFrame(() => { pending = false; scan(); });
    }).observe(document.body, { childList: true, subtree: true });
    document.addEventListener("DOMContentLoaded", scan);
    scan();
})();
