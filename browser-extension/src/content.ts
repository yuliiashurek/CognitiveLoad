import { createPrivacySafePageContext, type PrivacySafePageContext } from "./privacy";
import { IntervalSampler, NAVIGATION_CHECK_INTERVAL_MS, POINTER_SAMPLE_INTERVAL_MS } from "./sampling";
import { extractDomFeatureSnapshot } from "./dom-features";
import type { DomFeatureTrigger } from "./dom-feature-model";
import {
    createClientTimestamp,
    pagePayload,
    sanitizeElementDescriptor,
    type BrowserEventType
} from "./telemetry-model";

const documentInstanceId = crypto.randomUUID();
const elementIds = new WeakMap<Element, string>();
const pointerSampler = new IntervalSampler(POINTER_SAMPLE_INTERVAL_MS);
let nextElementNumber = 1;
let previousScrollX = window.scrollX;
let previousScrollY = window.scrollY;
let lastObservedHref = window.location.href;
let currentPage: PrivacySafePageContext;
let navigationTimer: number | undefined;
let mutationObserver: MutationObserver | undefined;
let snapshotTimer: number | undefined;
let snapshotMaximumWaitTimer: number | undefined;
let pendingSnapshotTrigger: DomFeatureTrigger | undefined;
let pendingSnapshotForced = false;
let previousSnapshotFingerprint: string | undefined;
let initialSnapshotTrigger: DomFeatureTrigger = "document-ready";
let active = false;

const SNAPSHOT_DEBOUNCE_MS = 750;
const SNAPSHOT_MAXIMUM_WAIT_MS = 3000;
const observedAttributes = [
    "class", "style", "hidden", "open", "disabled", "role", "tabindex", "type",
    "href", "aria-hidden", "aria-disabled", "contenteditable", "inert"
];

async function probeClock(): Promise<void> {
    if (!active) return;
    try {
        const id = crypto.randomUUID();
        const response = await sendMessage({ type: "CLOCK_PROBE", id, documentInstanceId,
            clientSentAt: new Date().toISOString(), clientSentMonotonicUs: Math.round(performance.now() * 1000) });
        const clientReceivedAt = new Date().toISOString();
        const clientReceivedMonotonicUs = Math.round(performance.now() * 1000);
        if (response?.ok) await sendMessage({ type: "CLOCK_ACK", id, documentInstanceId, clientReceivedAt, clientReceivedMonotonicUs });
    } catch { /* A lost probe remains explicitly unacknowledged; no fabricated clock offset. */ }
}

chrome.runtime.onMessage.addListener(message => {
    if (message?.type === "STOP_CAPTURE") {
        active = false;
        if (navigationTimer !== undefined) window.clearInterval(navigationTimer);
        mutationObserver?.disconnect();
        clearSnapshotTimers();
    }
});

void initialize();

async function initialize(): Promise<void> {
    currentPage = await createPrivacySafePageContext(lastObservedHref);
    const attachResponse = await sendMessage({ type: "CONTENT_ATTACH", documentInstanceId });
    if (attachResponse?.accepted !== true) {
        return;
    }
    initialSnapshotTrigger = attachResponse.initialDomFeatureTrigger === "execution-start"
        ? "execution-start"
        : "document-ready";

    active = true;
    window.setTimeout(() => void probeClock(), 1500);
    window.setInterval(() => void probeClock(), 30000);
    installObservers();
    publish("document-start", {
        ...pagePayload(currentPage),
        viewportWidth: window.innerWidth,
        viewportHeight: window.innerHeight,
        readyState: document.readyState
    });
}

function installObservers(): void {
    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", publishDocumentReady, { once: true });
    } else {
        publishDocumentReady();
    }

    document.addEventListener("click", onClick, { capture: true });
    document.addEventListener("scroll", onScroll, { passive: true });
    document.addEventListener("pointermove", onPointerMove, { passive: true });
    window.addEventListener("resize", onViewportChange, { passive: true });
    window.addEventListener("popstate", checkNavigation);
    window.addEventListener("hashchange", checkNavigation);
    window.addEventListener("pagehide", onPageHide, { once: true });
    navigationTimer = window.setInterval(checkNavigation, NAVIGATION_CHECK_INTERVAL_MS);
    mutationObserver = new MutationObserver(mutations => {
        if (mutations.some(mutation => mutation.type === "childList"
            || mutation.type === "characterData"
            || mutation.type === "attributes")) {
            scheduleSnapshot("dom-mutation", false);
        }
    });
    if (document.documentElement) {
        startMutationObservation();
    } else {
        document.addEventListener("DOMContentLoaded", startMutationObservation, { once: true });
    }
}

function startMutationObservation(): void {
    if (!active || !mutationObserver || !document.documentElement) return;
    mutationObserver.observe(document.documentElement, {
        subtree: true,
        childList: true,
        characterData: true,
        attributes: true,
        attributeFilter: observedAttributes
    });
}

function publishDocumentReady(): void {
    publish("document-ready", {
        ...pagePayload(currentPage),
        viewportWidth: window.innerWidth,
        viewportHeight: window.innerHeight
    });
    scheduleSnapshot(initialSnapshotTrigger, true);
}

function onClick(event: MouseEvent): void {
    const target = event.composedPath().find(item => item instanceof Element) as Element | undefined;
    if (!target) {
        return;
    }

    const rect = target.getBoundingClientRect();
    publish("click", {
        ...pagePayload(currentPage),
        clientX: event.clientX,
        clientY: event.clientY,
        element: sanitizeElementDescriptor({
            elementInstanceId: getElementInstanceId(target),
            tag: target.tagName,
            role: target.getAttribute("role"),
            type: getElementType(target),
            domDepth: getDomDepth(target),
            rect: { x: rect.x, y: rect.y, width: rect.width, height: rect.height }
        })
    });
}

function onScroll(): void {
    const scrollX = window.scrollX;
    const scrollY = window.scrollY;
    publish("scroll", {
        ...pagePayload(currentPage),
        scrollX,
        scrollY,
        previousScrollX,
        previousScrollY,
        deltaX: scrollX - previousScrollX,
        deltaY: scrollY - previousScrollY,
        viewportWidth: window.innerWidth,
        viewportHeight: window.innerHeight
    });
    previousScrollX = scrollX;
    previousScrollY = scrollY;
}

function onPointerMove(event: PointerEvent): void {
    if (!pointerSampler.shouldSample(performance.now())) {
        return;
    }

    publish("pointer", {
        ...pagePayload(currentPage),
        clientX: event.clientX,
        clientY: event.clientY,
        viewportWidth: window.innerWidth,
        viewportHeight: window.innerHeight
    });
}

function onViewportChange(): void {
    publish("viewport-change", {
        ...pagePayload(currentPage),
        viewportWidth: window.innerWidth,
        viewportHeight: window.innerHeight
    });
    scheduleSnapshot("viewport-change", false);
}

async function checkNavigation(): Promise<void> {
    if (!active || lastObservedHref === window.location.href) {
        return;
    }

    lastObservedHref = window.location.href;
    const previousPageKey = currentPage.pageKey;
    currentPage = await createPrivacySafePageContext(lastObservedHref);
    publish("page-navigation", {
        ...pagePayload(currentPage),
        viewportWidth: window.innerWidth,
        viewportHeight: window.innerHeight
    });
    scheduleSnapshot("spa-navigation", currentPage.pageKey !== previousPageKey);
}

function onPageHide(): void {
    active = false;
    if (navigationTimer !== undefined) {
        window.clearInterval(navigationTimer);
    }
    mutationObserver?.disconnect();
    clearSnapshotTimers();

    publish("document-stop", pagePayload(currentPage));
}

function scheduleSnapshot(trigger: DomFeatureTrigger, forced: boolean): void {
    if (!active) return;
    pendingSnapshotTrigger = selectHigherPriorityTrigger(pendingSnapshotTrigger, trigger);
    pendingSnapshotForced ||= forced;
    if (snapshotTimer !== undefined) window.clearTimeout(snapshotTimer);
    snapshotTimer = window.setTimeout(() => void captureScheduledSnapshot(), SNAPSHOT_DEBOUNCE_MS);
    snapshotMaximumWaitTimer ??= window.setTimeout(() => void captureScheduledSnapshot(), SNAPSHOT_MAXIMUM_WAIT_MS);
}

async function captureScheduledSnapshot(): Promise<void> {
    if (!active || !pendingSnapshotTrigger) return;
    const trigger = pendingSnapshotTrigger;
    const forced = pendingSnapshotForced;
    pendingSnapshotTrigger = undefined;
    pendingSnapshotForced = false;
    clearSnapshotTimers();

    const snapshot = extractDomFeatureSnapshot(documentInstanceId, currentPage, trigger);
    if (!snapshot) {
        scheduleSnapshot(trigger, forced);
        return;
    }
    const fingerprint = JSON.stringify({
        pageKey: snapshot.pageKey,
        devicePixelRatio: snapshot.devicePixelRatio,
        coverage: snapshot.coverage,
        features: snapshot.features
    });
    if (!forced && fingerprint === previousSnapshotFingerprint) return;
    previousSnapshotFingerprint = fingerprint;
    await sendMessage({ type: "DOM_FEATURE_SNAPSHOT", snapshot });
}

function clearSnapshotTimers(): void {
    if (snapshotTimer !== undefined) window.clearTimeout(snapshotTimer);
    if (snapshotMaximumWaitTimer !== undefined) window.clearTimeout(snapshotMaximumWaitTimer);
    snapshotTimer = undefined;
    snapshotMaximumWaitTimer = undefined;
}

function selectHigherPriorityTrigger(
    current: DomFeatureTrigger | undefined,
    candidate: DomFeatureTrigger): DomFeatureTrigger {
    const priority: Record<DomFeatureTrigger, number> = {
        "dom-mutation": 0,
        "viewport-change": 1,
        "document-ready": 2,
        "execution-start": 3,
        "spa-navigation": 4
    };
    return current && priority[current] >= priority[candidate] ? current : candidate;
}

function publish(eventType: BrowserEventType, payload: Record<string, unknown>): void {
    if (!active && eventType !== "document-stop") {
        return;
    }

    void chrome.runtime.sendMessage({
        type: "CAPTURE_EVENT",
        documentInstanceId,
        eventType,
        clientTimestamp: createClientTimestamp(),
        payload
    });
}

function getElementInstanceId(element: Element): string {
    const existing = elementIds.get(element);
    if (existing) {
        return existing;
    }

    const created = `element-${nextElementNumber++}`;
    elementIds.set(element, created);
    return created;
}

function getElementType(element: Element): string | null {
    return element instanceof HTMLInputElement
        || element instanceof HTMLButtonElement
        || element instanceof HTMLSelectElement
        || element instanceof HTMLTextAreaElement
        ? element.type
        : null;
}

function getDomDepth(element: Element): number {
    let depth = 0;
    let current: Element | null = element;
    while (current.parentElement) {
        depth++;
        current = current.parentElement;
    }

    return depth;
}

async function sendMessage(message: unknown): Promise<Record<string, unknown> | null> {
    try {
        return await chrome.runtime.sendMessage(message) as Record<string, unknown>;
    } catch {
        return null;
    }
}
