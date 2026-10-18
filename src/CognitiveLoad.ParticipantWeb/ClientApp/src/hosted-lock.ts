export interface HostedRunnerLease {
    release(): void;
}

interface LockLike { readonly name: string; }
interface LockManagerLike {
    request<T>(
        name: string,
        options: { ifAvailable: true },
        callback: (lock: LockLike | null) => Promise<T>): Promise<T>;
}

export async function acquireHostedRunnerLease(
    executionId: string,
    locks: LockManagerLike | undefined = (navigator as Navigator & { locks?: LockManagerLike }).locks)
    : Promise<HostedRunnerLease | null> {
    if (!locks) throw new Error("This browser does not support the Web Locks API required for safe Hosted capture.");

    let resolveAcquisition!: (lease: HostedRunnerLease | null) => void;
    const acquisition = new Promise<HostedRunnerLease | null>(resolve => {
        resolveAcquisition = resolve;
    });
    void locks.request(
        `cognitive-load-hosted:${executionId}`,
        { ifAvailable: true },
        async lock => {
            if (!lock) {
                resolveAcquisition(null);
                return;
            }
            let release!: () => void;
            const held = new Promise<void>(resolve => { release = resolve; });
            let released = false;
            resolveAcquisition({
                release: () => {
                    if (released) return;
                    released = true;
                    release();
                }
            });
            await held;
        });
    return acquisition;
}
