(() => {
    const typePicker = document.querySelector("#experiment-type");
    const externalForm = document.querySelector("#external-experiment-form");
    const pilotForm = document.querySelector("#pilot-experiment-form");
    const updateCreateForm = () => {
        if (!typePicker || !externalForm || !pilotForm) return;
        externalForm.hidden = typePicker.value !== "external";
        pilotForm.hidden = typePicker.value !== "pilot";
    };
    typePicker?.addEventListener("change", updateCreateForm);
    updateCreateForm();

    const table = document.querySelector("#experiments-table");
    const body = table?.querySelector("tbody");
    const search = document.querySelector("#experiment-search");
    search?.addEventListener("input", () => {
        const query = search.value.trim().toLocaleLowerCase("uk");
        for (const row of body?.rows ?? []) row.hidden = !row.dataset.title.includes(query);
    });

    for (const button of table?.querySelectorAll("[data-sort]") ?? []) {
        button.addEventListener("click", () => {
            if (!body) return;
            const key = button.dataset.sort;
            const nextDirection = button.dataset.direction === "asc" ? "desc" : "asc";
            for (const candidate of table.querySelectorAll("[data-sort]")) delete candidate.dataset.direction;
            button.dataset.direction = nextDirection;
            const rows = [...body.rows];
            rows.sort((left, right) => String(left.dataset[key] ?? "").localeCompare(
                String(right.dataset[key] ?? ""), "uk", { numeric: true }) * (nextDirection === "asc" ? 1 : -1));
            body.append(...rows);
        });
    }

    for (const row of body?.rows ?? []) {
        row.addEventListener("click", event => {
            if (event.target.closest("a,button")) return;
            location.href = row.dataset.rowLink;
        });
    }

    const overviewButtons = [...document.querySelectorAll("[data-overview-tab]")];
    const selectOverview = name => {
        for (const button of overviewButtons) {
            const active = button.dataset.overviewTab === name;
            button.classList.toggle("active", active);
            button.setAttribute("aria-selected", String(active));
        }
        for (const panel of document.querySelectorAll("[data-overview-panel]")) panel.hidden = panel.dataset.overviewPanel !== name;
    };
    for (const button of overviewButtons) button.addEventListener("click", () => selectOverview(button.dataset.overviewTab));
    if (new URLSearchParams(location.search).get("tab") === "participants") selectOverview("participants");

    const tabButtons = document.querySelectorAll("[data-result-tab]");
    const panels = document.querySelectorAll("[data-result-panel]");
    for (const button of tabButtons) {
        button.addEventListener("click", () => {
            for (const candidate of tabButtons) candidate.classList.toggle("active", candidate === button);
            for (const panel of panels) panel.hidden = panel.dataset.resultPanel !== button.dataset.resultTab;
        });
    }

    const executionBrowser = document.querySelector("[data-execution-browser]");
    const executionDetails = document.querySelector("[data-execution-details]");
    const detailsToggle = document.querySelector("[data-toggle-execution-details]");
    const executionRows = [...document.querySelectorAll("[data-execution-row]")];
    const detailPanels = [...document.querySelectorAll("[data-execution-detail]")];
    const selectExecution = row => {
        if (!row) return;
        for (const candidate of executionRows) candidate.classList.toggle("selected", candidate === row);
        for (const detail of detailPanels) detail.hidden = detail.dataset.executionDetail !== row.dataset.executionId;
    };
    for (const row of executionRows) {
        row.addEventListener("click", () => selectExecution(row));
        row.addEventListener("keydown", event => {
            if (event.key === "Enter" || event.key === " ") {
                event.preventDefault();
                selectExecution(row);
            }
        });
    }
    detailsToggle?.addEventListener("click", () => {
        if (!executionBrowser || !executionDetails) return;
        const opened = executionBrowser.classList.toggle("details-open");
        executionDetails.hidden = !opened;
        detailsToggle.classList.toggle("active", opened);
        detailsToggle.querySelector("span").textContent = opened ? "◨" : "◧";
        detailsToggle.title = opened ? "Сховати деталі" : "Показати деталі";
    });

    for (const opener of document.querySelectorAll("[data-open-dialog]")) {
        opener.addEventListener("click", () => document.getElementById(opener.dataset.openDialog)?.showModal());
    }
    for (const closer of document.querySelectorAll("[data-close-dialog]")) {
        closer.addEventListener("click", () => closer.closest("dialog")?.close());
    }
    for (const dialog of document.querySelectorAll("dialog.admin-dialog")) {
        dialog.addEventListener("click", event => {
            if (event.target === dialog) dialog.close();
        });
    }

    const page = document.querySelector(".admin-page");
    const topbarTitle = document.querySelector(".admin-topbar strong");
    const originalTopbarTitle = topbarTitle?.textContent ?? "";
    for (const button of document.querySelectorAll("[data-expand-panel]")) {
        button.addEventListener("click", () => {
            const panel = document.querySelector(`[data-expandable-panel="${button.dataset.expandPanel}"]`);
            if (!page || !panel) return;
            const expanded = panel.classList.toggle("is-expanded");
            page.classList.toggle("panel-expanded", expanded);
            if (topbarTitle) {
                const isExperimentPanel = button.dataset.expandPanel === "overview" || button.dataset.expandPanel === "results";
                topbarTitle.textContent = expanded && isExperimentPanel && page.dataset.experimentTitle
                    ? page.dataset.experimentTitle
                    : originalTopbarTitle;
            }
            button.querySelector("span").textContent = expanded ? "⤡" : "⤢";
            button.title = expanded ? "Згорнути блок" : "Розгорнути блок";
            button.setAttribute("aria-label", expanded ? "Згорнути блок" : "Розгорнути блок");
        });
    }

    addEventListener("keydown", event => {
        if (event.key !== "Escape") return;
        const expanded = document.querySelector("[data-expandable-panel].is-expanded");
        expanded?.querySelector("[data-expand-panel]")?.click();
    });

    const stepsEditor = document.querySelector("[data-task-steps-editor]");
    if (stepsEditor) {
        const list = stepsEditor.querySelector("[data-task-steps-list]");
        const reindex = () => [...list.querySelectorAll("[data-task-step]")].forEach((row, index) => {
            row.querySelector(".step-order").textContent = String(index + 1);
            row.querySelector("input").name = `External.Steps[${index}]`;
            row.querySelector("[data-step-up]").disabled = index === 0;
            row.querySelector("[data-step-down]").disabled = index === list.children.length - 1;
        });
        const bind = row => {
            row.querySelector("[data-step-up]").addEventListener("click", () => { if (row.previousElementSibling) list.insertBefore(row, row.previousElementSibling); reindex(); });
            row.querySelector("[data-step-down]").addEventListener("click", () => { if (row.nextElementSibling) list.insertBefore(row.nextElementSibling, row); reindex(); });
            row.querySelector("[data-step-delete]").addEventListener("click", () => { if (list.children.length > 1) row.remove(); reindex(); });
        };
        [...list.querySelectorAll("[data-task-step]")].forEach(bind);
        stepsEditor.querySelector("[data-step-add]").addEventListener("click", () => {
            const row = document.createElement("div"); row.className = "task-step-row"; row.dataset.taskStep = "";
            row.innerHTML = `<span class="step-order"></span><input class="form-control" required maxlength="2000" placeholder="Опишіть підціль"><button type="button" class="icon-button" data-step-up title="Вище">↑</button><button type="button" class="icon-button" data-step-down title="Нижче">↓</button><button type="button" class="icon-button danger" data-step-delete title="Видалити">×</button>`;
            list.append(row); bind(row); reindex(); row.querySelector("input").focus();
        });
        reindex();
    }
})();

document.querySelector('[data-select-all-executions]')?.addEventListener('change', event => {
    for (const box of document.querySelectorAll('[data-export-execution]')) box.checked = event.target.checked;
});
for (const box of document.querySelectorAll('[data-export-execution]')) {
    box.addEventListener('click', event => event.stopPropagation());
    box.addEventListener('keydown', event => event.stopPropagation());
}
