import { captureSanitizedPageState, type SanitizedPageState } from "./external-step-tracking";
import { captureScreen, evaluateAutomaticJson, type ScreenModel } from "./automatic-result";

export type Property = "visible" | "checked" | "selected" | "expanded" | "loaded";
export interface Assertion { key: string; property: Property; value: boolean }
export interface ResultRule { version: 2; origin: string; pageIdentity: string; reviewed: boolean; assertions: Assertion[] }
export interface VerificationState extends SanitizedPageState {
    observations: Assertion[];
    ready: boolean;
    pageIdentity: string;
    screen?: ScreenModel;
}
export interface Candidate extends Assertion { label: string }
const properties: Property[] = ["visible", "checked", "selected", "expanded", "loaded"];
const labels = new Map<string, string>(); // Local only. Never included in telemetry.
const selector = "button,a[href],input,select,option,textarea,img,dialog,[role],[aria-selected],[aria-checked],[aria-expanded],h1,h2,h3,[data-testid]";

// Only recognized transport/session fields are removed. File names, resource IDs,
// hash routes and unknown query parameters remain significant.
export function resourceIdentity(address: string): string | null {
    try {
        const url = new URL(address);
        if (!/^https?:$/.test(url.protocol)) return null;
        url.pathname = redactSessionPath(url.pathname);
        for (const key of [...url.searchParams.keys()]) {
            if (/^(PHPSESSID|JSESSIONID|ASP\.NET_SessionId)$/i.test(key)
                || /^X-Amz-(Signature|Credential|Date|Expires|Security-Token|Algorithm|SignedHeaders)$/i.test(key))
                url.searchParams.delete(key);
        }
        url.searchParams.sort();
        return url.href;
    } catch { return null; }
}

export function redactSessionPath(path: string): string {
    return path.replace(/\(S\([^/)]*\)\)/gi, "(S(session))")
        .replace(/;jsessionid=[^/;]*/gi, ";jsessionid=session");
}

function normalized(value: string | null | undefined): string {
    return (value ?? "").replace(/\s+/g, " ").trim();
}
function name(element: Element): string {
    const labelled = element.getAttribute("aria-labelledby")?.split(/\s+/)
        .map(id => element.ownerDocument.getElementById(id)?.textContent ?? "").join(" ");
    const inputLabels = (element as HTMLInputElement).labels;
    return normalized(labelled || element.getAttribute("aria-label")
        || (inputLabels ? Array.from(inputLabels).map(x => x.textContent).join(" ") : "")
        || element.getAttribute("alt") || element.getAttribute("title")
        || (element.matches("input,textarea,select") ? "" : element.textContent));
}
function visible(element: Element): boolean {
    const rect = element.getBoundingClientRect();
    if (!element.isConnected || rect.width <= 0 || rect.height <= 0) return false;
    for (let current: Element | null = element; current; current = current.parentElement) {
        const style = element.ownerDocument.defaultView!.getComputedStyle(current);
        if (style.display === "none" || style.visibility !== "visible" || Number(style.opacity) === 0
            || current.hasAttribute("inert") || current.getAttribute("aria-hidden") === "true") return false;
    }
    return true;
}
function identity(element: Element): string | null {
    const label = name(element);
    const testId = element.getAttribute("data-testid");
    // No position, generated id, name-only radio group or raw HTML fallback.
    if ((!label && !testId) || label.length > 512) return null;
    const scope = element.closest("tr,[role=row],fieldset,[role=group],[role=listitem]");
    const context = scope && scope !== element ? name(scope) : "";
    if (context.length > 1024) return null;
    let resource = "";
    if (element instanceof HTMLImageElement || element instanceof HTMLAnchorElement) {
        const address = resourceIdentity(element instanceof HTMLImageElement ? element.currentSrc || element.src : element.href);
        if (!address) return null; // blob/canvas need an application-specific proof.
        resource = address;
    }
    return JSON.stringify([element.tagName.toLowerCase(), element.getAttribute("role"),
        element.getAttribute("type"), testId || "", label, context, resource]);
}
async function digest(value: string): Promise<string> {
    const bytes = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(value));
    return [...new Uint8Array(bytes)].map(x => x.toString(16).padStart(2, "0")).join("");
}

export async function captureVerificationState(doc: Document = document, includeLegacy = true): Promise<VerificationState> {
    const screen = captureScreen(doc);
    const win = doc.defaultView!;
    const base: SanitizedPageState = includeLegacy ? captureSanitizedPageState(doc) : {
        schemaVersion: 1, origin: win.location.origin, pathname: win.location.pathname, title: "",
        viewport: { width: win.innerWidth, height: win.innerHeight, devicePixelRatio: win.devicePixelRatio },
        scroll: { x: win.scrollX, y: win.scrollY }, elements: [],
        semantic: { dialogs: 0, invalidControls: 0, selectedControls: 0 }, truncated: false
    };
    const pageResource = resourceIdentity(doc.defaultView!.location.href);
    base.pathname = redactSessionPath(base.pathname);
    const elements = includeLegacy ? Array.from(doc.querySelectorAll(selector)).filter(x => !x.closest("[data-cognitive-load-overlay]")) : [];
    // Read the DOM synchronously before hashing, so a single observation does not span renders.
    const raw = elements.slice(0, 500).flatMap(element => {
        const id = identity(element);
        if (!id) return [];
        const shown = element instanceof HTMLOptionElement
            ? !!element.closest("select") && visible(element.closest("select")!) : visible(element);
        const values: Array<{ property: Property; value: boolean }> = [{ property: "visible", value: shown }];
        if (shown) {
            for (const property of ["checked", "selected", "expanded"] as const) {
                const aria = element.getAttribute(`aria-${property}`);
                const native = property === "checked" && element instanceof HTMLInputElement && /^(radio|checkbox)$/.test(element.type)
                    ? element.checked : property === "selected" && element instanceof HTMLOptionElement ? element.selected : undefined;
                const value = native ?? (aria === "true" ? true : aria === "false" ? false : undefined);
                if (value !== undefined) values.push({ property, value });
            }
            if (element instanceof HTMLImageElement)
                values.push({ property: "loaded", value: element.complete && element.naturalWidth > 0 && element.naturalHeight > 0 });
        }
        return [{ id, label: name(element) || "Елемент зі стабільним ідентифікатором", values }];
    });
    const ready = doc.readyState === "complete" && !Array.from(doc.querySelectorAll('[aria-busy="true"]')).some(visible);
    const observations = (await Promise.all(raw.map(async entry => {
        const key = await digest(entry.id);
        labels.set(key, entry.label);
        return entry.values.map(value => ({ key, ...value }));
    }))).flat();
    return { ...base, observations, screen: await screen, ready: ready && pageResource !== null,
        pageIdentity: pageResource ? await digest(pageResource) : "", truncated: base.truncated || elements.length > 500 };
}

export function proposeResults(before: VerificationState, after: VerificationState): Candidate[] {
    if (!after.ready || before.truncated || after.truncated || before.origin !== after.origin) return [];
    return after.observations.filter(item => {
        // An image placeholder being visible does not establish that the image loaded.
        if (item.property === "visible" && item.value
            && after.observations.some(x => x.key === item.key && x.property === "loaded")) return false;
        if (after.observations.filter(x => x.key === item.key && x.property === item.property).length !== 1) return false;
        const old = before.observations.filter(x => x.key === item.key && x.property === item.property);
        // No disappearance assertions from an absent node, nor unchanged ambient controls.
        return old.length === 1 ? old[0].value !== item.value : old.length === 0 && item.value;
    }).map(item => ({ ...item, label: `${labels.get(item.key) ?? "Елемент"}: ${propertyLabel(item.property, item.value)}` }));
}
function propertyLabel(property: Property, value: boolean): string {
    const text = { visible: ["прихований", "видимий"], checked: ["позначку знято", "позначено"],
        selected: ["не вибрано", "вибрано"], expanded: ["згорнуто", "розгорнуто"], loaded: ["не завантажено", "зображення завантажене"] };
    return text[property][value ? 1 : 0];
}

export function isResultRule(value: unknown): value is ResultRule {
    if (!value || typeof value !== "object" || Array.isArray(value)) return false;
    const rule = value as ResultRule;
    return Object.keys(rule).every(x => ["version", "origin", "pageIdentity", "reviewed", "assertions"].includes(x))
        && rule.version === 2 && rule.reviewed === true && typeof rule.origin === "string"
        && /^https?:\/\/[^/]+$/.test(rule.origin) && /^[a-f0-9]{64}$/.test(rule.pageIdentity) && Array.isArray(rule.assertions)
        && rule.assertions.length > 0 && rule.assertions.length <= 100
        && rule.assertions.every(x => x && Object.keys(x).every(k => ["key", "property", "value"].includes(k))
            && /^[a-f0-9]{64}$/.test(x.key) && properties.includes(x.property) && typeof x.value === "boolean");
}

export type VerificationResult = "matched" | "not-matched" | "inconclusive";
export function evaluateResult(state: VerificationState, json?: string | null): VerificationResult {
    if (state.ready && state.screen) {
        const automatic = evaluateAutomaticJson(json, state.origin, state.screen);
        if (automatic) return automatic.outcome;
    }
    if (!json || !state.ready || state.truncated) return "inconclusive";
    try {
        const parsed = JSON.parse(json);
        const rules = parsed?.version === 2 && Array.isArray(parsed.alternatives)
            && Object.keys(parsed).every(x => ["version", "alternatives"].includes(x))
            ? parsed.alternatives : [parsed];
        if (!rules.length || rules.length > 100 || !rules.every(isResultRule)) return "inconclusive";
        const outcomes = (rules as ResultRule[]).map(rule => {
            if (rule.origin !== state.origin || rule.pageIdentity !== state.pageIdentity) return "inconclusive";
            const evidence = rule.assertions.map(expected => {
                const found = state.observations.filter(x => x.key === expected.key && x.property === expected.property);
                return found.length === 1 ? found[0].value === expected.value : null;
            });
            if (evidence.includes(null)) return "inconclusive";
            return evidence.every(Boolean) ? "matched" : "not-matched";
        });
        return outcomes.includes("matched") ? "matched" : outcomes.includes("inconclusive") ? "inconclusive" : "not-matched";
    } catch { return "inconclusive"; }
}

export async function waitForResult(json: string | null | undefined, capture = captureVerificationState,
    isCurrent = () => true, timeoutMs = 5000): Promise<VerificationResult> {
    const deadline = Date.now() + timeoutMs;
    let consecutive = 0;
    let outcome: VerificationResult = "inconclusive";
    do {
        if (!isCurrent()) return "inconclusive";
        outcome = evaluateResult(await capture(), json);
        if (!isCurrent()) return "inconclusive";
        consecutive = outcome === "matched" ? consecutive + 1 : 0;
        if (consecutive >= 2) return "matched";
        await new Promise(resolve => setTimeout(resolve, 250));
    } while (Date.now() < deadline);
    return outcome === "matched" ? "inconclusive" : outcome;
}
