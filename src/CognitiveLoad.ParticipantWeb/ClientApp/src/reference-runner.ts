import { BrowserTracker } from "@cognitive-load/browser-tracking-core";
import { expectedSurveyState, initializeSurveyBuilder, type SurveyState } from "./survey-builder";

const container = document.querySelector<HTMLElement>("#reference-runner");
if (container) void startReference(container);

async function startReference(container: HTMLElement): Promise<void> {
    const root = container.querySelector<HTMLElement>("#interface-root")!;
    const readState = initializeSurveyBuilder(root);
    const status = document.querySelector<HTMLElement>("#reference-status")!;
    const summary = document.querySelector<HTMLElement>("#reference-summary")!;
    const record = document.querySelector<HTMLButtonElement>("#record-reference")!;
    const confirm = document.querySelector<HTMLButtonElement>("#confirm-reference")!;
    const next = document.querySelector<HTMLAnchorElement>("#reference-next")!;
    const actions: string[] = [];
    const navigation: string[] = [root.dataset.logicalStateId ?? "GeneralSettings"];
    const trajectory: Array<{ x: number; y: number; normalizedX: number; normalizedY: number;
        viewportWidth: number; viewportHeight: number; devicePixelRatio: number; offsetMs: number; breakBefore: boolean }> = [];
    const started = performance.now();
    let breakBefore = false;
    let savedState: SurveyState | null = null;
    let referenceId: string | null = null;
    window.addEventListener("cognitive-load:metric-event", raw => {
        const event = (raw as CustomEvent<Record<string, unknown>>).detail;
        if (event.eventType === "meaningful-interaction" && typeof event.actionType === "string") actions.push(event.actionType);
        if (event.eventType === "state-changed" && typeof event.logicalStateId === "string") navigation.push(event.logicalStateId);
        if (event.eventType === "task-completed") {
            savedState = readState();
            const valid = JSON.stringify(savedState) === JSON.stringify(expectedSurveyState);
            status.textContent = valid ? "Кінцевий стан правильний. Перевірте запис і натисніть «Записати еталон»."
                : "Кінцевий стан неправильний. Виправте анкету та збережіть ще раз.";
            record.disabled = !valid;
        }
    });
    const tracker = await BrowserTracker.create({
        onBrowserEvent: event => {
            if (["focus-lost", "pointer-leave", "viewport-change", "document-stop"].includes(event.eventType)) breakBefore = true;
            if (event.eventType !== "pointer") return;
            const { clientX: x, clientY: y, normalizedX, normalizedY, viewportWidth, viewportHeight, devicePixelRatio } = event.payload;
            if ([x, y, normalizedX, normalizedY, viewportWidth, viewportHeight, devicePixelRatio]
                .every(value => typeof value === "number" && Number.isFinite(value)) && trajectory.length < 20_000)
                trajectory.push({ x: x as number, y: y as number, normalizedX: normalizedX as number,
                    normalizedY: normalizedY as number, viewportWidth: viewportWidth as number,
                    viewportHeight: viewportHeight as number, devicePixelRatio: devicePixelRatio as number,
                    offsetMs: performance.now() - started, breakBefore });
            breakBefore = false;
        },
        onDomFeatureSnapshot: () => { }
    }, { interactionRoot: root, featureRoot: root });
    tracker.start("execution-start");
    const api = container.dataset.apiBaseUrl!;
    const csrf = async (): Promise<Record<string,string>> => {
        const response = await fetch("/account-api/csrf", { credentials: "same-origin" });
        const body = await response.json() as { token: string };
        return { "X-CSRF-TOKEN": body.token, "Content-Type": "application/json" };
    };
    const task = container.dataset.taskId!;
    record.addEventListener("click", async () => {
        if (!savedState) return;
        record.disabled = true;
        tracker.stop();
        const body = { actualFinalStateJson: JSON.stringify(savedState), significantActions: actions,
            navigationStates: navigation, mouseTrajectory: trajectory };
        const rawLength = trajectory.slice(1).reduce((sum, point, index) =>
            sum + Math.hypot(point.x - trajectory[index].x, point.y - trajectory[index].y), 0);
        const normalizedLength = trajectory.slice(1).reduce((sum, point, index) =>
            sum + Math.hypot(point.normalizedX - trajectory[index].normalizedX,
                point.normalizedY - trajectory[index].normalizedY), 0);
        summary.textContent = JSON.stringify({ finalStateValid: true, actions, actionCount: actions.length,
            navigation, mouseSampleCount: trajectory.length, coordinateSystem: "NormalizedViewport",
            normalizedMousePathLength: normalizedLength, rawMousePathLengthPx: rawLength,
            viewportWidth: trajectory[0]?.viewportWidth, viewportHeight: trajectory[0]?.viewportHeight,
            devicePixelRatio: trajectory[0]?.devicePixelRatio,
            durationMs: performance.now() - started, telemetry: "local browser capture only" }, null, 2);
        try {
            const response = await fetch(`${api}/api/admin/tasks/${task}/reference`, {
                method: "POST", headers: await csrf(), body: JSON.stringify(body)
            });
            if (!response.ok) throw new Error(`Запис не збережено: HTTP ${response.status}`);
            const view = await response.json() as { referenceExecutionId: string };
            referenceId = view.referenceExecutionId;
            confirm.disabled = false;
            status.textContent = "Еталон записано. Перегляньте дані та підтвердьте.";
        } catch (error) { status.textContent = String(error); record.disabled = false; }
    });
    confirm.addEventListener("click", async () => {
        if (!referenceId) return;
        confirm.disabled = true;
        const response = await fetch(`${api}/api/admin/tasks/${task}/reference/${referenceId}/confirm`, { method: "POST", headers: await csrf() });
        status.textContent = response.ok ? "Еталон підтверджено. Можна переходити до наступного кроку."
            : `Не вдалося підтвердити еталон: HTTP ${response.status}`;
        if (response.ok) next.hidden = false;
        else confirm.disabled = false;
    });
}
