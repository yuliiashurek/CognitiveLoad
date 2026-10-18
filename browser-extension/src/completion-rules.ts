export type UrlCompletionConfiguration = { strategy?: unknown; value?: unknown };

export function matchesUrlCompletion(
    configuration: UrlCompletionConfiguration,
    origin: string,
    pathname: string
): boolean {
    const value = typeof configuration.value === "string" ? configuration.value : "";
    if (!value) return false;
    const current = `${origin}${pathname}`;
    return configuration.strategy === "Contains" ? current.includes(value) : current === value;
}

export function isElementVisiblyRendered(element: Element): boolean {
    const style = getComputedStyle(element);
    return element.isConnected && style.display !== "none" && style.visibility !== "hidden"
        && style.visibility !== "collapse" && element.getClientRects().length > 0;
}
