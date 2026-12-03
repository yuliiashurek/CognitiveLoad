import { captureSanitizedPageState, type SanitizedPageState } from "./external-step-tracking";
import { captureScreen, evaluateAutomaticJson, type ScreenModel } from "./automatic-result";

export type Property = "visible" | "checked" | "selected" | "expanded" | "loaded" | "text" | "value";
export interface Assertion
{
	key: string;
	property: Property;
	value: boolean | string
}
export interface ResultRule
{
	version: 2;
	origin: string;
	pageIdentity: string;
	reviewed: boolean;
	assertions: Assertion[];
	mode?: "result" | "action" | "both";
	actions?: string[];
	tables?: TableCondition[]
}
export interface VerificationState
	extends SanitizedPageState
{
	observations: Assertion[];
	ready: boolean;
	pageIdentity: string;
	screen?: ScreenModel;
	tables?: TableCondition[];
}
export interface Candidate
	extends Assertion
{
	label: string
}
const properties: Property[] = ["visible", "checked", "selected", "expanded", "loaded", "text", "value"];
const priorities = new Map<string, number>();
const labels = new Map<string, string>(); // Local only. Never included in telemetry.
const selector = "button,a[href],input,select,option,textarea,img,dialog,[role],[aria-selected],[aria-checked],[aria-expanded],h1,h2,h3,h4,h5,h6,table,th,td,[role=cell],[role=gridcell],[column-index],[data-column-index],[title],[class],[data-testid],[id]";

// One reader per synchronous DOM capture. Reuse shared ancestors and table metadata,
// but never carry DOM-derived values into a later verification of the page.
class DomReadCache
{
	readonly structuralNames = new WeakMap<Element, string>();
	readonly names = new WeakMap<Element, string>();
	readonly contexts = new WeakMap<Element, string>();
	readonly ancestorVisibility = new WeakMap<Element, boolean>();
	readonly columns = new WeakMap<Element, Map<string, string>>();
	owners?: Element[];
}
function cached<T>(cache: WeakMap<Element, T>, element: Element, read: () => T): T
{
	if (cache.has(element))
	{
		return cache.get(element)!;
	}
	const value = read();
	cache.set(element, value);
	return value;
}
function captureDigest(): typeof digest
{
	const hashes = new Map<string, Promise<string>>();
	return value =>
	{
		let hash = hashes.get(value);
		if (!hash)
		{
			hash = digest(value);
			hashes.set(value, hash);
		}
		return hash;
	};
}

// Only recognized transport/session fields are removed. File names, resource IDs,
// hash routes and unknown query parameters remain significant.
export function resourceIdentity(address: string): string | null
{
	try
	{
		const url = new URL(address);
		if (!/^https?:$/.test(url.protocol))
		{
			return null;
		}
		url.pathname = redactSessionPath(url.pathname);
		for (const key of [...url.searchParams.keys()])
		{
			if (/^(PHPSESSID|JSESSIONID|ASP\.NET_SessionId)$/i.test(key)
				|| /^X-Amz-(Signature|Credential|Date|Expires|Security-Token|Algorithm|SignedHeaders)$/i.test(key))
			{
				url.searchParams.delete(key);
			}
		}
		url.searchParams.sort();
		return url.href;
	}
	catch
	{
		return null;
	}
}

export function redactSessionPath(path: string): string
{
	return path.replace(/\(S\([^/)]*\)\)/gi, "(S(session))")
		.replace(/;jsessionid=[^/;]*/gi, ";jsessionid=session");
}

function normalized(value: string | null | undefined): string
{
	return (value ?? "").replace(/\s+/g, " ").trim();
}
function structuralName(element: Element, cache: DomReadCache): string
{
	// Container identity depends on its schema, never changing row values.
	return cached(cache.structuralNames, element, () =>
	{
		const headers = Array.from(element.querySelectorAll("th,[role=columnheader],[class]"))
			.filter(x => x.matches("th,[role=columnheader]") || /(?:column.?caption|column.?header)/i.test(
				x.className.toString()))
			.map(x => normalized(x.textContent)).filter(Boolean);
		return [...new Set(headers)].join(" | ").slice(0, 512);
	});
}
function isCollection(element: Element): boolean
{
	return element.matches("table,[role=grid],[role=table],[role=treegrid]")
		|| /(?:grid|table)[-_](?:view[-_])?(?:container|wrapper)/i.test(element.className.toString());
}
function name(element: Element, cache: DomReadCache): string
{
	return cached(cache.names, element, () =>
	{
		const labelled = element.getAttribute("aria-labelledby")?.split(/\s+/)
			.map(id => element.ownerDocument.getElementById(id)?.textContent ?? "").join(" ");
		const inputLabels = (element as HTMLInputElement).labels;
		return normalized(
			(isCollection(element) ? structuralName(element, cache) : "") || labelled || element.getAttribute(
				"aria-label")
			|| (inputLabels ? Array.from(inputLabels).map(x => x.textContent).join(" ") : "")
			|| element.getAttribute("alt") || element.getAttribute("title")
			|| (element.matches("input,textarea,select") ? "" : element.textContent));
	});
}
function ancestorsVisible(element: Element, cache: DomReadCache): boolean
{
	return cached(cache.ancestorVisibility, element, () =>
	{
		const style = element.ownerDocument.defaultView!.getComputedStyle(element);
		return style.display !== "none" && style.visibility === "visible" && Number(style.opacity) !== 0
			&& !element.hasAttribute("inert") && element.getAttribute("aria-hidden") !== "true"
			&& (!element.parentElement || ancestorsVisible(element.parentElement, cache));
	});
}
function visible(element: Element, cache: DomReadCache): boolean
{
	const rect = element.getBoundingClientRect();
	if (!element.isConnected || rect.width <= 0 || rect.height <= 0)
	{
		return false;
	}
	return ancestorsVisible(element, cache);
}
const cellSelector = "td,th,[role=cell],[role=gridcell],[column-index],[data-column-index]";
function cellIdentity(element: Element, cache: DomReadCache): string | null
{
	const text = normalized(element.textContent);
	if (!text || text.length > 4096)
	{
		return null;
	}
	let collection: Element | null = element.parentElement;
	while (collection && !isCollection(collection))
		collection = collection.parentElement;
	if (!collection)
	{
		return null;
	}
	const column = element.getAttribute("aria-colindex") || element.getAttribute("column-index")
		|| element.getAttribute("data-column-index") || (element instanceof HTMLTableCellElement ? String(
			element.cellIndex) : "");
	// The row's other values (timestamps, status, etc.) are deliberately absent.
	// Repeated indistinguishable cells remain ambiguous rather than selecting the row.
	return JSON.stringify(["cell", element.tagName.toLowerCase(), column, text,
		structuralName(collection, cache), collectionContext(collection, cache)]);
}
function identity(element: Element, cache: DomReadCache): string | null
{
	if (element.matches(cellSelector))
	{
		return cellIdentity(element, cache);
	}
	const label = name(element, cache);
	const testId = element.getAttribute("data-testid");
	const stableId = !label && element.id && !/[0-9]{4,}|[a-f0-9]{12,}/i.test(element.id) ? element.id : "";
	// No position, generated id, name-only radio group or raw HTML fallback.
	if ((!label && !testId && !stableId) || label.length > 512)
	{
		return null;
	}
	const scope = element.closest("tr,[role=row],fieldset,[role=group],[role=listitem]");
	const context = scope && scope !== element ? name(scope, cache) : "";
	if (context.length > 1024)
	{
		return null;
	}
	let resource = "";
	if (element instanceof HTMLImageElement || element instanceof HTMLAnchorElement)
	{
		const address = resourceIdentity(
			element instanceof HTMLImageElement ? element.currentSrc || element.src : element.href);
		if (!address)
		{
			return null;
		} // blob/canvas need an application-specific proof.
		resource = address;
	}
	return JSON.stringify([element.tagName.toLowerCase(), element.getAttribute("role"),
	element.getAttribute("type"), testId || stableId || "", testId || stableId ? "" : label, context, resource, ...(classSelection(
		element) !== undefined ? [Array.from(element.classList)
		.filter(
			x => /(?:tab|header|navigation-item)/i.test(x) && !/(?:active|selected|current|hidden|visible)/i.test(x)).sort().join(
				" ")] : []), ...(isCollection(element) ? [collectionContext(element, cache), element.getAttribute(
					"role") || Array.from(element.classList).filter(
						x => /(?:grid|table)[-_](?:view[-_])?(?:container|wrapper)/i.test(x)).sort().join(" ")] : [])]);
}
// Resolve labelled owners through DOM references without storing generated IDs.
// Works with aria-controls and custom attributes that reference a container ID.
function collectionContext(element: Element, cache: DomReadCache): string
{
	if (!isCollection(element))
	{
		return "";
	}
	return cached(cache.contexts, element, () =>
	{
		for (let ancestor: Element | null = element; ancestor && ancestor.tagName !== "BODY"; ancestor = ancestor.parentElement)
		{
			if (!ancestor.id)
			{
				continue;
			}
			const owners = (cache.owners ??= Array.from(element.ownerDocument.querySelectorAll("[title],[aria-label],[role=tab]")))
				.filter(x => x !== element && !element.contains(x) && !x.closest("[data-cognitive-load-overlay]")
					&& Array.from(x.attributes).some(
						a => a.name !== "id" && a.value.split(/\s+/).includes(ancestor!.id)));
			const names = [...new Set(owners.map(owner => name(owner, cache)).filter(Boolean))];
			if (names.length === 1)
			{
				return names[0];
			}
		}
		return "";
	});
}
function eligible(element: Element): boolean
{
	return element.namespaceURI === "http://www.w3.org/1999/xhtml"
		&& !element.closest("script,style,template,noscript,[data-cognitive-load-overlay]")
		&& !element.matches("input[type=hidden]");
}
function classSelection(element: Element): boolean | undefined
{
	const tokens = Array.from(element.classList);
	const active = tokens.some(x => /^(?:active|selected|current)(?:[-_]|$)|(?:[-_])(?:active|selected|current)$/.test(x));
	// Custom tab widgets often expose their state only through CSS classes.
	const tab = element.matches("[role=tab]") || (element.hasAttribute("title")
		&& tokens.some(x => /(?:tab|header|navigation-item)/i.test(x)));
	return tab ? active : undefined;
}
async function digest(value: string): Promise<string>
{
	const bytes = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(value));
	return [...new Uint8Array(bytes)].map(x => x.toString(16).padStart(2, "0")).join("");
}

export async function captureVerificationState(doc: Document = document, includeLegacy = true,
	ruleJson?: string | null): Promise<VerificationState>
{
	const cache = new DomReadCache();
	const hash = captureDigest();
	const screen = captureScreen(doc);
	const tables = captureTables(doc, cache, hash, ruleJson);
	const win = doc.defaultView!;
	const base: SanitizedPageState = includeLegacy ? captureSanitizedPageState(doc) : {
		schemaVersion: 1,
		origin: win.location.origin,
		pathname: win.location.pathname,
		title: "",
		viewport: {
			width: win.innerWidth,
			height: win.innerHeight,
			devicePixelRatio: win.devicePixelRatio
		},
		scroll: {
			x: win.scrollX,
			y: win.scrollY
		},
		elements: [],
		semantic: {
			dialogs: 0,
			invalidControls: 0,
			selectedControls: 0
		},
		truncated: false
	};
	const pageResource = resourceIdentity(doc.defaultView!.location.href);
	base.pathname = redactSessionPath(base.pathname);
	const elements = includeLegacy ? Array.from(doc.querySelectorAll(selector)).filter(eligible) : [];
	// Read the DOM synchronously before hashing, so a single observation does not span renders.
	const raw = elements.flatMap(element =>
	{
		const id = identity(element, cache);
		if (!id)
		{
			return [];
		}
		const shown = element instanceof HTMLOptionElement
			? !!element.closest("select") && visible(element.closest("select")!, cache) : visible(element, cache);
		const values: Array<{
			property: Property;
			value: boolean | string
		}> = [{
			property: "visible",
			value: shown
		}];
		if (shown)
		{
			// Field contents stay local; only equality fingerprints enter the checkpoint.
			if (element.matches("input:not([type=password]):not([type=hidden]):not([type=file]),textarea,select"))
			{
				values.push({
					property: "value",
					value: String((element as HTMLInputElement).value)
				});
			}
			if (!element.matches("input,textarea,select") && normalized(element.textContent))
			{
				values.push({
					property: "text",
					value: normalized(element.textContent).slice(0, 4096)
				});
			}
			for (const property of ["checked", "selected", "expanded"] as const)
			{
				const aria = element.getAttribute(`aria-${property}`);
				const native = property === "checked" && element instanceof HTMLInputElement && /^(radio|checkbox)$/.test(
					element.type)
					? element.checked : property === "selected" && element instanceof HTMLOptionElement ? element.selected : undefined;
				const value = native ?? (aria === "true" ? true : aria === "false" ? false : property === "selected" ? classSelection(
					element) : undefined);
				if (value !== undefined)
				{
					values.push({
						property,
						value
					});
				}
			}
			if (element instanceof HTMLImageElement)
			{
				values.push({
					property: "loaded",
					value: element.complete && element.naturalWidth > 0 && element.naturalHeight > 0
				});
			}
		}
		return [{
			id,
			priority: isCollection(element) ? 90 : element.matches("h1,h2,h3,[role=heading],dialog,[role=dialog]") ? 70 : 0,
			label: element.matches(cellSelector) ? `Клітинка «${normalized(element.textContent).slice(0, 160)}»` : isCollection(
				element)
				? `${Array.from(element.classList).some(x => /wrapper/i.test(x)) ? "Контейнер таблиці" : "Таблиця / грід"} ${name(
					element, cache)}${collectionContext(element, cache) ? ` - ${collectionContext(element, cache)}` : ""}`
				: name(element, cache) || "Елемент зі стабільним ідентифікатором",
			values
		}];
	});
	const ready = doc.readyState === "complete" && !Array.from(doc.querySelectorAll('[aria-busy="true"]')).filter(
		eligible).some(element => visible(element, cache));
	const observations = (await Promise.all(raw.map(async entry =>
	{
		const key = await hash(entry.id);
		labels.set(key, entry.label);
		priorities.set(key, entry.priority);
		return Promise.all(entry.values.map(async value => ({
			key,
			...value,
			value: typeof value.value === "string" ? await hash(value.value) : value.value
		})));
	}))).flat();
	const result = {
		...base,
		observations,
		screen: await screen,
		ready: ready && pageResource !== null,
		pageIdentity: pageResource ? await hash(pageResource) : "",
		truncated: false
	};
	// Full grid evidence stays local; only selected hashed conditions are persisted.
	Object.defineProperty(result, "tables", {
		value: await tables,
		enumerable: false
	});
	return result;
}

function observationId(item: Assertion): string
{
	return `${item.key}:${item.property}`;
}
function indexObservations(observations: Assertion[]): Map<string, Assertion | null>
{
	const index = new Map<string, Assertion | null>();
	for (const item of observations)
	{
		const id = observationId(item);
		// Keep ambiguity explicit even when duplicate observations have equal values.
		index.set(id, index.has(id) ? null : item);
	}
	return index;
}
export function proposeResults(before: VerificationState, after: VerificationState): Candidate[]
{
	if (!after.ready || before.truncated || after.truncated || before.origin !== after.origin)
	{
		return [];
	}
	const oldIndex = indexObservations(before.observations), newIndex = indexObservations(after.observations);
	const images = new Set(after.observations.filter(x => x.property === "loaded").map(x => x.key));
	return after.observations.filter(item =>
	{
		// An image placeholder being visible does not establish that the image loaded.
		if (item.property === "visible" && item.value && images.has(item.key))
		{
			return false;
		}
		const id = observationId(item);
		if (newIndex.get(id) === null)
		{
			return false;
		}
		const old = oldIndex.get(id);
		// No disappearance assertions from an absent node, nor unchanged ambient controls.
		return old === undefined ? !!item.value : old !== null && old.value !== item.value;
	}).map(item => ({
		...item,
		label: `${labels.get(item.key) ?? "Елемент"} ${propertyLabel(item.property, item.value)}`
	}));
}
export async function elementCandidates(element: Element, state: VerificationState): Promise<Candidate[]>
{
	const cache = new DomReadCache();
	const candidates = resultCandidates(state);
	const cell = element.closest(cellSelector);
	if (cell)
	{
		const id = identity(cell, cache);
		if (!id)
		{
			return [];
		}
		const key = await digest(id);
		return candidates.filter(x => x.key === key);
	}
	const found: Candidate[] = [];
	for (let target: Element | null = element; target && target.tagName !== "BODY"; target = target.parentElement)
	{
		if (!eligible(target))
		{
			continue;
		}
		const id = identity(target, cache);
		if (!id)
		{
			continue;
		}
		const key = await digest(id);
		found.push(...candidates.filter(x => x.key === key));
		if (isCollection(target))
		{
			break;
		}
	}
	return found;
}
export function resultCandidates(state: VerificationState): Candidate[]
{
	const index = indexObservations(state.observations);
	return state.observations.filter(item => index.get(observationId(item)) !== null)
		.map(item => ({
			...item,
			label: `${labels.get(item.key) ?? "Елемент"} ${propertyLabel(item.property, item.value)}`
		}));
}
function propertyLabel(property: Property, value: boolean | string): string
{
	if (property === "text")
	{
		return "текст точно відповідає еталону";
	}
	if (property === "value")
	{
		return "значення точно відповідає еталону";
	}
	const text = {
		visible: ["прихований", "видимий"],
		checked: ["позначку знято", "позначено"],
		selected: ["не вибрано", "вибрано"],
		expanded: ["згорнуто", "розгорнуто"],
		loaded: ["не завантажено", "зображення завантажене"]
	};
	return text[property][value ? 1 : 0];
}

export function isResultRule(value: unknown): value is ResultRule
{
	if (!value || typeof value !== "object" || Array.isArray(value))
	{
		return false;
	}
	const rule = value as ResultRule;
	const count = rule.assertions?.length + (rule.tables?.length ?? 0);
	return (rule.tables === undefined || validTables(rule.tables)) && Object.keys(rule).every(
		x => ["version", "origin", "pageIdentity", "reviewed", "assertions", "mode", "actions", "tables"].includes(x))
		&& rule.version === 2 && rule.reviewed === true && typeof rule.origin === "string"
		&& /^https?:\/\/[^/]+$/.test(rule.origin) && /^[a-f0-9]{64}$/.test(rule.pageIdentity) && Array.isArray(
			rule.assertions)
		&& rule.assertions.length <= 100
		&& (rule.mode === undefined ? rule.actions === undefined && count > 0
			: ["result", "action", "both"].includes(rule.mode) && Array.isArray(rule.actions)
			&& rule.actions.length <= 100 && rule.actions.every(x => /^[a-f0-9]{64}$/.test(x))
			&& (rule.mode === "action" ? count === 0 && rule.actions.length > 0
				: count > 0 && (rule.mode === "both" ? rule.actions.length > 0 : rule.actions.length === 0)))
		&& rule.assertions.every(x => x && Object.keys(x).every(k => ["key", "property", "value"].includes(k))
			&& /^[a-f0-9]{64}$/.test(x.key) && properties.includes(x.property) && ((x.property === "text" || x.property === "value") ? typeof x.value === "string" && /^[a-f0-9]{64}$/.test(
				x.value) : typeof x.value === "boolean"));
}

export type VerificationResult = "matched" | "not-matched" | "inconclusive";
export function evaluateResult(state: VerificationState, json?: string | null, actionKeys: string[] = []): VerificationResult
{
	if (state.ready && state.screen)
	{
		const automatic = evaluateAutomaticJson(json, state.origin, state.screen);
		if (automatic)
		{
			return automatic.outcome;
		}
	}
	if (!json || !state.ready || state.truncated)
	{
		return "inconclusive";
	}
	try
	{
		const parsed = JSON.parse(json);
		const rules = parsed?.version === 2 && Array.isArray(parsed.alternatives)
			&& Object.keys(parsed).every(x => ["version", "alternatives"].includes(x))
			? parsed.alternatives : [parsed];
		if (!rules.length || rules.length > 100 || !rules.every(isResultRule))
		{
			return "inconclusive";
		}
		const outcomes = (rules as ResultRule[]).map(rule =>
		{
			if (rule.origin !== state.origin)
			{
				return "inconclusive";
			}
			const actionsMatch = (rule.actions ?? []).every(key => actionKeys.includes(key));
			if (rule.mode === "action")
			{
				return actionsMatch ? "matched" : "not-matched";
			}
			if (rule.pageIdentity !== state.pageIdentity)
			{
				return "inconclusive";
			}
			if (!actionsMatch)
			{
				return "not-matched";
			}
			const evidence = rule.assertions.map(expected =>
			{
				const found = state.observations.filter(x => x.key === expected.key && x.property === expected.property);
				return found.length === 1 ? found[0].value === expected.value : null;
			});
			for (const table of rule.tables ?? [])
				evidence.push(matchTable(table, state.tables ?? []));
			if (evidence.includes(null))
			{
				return "inconclusive";
			}
			return evidence.every(Boolean) ? "matched" : "not-matched";
		});
		return outcomes.includes("matched") ? "matched" : outcomes.includes("inconclusive") ? "inconclusive" : "not-matched";
	}
	catch
	{
		return "inconclusive";
	}
}

export async function waitForResult(json: string | null | undefined, capture = captureVerificationState,
	isCurrent = () => true, timeoutMs = 5000): Promise<VerificationResult>
{
	const deadline = Date.now() + timeoutMs;
	let consecutive = 0;
	let outcome: VerificationResult = "inconclusive";
	do
	{
		if (!isCurrent())
		{
			return "inconclusive";
		}
		outcome = evaluateResult(await (capture === captureVerificationState
			? captureVerificationState(document, true, json) : capture()), json);
		if (!isCurrent())
		{
			return "inconclusive";
		}
		consecutive = outcome === "matched" ? consecutive + 1 : 0;
		if (consecutive >= 2)
		{
			return "matched";
		}
		await new Promise(resolve => setTimeout(resolve, 250));
	} while (Date.now() < deadline);
	return outcome === "matched" ? "inconclusive" : outcome;
}

// Recommendations are local, reviewable suggestions, never a bypass of result verification.
export function recommendResults(before: VerificationState, after: VerificationState): Candidate[]
{
	const changed = proposeResults(before, after).filter(x => x.value === true);
	const score = (x: Candidate): number => x.property === "selected" ? 100 : x.property === "loaded" ? 80
		: x.property === "visible" ? priorities.get(x.key) ?? 0 : 0;
	const ranked = changed.filter(x => score(x) >= 70).sort((a, b) => score(b) - score(a));
	const seen = new Set<string>();
	return ranked.filter(x =>
	{
		if (seen.has(x.key))
		{
			return false;
		}
		seen.add(x.key);
		return true;
	}).slice(0, 3);
}

export type TableOperator = "equals" | "not-empty" | "empty" | "starts-with" | "ends-with" | "length-equals";
export interface TableCellCondition
{
	column: string;
	value: string;
	operator?: TableOperator;
	length?: number;
}
interface TableCellObservation extends TableCellCondition
{
	textLength?: number;
	prefixes?: Record<number, string>;
	suffixes?: Record<number, string>;
}
export interface TableCondition
{
	key: string;
	rows: TableCellObservation[][]
}
export interface PickedCell
{
	table: string;
	row: Element;
	column: string;
	value: string;
	label: string;
	text: string;
	columnLabel: string;
	operand?: string;
	operator?: TableOperator;
	length?: number;
}

// Operands remain local; persisted rules contain hashes and character counts only.
export async function configureTableCell(cell: PickedCell, operator: TableOperator, operand: string): Promise<void>
{
	const text = normalized(operand);
	const length = operator === "length-equals" ? Number(operand) : Array.from(text).length;
	if ((operator === "length-equals" && (!/^\d+$/.test(operand) || !Number.isSafeInteger(length) || length > 4096))
		|| (["starts-with", "ends-with"].includes(operator) && !length) || text.length > 4096)
	{
		throw new Error("Вкажіть текст або цілу довжину від 0 до 4096.");
	}
	const value = await digest(["not-empty", "empty", "length-equals"].includes(operator) ? "" : text);
	cell.operator = operator;
	cell.operand = operand;
	cell.value = value;
	cell.length = ["starts-with", "ends-with", "length-equals"].includes(operator) ? length : undefined;
	const description = { equals: `дорівнює «${text}»`, "not-empty": "не пусто", empty: "пусто",
		"starts-with": `починається з «${text}»`, "ends-with": `закінчується на «${text}»`,
		"length-equals": `довжина дорівнює ${length}` }[operator];
	cell.label = `${cell.columnLabel}: ${description}`;
}
const tableCells = "td,[role=cell],[role=gridcell],[column-index],[data-column-index]";
function tableOf(cell: Element): Element | null
{
	let node = cell.parentElement;
	while (node && !isCollection(node))
		node = node.parentElement;
	return node;
}
function rowOf(cell: Element, table: Element): Element | null
{
	for (let row = cell.parentElement; row && row !== table; row = row.parentElement)
	{
		if (row.matches("tr,[role=row]") || /(?:^|[-_])row(?:$|[-_])/.test(row.className.toString()))
		{
			return row;
		}
	}
	return null; // Never guess that the whole grid is one row.
}
function columnOf(cell: Element, table: Element, cache: DomReadCache): string | null
{
	const index = cell.getAttribute("aria-colindex") ?? cell.getAttribute("column-index") ?? cell.getAttribute(
		"data-column-index")
		?? (cell instanceof HTMLTableCellElement ? String(cell.cellIndex) : null);
	if (index === null)
	{
		return null;
	}
	const columns = cached(cache.columns, table, () =>
	{
		const headers = Array.from(table.querySelectorAll("th,[role=columnheader],[class*='column-caption'],[class*='column-header']"));
		const counts = new Map<string, number>();
		const indexed = headers.map(header =>
		{
			const label = normalized(header.textContent);
			counts.set(label, (counts.get(label) ?? 0) + 1);
			return {
				label,
				index: header.getAttribute("aria-colindex") ?? header.getAttribute("column-index") ?? header.getAttribute(
					"data-column-index")
					?? (header instanceof HTMLTableCellElement ? String(header.cellIndex) : null)
			};
		});
		const result = new Map<string, string>();
		for (const header of indexed)
			if (header.index !== null && !result.has(header.index))
			{
				result.set(header.index,
					header.label && counts.get(header.label) === 1 ? `header:${header.label}` : `column:${header.index}`);
			}
		return result;
	});
	return columns.get(index) ?? `column:${index}`;
}
async function tableKey(table: Element, cache: DomReadCache, hash = digest): Promise<string>
{
	return hash(JSON.stringify(
		["table-cells", structuralName(table, cache), collectionContext(table, cache), table.getAttribute("aria-label") ?? ""]));
}
export async function pickTableCell(target: Element): Promise<PickedCell | null>
{
	const cache = new DomReadCache();
	const cell = target.closest(tableCells);
	if (!cell || !eligible(cell) || !visible(cell, cache) || cell.matches("th,[role=columnheader]") || cell.closest(
		"thead"))
	{
		return null;
	}
	const table = tableOf(cell);
	if (!table)
	{
		return null;
	}
	const row = rowOf(cell, table), column = columnOf(cell, table, cache), value = normalized(cell.textContent);
	if (!row || !column || value.length > 4096)
	{
		return null;
	}
	return {
		table: await tableKey(table, cache),
		row,
		column: await digest(column),
		value: await digest(value),
		label: `${column.replace(/^(header|column):/, "Колонка ")} = «${value}»`,
		text: value,
		columnLabel: column.replace(/^(header|column):/, "Колонка ")
	};
}
export function tableRules(cells: PickedCell[]): TableCondition[]
{
	const tables = new Map<string, Map<Element, PickedCell[]>>();
	for (const cell of cells)
	{
		if (!tables.has(cell.table))
		{
			tables.set(cell.table, new Map());
		}
		const rows = tables.get(cell.table)!;
		if (!rows.has(cell.row))
		{
			rows.set(cell.row, []);
		}
		rows.get(cell.row)!.push(cell);
	}
	return [...tables].map(([key, rows]) => ({
		key,
		rows: [...rows.values()].map(row => row.map(({ column, value, operator, length }) => ({
			column,
			value,
			...(operator ? { operator } : {}),
			...(length !== undefined ? { length } : {})
		})))
	}));
}
async function captureTables(doc: Document, cache: DomReadCache, hash: typeof digest,
	ruleJson?: string | null): Promise<TableCondition[]>
{
	let requested: TableCondition[] = [];
	try
	{
		const parsed = JSON.parse(ruleJson ?? "null");
		const rules = parsed?.alternatives ?? [parsed];
		requested = rules.filter(isResultRule).flatMap((r: ResultRule) => r.tables ?? []);
	}
	catch { /* Invalid rules cannot request extra evidence. */ }
	const groups = new Map<Element, Map<Element, Array<{
		column: string;
		value: string
	}>>>();
	for (const cell of Array.from(doc.querySelectorAll(tableCells)))
	{
		if (!eligible(cell) || !visible(cell, cache) || cell.closest("thead") || cell.matches("[role=columnheader]") || cell.querySelector(
			tableCells))
		{
			continue;
		}
		const table = tableOf(cell);
		if (!table)
		{
			continue;
		}
		const row = rowOf(cell, table), column = columnOf(cell, table, cache), value = normalized(cell.textContent);
		if (!row || !column || value.length > 4096)
		{
			continue;
		}
		if (!groups.has(table))
		{
			groups.set(table, new Map());
		}
		const rows = groups.get(table)!;
		if (!rows.has(row))
		{
			rows.set(row, []);
		}
		rows.get(row)!.push({
			column,
			value
		});
	}
	return Promise.all([...groups].map(async ([table, rows]) =>
	{
		const key = await tableKey(table, cache, hash);
		const conditions = requested.filter(t => t.key === key).flatMap(t => t.rows.flat());
		return { key, rows: await Promise.all([...rows.values()].map(row => Promise.all(row.map(async c =>
		{
			const column = await hash(c.column), characters = Array.from(c.value);
			const pieces = async (operator: TableOperator) => Object.fromEntries(await Promise.all(
				[...new Set(conditions.filter(x => x.column === column && x.operator === operator).map(x => x.length!))]
					.map(async length => [length, await hash(operator === "starts-with"
						? characters.slice(0, length).join("") : characters.slice(-length).join(""))])));
			const observation: TableCellObservation = { column, value: await hash(c.value) };
			Object.defineProperties(observation, {
				textLength: { value: characters.length },
				prefixes: { value: await pieces("starts-with") },
				suffixes: { value: await pieces("ends-with") }
			});
			return observation;
		})))) };
	}));
}
export function validTables(value: unknown): value is TableCondition[]
{
	const hash = (v: unknown) => typeof v === "string" && /^[a-f0-9]{64}$/.test(v);
	return Array.isArray(value) && value.length <= 100 && value.every(t => t && Object.keys(t).every(k => ["key", "rows"].includes(k)) && hash(t.key)
		&& Array.isArray(t.rows) && t.rows.length > 0 && t.rows.length <= 100 && t.rows.every(
			(r: any) => Array.isArray(r) && r.length > 0 && r.length <= 100
			&& new Set(r.map(c => c?.column)).size === r.length && r.every(c => c && Object.keys(c).every(k => ["column", "value", "operator", "length"].includes(k)) && hash(c.column) && hash(c.value)
				&& validTableOperator(c))));
}
function validTableOperator(cell: TableCellCondition): boolean
{
	if (cell.operator !== undefined && typeof cell.operator !== "string") return false;
	const operator = cell.operator ?? "equals";
	if (["equals", "not-empty", "empty"].includes(operator)) return cell.length === undefined;
	return ["starts-with", "ends-with", "length-equals"].includes(operator)
		&& Number.isSafeInteger(cell.length) && cell.length! >= (operator === "length-equals" ? 0 : 1) && cell.length! <= 4096;
}
function matchTableCell(expected: TableCellCondition, actual: TableCellObservation): boolean
{
	switch (expected.operator ?? "equals")
	{
		case "not-empty": return actual.textLength !== undefined && actual.textLength > 0;
		case "empty": return actual.textLength === 0;
		case "length-equals": return actual.textLength === expected.length;
		case "starts-with": return actual.textLength! >= expected.length! && actual.prefixes?.[expected.length!] === expected.value;
		case "ends-with": return actual.textLength! >= expected.length! && actual.suffixes?.[expected.length!] === expected.value;
		default: return actual.value === expected.value;
	}
}
export function matchTable(expected: TableCondition, tables: TableCondition[]): boolean | null
{
	const found = tables.filter(t => t.key === expected.key);
	if (found.length !== 1)
	{
		return null;
	}
	const rows = found[0].rows;
	const assigned = new Map<number, number>();
	function assign(wanted: number, seen: Set<number>): boolean
	{
		for (let i = 0; i < rows.length; i++)
		{
			if (seen.has(i) || !expected.rows[wanted].every(c =>
			{
				const cells = rows[i].filter(x => x.column === c.column);
				return cells.length === 1 && matchTableCell(c, cells[0]);
			}))
			{
				continue;
			}
			seen.add(i);
			if (!assigned.has(i) || assign(assigned.get(i)!, seen))
			{
				assigned.set(i, wanted);
				return true;
			}
		}
		return false;
	}
	// Missing evidence may be outside a virtualized/paginated grid never claim failure from unseen rows.
	return expected.rows.every((_, i) => assign(i, new Set())) ? true : null;
}
