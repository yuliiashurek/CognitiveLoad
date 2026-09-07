import { createPrivacySafePageContext, type PrivacySafePageContext } from "./privacy";
import { IntervalSampler, NAVIGATION_CHECK_INTERVAL_MS, POINTER_SAMPLE_INTERVAL_MS } from "./sampling";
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
let active = false;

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
    }
});

void initialize();

async function initialize(): Promise<void> {
    currentPage = await createPrivacySafePageContext(lastObservedHref);
    const attachResponse = await sendMessage({ type: "CONTENT_ATTACH", documentInstanceId });
    if (attachResponse?.accepted !== true) {
        return;
    }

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
}

function publishDocumentReady(): void {
    publish("document-ready", {
        ...pagePayload(currentPage),
        viewportWidth: window.innerWidth,
        viewportHeight: window.innerHeight
    });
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
}

async function checkNavigation(): Promise<void> {
    if (!active || lastObservedHref === window.location.href) {
        return;
    }

    lastObservedHref = window.location.href;
    currentPage = await createPrivacySafePageContext(lastObservedHref);
    publish("page-navigation", {
        ...pagePayload(currentPage),
        viewportWidth: window.innerWidth,
        viewportHeight: window.innerHeight
    });
}

function onPageHide(): void {
    active = false;
    if (navigationTimer !== undefined) {
        window.clearInterval(navigationTimer);
    }

    publish("document-stop", pagePayload(currentPage));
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
