import test from "node:test";
import assert from "node:assert/strict";
import { confirmedStepFailure } from "../src/confirmed-errors";

test("only an explicit repeated reviewed mismatch counts as a failed completion", () => {
    assert.equal(confirmedStepFailure(true, false, "not-matched", "not-matched"), true);
    for (const first of ["matched", "inconclusive", "not-matched"] as const)
        for (const second of ["matched", "inconclusive", "not-matched"] as const) {
            assert.equal(confirmedStepFailure(false, false, first, second), false);
            assert.equal(confirmedStepFailure(true, true, first, second), false);
            if (first !== "not-matched" || second !== "not-matched")
                assert.equal(confirmedStepFailure(true, false, first, second), false);
        }
});
