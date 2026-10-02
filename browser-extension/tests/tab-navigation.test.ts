import assert from "node:assert/strict";
import test from "node:test";
import { sameOriginActiveSuccessorTabId, type TargetTabState } from "../src/tab-navigation";

const activeState: TargetTabState = {
    activated: true,
    stopping: false,
    sealed: false,
    targetTabId: 10,
    targetOrigin: "https://en.wikipedia.org"
};

test("adopts an active direct child tab on the authorized origin", () => {
    assert.equal(sameOriginActiveSuccessorTabId(activeState, {
        id: 11,
        openerTabId: 10,
        active: true,
        url: "https://en.wikipedia.org/wiki/Demographics_of_Ukraine"
    }), 11);
});

test("does not adopt a child tab from another origin", () => {
    assert.equal(sameOriginActiveSuccessorTabId(activeState, {
        id: 11,
        openerTabId: 10,
        active: true,
        url: "https://example.org/"
    }), null);
});

test("adopts the active same-origin successor when the browser omits openerTabId", () => {
    assert.equal(sameOriginActiveSuccessorTabId(activeState, {
        id: 12,
        active: true,
        url: "https://en.wikipedia.org/wiki/Demographics_of_Ukraine"
    }), 12);
});

test("does not adopt inactive tabs or the already-authorized target tab", () => {
    assert.equal(sameOriginActiveSuccessorTabId(activeState, {
        id: 11,
        openerTabId: 10,
        active: false,
        url: "https://en.wikipedia.org/wiki/Ukraine"
    }), null);
    assert.equal(sameOriginActiveSuccessorTabId(activeState, {
        id: 10,
        active: true,
        url: "https://en.wikipedia.org/wiki/Ukraine"
    }), null);
});

test("does not adopt tabs after capture is stopping or sealed", () => {
    const candidate = {
        id: 11,
        openerTabId: 10,
        active: true,
        url: "https://en.wikipedia.org/wiki/Ukraine"
    };
    assert.equal(sameOriginActiveSuccessorTabId({ ...activeState, stopping: true }, candidate), null);
    assert.equal(sameOriginActiveSuccessorTabId({ ...activeState, sealed: true }, candidate), null);
});
