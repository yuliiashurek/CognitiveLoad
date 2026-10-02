import assert from "node:assert/strict";
import test from "node:test";
import { matchesUrlCompletion } from "../src/completion-rules";

test("URL completion ignores query and fragment supplied outside origin/pathname", () => {
    assert.equal(matchesUrlCompletion({ strategy: "Exact", value: "https://example.test/done" },
        "https://example.test", "/done"), true);
    assert.equal(matchesUrlCompletion({ strategy: "Exact", value: "https://example.test/done?secret=1" },
        "https://example.test", "/done"), false);
    assert.equal(matchesUrlCompletion({ strategy: "Contains", value: "/orders/complete" },
        "https://example.test", "/account/orders/complete"), true);
});

test("URL completion rejects empty configuration", () => {
    assert.equal(matchesUrlCompletion({}, "https://example.test", "/done"), false);
});
