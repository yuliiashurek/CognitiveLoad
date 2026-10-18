import type { CapturedDomFeatureSnapshot } from "@cognitive-load/browser-tracking-core";

export {
    DOM_FEATURE_EXTRACTOR_VERSION,
    DOM_FEATURE_SCHEMA_VERSION,
    isCapturedDomFeatureSnapshot
} from "@cognitive-load/browser-tracking-core";
export type {
    CapturedDomFeatureSnapshot,
    DomFeatureCoverageV1,
    DomFeaturesV1,
    DomFeatureTrigger
} from "@cognitive-load/browser-tracking-core";

export interface DomFeatureSnapshot extends CapturedDomFeatureSnapshot {
    snapshotId: string;
    snapshotSequenceNumber: number;
    sessionId: string;
    sessionInterfaceExecutionId: string;
    sessionTaskExecutionId: string;
    producerStreamId: string;
}
