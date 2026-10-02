import type { CapturedBrowserEvent } from "@cognitive-load/browser-tracking-core";

export type {
    BrowserEventType,
    CapturedBrowserEvent,
    ClientTimestamp,
    ElementDescriptorInput
} from "@cognitive-load/browser-tracking-core";

export interface BrowserEventEnvelope extends CapturedBrowserEvent {
    schemaVersion: 1;
    eventId: string;
    sessionId: string;
    sessionInterfaceExecutionId: string;
    sessionTaskExecutionId: string;
    producerStreamId: string;
    sequenceNumber: number;
    extensionVersion: string;
}
