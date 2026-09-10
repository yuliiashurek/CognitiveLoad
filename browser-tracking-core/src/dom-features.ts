import {
    DOM_FEATURE_EXTRACTOR_VERSION,
    DOM_FEATURE_SCHEMA_VERSION,
    type CapturedDomFeatureSnapshot,
    type DomFeatureCoverageV1,
    type DomFeaturesV1,
    type DomFeatureTrigger
} from "./dom-feature-model";
import type { PrivacySafePageContext } from "./privacy";
import { createClientTimestamp } from "./telemetry-model";

const excludedVisualTags = new Set(["SCRIPT", "STYLE", "TEMPLATE", "NOSCRIPT"]);
const interactiveRoles = new Set([
    "button", "link", "checkbox", "radio", "switch", "textbox", "searchbox",
    "combobox", "listbox", "option", "menuitem", "menuitemcheckbox",
    "menuitemradio", "tab", "treeitem", "slider", "spinbutton"
]);
const landmarkRoles = new Set([
    "banner", "complementary", "contentinfo", "form", "main", "navigation", "region", "search"
]);
const nativeLandmarkTags = new Set(["MAIN", "HEADER", "FOOTER", "NAV", "ASIDE", "FORM"]);
const blockDisplays = new Set([
    "block", "flow-root", "flex", "inline-flex", "grid", "inline-grid", "list-item",
    "table", "table-row", "table-cell", "table-caption"
]);

export const DOM_FEATURE_COVERAGE: DomFeatureCoverageV1 = {
    frameScope: "main-frame-only",
    domScope: "light-dom-only",
    iframeContentsTraversed: false,
    shadowDomTraversed: false,
    shadowHostDetection: "open-only"
};

interface ElementState {
    visible: boolean;
    inert: boolean;
    display: string;
}

export function extractDomFeatureSnapshot(
    documentInstanceId: string,
    page: PrivacySafePageContext,
    trigger: DomFeatureTrigger,
    featureRoot?: Element): CapturedDomFeatureSnapshot | null {
    const root = featureRoot ?? document.body;
    if (!root || !root.isConnected) return null;

    const startedAt = performance.now();
    const elements: Element[] = [];
    const depths = new Map<Element, number>();
    const states = new Map<Element, ElementState>();
    let maxDomDepth = 0;
    let depthSum = 0;

    const stack: Array<{ element: Element; depth: number; ancestorVisible: boolean; ancestorInert: boolean }> = [
        { element: root, depth: 0, ancestorVisible: true, ancestorInert: false }
    ];
    while (stack.length > 0) {
        const { element, depth, ancestorVisible, ancestorInert } = stack.pop()!;
        elements.push(element);
        depths.set(element, depth);
        depthSum += depth;
        maxDomDepth = Math.max(maxDomDepth, depth);

        const ownInert = element.hasAttribute("inert");
        const inert = ancestorInert || ownInert;
        let display = "";
        let styleVisible = false;
        let visible = false;
        if (ancestorVisible && !excludedVisualTags.has(element.tagName)) {
            const style = getComputedStyle(element);
            display = style.display;
            styleVisible = style.display !== "none"
                && style.visibility !== "hidden"
                && style.visibility !== "collapse"
                && Number.parseFloat(style.opacity || "1") !== 0;
            visible = styleVisible && hasVisibleGeometry(element, style.position === "fixed");
        }
        states.set(element, { visible, inert, display });

        const childrenMayBeVisible = ancestorVisible && !excludedVisualTags.has(element.tagName) && styleVisible;
        const children = Array.from(element.children);
        for (let index = children.length - 1; index >= 0; index--) {
            stack.push({
                element: children[index],
                depth: depth + 1,
                ancestorVisible: childrenMayBeVisible,
                ancestorInert: inert
            });
        }
    }
    const visibleElements = elements.filter(element => states.get(element)?.visible === true);
    const interactiveElements = visibleElements.filter(element => isInteractive(element, states.get(element)!));
    const viewportWidth = finiteDimension(window.innerWidth);
    const viewportHeight = finiteDimension(window.innerHeight);
    const documentWidth = featureRoot ? elementDimension(root, "width") : documentDimension("width");
    const documentHeight = featureRoot ? elementDimension(root, "height") : documentDimension("height");
    const verticalViewportCount = Math.max(1, documentHeight / Math.max(1, viewportHeight));

    const features: DomFeaturesV1 = {
        totalDomNodes: elements.length,
        visibleDomNodes: visibleElements.length,
        maxDomDepth,
        meanDomDepth: elements.length === 0 ? 0 : depthSum / elements.length,
        buttonsCount: countTag(visibleElements, "BUTTON"),
        linksCount: visibleElements.filter(element => (element.tagName === "A" || element.tagName === "AREA") && element.hasAttribute("href")).length,
        inputsCount: visibleElements.filter(element => element.tagName === "INPUT" && inputType(element) !== "hidden").length,
        selectsCount: countTag(visibleElements, "SELECT"),
        textareasCount: countTag(visibleElements, "TEXTAREA"),
        formsCount: countTag(visibleElements, "FORM"),
        imagesCount: countTag(visibleElements, "IMG"),
        interactiveElementsCount: interactiveElements.length,
        headingsCount: visibleElements.filter(element => /^H[1-6]$/.test(element.tagName)).length,
        listsCount: visibleElements.filter(element => ["UL", "OL", "DL"].includes(element.tagName)).length,
        tablesCount: countTag(visibleElements, "TABLE"),
        dialogsCount: visibleElements.filter(element => element.tagName === "DIALOG" || ["dialog", "alertdialog"].includes(normalizedRole(element))).length,
        navigationLandmarksCount: visibleElements.filter(element => element.tagName === "NAV" || normalizedRole(element) === "navigation").length,
        semanticLandmarksCount: visibleElements.filter(element => nativeLandmarkTags.has(element.tagName) || landmarkRoles.has(normalizedRole(element))).length,
        visibleTextBlocksCount: countVisibleTextBlocks(root, states),
        viewportWidth,
        viewportHeight,
        documentWidth,
        documentHeight,
        scrollablePageRatio: Math.max(0, documentHeight - viewportHeight) / Math.max(1, viewportHeight),
        interactiveElementsPerViewport: interactiveElements.length / verticalViewportCount,
        interactiveDensity: visibleElements.length === 0 ? 0 : interactiveElements.length / visibleElements.length,
        iframeElementsCount: countTag(elements, "IFRAME"),
        shadowHostCount: elements.filter(element => element.shadowRoot !== null).length
    };

    return {
        documentInstanceId,
        clientTimestamp: createClientTimestamp(),
        origin: page.origin,
        pageKey: page.pageKey,
        trigger,
        schemaVersion: DOM_FEATURE_SCHEMA_VERSION,
        extractorVersion: DOM_FEATURE_EXTRACTOR_VERSION,
        devicePixelRatio: finiteNonNegative(window.devicePixelRatio),
        extractionDurationMs: finiteNonNegative(performance.now() - startedAt),
        coverage: DOM_FEATURE_COVERAGE,
        features
    };
}

export function hasFiniteNonZeroRect(rect: Pick<DOMRect, "x" | "y" | "width" | "height">): boolean {
    return Number.isFinite(rect.x) && Number.isFinite(rect.y)
        && Number.isFinite(rect.width) && Number.isFinite(rect.height)
        && rect.width > 0 && rect.height > 0;
}

export function fixedRectIntersectsViewport(
    rect: Pick<DOMRect, "left" | "right" | "top" | "bottom">,
    viewportWidth: number,
    viewportHeight: number): boolean {
    return rect.right > 0 && rect.bottom > 0 && rect.left < viewportWidth && rect.top < viewportHeight;
}

export function derivedLayoutFeatures(
    interactiveCount: number,
    visibleCount: number,
    viewportHeight: number,
    documentHeight: number): Pick<DomFeaturesV1, "scrollablePageRatio" | "interactiveElementsPerViewport" | "interactiveDensity"> {
    const safeViewportHeight = Math.max(1, viewportHeight);
    return {
        scrollablePageRatio: Math.max(0, documentHeight - viewportHeight) / safeViewportHeight,
        interactiveElementsPerViewport: interactiveCount / Math.max(1, documentHeight / safeViewportHeight),
        interactiveDensity: visibleCount === 0 ? 0 : interactiveCount / visibleCount
    };
}

function hasVisibleGeometry(element: Element, fixed: boolean): boolean {
    for (const rect of Array.from(element.getClientRects())) {
        if (!hasFiniteNonZeroRect(rect)) continue;
        if (!fixed || fixedRectIntersectsViewport(rect, window.innerWidth, window.innerHeight)) return true;
    }
    return false;
}

function isInteractive(element: Element, state: ElementState): boolean {
    if (!state.visible || state.inert || element.matches(":disabled") || normalizedAttribute(element, "aria-disabled") === "true") return false;
    const tag = element.tagName;
    if (tag === "BUTTON" || tag === "SELECT" || tag === "TEXTAREA" || tag === "SUMMARY") return true;
    if ((tag === "A" || tag === "AREA") && element.hasAttribute("href")) return true;
    if (tag === "INPUT" && inputType(element) !== "hidden") return true;
    if (interactiveRoles.has(normalizedRole(element))) return true;
    if (element.hasAttribute("tabindex")) {
        const tabIndex = Number.parseInt(element.getAttribute("tabindex") ?? "", 10);
        if (Number.isFinite(tabIndex) && tabIndex >= 0) return true;
    }
    return element.hasAttribute("contenteditable")
        && (element as HTMLElement).isContentEditable
        && !(element.parentElement as HTMLElement | null)?.isContentEditable;
}

function countVisibleTextBlocks(root: Element, states: ReadonlyMap<Element, ElementState>): number {
    const containers = new Set<Element>();
    const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
    let node: Node | null;
    while ((node = walker.nextNode()) !== null) {
        if (!(node instanceof Text) || !/\S/u.test(node.data)) continue;
        let container = node.parentElement;
        while (container && container !== root && !blockDisplays.has(states.get(container)?.display ?? "")) {
            container = container.parentElement;
        }
        if (!container || states.get(container)?.visible !== true || !textNodeHasVisibleGeometry(node)) continue;
        containers.add(container);
    }
    return containers.size;
}

function textNodeHasVisibleGeometry(node: Text): boolean {
    const range = document.createRange();
    range.selectNodeContents(node);
    const visible = Array.from(range.getClientRects()).some(hasFiniteNonZeroRect);
    range.detach();
    return visible;
}

function countTag(elements: readonly Element[], tag: string): number {
    return elements.filter(element => element.tagName === tag).length;
}

function normalizedRole(element: Element): string {
    return normalizedAttribute(element, "role");
}

function normalizedAttribute(element: Element, name: string): string {
    return (element.getAttribute(name) ?? "").trim().toLowerCase();
}

function inputType(element: Element): string {
    return element instanceof HTMLInputElement ? element.type.toLowerCase() : "";
}

function documentDimension(axis: "width" | "height"): number {
    const root = document.documentElement;
    const body = document.body;
    const suffix = axis === "width" ? "Width" : "Height";
    return finiteDimension(Math.max(
        Number(root[`scroll${suffix}` as keyof HTMLElement]) || 0,
        Number(root[`offset${suffix}` as keyof HTMLElement]) || 0,
        Number(root[`client${suffix}` as keyof HTMLElement]) || 0,
        Number(body?.[`scroll${suffix}` as keyof HTMLElement]) || 0,
        Number(body?.[`offset${suffix}` as keyof HTMLElement]) || 0,
        Number(body?.[`client${suffix}` as keyof HTMLElement]) || 0));
}

function elementDimension(element: Element, axis: "width" | "height"): number {
    const html = element as HTMLElement;
    const suffix = axis === "width" ? "Width" : "Height";
    const rect = element.getBoundingClientRect();
    return finiteDimension(Math.max(
        Number(html[`scroll${suffix}` as keyof HTMLElement]) || 0,
        Number(html[`offset${suffix}` as keyof HTMLElement]) || 0,
        Number(html[`client${suffix}` as keyof HTMLElement]) || 0,
        axis === "width" ? rect.width : rect.height));
}

function finiteDimension(value: number): number {
    return Math.max(0, Math.round(finiteNonNegative(value)));
}

function finiteNonNegative(value: number): number {
    return Number.isFinite(value) ? Math.max(0, value) : 0;
}
