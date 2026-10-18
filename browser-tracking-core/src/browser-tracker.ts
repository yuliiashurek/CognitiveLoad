import { extractDomFeatureSnapshot } from "./dom-features";
import type { CapturedDomFeatureSnapshot, DomFeatureTrigger } from "./dom-feature-model";
import { DocumentIdentity, ElementIdentity, getDomDepth, getElementType } from "./identity";
import { createPrivacySafePageContext, type PrivacySafePageContext } from "./privacy";
import { IntervalSampler, NAVIGATION_CHECK_INTERVAL_MS, POINTER_SAMPLE_INTERVAL_MS } from "./sampling";
import { SnapshotScheduler } from "./snapshot-scheduler";
import {
    createClientTimestamp,
    pagePayload,
    sanitizeElementDescriptor,
    type BrowserEventType,
    type CapturedBrowserEvent
} from "./telemetry-model";

export interface BrowserTrackerCallbacks {
    onBrowserEvent(event: CapturedBrowserEvent): void | Promise<void>;
    onDomFeatureSnapshot(snapshot: CapturedDomFeatureSnapshot): void | Promise<void>;
}

export interface BrowserTrackerOptions {
    createDocumentInstanceId?: () => string;
    pointerSampleIntervalMilliseconds?: number;
    navigationCheckIntervalMilliseconds?: number;
    interactionRoot?: Element;
    featureRoot?: Element;
}

const observedAttributes = [
    "class", "style", "hidden", "open", "disabled", "role", "tabindex", "type",
    "href", "aria-hidden", "aria-disabled", "contenteditable", "inert"
];

export class BrowserTracker {
    private readonly elementIdentity = new ElementIdentity();
    private readonly activitySampler = new IntervalSampler(250);
    private readonly pointerSampler: IntervalSampler;
    private readonly navigationCheckIntervalMilliseconds: number;
    private readonly snapshotScheduler: SnapshotScheduler;
    private previousScrollX: number;
    private previousScrollY: number;
    private lastObservedHref: string;
    private currentPage: PrivacySafePageContext;
    private navigationTimer: number | undefined;
    private mutationObserver: MutationObserver | undefined;
    private previousSnapshotFingerprint: string | undefined;
    private initialSnapshotTrigger: DomFeatureTrigger = "document-ready";
    private active = false;
    private readonly interactionRoot: Document | Element;
    private readonly featureRoot: Element | undefined;

    private constructor(
        private readonly callbacks: BrowserTrackerCallbacks,
        currentPage: PrivacySafePageContext,
        options: BrowserTrackerOptions) {
        this.documentInstanceId = new DocumentIdentity(options.createDocumentInstanceId).documentInstanceId;
        this.pointerSampler = new IntervalSampler(
            options.pointerSampleIntervalMilliseconds ?? POINTER_SAMPLE_INTERVAL_MS);
        this.navigationCheckIntervalMilliseconds = options.navigationCheckIntervalMilliseconds
            ?? NAVIGATION_CHECK_INTERVAL_MS;
        this.interactionRoot = options.interactionRoot ?? document;
        this.featureRoot = options.featureRoot;
        this.previousScrollX = window.scrollX;
        this.previousScrollY = window.scrollY;
        this.lastObservedHref = window.location.href;
        this.currentPage = currentPage;
        this.snapshotScheduler = new SnapshotScheduler((trigger, forced) => this.captureSnapshot(trigger, forced));
    }

    public readonly documentInstanceId: string;

    public static async create(
        callbacks: BrowserTrackerCallbacks,
        options: BrowserTrackerOptions = {}): Promise<BrowserTracker> {
        const currentPage = await createPrivacySafePageContext(window.location.href);
        return new BrowserTracker(callbacks, currentPage, options);
    }

    public start(initialSnapshotTrigger: DomFeatureTrigger = "document-ready"): void {
        if (this.active) return;
        this.initialSnapshotTrigger = initialSnapshotTrigger === "execution-start"
            ? "execution-start"
            : "document-ready";
        this.active = true;
        this.installObservers();
        this.publish("document-start", {
            ...pagePayload(this.currentPage), kind: "measurement-2",
            viewportWidth: window.innerWidth,
            viewportHeight: window.innerHeight,
            readyState: document.readyState
        });
    }

    public stop(): void {
        if (!this.active) return;
        this.active = false;
        document.removeEventListener("DOMContentLoaded", this.onDocumentReady);
        this.interactionRoot.removeEventListener("input", this.onInputActivity, { capture: true });
        this.interactionRoot.removeEventListener("keydown", this.onInputActivity, { capture: true });
        this.interactionRoot.removeEventListener("pointerleave", this.onPointerLeave, { capture: true });
        this.interactionRoot.removeEventListener("click", this.onClick as EventListener, { capture: true });
        document.removeEventListener("scroll", this.onScroll);
        this.interactionRoot.removeEventListener("pointermove", this.onPointerMove as EventListener);
        window.removeEventListener("resize", this.onViewportChange);
        window.removeEventListener("popstate", this.onNavigationSignal);
        window.removeEventListener("hashchange", this.onNavigationSignal);
        window.removeEventListener("pagehide", this.onPageHide);
        window.removeEventListener("blur", this.onFocusLost);
        window.removeEventListener("focus", this.onFocusRestored);
        document.removeEventListener("visibilitychange", this.onVisibilityChanged);
        if (this.navigationTimer !== undefined) window.clearInterval(this.navigationTimer);
        this.navigationTimer = undefined;
        this.mutationObserver?.disconnect();
        this.mutationObserver = undefined;
        this.snapshotScheduler.clear();
    }

    private installObservers(): void {
        if (document.readyState === "loading") {
            document.addEventListener("DOMContentLoaded", this.onDocumentReady, { once: true });
        } else {
            this.onDocumentReady();
        }

        this.interactionRoot.addEventListener("input", this.onInputActivity, { capture: true });
        this.interactionRoot.addEventListener("keydown", this.onInputActivity, { capture: true });
        this.interactionRoot.addEventListener("pointerleave", this.onPointerLeave, { capture: true });
        this.interactionRoot.addEventListener("click", this.onClick as EventListener, { capture: true });
        document.addEventListener("scroll", this.onScroll, { passive: true });
        this.interactionRoot.addEventListener("pointermove", this.onPointerMove as EventListener, { passive: true });
        window.addEventListener("resize", this.onViewportChange, { passive: true });
        window.addEventListener("popstate", this.onNavigationSignal);
        window.addEventListener("hashchange", this.onNavigationSignal);
        window.addEventListener("pagehide", this.onPageHide, { once: true });
        window.addEventListener("blur", this.onFocusLost);
        window.addEventListener("focus", this.onFocusRestored);
        document.addEventListener("visibilitychange", this.onVisibilityChanged);
        this.navigationTimer = window.setInterval(
            () => void this.checkNavigation(),
            this.navigationCheckIntervalMilliseconds);
        this.mutationObserver = new MutationObserver(mutations => {
            if (mutations.some(mutation => mutation.type === "childList"
                || mutation.type === "characterData"
                || mutation.type === "attributes")) {
                this.scheduleSnapshot("dom-mutation", false);
            }
        });
        this.startMutationObservation();
    }

    private startMutationObservation(): void {
        const observationRoot = this.featureRoot ?? document.documentElement;
        if (!this.active || !this.mutationObserver || !observationRoot) return;
        this.mutationObserver.observe(observationRoot, {
            subtree: true,
            childList: true,
            characterData: true,
            attributes: true,
            attributeFilter: observedAttributes
        });
    }

    private readonly onDocumentReady = (): void => {
        if (!this.active) return;
        this.startMutationObservation();
        this.publish("document-ready", {
            ...pagePayload(this.currentPage),
            viewportWidth: window.innerWidth,
            viewportHeight: window.innerHeight
        });
        this.scheduleSnapshot(this.initialSnapshotTrigger, true);
    };

    private readonly onInputActivity = (event: Event): void => {
        if (event.composedPath().some(item => item instanceof Element && item.hasAttribute("data-cognitive-load-overlay"))) return;
        if (this.activitySampler.shouldSample(performance.now()))
            this.publish("input-activity", { ...pagePayload(this.currentPage), kind: "input" });
    };
    private readonly onPointerLeave = (event: Event): void => {
        if (event.target === this.interactionRoot || event.target === document.documentElement)
            this.publish("pointer-leave", pagePayload(this.currentPage));
    };

    private readonly onClick = (event: MouseEvent): void => {
        if (event.composedPath().some(item => item instanceof Element && item.hasAttribute("data-cognitive-load-overlay"))) return;
        const target = event.composedPath().find(item => item instanceof Element) as Element | undefined;
        if (!target) return;

        const rect = target.getBoundingClientRect();
        const viewportWidth = window.innerWidth;
        const viewportHeight = window.innerHeight;
        this.publish("click", {
            ...pagePayload(this.currentPage),
            clientX: event.clientX,
            clientY: event.clientY,
            pageX: event.pageX,
            pageY: event.pageY,
            scrollX: window.scrollX,
            scrollY: window.scrollY,
            viewportWidth,
            viewportHeight,
            devicePixelRatio: window.devicePixelRatio,
            normalizedX: viewportWidth > 0 && Number.isFinite(event.clientX) ? event.clientX / viewportWidth : undefined,
            normalizedY: viewportHeight > 0 && Number.isFinite(event.clientY) ? event.clientY / viewportHeight : undefined,
            element: sanitizeElementDescriptor({
                elementInstanceId: this.elementIdentity.get(target),
                tag: target.tagName,
                role: target.getAttribute("role"),
                type: getElementType(target),
                domDepth: getDomDepth(target),
                rect: { x: rect.x, y: rect.y, width: rect.width, height: rect.height }
            })
        });
    };

    private readonly onScroll = (): void => {
        const scrollX = window.scrollX;
        const scrollY = window.scrollY;
        this.publish("scroll", {
            ...pagePayload(this.currentPage),
            scrollX,
            scrollY,
            previousScrollX: this.previousScrollX,
            previousScrollY: this.previousScrollY,
            deltaX: scrollX - this.previousScrollX,
            deltaY: scrollY - this.previousScrollY,
            viewportWidth: window.innerWidth,
            viewportHeight: window.innerHeight
        });
        this.previousScrollX = scrollX;
        this.previousScrollY = scrollY;
    };

    private readonly onPointerMove = (event: PointerEvent): void => {
        if (event.composedPath().some(item => item instanceof Element && item.hasAttribute("data-cognitive-load-overlay"))) return;
        if (!this.pointerSampler.shouldSample(performance.now())) return;
        const viewportWidth = window.innerWidth;
        const viewportHeight = window.innerHeight;
        this.publish("pointer", {
            ...pagePayload(this.currentPage),
            clientX: event.clientX,
            clientY: event.clientY,
            pageX: event.pageX,
            pageY: event.pageY,
            scrollX: window.scrollX,
            scrollY: window.scrollY,
            viewportWidth,
            viewportHeight,
            devicePixelRatio: window.devicePixelRatio,
            normalizedX: viewportWidth > 0 && Number.isFinite(event.clientX) ? event.clientX / viewportWidth : undefined,
            normalizedY: viewportHeight > 0 && Number.isFinite(event.clientY) ? event.clientY / viewportHeight : undefined
        });
    };

    private readonly onViewportChange = (): void => {
        this.publish("viewport-change", {
            ...pagePayload(this.currentPage),
            viewportWidth: window.innerWidth,
            viewportHeight: window.innerHeight
        });
        this.scheduleSnapshot("viewport-change", false);
    };

    private readonly onNavigationSignal = (): void => {
        void this.checkNavigation();
    };

    private async checkNavigation(): Promise<void> {
        if (!this.active || this.lastObservedHref === window.location.href) return;
        this.lastObservedHref = window.location.href;
        const previousPageKey = this.currentPage.pageKey;
        this.currentPage = await createPrivacySafePageContext(this.lastObservedHref);
        if (!this.active) return;
        this.publish("page-navigation", {
            ...pagePayload(this.currentPage),
            viewportWidth: window.innerWidth,
            viewportHeight: window.innerHeight
        });
        this.scheduleSnapshot("spa-navigation", this.currentPage.pageKey !== previousPageKey);
    }

    private readonly onPageHide = (): void => {
        if (!this.active) return;
        this.publish("document-stop", pagePayload(this.currentPage));
        this.stop();
    };

    private readonly onFocusLost = (): void => {
        this.publish("focus-lost", { ...pagePayload(this.currentPage), focusState: "out-of-app" });
    };

    private readonly onFocusRestored = (): void => {
        this.publish("focus-restored", { ...pagePayload(this.currentPage), focusState: "in-app" });
    };

    private readonly onVisibilityChanged = (): void => {
        this.publish("visibility-changed", {
            ...pagePayload(this.currentPage), visibilityState: document.visibilityState
        });
    };

    private scheduleSnapshot(trigger: DomFeatureTrigger, forced: boolean): void {
        if (this.active) this.snapshotScheduler.schedule(trigger, forced);
    }

    private async captureSnapshot(trigger: DomFeatureTrigger, forced: boolean): Promise<void> {
        if (!this.active) return;
        const snapshot = extractDomFeatureSnapshot(
            this.documentInstanceId,
            this.currentPage,
            trigger,
            this.featureRoot);
        if (!snapshot) {
            this.scheduleSnapshot(trigger, forced);
            return;
        }
        const fingerprint = JSON.stringify({
            pageKey: snapshot.pageKey,
            devicePixelRatio: snapshot.devicePixelRatio,
            coverage: snapshot.coverage,
            features: snapshot.features
        });
        if (!forced && fingerprint === this.previousSnapshotFingerprint) return;
        this.previousSnapshotFingerprint = fingerprint;
        this.invokeCallback(this.callbacks.onDomFeatureSnapshot(snapshot));
    }

    private publish(eventType: BrowserEventType, payload: Record<string, unknown>): void {
        if (!this.active && eventType !== "document-stop") return;
        this.invokeCallback(this.callbacks.onBrowserEvent({
            documentInstanceId: this.documentInstanceId,
            eventType,
            clientTimestamp: createClientTimestamp(),
            payload
        }));
    }

    private invokeCallback(result: void | Promise<void>): void {
        if (result instanceof Promise) void result.catch(() => undefined);
    }
}
