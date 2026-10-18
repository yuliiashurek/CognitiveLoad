import assert from "node:assert/strict";
import test from "node:test";
import { splitSemanticEvent } from "../src/semantic-event";

test("survey final state is not sent in semantic browser telemetry", () => {
    const state = { title: "Private survey title", questions: [{ text: "Private question" }] };
    const split = splitSemanticEvent({ eventType: "task-completed", taskSuccess: false, finalState: state });
    assert.equal(split.eventType, "task-completed");
    assert.deepEqual(split.finalState, state);
    assert.deepEqual(split.telemetryPayload, { taskSuccess: false });
    assert.equal(JSON.stringify(split.telemetryPayload).includes("Private"), false);
});
