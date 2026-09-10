export class DocumentIdentity {
    public readonly documentInstanceId: string;

    public constructor(createId: () => string = () => crypto.randomUUID()) {
        this.documentInstanceId = createId();
    }
}

export class ElementIdentity {
    private readonly identifiers = new WeakMap<Element, string>();
    private nextElementNumber = 1;

    public get(element: Element): string {
        const existing = this.identifiers.get(element);
        if (existing) return existing;

        const created = `element-${this.nextElementNumber++}`;
        this.identifiers.set(element, created);
        return created;
    }
}

export function getElementType(element: Element): string | null {
    return element instanceof HTMLInputElement
        || element instanceof HTMLButtonElement
        || element instanceof HTMLSelectElement
        || element instanceof HTMLTextAreaElement
        ? element.type
        : null;
}

export function getDomDepth(element: Element): number {
    let depth = 0;
    let current: Element | null = element;
    while (current.parentElement) {
        depth++;
        current = current.parentElement;
    }
    return depth;
}
