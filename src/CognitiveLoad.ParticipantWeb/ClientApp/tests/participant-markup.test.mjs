import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import path from "node:path";
import test from "node:test";
import { fileURLToPath } from "node:url";

const root=path.resolve(path.dirname(fileURLToPath(import.meta.url)),"..");
const run=await readFile(path.join(root,"..","Pages","Run.cshtml"),"utf8");
const join=await readFile(path.join(root,"..","Pages","Join.cshtml"),"utf8");

test("diagnostics and gaze overlays stay outside the tracked interface root",()=>{
    assert.ok(run.indexOf('id="hosted-diagnostics"')>run.indexOf('</main>'));
    assert.ok(run.indexOf('id="gaze-debug-dot"')>run.indexOf('</main>'));
    assert.equal(run.includes('id="interface-root"'),false,"interface-root belongs only to the hosted template partial");
});

test("participant journey exposes welcome, preparation, task and final states",()=>{
    for(const id of ["access-section","session-section","gaze-intro","final-section","flow-message"]) assert.ok(join.includes(`id="${id}"`));
    assert.match(join,/Продовжити/); assert.match(join,/Почати завдання/); assert.match(join,/Експеримент завершено/);
});

test("finish dialog and development gaze controls are present",()=>{
    assert.match(run,/Завершити завдання\?/); assert.ok(run.includes('id="toggle-gaze-dot"')); assert.ok(run.includes('id="toggle-debug-overlay"'));
});
