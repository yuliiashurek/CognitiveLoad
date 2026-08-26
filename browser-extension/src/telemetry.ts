type TelemetryEventType = "dom-ready" | "click" | "scroll";

interface TelemetryEvent {
    type: TelemetryEventType;
    occurredAt: string;
    pageUrl: string;
    payload: Record<string, unknown>;
}

function createTelemetryEvent(
    type: TelemetryEventType,
    payload: Record<string, unknown> = {}): TelemetryEvent {
    return {
        type,
        occurredAt: new Date().toISOString(),
        pageUrl: window.location.href,
        payload
    };
}
