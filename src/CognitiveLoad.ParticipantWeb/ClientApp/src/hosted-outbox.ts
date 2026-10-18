export function retryDelay(failures: number, random = Math.random()): number {
    return Math.min(30000, 1000 * 2 ** Math.min(failures, 5)) * (0.75 + random * 0.5);
}
