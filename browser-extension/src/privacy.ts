export interface PrivacySafePageContext {
    origin: string;
    pageKey: string;
}

export function normalizePathname(pathname: string): string {
    const normalized = pathname.normalize("NFC").replace(/\/{2,}/g, "/");
    return normalized.length > 1 ? normalized.replace(/\/+$/, "") : normalized;
}

export async function createPrivacySafePageContext(url: string): Promise<PrivacySafePageContext> {
    const parsed = new URL(url);
    const normalizedPathname = normalizePathname(parsed.pathname || "/");
    const digest = await crypto.subtle.digest(
        "SHA-256",
        new TextEncoder().encode(normalizedPathname));
    const truncated = new Uint8Array(digest).slice(0, 16);

    return {
        origin: parsed.origin,
        pageKey: `p1_${toBase64Url(truncated)}`
    };
}

function toBase64Url(bytes: Uint8Array): string {
    let binary = "";
    for (const byte of bytes) {
        binary += String.fromCharCode(byte);
    }

    return btoa(binary).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}
