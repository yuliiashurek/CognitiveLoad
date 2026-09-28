export interface SurveyQuestion { text: string; type: string; min?: number; max?: number; required: boolean }
export interface SurveyState {
    title: string; priority: string; durationDays: number; anonymous: boolean; status: string; questions: SurveyQuestion[];
}

export const expectedSurveyState: SurveyState = {
    title: "Оцінка сервісу", priority: "High", durationDays: 7, anonymous: true, status: "Active",
    questions: [
        { text: "Наскільки ви задоволені сервісом?", type: "Rating", min: 1, max: 5, required: true },
        { text: "Що варто покращити?", type: "Text", required: false }
    ]
};

export function classifyRecoveredFinalState(failedSaveActionIndex: number, successfulSaveActionIndex: number): "Minor" | "Major" {
    const recoveryActions = Math.max(0, successfulSaveActionIndex - failedSaveActionIndex - 1);
    return recoveryActions <= 1 ? "Minor" : "Major";
}

export function initializeSurveyBuilder(root: HTMLElement): () => SurveyState {
    let significantActionIndex = 0;
    let failedSaveActionIndex: number | null = null;
    const incorrectSince = new Map<string, number>();
    const emit = (eventType: string, detail: Record<string, unknown> = {}): void => {
        if (eventType === "meaningful-interaction") significantActionIndex++;
        window.dispatchEvent(new CustomEvent("cognitive-load:metric-event", {
            detail: { eventType, logicalStateId: root.dataset.logicalStateId, ...detail }
        }));
    };
    const field = <T extends HTMLInputElement | HTMLSelectElement>(name: string): T => {
        const element = root.querySelector<T>(`[data-survey-field="${name}"]`);
        if (!element) throw new Error(`Missing survey field: ${name}`);
        return element;
    };
    const questions = root.querySelector<HTMLElement>("[data-questions]")!;
    const rows: HTMLElement[] = [];
    const read = (): SurveyState => ({
        title: field<HTMLInputElement>("title").value.trim(),
        priority: field<HTMLSelectElement>("priority").value,
        durationDays: Number(field<HTMLInputElement>("durationDays").value),
        anonymous: field<HTMLInputElement>("anonymous").checked,
        status: field<HTMLSelectElement>("status").value,
        questions: rows.map(row => {
            const text = row.querySelector<HTMLInputElement>("[data-question-text]")!.value.trim();
            const type = row.querySelector<HTMLSelectElement>("[data-question-type]")!.value;
            const required = row.querySelector<HTMLInputElement>("[data-question-required]")!.checked;
            return type === "Rating" ? { text, type, min: Number(row.querySelector<HTMLInputElement>("[data-rating-min]")!.value),
                max: Number(row.querySelector<HTMLInputElement>("[data-rating-max]")!.value), required } : { text, type, required };
        })
    });
    const setState = (state: string): void => {
        if (root.dataset.logicalStateId === state) return;
        root.dataset.logicalStateId = state;
        root.querySelectorAll<HTMLElement>("[data-panel]").forEach(panel => { panel.hidden = panel.dataset.panel !== state; });
        emit("state-changed", { logicalStateId: state });
    };
    const correction = (key: string, correct: boolean): void => {
        if (!correct && !incorrectSince.has(key)) incorrectSince.set(key, significantActionIndex);
        if (correct && incorrectSince.has(key)) {
            const gap = significantActionIndex - incorrectSince.get(key)!;
            incorrectSince.delete(key);
            emit("error", { errorType: "corrected-value", severity: gap > 1 ? "Major" : "Minor",
                description: gap > 1 ? "A prior incorrect setting required later correction." : "An incorrect setting was immediately corrected." });
        }
    };
    root.querySelectorAll<HTMLButtonElement>("[data-section]").forEach(button => button.addEventListener("click", () => {
        if (root.dataset.logicalStateId === button.dataset.section) return;
        emit("meaningful-interaction", { actionType: "navigate-section", valueCategory: button.dataset.section });
        setState(button.dataset.section!);
    }));
    const actionNames: Record<string, string> = {
        title: "set-title", priority: "set-priority", durationDays: "set-duration",
        anonymous: "set-anonymous", status: "set-status"
    };
    root.querySelectorAll<HTMLInputElement | HTMLSelectElement>("[data-survey-field]").forEach(input =>
        input.addEventListener("change", () => {
            emit("meaningful-interaction", {
            actionType: actionNames[input.dataset.surveyField!], valueCategory: input instanceof HTMLInputElement && input.type === "checkbox"
                ? String(input.checked) : "changed"
            });
            const name = input.dataset.surveyField!;
            const actual = input instanceof HTMLInputElement && input.type === "checkbox" ? input.checked
                : name === "durationDays" ? Number(input.value) : input.value.trim();
            correction(name, actual === expectedSurveyState[name as keyof Omit<SurveyState, "questions">]);
        }));
    root.querySelector<HTMLButtonElement>("[data-add-question]")!.addEventListener("click", () => {
        const index = rows.length + 1;
        const row = document.createElement("div");
        row.className = "survey-question";
        row.innerHTML = `<h4>Питання ${index}</h4><label>Текст питання <input data-question-text type="text"></label>
            <label>Тип <select data-question-type><option value="Text">Текст</option><option value="Rating">Шкала</option></select></label>
            <div data-rating-options hidden><label>Мінімум <input data-rating-min type="number" value="1"></label>
            <label>Максимум <input data-rating-max type="number" value="5"></label></div>
            <label><input data-question-required type="checkbox"> Обов’язкове питання</label>
            <button type="button" data-remove-question class="button button-secondary">Видалити</button>`;
        questions.append(row); rows.push(row);
        emit("meaningful-interaction", { actionType: "add-question", valueCategory: "question" });
        // B edits inline on the Questions tab; A has a dedicated logical editor state.
        setState(root.dataset.variant === "B" ? "QuestionsList" : "QuestionEditor");
        const bind = (selector: string, actionType: string): void => row.querySelector<HTMLInputElement | HTMLSelectElement>(selector)!
            .addEventListener("change", () => {
                if (actionType === "set-question-type")
                    row.querySelector<HTMLElement>("[data-rating-options]")!.hidden = row.querySelector<HTMLSelectElement>("[data-question-type]")!.value !== "Rating";
                emit("meaningful-interaction", { actionType, valueCategory: "changed" });
                const expected = expectedSurveyState.questions[rows.indexOf(row)];
                if (!expected) return;
                const input = row.querySelector<HTMLInputElement | HTMLSelectElement>(selector)!;
                const actual = input instanceof HTMLInputElement && input.type === "checkbox" ? input.checked
                    : input instanceof HTMLInputElement && input.type === "number" ? Number(input.value) : input.value.trim();
                const key = actionType === "set-question-text" ? "text" : actionType === "set-question-type" ? "type"
                    : actionType === "set-question-required" ? "required" : actionType === "set-rating-min" ? "min" : "max";
                correction(`question-${rows.indexOf(row)}-${key}`, actual === expected[key as keyof SurveyQuestion]);
            });
        bind("[data-question-text]", "set-question-text"); bind("[data-question-type]", "set-question-type");
        bind("[data-rating-min]", "set-rating-min"); bind("[data-rating-max]", "set-rating-max");
        bind("[data-question-required]", "set-question-required");
        row.querySelector<HTMLButtonElement>("[data-remove-question]")!.addEventListener("click", () => {
            rows.splice(rows.indexOf(row), 1); row.remove();
            emit("meaningful-interaction", { actionType: "remove-question", valueCategory: "question" });
            setState("QuestionsList");
        });
    });
    root.querySelector<HTMLButtonElement>("[data-survey-save]")!.addEventListener("click", () => {
        const state = read();
        const success = JSON.stringify(state) === JSON.stringify(expectedSurveyState);
        emit("meaningful-interaction", { actionType: "save", valueCategory: "survey" });
        if (!success && failedSaveActionIndex === null) failedSaveActionIndex = significantActionIndex;
        if (success && failedSaveActionIndex !== null) {
            const severity = classifyRecoveredFinalState(failedSaveActionIndex, significantActionIndex);
            emit("error", { severity, errorType: "recovered-final-state",
                description: severity === "Minor" ? "An incorrect save was corrected immediately."
                    : "An incorrect save required multiple recovery actions." });
            failedSaveActionIndex = null;
        }
        root.querySelector<HTMLElement>("[data-survey-message]")!.textContent = success
            ? "Анкету збережено. Завдання виконано." : "Анкету збережено, але результат не відповідає умовам завдання.";
        emit("task-completed", { taskSuccess: success, finalState: state });
    });
    return read;
}
