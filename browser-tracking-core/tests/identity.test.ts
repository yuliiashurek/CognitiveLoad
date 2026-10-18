import assert from "node:assert/strict";
import test from "node:test";
import { DocumentIdentity, ElementIdentity } from "../src/identity";

test("document identity is created once per tracker instance", () => {
    const first = new DocumentIdentity(() => "document-a");
    const second = new DocumentIdentity(() => "document-b");
    assert.equal(first.documentInstanceId, "document-a");
    assert.equal(first.documentInstanceId, "document-a");
    assert.notEqual(first.documentInstanceId, second.documentInstanceId);
});

test("element identity is stable only inside one document-local registry", () => {
    const firstElement = {} as Element;
    const secondElement = {} as Element;
    const documentA = new ElementIdentity();
    const documentB = new ElementIdentity();
    assert.equal(documentA.get(firstElement), "element-1");
    assert.equal(documentA.get(firstElement), "element-1");
    assert.equal(documentA.get(secondElement), "element-2");
    assert.equal(documentB.get(firstElement), "element-1");
});
