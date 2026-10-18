import assert from "node:assert/strict";
import test from "node:test";
import { acquireHostedRunnerLease } from "../src/hosted-lock";

test("Web Lock permits only one active Hosted runner for an execution", async () => {
    const locks = new FakeLockManager();
    const first = await acquireHostedRunnerLease("execution", locks);
    assert.ok(first);
    assert.equal(await acquireHostedRunnerLease("execution", locks), null);
    first.release();
    await new Promise(resolve => setTimeout(resolve, 0));
    const afterRelease = await acquireHostedRunnerLease("execution", locks);
    assert.ok(afterRelease);
    afterRelease.release();
});

class FakeLockManager {
    private readonly held = new Set<string>();
    public async request<T>(name: string, _options: { ifAvailable: true }, callback: (lock: { name: string } | null) => Promise<T>): Promise<T> {
        if (this.held.has(name)) return callback(null);
        this.held.add(name);
        try { return await callback({ name }); }
        finally { this.held.delete(name); }
    }
}
