import { strict as assert } from "node:assert";
import { test } from "node:test";
import { StableVisits } from "../src/screen-visits";
test("stable A-B-A records return; repeated checks and transient render states do not", () => {
    const v = new StableVisits();
    assert.equal(v.observe("A",0),null);
    assert.equal(v.observe("A",400),"A");
    assert.equal(v.observe("A",800),null);
    assert.equal(v.observe("spinner",900),null);
    assert.equal(v.observe("B",1000),null);
    assert.equal(v.observe("B",1400),"B");
    assert.equal(v.observe("A",1600),null);
    assert.equal(v.observe("A",2000),"A");
});
test("reload of the same task and screen is not a new visit", () => {
    const v = new StableVisits("A");
    v.observe("A",0);
    assert.equal(v.observe("A",500),null);
    v.observe("B",600);
    assert.equal(v.observe("B",1000),"B");
});
