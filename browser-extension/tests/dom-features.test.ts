import assert from "node:assert/strict";
import test from "node:test";
import {
    DOM_FEATURE_COVERAGE,
    derivedLayoutFeatures,
    fixedRectIntersectsViewport,
    hasFiniteNonZeroRect
} from "../src/dom-features";
import {
    DOM_FEATURE_EXTRACTOR_VERSION,
    DOM_FEATURE_SCHEMA_VERSION,
    isCapturedDomFeatureSnapshot,
    type CapturedDomFeatureSnapshot,
    type DomFeaturesV1
} from "../src/dom-feature-model";

const features: DomFeaturesV1 = {
    totalDomNodes: 10, visibleDomNodes: 8, maxDomDepth: 3, meanDomDepth: 1.5,
    buttonsCount: 1, linksCount: 2, inputsCount: 1, selectsCount: 0,
    textareasCount: 0, formsCount: 1, imagesCount: 0, interactiveElementsCount: 4,
    headingsCount: 1, listsCount: 0, tablesCount: 0, dialogsCount: 0,
    navigationLandmarksCount: 1, semanticLandmarksCount: 2, visibleTextBlocksCount: 3,
    viewportWidth: 1280, viewportHeight: 720, documentWidth: 1280, documentHeight: 1440,
    scrollablePageRatio: 1, interactiveElementsPerViewport: 2, interactiveDensity: 0.5,
    iframeElementsCount: 0, shadowHostCount: 0
};

function captured(): CapturedDomFeatureSnapshot {
    return {
        documentInstanceId: "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
        clientTimestamp: { unixTimeMs: 3, timeOriginMs: 1, monotonicOffsetMs: 2 },
        origin: "https://example.org",
        pageKey: "p1_abcdefghijklmnopqrstuv",
        trigger: "execution-start",
        schemaVersion: DOM_FEATURE_SCHEMA_VERSION,
        extractorVersion: DOM_FEATURE_EXTRACTOR_VERSION,
        devicePixelRatio: 1.25,
        extractionDurationMs: 4.2,
        coverage: DOM_FEATURE_COVERAGE,
        features
    };
}

test("geometry rule accepts finite non-zero client rects without document-coordinate comparison", () => {
    assert.equal(hasFiniteNonZeroRect({ x: -5000, y: 20, width: 10, height: 10 }), true);
    assert.equal(hasFiniteNonZeroRect({ x: 0, y: 0, width: 0, height: 10 }), false);
    assert.equal(hasFiniteNonZeroRect({ x: Number.NaN, y: 0, width: 10, height: 10 }), false);
});

test("fixed geometry requires viewport intersection", () => {
    assert.equal(fixedRectIntersectsViewport({ left: 10, right: 20, top: 10, bottom: 20 }, 100, 100), true);
    assert.equal(fixedRectIntersectsViewport({ left: -20, right: -1, top: 10, bottom: 20 }, 100, 100), false);
});

test("derived layout formulas are deterministic", () => {
    assert.deepEqual(derivedLayoutFeatures(20, 100, 800, 2400), {
        scrollablePageRatio: 2,
        interactiveElementsPerViewport: 20 / 3,
        interactiveDensity: 0.2
    });
});

test("versioned snapshot validator rejects extra feature fields and non-finite values", () => {
    const valid = captured();
    assert.equal(isCapturedDomFeatureSnapshot(valid), true);
    assert.equal(isCapturedDomFeatureSnapshot({ ...valid, features: { ...features, textContent: 1 } }), false);
    assert.equal(isCapturedDomFeatureSnapshot({ ...valid, textContent: "not accepted" }), false);
    assert.equal(isCapturedDomFeatureSnapshot({ ...valid, features: { ...features, totalDomNodes: Number.NaN } }), false);
});

test("serialized spike snapshot contains no content or locator fields", () => {
    const serialized = JSON.stringify(captured());
    for (const forbidden of ["textContent", "inputValue", "password", "elementId", "className", "href", "src", "query", "fragment"]) {
        assert.equal(serialized.includes(forbidden), false, forbidden);
    }
});
