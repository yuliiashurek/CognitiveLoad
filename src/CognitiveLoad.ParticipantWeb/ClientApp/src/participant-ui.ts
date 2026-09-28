export function setButtonLoading(button: HTMLButtonElement, loading: boolean, idleText: string, loadingText: string): void {
    button.disabled = loading;
    button.textContent = loading ? loadingText : idleText;
    button.setAttribute("aria-busy", String(loading));
}

export function humanizeHostedError(value: unknown): string {
    const detail = value instanceof Error ? value.message : String(value);
    if (/already active in another tab or window/i.test(detail))
        return "Це завдання вже відкрите в іншій вкладці. Закрийте іншу вкладку із завданням та оновіть цю сторінку.";
    if (/does not support the Web Locks API/i.test(detail))
        return "Цей браузер не підтримує безпечний запуск завдання. Відкрийте його в актуальній версії Chrome або Edge.";
    if (/camera|notallowed|notreadable|security/i.test(detail))
        return "Не вдалося підключити камеру. Перевірте дозвіл браузера та спробуйте ще раз.";
    if (/network|fetch|http|telemetry|flush|seal/i.test(detail))
        return "Не вдалося зберегти результати. Перевірте підключення та спробуйте ще раз.";
    return "Сталася помилка. Спробуйте ще раз або поверніться до сторінки експерименту.";
}

export function confirmWithDialog(dialog: HTMLDialogElement): Promise<boolean> {
    dialog.showModal();
    return new Promise(resolve => dialog.addEventListener("close", () => resolve(dialog.returnValue === "confirm"), { once: true }));
}
