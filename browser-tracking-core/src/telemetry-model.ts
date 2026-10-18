import type { PrivacySafePageContext } from "./privacy";

export type BrowserEventType =
    | "document-start"
    | "document-ready"
    | "document-stop"
    | "page-navigation"
    | "viewport-change"
    | "click"
    | "scroll"
    | "pointer"
    | "pointer-leave"
    | "input-activity"
    | "result-confirmed"
    | "meaningful-interaction"
    | "task-started"
    | "state-changed"
    | "focus-lost"
    | "focus-restored"
    | "visibility-changed"
    | "error"
    | "task-completed"
    | "task-failed"
    | "technical-delay-start"
    | "technical-delay-end"
    | "technical-failure";

export interface ClientTimestamp {
    unixTimeMs: number;
    timeOriginMs: number;
    monotonicOffsetMs: number;
}

export interface CapturedBrowserEvent {
    eventType: BrowserEventType;
    documentInstanceId: string;
    clientTimestamp: ClientTimestamp;
    payload: Record<string, unknown>;
}

export interface ElementDescriptorInput {
    elementInstanceId: string;
    tag: string;
    role: string | null;
    type: string | null;
    domDepth: number;
    rect: { x: number; y: number; width: number; height: number };
}

export function createClientTimestamp(): ClientTimestamp {
    const monotonicOffsetMs = performance.now();
    return {
        unixTimeMs: Date.now(),
        timeOriginMs: performance.timeOrigin,
        monotonicOffsetMs
    };
}

export function sanitizeElementDescriptor(input: ElementDescriptorInput): Record<string, unknown> {
    return {
        elementInstanceId: boundedString(input.elementInstanceId, 64),
        tag: boundedString(input.tag.toLowerCase(), 32),
        role: nullableBoundedString(input.role, 64),
        type: nullableBoundedString(input.type, 32),
        domDepth: Math.max(0, Math.min(512, Math.trunc(finite(input.domDepth)))),
        rect: {
            x: finite(input.rect.x),
            y: finite(input.rect.y),
            width: Math.max(0, finite(input.rect.width)),
            height: Math.max(0, finite(input.rect.height))
        }
    };
}

export function pagePayload(page: PrivacySafePageContext): Record<string, unknown> {
    return { origin: page.origin, pageKey: page.pageKey };
}

function finite(value: number): number {
    return Number.isFinite(value) ? value : 0;
}

function boundedString(value: string, maxLength: number): string {
    return value.slice(0, maxLength);
}

function nullableBoundedString(value: string | null, maxLength: number): string | null {
    return value === null ? null : boundedString(value, maxLength);
}
