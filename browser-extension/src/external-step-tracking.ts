export interface ExternalTaskStepContext {
    id: string;
    order: number;
    instruction: string;
    isRequired: boolean;
    completionSignatureJson?: string | null;
    completionSignatureVersion?: number | null;
    completionSignatureConfidence?: number | null;
}

export interface SanitizedPageState {
    schemaVersion: 1;
    origin: string;
    pathname: string;
    title: string;
    viewport: { width: number; height: number; devicePixelRatio: number };
    scroll: { x: number; y: number };
    elements: SanitizedElementState[];
    semantic: { dialogs: number; invalidControls: number; selectedControls: number };
    truncated: boolean;
}

export interface SanitizedElementState {
    locatorHash: string;
    tag: string;
    role: string | null;
    type: string | null;
    visible: boolean;
    checked: boolean | null;
    selected: boolean | null;
    disabled: boolean;
    expanded: boolean | null;
    bounds: { x: number; y: number; width: number; height: number };
}

const MAX_ELEMENTS = 500;
const interactiveSelector = "button,a[href],input,select,textarea,[role=button],[role=link],[role=tab],[role=menuitem],[role=checkbox],[role=radio],[role=option],[role=dialog],[aria-selected],[aria-checked],[aria-expanded],[aria-invalid]";

export function captureSanitizedPageState(doc: Document = document): SanitizedPageState {
    const win = doc.defaultView ?? window;
    const candidates = Array.from(doc.querySelectorAll(interactiveSelector));
    const elements = candidates.slice(0, MAX_ELEMENTS).map((element, index) => sanitizeElement(element, index, win));
    return {
        schemaVersion: 1,
        origin: win.location.origin,
        pathname: win.location.pathname,
        // Page titles can contain user names, document names or other arbitrary text.
        // Keep only a stable local fingerprint for state comparison.
        title: doc.title ? `title-${fnv1a(doc.title)}` : "",
        viewport: { width: win.innerWidth, height: win.innerHeight, devicePixelRatio: finite(win.devicePixelRatio, 1) },
        scroll: { x: finite(win.scrollX), y: finite(win.scrollY) },
        elements,
        semantic: {
            dialogs: elements.filter(x => x.role === "dialog").length,
            invalidControls: candidates.filter(x => x.matches(":invalid,[aria-invalid=true]")).length,
            selectedControls: elements.filter(x => x.checked === true || x.selected === true).length
        },
        truncated: candidates.length > MAX_ELEMENTS
    };
}

export function matchesCompletionSignature(state: SanitizedPageState, json?: string | null): boolean {
    if (!json) return false;
    try {
        const rule = JSON.parse(json) as Record<string, unknown>;
        const pathname = typeof rule.pathname === "string" ? rule.pathname : null;
        const hashes = Array.isArray(rule.requiredElementHashes)
            ? rule.requiredElementHashes.filter((x): x is string => typeof x === "string") : [];
        const checkedHashes = stringArray(rule.requiredCheckedElementHashes);
        const selectedHashes = stringArray(rule.requiredSelectedElementHashes);
        const expandedHashes = stringArray(rule.requiredExpandedElementHashes);
        const minSelected = Number.isInteger(rule.minSelectedControls) ? Number(rule.minSelectedControls) : null;
        const signals = [
            pathname ? state.pathname === pathname : null,
            hashes.length ? hashes.every(hash => state.elements.some(x => x.locatorHash === hash && x.visible)) : null,
            checkedHashes.length
                ? checkedHashes.every(hash => state.elements.some(x => x.locatorHash === hash && x.checked === true))
                : null,
            selectedHashes.length
                ? selectedHashes.every(hash => state.elements.some(x => x.locatorHash === hash && x.selected === true))
                : null,
            expandedHashes.length
                ? expandedHashes.every(hash => state.elements.some(x => x.locatorHash === hash && x.expanded === true))
                : null,
            minSelected !== null ? state.semantic.selectedControls >= minSelected : null
        ].filter((x): x is boolean => x !== null);
        return signals.length > 0 && signals.every(Boolean);
    } catch { return false; }
}

export function detectCompletionSignature(
    before: SanitizedPageState,
    after: SanitizedPageState): { rule: Record<string, unknown>; summary: string } {
    const added = after.elements.filter(item => item.visible && !before.elements.some(old => old.locatorHash === item.locatorHash))
        .slice(0, 3).map(item => item.locatorHash);
    const checked = after.elements.filter(item => item.checked === true).map(item => item.locatorHash);
    const selected = after.elements.filter(item => item.selected === true).map(item => item.locatorHash);
    const expanded = after.elements.filter(item => item.expanded === true).map(item => item.locatorHash);
    const rule: Record<string, unknown> = {};
    const labels: string[] = [];
    if (before.pathname !== after.pathname) { rule.pathname = after.pathname; labels.push("URL path"); }
    if (added.length) { rule.requiredElementHashes = added; labels.push("visible semantic elements"); }
    if (checked.length) { rule.requiredCheckedElementHashes = checked; labels.push("checked controls"); }
    if (selected.length) { rule.requiredSelectedElementHashes = selected; labels.push("selected options"); }
    if (expanded.length) { rule.requiredExpandedElementHashes = expanded; labels.push("expanded controls"); }
    if (after.semantic.selectedControls > before.semantic.selectedControls) {
        rule.minSelectedControls = after.semantic.selectedControls; labels.push("selected control count");
    }
    if (labels.length === 0) {
        rule.requiredElementHashes = after.elements.filter(x => x.visible).slice(-2).map(x => x.locatorHash);
        labels.push("final semantic state");
    }
    return { rule, summary: labels.join(" + ") };
}

export function classifyAutomaticSeverity(kind: "failed-completion" | "validation" | "abandoned", recoveryActions = 0): 1 | 2 | 3 {
    if (kind === "abandoned") return 3;
    if (kind === "failed-completion") return 2;
    return recoveryActions > 3 ? 2 : 1;
}

function sanitizeElement(element: Element, index: number, win: Window): SanitizedElementState {
    const html = element as HTMLElement;
    const input = element as HTMLInputElement;
    const option = element as HTMLOptionElement;
    const rect = element.getBoundingClientRect();
    const role = element.getAttribute("role")?.toLowerCase() || inferredRole(element);
    const explicitIdentity = element.getAttribute("data-testid") || element.id || element.getAttribute("name");
    // The raw attribute value never leaves the page: it is used only as input to the local hash.
    // Prefer a stable explicit identity when one exists. Appending the candidate index or DOM
    // position made stateful controls change identity whenever a responsive page rebuilt its layout.
    const locatorHash = createPrivacySafeLocatorHash(element.tagName.toLowerCase(), role, input.type || null,
        explicitIdentity, structuralPosition(element), index);
    return {
        locatorHash,
        tag: element.tagName.toLowerCase().slice(0, 32),
        role,
        type: input.type ? input.type.toLowerCase().slice(0, 32) : null,
        visible: isVisible(element, win, rect),
        checked: "checked" in input && (input.type === "checkbox" || input.type === "radio") ? Boolean(input.checked) : ariaBoolean(element, "aria-checked"),
        selected: "selected" in option ? Boolean(option.selected) : ariaBoolean(element, "aria-selected"),
        disabled: element.matches(":disabled,[aria-disabled=true]") || Boolean(element.closest("[inert]")),
        expanded: ariaBoolean(element, "aria-expanded"),
        bounds: { x: finite(rect.x), y: finite(rect.y), width: Math.max(0, finite(rect.width)), height: Math.max(0, finite(rect.height)) }
    };
}

export function createPrivacySafeLocatorHash(tag: string, role: string | null, type: string | null,
    explicitIdentity: string | null, position: string, index: number): string {
    const safeIdentity = explicitIdentity
        ? [tag, role || "", type || "", explicitIdentity].join("|")
        : [tag, role || "", type || "", position, String(index)].join("|");
    return `e${fnv1a(safeIdentity)}`;
}

function isVisible(element: Element, win: Window, rect: DOMRect): boolean {
    if (!element.isConnected || rect.width <= 0 || rect.height <= 0) return false;
    let current: Element | null = element;
    while (current) {
        const style = win.getComputedStyle(current);
        if (style.display === "none" || style.visibility === "hidden" || style.visibility === "collapse") return false;
        current = current.parentElement;
    }
    return true;
}

function structuralPosition(element: Element): string {
    const parts: number[] = [];
    let current: Element | null = element;
    for (let depth = 0; current?.parentElement && depth < 8; depth++, current = current.parentElement)
        parts.push(Array.prototype.indexOf.call(current.parentElement.children, current));
    return parts.reverse().join(".");
}

function inferredRole(element: Element): string | null {
    const tag = element.tagName.toLowerCase();
    if (tag === "button") return "button";
    if (tag === "a" && element.hasAttribute("href")) return "link";
    if (["input", "select", "textarea"].includes(tag)) return "control";
    return null;
}

function ariaBoolean(element: Element, name: string): boolean | null {
    const value = element.getAttribute(name);
    return value === "true" ? true : value === "false" ? false : null;
}

function finite(value: number, fallback = 0): number { return Number.isFinite(value) ? value : fallback; }
function stringArray(value: unknown): string[] {
    return Array.isArray(value) ? value.filter((item): item is string => typeof item === "string") : [];
}
function fnv1a(value: string): string {
    let hash = 0x811c9dc5;
    for (let i = 0; i < value.length; i++) { hash ^= value.charCodeAt(i); hash = Math.imul(hash, 0x01000193); }
    return (hash >>> 0).toString(16).padStart(8, "0");
}
