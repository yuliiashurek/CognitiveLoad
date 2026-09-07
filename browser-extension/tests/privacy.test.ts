import assert from "node:assert/strict";
import test from "node:test";
import { createPrivacySafePageContext, normalizePathname } from "../src/privacy";
import { sanitizeElementDescriptor } from "../src/telemetry-model";

test("page context exposes origin and a stable hash, not path/query/fragment", async () => {
    const first = await createPrivacySafePageContext("https://example.org/private/account/?token=secret#profile");
    const equivalent = await createPrivacySafePageContext("https://example.org/private//account?different=yes");
    const different = await createPrivacySafePageContext("https://example.org/other");

    assert.equal(first.origin, "https://example.org");
    assert.equal(first.pageKey, equivalent.pageKey);
    assert.notEqual(first.pageKey, different.pageKey);
    assert.doesNotMatch(JSON.stringify(first), /private|account|token|secret|profile/);
});

test("normalizes repeated and trailing path separators without lowercasing", () => {
    assert.equal(normalizePathname("/Case//Sensitive///"), "/Case/Sensitive");
    assert.equal(normalizePathname("/"), "/");
});

test("element descriptor contains a local instance id but never a DOM id or content", () => {
    const result = sanitizeElementDescriptor({
        elementInstanceId: "element-7",
        tag: "BUTTON",
        role: "button",
        type: "submit",
        domDepth: 4,
        rect: { x: 1, y: 2, width: 100, height: 30 }
    });

    assert.equal(result.elementInstanceId, "element-7");
    assert.equal(result.tag, "button");
    assert.equal("id" in result, false);
    assert.equal("value" in result, false);
    assert.equal("text" in result, false);
});
