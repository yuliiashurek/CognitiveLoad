export function hostPermissionPattern(origin: string): string {
    const parsed = new URL(origin);
    if (parsed.protocol !== "https:") {
        throw new Error("Only HTTPS target origins are supported.");
    }

    return `${parsed.protocol}//${parsed.hostname}/*`;
}
