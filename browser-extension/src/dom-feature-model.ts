import type { ClientTimestamp } from "./telemetry-model";

export const DOM_FEATURE_SCHEMA_VERSION = 1 as const;
export const DOM_FEATURE_EXTRACTOR_VERSION = "rendered-dom-features/1.0.0-spike" as const;

export type DomFeatureTrigger =
    | "execution-start"
    | "document-ready"
    | "dom-mutation"
    | "spa-navigation"
    | "viewport-change";

export interface DomFeaturesV1 {
    totalDomNodes: number;
    visibleDomNodes: number;
    maxDomDepth: number;
    meanDomDepth: number;
    buttonsCount: number;
    linksCount: number;
    inputsCount: number;
    selectsCount: number;
    textareasCount: number;
    formsCount: number;
    imagesCount: number;
    interactiveElementsCount: number;
    headingsCount: number;
    listsCount: number;
    tablesCount: number;
    dialogsCount: number;
    navigationLandmarksCount: number;
    semanticLandmarksCount: number;
    visibleTextBlocksCount: number;
    viewportWidth: number;
    viewportHeight: number;
    documentWidth: number;
    documentHeight: number;
    scrollablePageRatio: number;
    interactiveElementsPerViewport: number;
    interactiveDensity: number;
    iframeElementsCount: number;
    shadowHostCount: number;
}

export interface DomFeatureCoverageV1 {
    frameScope: "main-frame-only";
    domScope: "light-dom-only";
    iframeContentsTraversed: false;
    shadowDomTraversed: false;
    shadowHostDetection: "open-only";
}

export interface CapturedDomFeatureSnapshot {
    documentInstanceId: string;
    clientTimestamp: ClientTimestamp;
    origin: string;
    pageKey: string;
    trigger: DomFeatureTrigger;
    schemaVersion: typeof DOM_FEATURE_SCHEMA_VERSION;
    extractorVersion: typeof DOM_FEATURE_EXTRACTOR_VERSION;
    devicePixelRatio: number;
    extractionDurationMs: number;
    coverage: DomFeatureCoverageV1;
    features: DomFeaturesV1;
}

export interface DomFeatureSnapshot extends CapturedDomFeatureSnapshot {
    snapshotId: string;
    snapshotSequenceNumber: number;
    sessionId: string;
    sessionInterfaceExecutionId: string;
    producerStreamId: string;
}

const featureKeys: readonly (keyof DomFeaturesV1)[] = [
    "totalDomNodes", "visibleDomNodes", "maxDomDepth", "meanDomDepth",
    "buttonsCount", "linksCount", "inputsCount", "selectsCount", "textareasCount",
    "formsCount", "imagesCount", "interactiveElementsCount", "headingsCount",
    "listsCount", "tablesCount", "dialogsCount", "navigationLandmarksCount",
    "semanticLandmarksCount", "visibleTextBlocksCount", "viewportWidth", "viewportHeight",
    "documentWidth", "documentHeight", "scrollablePageRatio",
    "interactiveElementsPerViewport", "interactiveDensity", "iframeElementsCount",
    "shadowHostCount"
];

const triggers = new Set<DomFeatureTrigger>([
    "execution-start", "document-ready", "dom-mutation", "spa-navigation", "viewport-change"
]);
const capturedKeys = [
    "documentInstanceId", "clientTimestamp", "origin", "pageKey", "trigger", "schemaVersion",
    "extractorVersion", "devicePixelRatio", "extractionDurationMs", "coverage", "features"
] as const;
const integerFeatureKeys: readonly (keyof DomFeaturesV1)[] = [
    "totalDomNodes", "visibleDomNodes", "maxDomDepth", "buttonsCount", "linksCount",
    "inputsCount", "selectsCount", "textareasCount", "formsCount", "imagesCount",
    "interactiveElementsCount", "headingsCount", "listsCount", "tablesCount", "dialogsCount",
    "navigationLandmarksCount", "semanticLandmarksCount", "visibleTextBlocksCount", "viewportWidth",
    "viewportHeight", "documentWidth", "documentHeight", "iframeElementsCount", "shadowHostCount"
];

export function isCapturedDomFeatureSnapshot(value: unknown): value is CapturedDomFeatureSnapshot {
    if (!isRecord(value) || !hasExactKeys(value, capturedKeys)
        || value.schemaVersion !== DOM_FEATURE_SCHEMA_VERSION
        || value.extractorVersion !== DOM_FEATURE_EXTRACTOR_VERSION
        || typeof value.documentInstanceId !== "string" || !uuidPattern.test(value.documentInstanceId)
        || typeof value.origin !== "string" || !isCanonicalOrigin(value.origin)
        || typeof value.pageKey !== "string" || !/^p1_[A-Za-z0-9_-]{22}$/.test(value.pageKey)
        || typeof value.trigger !== "string" || !triggers.has(value.trigger as DomFeatureTrigger)
        || !isFinitePositive(value.devicePixelRatio)
        || !isFiniteNonNegative(value.extractionDurationMs)
        || !isClientTimestamp(value.clientTimestamp)
        || !isCoverage(value.coverage)
        || !isRecord(value.features)) {
        return false;
    }

    const features = value.features as Record<string, unknown>;
    const keys = Object.keys(features);
    if (keys.length !== featureKeys.length
        || !featureKeys.every(key => isFiniteNonNegative(features[key]))
        || !integerFeatureKeys.every(key => Number.isSafeInteger(features[key]))) {
        return false;
    }
    const typed = features as unknown as DomFeaturesV1;
    return typed.visibleDomNodes <= typed.totalDomNodes
        && typed.interactiveElementsCount <= typed.visibleDomNodes
        && typed.interactiveDensity <= 1
        && (typed.totalDomNodes > 0 || (typed.maxDomDepth === 0 && typed.meanDomDepth === 0));
}

function isCoverage(value: unknown): value is DomFeatureCoverageV1 {
    return isRecord(value) && hasExactKeys(value, [
        "frameScope", "domScope", "iframeContentsTraversed", "shadowDomTraversed", "shadowHostDetection"
    ])
        && value.frameScope === "main-frame-only"
        && value.domScope === "light-dom-only"
        && value.iframeContentsTraversed === false
        && value.shadowDomTraversed === false
        && value.shadowHostDetection === "open-only";
}

function isClientTimestamp(value: unknown): value is ClientTimestamp {
    return isRecord(value) && hasExactKeys(value, ["unixTimeMs", "timeOriginMs", "monotonicOffsetMs"])
        && isFiniteNonNegative(value.unixTimeMs)
        && isFiniteNonNegative(value.timeOriginMs)
        && isFiniteNonNegative(value.monotonicOffsetMs);
}

function isFiniteNonNegative(value: unknown): value is number {
    return typeof value === "number" && Number.isFinite(value) && value >= 0;
}

function isFinitePositive(value: unknown): value is number {
    return typeof value === "number" && Number.isFinite(value) && value > 0;
}

function hasExactKeys(value: Record<string, unknown>, expected: readonly string[]): boolean {
    const actual = Object.keys(value);
    return actual.length === expected.length && expected.every(key => Object.hasOwn(value, key));
}

function isCanonicalOrigin(value: string): boolean {
    try {
        const parsed = new URL(value);
        return parsed.origin === value && (parsed.protocol === "https:" || parsed.protocol === "http:");
    } catch {
        return false;
    }
}

function isRecord(value: unknown): value is Record<string, unknown> {
    return typeof value === "object" && value !== null && !Array.isArray(value);
}

const uuidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[1-8][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i;
