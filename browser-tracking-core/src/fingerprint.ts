import type { CapturedDomFeatureSnapshot } from "./dom-feature-model";

export async function createDomFeatureFingerprint(
    snapshot: CapturedDomFeatureSnapshot): Promise<string> {
    const canonical = canonicalJson({
        pageKey: snapshot.pageKey,
        devicePixelRatio: snapshot.devicePixelRatio,
        coverage: snapshot.coverage,
        features: snapshot.features
    });
    const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(canonical));
    return [...new Uint8Array(digest)].map(value => value.toString(16).padStart(2, "0")).join("");
}

function canonicalJson(value: unknown): string {
    if (Array.isArray(value)) return `[${value.map(canonicalJson).join(",")}]`;
    if (value !== null && typeof value === "object") {
        const record = value as Record<string, unknown>;
        return `{${Object.keys(record).sort().map(key => `${JSON.stringify(key)}:${canonicalJson(record[key])}`).join(",")}}`;
    }
    return JSON.stringify(value);
}
