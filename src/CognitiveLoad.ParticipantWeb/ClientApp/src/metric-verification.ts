const STATE_SELECTORS = {
    RequestList: "#request-list",
    RequestEdit: "#request-edit",
    TaskCompleted: "#request-completed"
} as const;

type MetricState = keyof typeof STATE_SELECTORS;

export function initializeMetricVerificationInterface(root: HTMLElement): void {
    if (!root.classList.contains("metric-interface")) return;

    const emit = (eventType: string, detail: Record<string, unknown> = {}): void => {
        window.dispatchEvent(new CustomEvent("cognitive-load:metric-event", {
            detail: { eventType, logicalStateId: root.dataset.logicalStateId, ...detail }
        }));
    };
    const find = <T extends Element>(selector: string): T => {
        const element = root.querySelector<T>(selector);
        if (!element) throw new Error(`Metric verification element is missing: ${selector}.`);
        return element;
    };
    const showState = (name: MetricState): void => {
        root.dataset.logicalStateId = name;
        root.querySelectorAll<HTMLElement>(".metric-state").forEach(element => { element.hidden = true; });
        find<HTMLElement>(STATE_SELECTORS[name]).hidden = false;
        emit("state-changed", { logicalStateId: name });
        if (name === "RequestEdit" && root.dataset.variant === "B") showTab("Priority");
    };
    const showTab = (tab: string): void => {
        root.querySelectorAll<HTMLElement>("[data-tab-panel]").forEach(panel => {
            panel.hidden = panel.dataset.tabPanel !== tab;
        });
        root.dataset.logicalStateId = `Request${tab}Tab`;
        emit("state-changed", { logicalStateId: root.dataset.logicalStateId });
    };

    root.querySelectorAll<HTMLButtonElement>("[data-request-tab]").forEach(button =>
        button.addEventListener("click", () => {
            const tab = button.dataset.requestTab;
            if (!tab) return;
            emit("meaningful-interaction", {
                actionType: "navigate-tab",
                valueCategory: tab,
                relatedElement: "request-tab"
            });
            showTab(tab);
        }));

    root.querySelectorAll<HTMLButtonElement>(".request-button").forEach(button => button.addEventListener("click", () => {
        const isTarget = button.dataset.request === "A-104";
        emit("meaningful-interaction", {
            actionType: "select-request",
            valueCategory: isTarget ? "target" : "non-target",
            relatedElement: "request-list-item"
        });
        if (!isTarget) {
            find("#request-message").textContent = "Це не потрібна заявка. Оберіть A-104.";
            emit("error", {
                errorType: "wrong-request",
                severity: "Minor",
                weight: 1,
                relatedElement: "request-list-item",
                description: "Обрано неправильну заявку."
            });
            return;
        }
        find("#request-message").textContent = "";
        showState("RequestEdit");
    }));

    const controls: ReadonlyArray<readonly [string, string]> = [
        ["#request-priority", "set-priority"],
        ["#request-category", "set-category"],
        ["#request-review", "set-requires-review"],
        ["#request-comment", "set-comment"]
    ];
    controls.forEach(([selector, actionType]) => find<HTMLInputElement | HTMLSelectElement>(selector)
        .addEventListener("change", event => {
            const target = event.currentTarget as HTMLInputElement | HTMLSelectElement;
            const valueCategory = selector === "#request-comment"
                ? "committed-text"
                : target instanceof HTMLInputElement && target.type === "checkbox"
                    ? String(target.checked)
                    : target.value;
            emit("meaningful-interaction", { actionType, valueCategory, relatedElement: selector.slice(1) });
        }));

    find<HTMLButtonElement>("#request-back").addEventListener("click", () => {
        emit("meaningful-interaction", { actionType: "back", relatedElement: "request-back" });
        showState("RequestList");
    });
    find<HTMLButtonElement>("#request-save").addEventListener("click", () => {
        emit("meaningful-interaction", { actionType: "save", relatedElement: "request-save" });
        const valid = find<HTMLSelectElement>("#request-priority").value === "High"
            && find<HTMLSelectElement>("#request-category").value === "Technical"
            && find<HTMLInputElement>("#request-review").checked
            && find<HTMLInputElement>("#request-comment").value === "Перевірено";
        if (!valid) {
            find("#save-message").textContent = "Перевірте пріоритет, категорію, позначку та коментар.";
            emit("error", {
                errorType: "invalid-request-values",
                severity: "Major",
                weight: 2,
                relatedElement: "request-save",
                description: "Спроба зберегти неправильні значення."
            });
            return;
        }
        showState("TaskCompleted");
        emit("task-completed", { taskSuccess: true });
    });
}
