import { featureHash, normalizeScreenText } from "./automatic-result";

// Navigation identity deliberately excludes headings, dialogs, form values, table rows, counters and
// completion buttons. Only hashes leave the document. Same-document apps need
// selected navigation to distinguish their screens.
export function navigationIdentity(doc: Document): string {
    const anchors = Array.from(doc.querySelectorAll(".tab-header.active-header,.tab-header.selected,[role=tab][aria-selected=true],nav [aria-current],[role=navigation] [aria-current]"))
        .filter(el => !el.closest("[data-cognitive-load-overlay],dialog,[role=dialog]") && el.getClientRects().length > 0
            && doc.defaultView?.getComputedStyle(el).visibility !== "hidden")
        .map(el => normalizeScreenText(el.getAttribute("aria-label") || el.getAttribute("title") || el.textContent || ""))
        .filter(Boolean).sort();    const url = new URL(doc.URL);
    // Query values can contain entered data and do not define a page. Hash routes
    // are included only for router-style paths, never arbitrary fragment text.
    return JSON.stringify([url.origin, normalizeScreenText(url.pathname), url.hash.startsWith("#/") ? url.hash.split("?")[0] : "", anchors]);
}

export class StableVisits {
    private candidate = "";
    private since = 0;
    public constructor(private previous = "") {}
    public observe(identity: string, now: number): string | null {
        if (identity !== this.candidate) { this.candidate = identity; this.since = now; return null; }
        if (now - this.since < 400 || identity === this.previous) return null;
        this.previous = identity;
        return identity;
    }
}

export function observeScreenVisits(doc: Document, task: string,
    publish: (payload: Record<string, unknown>) => void): () => void {
    const storageKey = `cognitive-load-screen-v3:${task}`;
    let previous = "";
    try { previous = sessionStorage.getItem(storageKey) || ""; } catch { /* storage may be disabled */ }
    const visits = new StableVisits(previous);
    let stopped = false, busy = false, lastHealth = -Infinity;
    let lastRoute = "", lastIdentity = "";
    async function sample(): Promise<void> {
        if (stopped || busy || doc.visibilityState === "hidden") return;
        busy = true;
        try {
            const navigation = navigationIdentity(doc);
            const parts = JSON.parse(navigation);
            const hasAnchors = (parts[3] as string[]).length > 0;
            const route = JSON.stringify(parts.slice(0,3));
            // A route alone cannot establish coverage of same-URL application
            // screens. Unrecognised/canvas-only pages must not become a valid zero.
            // A modal/loading overlay may temporarily hide navigation. Do not
            // fabricate an exit and return when the selected tab reappears.
            const identity = !hasAnchors && route === lastRoute && lastIdentity
                ? lastIdentity : await featureHash(navigation);
            if (stopped) return;
            lastRoute = route; lastIdentity = identity;
            const state = visits.observe(identity, performance.now());
            if (state) {
                publish({ logicalStateId: `screen-v3:${state}`, kind: "screen-visit" });
                try { sessionStorage.setItem(storageKey, state); } catch { /* optional continuity */ }
            }
            if (hasAnchors && performance.now() - lastHealth >= 2000) {
                lastHealth = performance.now();
                publish({ kind: "screen-observer-health" });
            }
        } finally { busy = false; }
    }
    const timer = setInterval(() => void sample(), 200);
    void sample();
    return () => { stopped = true; clearInterval(timer); };
}
