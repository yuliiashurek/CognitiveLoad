import type { VerificationResult } from "./result-verification";

// A similarity score or unavailable DOM is never proof of an incorrect result.
export function confirmedStepFailure(manual: boolean, inferred: boolean,
    first: VerificationResult, second: VerificationResult): boolean {
    return manual && !inferred && first === "not-matched" && second === "not-matched";
}

// One native validation failure per explicit submit attempt, not per invalid field.
// No field values, validation messages, or labels leave the page.
export function installFormErrors(doc: Document, emit: () => void): () => void {
    const attempts = new WeakMap<HTMLFormElement, { at: number; emitted: boolean }>();
    const excluded = (event: Event) => event.composedPath().some(x => x instanceof Element && x.hasAttribute("data-cognitive-load-overlay"));
    const activate = (event: Event) => {
        if (!event.isTrusted || excluded(event)) return;
        const target = event.target instanceof Element ? event.target : null;
        let form: HTMLFormElement | null = null;
        if (event.type === "click") {
            const control = target?.closest("button,input");
            if ((control instanceof HTMLButtonElement || control instanceof HTMLInputElement) && control.type === "submit") form = control.form;
        } else if ((event as KeyboardEvent).key === "Enter" && target instanceof HTMLInputElement
            && !["button", "reset", "checkbox", "radio"].includes(target.type)) form = target.form;
        if (form) attempts.set(form, { at: performance.now(), emitted: false });
    };
    const invalid = (event: Event) => {
        if (!event.isTrusted || excluded(event)) return;
        const target = event.target;
        if (!(target instanceof HTMLInputElement || target instanceof HTMLSelectElement || target instanceof HTMLTextAreaElement)) return;
        const attempt = target.form ? attempts.get(target.form) : undefined;
        if (!attempt || attempt.emitted || performance.now() - attempt.at > 1000) return;
        attempt.emitted = true;
        emit();
    };
    doc.addEventListener("click", activate, true);
    doc.addEventListener("keydown", activate, true);
    doc.addEventListener("invalid", invalid, true);
    return () => {
        doc.removeEventListener("click", activate, true);
        doc.removeEventListener("keydown", activate, true);
        doc.removeEventListener("invalid", invalid, true);
    };
}
