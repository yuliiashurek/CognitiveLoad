import { captureSanitizedPageState, type SanitizedPageState } from "./external-step-tracking";
import { captureScreen, evaluateAutomaticJson, type ScreenModel } from "./automatic-result";

export type Property = "visible" | "checked" | "selected" | "expanded" | "loaded" | "text" | "value";
export interface Assertion { key: string; property: Property; value: boolean | string }
export interface ResultRule { version: 2; origin: string; pageIdentity: string; reviewed: boolean; assertions: Assertion[]; mode?: "result" | "action" | "both"; actions?: string[]; tables?: TableCondition[] }
export interface VerificationState extends SanitizedPageState {
    observations: Assertion[];
    ready: boolean;
    pageIdentity: string;
    screen?: ScreenModel;
    tables?: TableCondition[];
}
export interface Candidate extends Assertion { label: string }
const properties: Property[] = ["visible", "checked", "selected", "expanded", "loaded", "text", "value"];
const priorities = new Map<string, number>();
const labels = new Map<string, string>(); // Local only. Never included in telemetry.
const selector = "button,a[href],input,select,option,textarea,img,dialog,[role],[aria-selected],[aria-checked],[aria-expanded],h1,h2,h3,h4,h5,h6,table,th,td,[role=cell],[role=gridcell],[column-index],[data-column-index],[title],[class],[data-testid],[id]";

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
function structuralName(element: Element): string {
    // Container identity depends on its schema, never changing row values.
    const headers = Array.from(element.querySelectorAll("th,[role=columnheader],[class]"))
        .filter(x => x.matches("th,[role=columnheader]") || /(?:column.?caption|column.?header)/i.test(x.className.toString()))
        .map(x => normalized(x.textContent)).filter(Boolean);
    return [...new Set(headers)].join(" | ").slice(0, 512);
}
function isCollection(element: Element): boolean {
    return element.matches("table,[role=grid],[role=table],[role=treegrid]")
        || /(?:grid|table)[-_](?:view[-_])?(?:container|wrapper)/i.test(element.className.toString());
}
function name(element: Element): string {
    const labelled = element.getAttribute("aria-labelledby")?.split(/\s+/)
        .map(id => element.ownerDocument.getElementById(id)?.textContent ?? "").join(" ");
    const inputLabels = (element as HTMLInputElement).labels;
    return normalized((isCollection(element) ? structuralName(element) : "") || labelled || element.getAttribute("aria-label")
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
const cellSelector = "td,th,[role=cell],[role=gridcell],[column-index],[data-column-index]";
function cellIdentity(element: Element): string | null {
    const text = normalized(element.textContent);
    if (!text || text.length > 4096) return null;
    let collection: Element | null = element.parentElement;
    while (collection && !isCollection(collection)) collection = collection.parentElement;
    if (!collection) return null;
    const column = element.getAttribute("aria-colindex") || element.getAttribute("column-index")
        || element.getAttribute("data-column-index") || (element instanceof HTMLTableCellElement ? String(element.cellIndex) : "");
    // The row's other values (timestamps, status, etc.) are deliberately absent.
    // Repeated indistinguishable cells remain ambiguous rather than selecting the row.
    return JSON.stringify(["cell", element.tagName.toLowerCase(), column, text,
        structuralName(collection), collectionContext(collection)]);
}
function identity(element: Element): string | null {
    if (element.matches(cellSelector)) return cellIdentity(element);
    const label = name(element);
    const testId = element.getAttribute("data-testid");
    const stableId = !label && element.id && !/[0-9]{4,}|[a-f0-9]{12,}/i.test(element.id) ? element.id : "";
    // No position, generated id, name-only radio group or raw HTML fallback.
    if ((!label && !testId && !stableId) || label.length > 512) return null;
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
        element.getAttribute("type"), testId || stableId || "", testId || stableId ? "" : label, context, resource, ...(classSelection(element) !== undefined ? [Array.from(element.classList)
            .filter(x => /(?:tab|header|navigation-item)/i.test(x) && !/(?:active|selected|current|hidden|visible)/i.test(x)).sort().join(" ")] : []), ...(isCollection(element) ? [collectionContext(element), element.getAttribute("role") || Array.from(element.classList).filter(x => /(?:grid|table)[-_](?:view[-_])?(?:container|wrapper)/i.test(x)).sort().join(" ")] : [])]);
}
// Resolve labelled owners through DOM references without storing generated IDs.
// Works with aria-controls and custom attributes that reference a container ID.
function collectionContext(element: Element): string {
    if (!isCollection(element)) return "";
    for (let ancestor: Element | null = element; ancestor && ancestor.tagName !== "BODY"; ancestor = ancestor.parentElement) {
        if (!ancestor.id) continue;
        const owners = Array.from(element.ownerDocument.querySelectorAll("[title],[aria-label],[role=tab]"))
            .filter(x => x !== element && !element.contains(x) && !x.closest("[data-cognitive-load-overlay]")
                && Array.from(x.attributes).some(a => a.name !== "id" && a.value.split(/\s+/).includes(ancestor!.id)));
        const names = [...new Set(owners.map(name).filter(Boolean))];
        if (names.length === 1) return names[0];
    }
    return "";
}
function eligible(element: Element): boolean {
    return element.namespaceURI === "http://www.w3.org/1999/xhtml"
        && !element.closest("script,style,template,noscript,[data-cognitive-load-overlay]")
        && !element.matches("input[type=hidden]");
}
function classSelection(element: Element): boolean | undefined {
    const tokens = Array.from(element.classList);
    const active = tokens.some(x => /^(?:active|selected|current)(?:[-_]|$)|(?:[-_])(?:active|selected|current)$/.test(x));
    // Custom tab widgets often expose their state only through CSS classes.
    const tab = element.matches("[role=tab]") || (element.hasAttribute("title")
        && tokens.some(x => /(?:tab|header|navigation-item)/i.test(x)));
    return tab ? active : undefined;
}
async function digest(value: string): Promise<string> {
    const bytes = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(value));
    return [...new Uint8Array(bytes)].map(x => x.toString(16).padStart(2, "0")).join("");
}

export async function captureVerificationState(doc: Document = document, includeLegacy = true): Promise<VerificationState> {
    const screen = captureScreen(doc);
    const tables = captureTables(doc);
    const win = doc.defaultView!;
    const base: SanitizedPageState = includeLegacy ? captureSanitizedPageState(doc) : {
        schemaVersion: 1, origin: win.location.origin, pathname: win.location.pathname, title: "",
        viewport: { width: win.innerWidth, height: win.innerHeight, devicePixelRatio: win.devicePixelRatio },
        scroll: { x: win.scrollX, y: win.scrollY }, elements: [],
        semantic: { dialogs: 0, invalidControls: 0, selectedControls: 0 }, truncated: false
    };
    const pageResource = resourceIdentity(doc.defaultView!.location.href);
    base.pathname = redactSessionPath(base.pathname);
    const elements = includeLegacy ? Array.from(doc.querySelectorAll(selector)).filter(eligible) : [];
    // Read the DOM synchronously before hashing, so a single observation does not span renders.
    const raw = elements.flatMap(element => {
        const id = identity(element);
        if (!id) return [];
        const shown = element instanceof HTMLOptionElement
            ? !!element.closest("select") && visible(element.closest("select")!) : visible(element);
        const values: Array<{ property: Property; value: boolean | string }> = [{ property: "visible", value: shown }];
        if (shown) {
            // Field contents stay local; only equality fingerprints enter the checkpoint.
            if (element.matches("input:not([type=password]):not([type=hidden]):not([type=file]),textarea,select"))
                values.push({ property: "value", value: String((element as HTMLInputElement).value) });
            if (!element.matches("input,textarea,select") && normalized(element.textContent))
                values.push({ property: "text", value: normalized(element.textContent).slice(0, 4096) });
            for (const property of ["checked", "selected", "expanded"] as const) {
                const aria = element.getAttribute(`aria-${property}`);
                const native = property === "checked" && element instanceof HTMLInputElement && /^(radio|checkbox)$/.test(element.type)
                    ? element.checked : property === "selected" && element instanceof HTMLOptionElement ? element.selected : undefined;
                const value = native ?? (aria === "true" ? true : aria === "false" ? false : property === "selected" ? classSelection(element) : undefined);
                if (value !== undefined) values.push({ property, value });
            }
            if (element instanceof HTMLImageElement)
                values.push({ property: "loaded", value: element.complete && element.naturalWidth > 0 && element.naturalHeight > 0 });
        }
        return [{ id, priority: isCollection(element) ? 90 : element.matches("h1,h2,h3,[role=heading],dialog,[role=dialog]") ? 70 : 0, label: element.matches(cellSelector) ? `Клітинка «${normalized(element.textContent).slice(0,160)}»` : isCollection(element)
            ? `${Array.from(element.classList).some(x => /wrapper/i.test(x)) ? "Контейнер таблиці" : "Таблиця / грід"}: ${name(element)}${collectionContext(element) ? ` — ${collectionContext(element)}` : ""}`
            : name(element) || "Елемент зі стабільним ідентифікатором", values }];
    });
    const ready = doc.readyState === "complete" && !Array.from(doc.querySelectorAll('[aria-busy="true"]')).filter(eligible).some(visible);
    const observations = (await Promise.all(raw.map(async entry => {
        const key = await digest(entry.id);
        labels.set(key, entry.label);
        priorities.set(key, entry.priority);
        return Promise.all(entry.values.map(async value => ({ key, ...value, value: typeof value.value === "string" ? await digest(value.value) : value.value })));
    }))).flat();
    const result = { ...base, observations, screen: await screen, ready: ready && pageResource !== null,
        pageIdentity: pageResource ? await digest(pageResource) : "", truncated: false };
    // Full grid evidence stays local; only selected hashed conditions are persisted.
    Object.defineProperty(result, "tables", { value: await tables, enumerable: false });
    return result;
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
export async function elementCandidates(element: Element, state: VerificationState): Promise<Candidate[]> {
    const candidates = resultCandidates(state);
    const cell = element.closest(cellSelector);
    if (cell) {
        const id = identity(cell);
        if (!id) return [];
        const key = await digest(id);
        return candidates.filter(x => x.key === key);
    }
    const found: Candidate[] = [];
    for (let target: Element | null = element; target && target.tagName !== "BODY"; target = target.parentElement) {
        if (!eligible(target)) continue;
        const id = identity(target);
        if (!id) continue;
        const key = await digest(id);
        found.push(...candidates.filter(x => x.key === key));
        if (isCollection(target)) break;
    }
    return found;
}
export function resultCandidates(state: VerificationState): Candidate[] {
    return state.observations.filter(item => state.observations.filter(x => x.key === item.key && x.property === item.property).length === 1)
        .map(item => ({ ...item, label: `${labels.get(item.key) ?? "Елемент"}: ${propertyLabel(item.property, item.value)}` }));
}
function propertyLabel(property: Property, value: boolean | string): string {
    if (property === "text") return "текст точно відповідає еталону";
    if (property === "value") return "значення точно відповідає еталону";
    const text = { visible: ["прихований", "видимий"], checked: ["позначку знято", "позначено"],
        selected: ["не вибрано", "вибрано"], expanded: ["згорнуто", "розгорнуто"], loaded: ["не завантажено", "зображення завантажене"] };
    return text[property][value ? 1 : 0];
}

export function isResultRule(value: unknown): value is ResultRule {
    if (!value || typeof value !== "object" || Array.isArray(value)) return false;
    const rule = value as ResultRule;
    const count = rule.assertions?.length + (rule.tables?.length ?? 0);
    return (rule.tables === undefined || validTables(rule.tables)) && Object.keys(rule).every(x => ["version", "origin", "pageIdentity", "reviewed", "assertions", "mode", "actions", "tables"].includes(x))
        && rule.version === 2 && rule.reviewed === true && typeof rule.origin === "string"
        && /^https?:\/\/[^/]+$/.test(rule.origin) && /^[a-f0-9]{64}$/.test(rule.pageIdentity) && Array.isArray(rule.assertions)
        && rule.assertions.length <= 100
        && (rule.mode === undefined ? rule.actions === undefined && count > 0
            : ["result", "action", "both"].includes(rule.mode) && Array.isArray(rule.actions)
                && rule.actions.length <= 100 && rule.actions.every(x => /^[a-f0-9]{64}$/.test(x))
                && (rule.mode === "action" ? count === 0 && rule.actions.length > 0
                    : count > 0 && (rule.mode === "both" ? rule.actions.length > 0 : rule.actions.length === 0)))
        && rule.assertions.every(x => x && Object.keys(x).every(k => ["key", "property", "value"].includes(k))
            && /^[a-f0-9]{64}$/.test(x.key) && properties.includes(x.property) && ((x.property === "text" || x.property === "value") ? typeof x.value === "string" && /^[a-f0-9]{64}$/.test(x.value) : typeof x.value === "boolean"));
}

export type VerificationResult = "matched" | "not-matched" | "inconclusive";
export function evaluateResult(state: VerificationState, json?: string | null, actionKeys: string[] = []): VerificationResult {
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
            if (rule.origin !== state.origin) return "inconclusive";
            const actionsMatch = (rule.actions ?? []).every(key => actionKeys.includes(key));
            if (rule.mode === "action") return actionsMatch ? "matched" : "not-matched";
            if (rule.pageIdentity !== state.pageIdentity) return "inconclusive";
            if (!actionsMatch) return "not-matched";
            const evidence = rule.assertions.map(expected => {
                const found = state.observations.filter(x => x.key === expected.key && x.property === expected.property);
                return found.length === 1 ? found[0].value === expected.value : null;
            });
            for (const table of rule.tables ?? []) evidence.push(matchTable(table, state.tables ?? []));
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

// Recommendations are local, reviewable suggestions, never a bypass of result verification.
export function recommendResults(before: VerificationState, after: VerificationState): Candidate[] {
    const changed = proposeResults(before, after).filter(x => x.value === true);
    const score = (x: Candidate): number => x.property === "selected" ? 100 : x.property === "loaded" ? 80
        : x.property === "visible" ? priorities.get(x.key) ?? 0 : 0;
    const ranked = changed.filter(x => score(x) >= 70).sort((a,b) => score(b) - score(a));
    const seen = new Set<string>();
    return ranked.filter(x => { if (seen.has(x.key)) return false; seen.add(x.key); return true; }).slice(0, 3);
}

export interface TableCondition { key: string; rows: Array<Array<{ column: string; value: string }>> }
export interface PickedCell { table: string; row: Element; column: string; value: string; label: string }
const tableCells = "td,[role=cell],[role=gridcell],[column-index],[data-column-index]";
function tableOf(cell: Element): Element | null {
    let node = cell.parentElement;
    while (node && !isCollection(node)) node = node.parentElement;
    return node;
}
function rowOf(cell: Element, table: Element): Element | null {
    for (let row = cell.parentElement; row && row !== table; row = row.parentElement) {
        if (row.matches("tr,[role=row]") || /(?:^|[-_])row(?:$|[-_])/.test(row.className.toString())) return row;
    }
    return null; // Never guess that the whole grid is one row.
}
function columnOf(cell: Element, table: Element): string | null {
    const index = cell.getAttribute("aria-colindex") ?? cell.getAttribute("column-index") ?? cell.getAttribute("data-column-index")
        ?? (cell instanceof HTMLTableCellElement ? String(cell.cellIndex) : null);
    if (index === null) return null;
    const headers = Array.from(table.querySelectorAll("th,[role=columnheader],[class*='column-caption'],[class*='column-header']"));
    const header = headers.find(h => (h.getAttribute("aria-colindex") ?? h.getAttribute("column-index") ?? h.getAttribute("data-column-index")
        ?? (h instanceof HTMLTableCellElement ? String(h.cellIndex) : null)) === index);
    const label = normalized(header?.textContent);
    return label && headers.filter(h => normalized(h.textContent) === label).length === 1 ? `header:${label}` : `column:${index}`;
}
async function tableKey(table: Element): Promise<string> {
    return digest(JSON.stringify(["table-cells", structuralName(table), collectionContext(table), table.getAttribute("aria-label") ?? ""]));
}
export async function pickTableCell(target: Element): Promise<PickedCell | null> {
    const cell = target.closest(tableCells);
    if (!cell || !eligible(cell) || !visible(cell) || cell.matches("th,[role=columnheader]") || cell.closest("thead")) return null;
    const table = tableOf(cell);
    if (!table) return null;
    const row = rowOf(cell, table), column = columnOf(cell, table), value = normalized(cell.textContent);
    if (!row || !column || value.length > 4096) return null;
    return { table: await tableKey(table), row, column: await digest(column), value: await digest(value), label: `${column.replace(/^(header|column):/, "Колонка ")} = «${value}»` };
}
export function tableRules(cells: PickedCell[]): TableCondition[] {
    const tables = new Map<string, Map<Element, PickedCell[]>>();
    for (const cell of cells) {
        if (!tables.has(cell.table)) tables.set(cell.table, new Map());
        const rows = tables.get(cell.table)!;
        if (!rows.has(cell.row)) rows.set(cell.row, []);
        rows.get(cell.row)!.push(cell);
    }
    return [...tables].map(([key, rows]) => ({ key, rows: [...rows.values()].map(row => row.map(({ column, value }) => ({ column, value }))) }));
}
async function captureTables(doc: Document): Promise<TableCondition[]> {
    const groups = new Map<Element, Map<Element, Array<{ column: string; value: string }>>>();
    for (const cell of Array.from(doc.querySelectorAll(tableCells))) {
        if (!eligible(cell) || !visible(cell) || cell.closest("thead") || cell.matches("[role=columnheader]") || cell.querySelector(tableCells)) continue;
        const table = tableOf(cell);
        if (!table) continue;
        const row = rowOf(cell, table), column = columnOf(cell, table), value = normalized(cell.textContent);
        if (!row || !column || value.length > 4096) continue;
        if (!groups.has(table)) groups.set(table, new Map());
        const rows = groups.get(table)!;
        if (!rows.has(row)) rows.set(row, []);
        rows.get(row)!.push({ column, value });
    }
    return Promise.all([...groups].map(async ([table, rows]) => ({key: await tableKey(table), rows: await Promise.all([...rows.values()].map(row => Promise.all(row.map(async c => ({column: await digest(c.column), value: await digest(c.value)})))))})));
}
export function validTables(value: unknown): value is TableCondition[] {
    const hash = (v: unknown) => typeof v === "string" && /^[a-f0-9]{64}$/.test(v);
    return Array.isArray(value) && value.length <= 100 && value.every(t => t && Object.keys(t).every(k => ["key","rows"].includes(k)) && hash(t.key)
        && Array.isArray(t.rows) && t.rows.length > 0 && t.rows.length <= 100 && t.rows.every((r: any) => Array.isArray(r) && r.length > 0 && r.length <= 100
            && new Set(r.map(c => c.column)).size === r.length && r.every(c => c && Object.keys(c).every(k => ["column","value"].includes(k)) && hash(c.column) && hash(c.value))));
}
export function matchTable(expected: TableCondition, tables: TableCondition[]): boolean | null {
    const found = tables.filter(t => t.key === expected.key);
    if (found.length !== 1) return null;
    const rows = found[0].rows;
    const assigned = new Map<number, number>();
    function assign(wanted: number, seen: Set<number>): boolean {
        for (let i = 0; i < rows.length; i++) {
            if (seen.has(i) || !expected.rows[wanted].every(c => {
                const cells = rows[i].filter(x => x.column === c.column);
                return cells.length === 1 && cells[0].value === c.value;
            })) continue;
            seen.add(i);
            if (!assigned.has(i) || assign(assigned.get(i)!, seen)) { assigned.set(i, wanted); return true; }
        }
        return false;
    }
    // Missing evidence may be outside a virtualized/paginated grid: never claim failure from unseen rows.
    return expected.rows.every((_, i) => assign(i, new Set())) ? true : null;
}
