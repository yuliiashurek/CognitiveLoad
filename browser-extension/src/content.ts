import {
    BrowserTracker,
    createClientTimestamp,
    createPrivacySafePageContext,
    type CapturedBrowserEvent,
    type CapturedDomFeatureSnapshot,
    type DomFeatureTrigger
} from "@cognitive-load/browser-tracking-core";
import { isElementVisiblyRendered, matchesUrlCompletion } from "./completion-rules";
import { captureSanitizedPageState, classifyAutomaticSeverity, detectCompletionSignature, matchesCompletionSignature,
    type ExternalTaskStepContext, type SanitizedPageState } from "./external-step-tracking";

let tracker: BrowserTracker | undefined;
let clockProbeTimeout: number | undefined;
let clockProbeInterval: number | undefined;
let completionObserver: MutationObserver | undefined;
let completionClickListener: ((event: Event) => void) | undefined;
let completionSent = false;
let referenceMode = false;
let currentReferenceStepRecorded = false;
let activeTaskExecutionId = "";
let completionRule: { type: string; configuration: Record<string, unknown> } | undefined;
let overlayHost: HTMLElement | undefined;
let overlayDocumentReadyListener: (() => void) | undefined;
let overlayIntegrityObserver: MutationObserver | undefined;
let overlayActivity: HTMLElement | undefined;
let gazePoint: HTMLElement | undefined;
let overlayGazeStatus: HTMLElement | undefined;
let semanticClickListener: ((event: Event) => void) | undefined;
let semanticChangeListener: ((event: Event) => void) | undefined;
let semanticSubmitListener: ((event: Event) => void) | undefined;
let significantActions: Array<{ selector: string; action: string; logicalStateId?: string }> = [];
let errorDefinitions: Array<{ selector: string; severity: string; description?: string }> = [];
let taskSteps: ExternalTaskStepContext[] = [];
let currentStepIndex = 0;
let currentPathIndex = 1;
let stepStartState: SanitizedPageState | undefined;
let stepMeaningfulActions: Array<Record<string, unknown>> = [];
let stepStartedAt = 0;
let awaitingAlternativePathStart = false;
let instructionMode: "FullTask" | "StepByStep" = "FullTask";
let semanticPublishTail: Promise<void> = Promise.resolve();
let initializeRunning = false;
let initializeRequestedAfterActivation = false;

chrome.runtime.onMessage.addListener(message => {
    if (message?.type === "STOP_CAPTURE") stopCapture();
    if (message?.type === "UPDATE_GAZE_POINT") updateGazePoint(message);
    if (message?.type === "ACTIVATE_CAPTURE" && !tracker) {
        if (initializeRunning) initializeRequestedAfterActivation = true;
        else void initialize();
    }
});

void initialize();

async function initialize(): Promise<void> {
    if (initializeRunning || tracker) return;
    initializeRunning = true;
    try {
        tracker = await BrowserTracker.create({
            onBrowserEvent: publishBrowserEvent,
            onDomFeatureSnapshot: publishDomFeatureSnapshot
        });

        const attachResponse = await attachToActiveExecution(tracker.documentInstanceId);
        if (attachResponse?.accepted !== true) {
            tracker = undefined;
            return;
        }

        activeTaskExecutionId = String(attachResponse.sessionTaskExecutionId ?? "");
        referenceMode = attachResponse.trackingMode === "verification" || attachResponse.trackingMode === "reference";
        completionRule = attachResponse.completionRule as typeof completionRule;
        significantActions = Array.isArray(attachResponse.significantActions) ? attachResponse.significantActions as typeof significantActions : [];
        errorDefinitions = Array.isArray(attachResponse.errorDefinitions) ? attachResponse.errorDefinitions as typeof errorDefinitions : [];
        taskSteps = Array.isArray(attachResponse.taskSteps) ? attachResponse.taskSteps as ExternalTaskStepContext[] : [];
        instructionMode = attachResponse.instructionMode === "StepByStep" ? "StepByStep" : "FullTask";
        const restoredProgress = attachResponse.taskStepProgress;
        if (isTaskStepProgress(restoredProgress, activeTaskExecutionId, taskSteps.length)) {
            currentStepIndex = restoredProgress.currentStepIndex;
            currentPathIndex = restoredProgress.currentPathIndex;
        }
        if (taskSteps.length > 0) {
            installStepOverlay(attachResponse);
        } else if (attachResponse.trackingMode !== "participant") {
            installResearchOverlay(attachResponse);
        }
        installCompletionRule();
        installSemanticRules();

        const initialSnapshotTrigger: DomFeatureTrigger = attachResponse.initialDomFeatureTrigger === "execution-start"
            ? "execution-start"
            : "document-ready";
        tracker.start(initialSnapshotTrigger);
        clockProbeTimeout = window.setTimeout(() => void probeClock(), 1500);
        clockProbeInterval = window.setInterval(() => void probeClock(), 30000);
    } finally {
        initializeRunning = false;
        if (initializeRequestedAfterActivation && !tracker) {
            initializeRequestedAfterActivation = false;
            void initialize();
        }
    }
}

async function attachToActiveExecution(documentInstanceId: string): Promise<Record<string, unknown> | null | undefined> {
    const retryDelays = [0, 100, 300];
    let response: Record<string, unknown> | null | undefined;
    for (const delay of retryDelays) {
        if (delay > 0) await new Promise(resolve => window.setTimeout(resolve, delay));
        response = await sendMessage({ type: "CONTENT_ATTACH", documentInstanceId });
        if (response?.accepted === true) return response;
    }
    return response;
}

function publishBrowserEvent(event: CapturedBrowserEvent): Promise<void> {
    const delivery = sendMessage({ type: "CAPTURE_EVENT", ...event });
    if (["click", "scroll", "page-navigation"].includes(event.eventType)) {
        appendOverlayActivity(event.eventType);
    }
    if (event.eventType === "page-navigation") checkUrlCompletion();
    return delivery.then(() => undefined);
}

function publishDomFeatureSnapshot(snapshot: CapturedDomFeatureSnapshot): void {
    void sendMessage({ type: "DOM_FEATURE_SNAPSHOT", snapshot });
}

async function probeClock(): Promise<void> {
    if (!tracker) return;
    try {
        const id = crypto.randomUUID();
        const documentInstanceId = tracker.documentInstanceId;
        const response = await sendMessage({
            type: "CLOCK_PROBE",
            id,
            documentInstanceId,
            clientSentAt: new Date().toISOString(),
            clientSentMonotonicUs: Math.round(performance.now() * 1000)
        });
        const clientReceivedAt = new Date().toISOString();
        const clientReceivedMonotonicUs = Math.round(performance.now() * 1000);
        if (response?.ok) {
            await sendMessage({
                type: "CLOCK_ACK",
                id,
                documentInstanceId,
                clientReceivedAt,
                clientReceivedMonotonicUs
            });
        }
    } catch {
        // A lost probe remains explicitly unacknowledged; no fabricated clock offset.
    }
}

function stopCapture(): void {
    tracker?.stop();
    tracker = undefined;
    if (clockProbeTimeout !== undefined) window.clearTimeout(clockProbeTimeout);
    if (clockProbeInterval !== undefined) window.clearInterval(clockProbeInterval);
    clockProbeTimeout = undefined;
    clockProbeInterval = undefined;
    completionObserver?.disconnect();
    completionObserver = undefined;
    if (completionClickListener) document.removeEventListener("click", completionClickListener, true);
    completionClickListener = undefined;
    if (semanticClickListener) document.removeEventListener("click", semanticClickListener, true);
    semanticClickListener = undefined;
    if (semanticChangeListener) document.removeEventListener("change", semanticChangeListener, true);
    if (semanticSubmitListener) document.removeEventListener("submit", semanticSubmitListener, true);
    semanticChangeListener = undefined;
    semanticSubmitListener = undefined;
    if (overlayDocumentReadyListener) document.removeEventListener("DOMContentLoaded", overlayDocumentReadyListener);
    overlayDocumentReadyListener = undefined;
    overlayIntegrityObserver?.disconnect();
    overlayIntegrityObserver = undefined;
    overlayHost?.remove();
    overlayHost = undefined;
    gazePoint = undefined;
    overlayGazeStatus = undefined;
}

function installSemanticRules(): void {
    semanticClickListener = event => {
        const path = event.composedPath();
        if (path.some(item => item instanceof Element && item.hasAttribute("data-cognitive-load-overlay"))) return;
        const target = path.find(item => item instanceof Element) as Element | undefined;
        if (!target || !tracker) return;
        const documentInstanceId = tracker.documentInstanceId;
        if (target.closest("[data-cognitive-load-overlay]")) return;
        publishAutomaticSemanticEvent(target, "control-click", documentInstanceId);
        void publishConfiguredSemanticEvents(target, documentInstanceId);
    };
    document.addEventListener("click", semanticClickListener, true);
    semanticChangeListener = event => {
        const target = event.target instanceof Element ? event.target : null;
        if (target && tracker) publishAutomaticSemanticEvent(target, "field-change", tracker.documentInstanceId);
    };
    semanticSubmitListener = event => {
        const target = event.target instanceof Element ? event.target : null;
        if (target && tracker) publishAutomaticSemanticEvent(target, "form-submit", tracker.documentInstanceId);
    };
    document.addEventListener("change", semanticChangeListener, true);
    document.addEventListener("submit", semanticSubmitListener, true);
}

function publishAutomaticSemanticEvent(target: Element, action: string, documentInstanceId: string): void {
    const actual = target.closest("button,a[href],input,select,textarea,[role]") ?? target;
    const payload = { action, tag: actual.tagName.toLowerCase().slice(0, 32),
        role: actual.getAttribute("role")?.slice(0, 64) ?? null,
        inputType: actual instanceof HTMLInputElement ? actual.type.slice(0, 32) : null };
    stepMeaningfulActions.push(payload);
    publishPrivacySafeBrowserEvent("meaningful-interaction", payload, documentInstanceId);
}

function publishPrivacySafeBrowserEvent(eventType: CapturedBrowserEvent["eventType"], payload: Record<string, unknown>,
    documentInstanceId = tracker?.documentInstanceId): void {
    if (!documentInstanceId) return;
    const clientTimestamp = createClientTimestamp();
    semanticPublishTail = semanticPublishTail.then(async () => {
        if (!tracker || tracker.documentInstanceId !== documentInstanceId) return;
        const page = await createPrivacySafePageContext(location.href);
        await publishBrowserEvent({ documentInstanceId, eventType, clientTimestamp, payload: { ...page, ...payload } });
    });
}

async function publishConfiguredSemanticEvents(target: Element, documentInstanceId: string): Promise<void> {
    const page = await createPrivacySafePageContext(location.href);
        for (const definition of significantActions) {
            if (!definition?.selector || !safeClosest(target, definition.selector)) continue;
            publishBrowserEvent({ documentInstanceId,
                eventType: "meaningful-interaction", clientTimestamp: createClientTimestamp(),
                payload: { ...page, action: String(definition.action || "configured-click").slice(0, 200) } });
            if (definition.logicalStateId) publishBrowserEvent({ documentInstanceId,
                eventType: "state-changed", clientTimestamp: createClientTimestamp(),
                payload: { ...page, logicalStateId: String(definition.logicalStateId).slice(0, 200) } });
        }
        for (const definition of errorDefinitions) {
            if (!definition?.selector || !safeClosest(target, definition.selector)) continue;
            publishBrowserEvent({ documentInstanceId,
                eventType: "error", clientTimestamp: createClientTimestamp(), payload: { ...page,
                    severity: ["Minor", "Major", "Critical"].includes(definition.severity) ? definition.severity : "Minor",
                    description: String(definition.description || "configured-error").slice(0, 500)
                } });
        }
}

function installCompletionRule(): void {
    if (!completionRule) return;
    if (completionRule.type === "Url") checkUrlCompletion();
    if (completionRule.type === "ElementClick") {
        completionClickListener = event => {
            const selector = stringConfiguration("selector");
            const target = event.target instanceof Element ? event.target : null;
            if (selector && target && safeClosest(target, selector)) signalCompletion("ElementClick");
        };
        document.addEventListener("click", completionClickListener, true);
    }
    if (completionRule.type === "ElementVisible") {
        const check = (): void => {
            const selector = stringConfiguration("selector");
            const element = selector ? safeQuery(selector) : null;
            if (element && isElementVisible(element)) signalCompletion("ElementVisible");
        };
        completionObserver = new MutationObserver(check);
        completionObserver.observe(document.documentElement, { childList: true, subtree: true, attributes: true,
            attributeFilter: ["class", "style", "hidden", "aria-hidden"] });
        check();
    }
}

function checkUrlCompletion(): void {
    if (completionRule?.type !== "Url") return;
    if (matchesUrlCompletion(completionRule.configuration, location.origin, location.pathname))
        signalCompletion("Url");
}

function signalCompletion(rule: string): void {
    // Reference recording must remain open for alternative paths until the
    // researcher explicitly finishes it, even if a normal completion rule fires.
    if (referenceMode) return;
    if (completionSent || !activeTaskExecutionId) return;
    completionSent = true;
    void sendMessage({ type: "COMPLETION_SIGNAL", rule, sessionTaskExecutionId: activeTaskExecutionId,
        url: `${location.origin}${location.pathname}`,
        completedStepIds: taskSteps.length > 0 ? taskSteps.slice(0, currentStepIndex).map(step => step.id) : [] });
    appendOverlayActivity(`completed:${rule}`);
}

async function finishReference(button: HTMLButtonElement, status: HTMLElement): Promise<void> {
    if (completionSent || !activeTaskExecutionId) return;
    const completedCount = Math.min(taskSteps.length,
        currentStepIndex + (currentReferenceStepRecorded ? 1 : 0));
    if (taskSteps.length > 0 && completedCount < taskSteps.length) {
        status.textContent = "Спочатку зафіксуйте всі пункти еталона.";
        return;
    }
    button.disabled = true;
    button.textContent = "Зберігаємо еталон…";
    await semanticPublishTail;
    const response = await sendMessage({ type: "COMPLETION_SIGNAL", rule: "ReferenceFinished",
        sessionTaskExecutionId: activeTaskExecutionId,
        url: `${location.origin}${location.pathname}`,
        completedStepIds: taskSteps.slice(0, completedCount).map(step => step.id) });
    if (response?.ok !== true || response.accepted === false) {
        button.disabled = false;
        button.textContent = "Завершити еталон";
        status.textContent = response?.error
            ? `Не вдалося завершити еталон: ${String(response.error)}`
            : "Не вдалося передати завершення. Перевірте, чи відкрито сторінку керування та чи не перезавантажувалося розширення.";
        return;
    }
    completionSent = true;
    // Background retains the completion signal and queued data. ParticipantWeb
    // requests stop/flush/seal and completes the reference through the API.
    overlayIntegrityObserver?.disconnect();
    overlayDocumentReadyListener && document.removeEventListener("DOMContentLoaded", overlayDocumentReadyListener);
    overlayHost?.remove();
    overlayHost = undefined;
}

function stringConfiguration(name: string): string {
    const value = completionRule?.configuration?.[name];
    return typeof value === "string" ? value : "";
}

function safeClosest(element: Element, selector: string): Element | null {
    try { return element.closest(selector); } catch { return null; }
}

function safeQuery(selector: string): Element | null {
    try { return document.querySelector(selector); } catch { return null; }
}

function isElementVisible(element: Element): boolean {
    return isElementVisiblyRendered(element);
}

function installStepOverlay(context: Record<string, unknown>): void {
    const researcher = context.trackingMode !== "participant";
    overlayHost = document.createElement("div");
    overlayHost.dataset.cognitiveLoadOverlay = "true";
    Object.assign(overlayHost.style, { all: "initial", position: "fixed", zIndex: "2147483647",
        right: "12px", top: "12px", pointerEvents: "none" });
    const shadow = overlayHost.attachShadow({ mode: "closed" });
    const style = document.createElement("style");
    style.textContent = `:host{all:initial}section{pointer-events:auto;width:300px;max-height:70vh;overflow:auto;padding:12px;border-radius:10px;background:#201b18ed;color:#fff;font:13px/1.4 system-ui;box-shadow:0 8px 28px #0007}strong{display:block;color:#f4c95d;margin-right:24px}.meta{color:#cfc6bd;font-size:11px;margin:5px 0}.instruction{margin:10px 0;padding:9px;background:#ffffff12;border-radius:7px}.all{padding-left:20px}.all li{margin:4px 0}.all li.active{color:#f4c95d;font-weight:700}button{font:inherit;padding:7px 9px;color:#fff;border:1px solid #ffffff55;border-radius:6px;background:#a4512c;cursor:pointer}.collapse{float:right;padding:1px 7px;background:transparent}.actions{display:flex;gap:6px;flex-wrap:wrap}.secondary{background:#ffffff18}.status{margin-top:8px;font-size:12px}.debug{margin-top:8px;padding-top:7px;border-top:1px solid #ffffff33;color:#ddd}`;
    const panel = document.createElement("section");
    const collapse = document.createElement("button");
    collapse.className = "collapse"; collapse.textContent = "−";
    const title = document.createElement("strong");
    title.textContent = researcher ? "CognitiveLoad — запис еталона" : "CognitiveLoad — завдання";
    const meta = document.createElement("div"); meta.className = "meta";
    const instruction = document.createElement("div"); instruction.className = "instruction";
    const list = document.createElement("ol"); list.className = "all";
    const actions = document.createElement("div"); actions.className = "actions";
    const complete = document.createElement("button");
    complete.dataset.referenceCheckpoint = "true";
    complete.textContent = researcher ? "✓ Пункт виконано" : "Перевірити результат";
    const cancel = document.createElement("button"); cancel.className = "secondary"; cancel.textContent = "Скасувати запис";
    const alternative = document.createElement("button"); alternative.className = "secondary"; alternative.textContent = "+ Альтернативний шлях"; alternative.hidden = true;
    const next = document.createElement("button"); next.className = "secondary"; next.textContent = "Наступний пункт"; next.hidden = true;
    next.dataset.nextReferenceStep = "true";
    const status = document.createElement("div"); status.className = "status";
    const finish = document.createElement("button");
    finish.textContent = "Завершити еталон";
    finish.dataset.finishReference = "true";
    finish.disabled = currentStepIndex < taskSteps.length;
    const debug = document.createElement("div"); debug.className = "debug";
    let verificationAttempt = 0;
    overlayActivity = document.createElement("ol");
    if (researcher) {
        debug.textContent = `Recording: ● Active · Gaze: `;
        overlayGazeStatus = document.createElement("span"); overlayGazeStatus.textContent = "Unavailable";
        debug.append(overlayGazeStatus, overlayActivity);
    }
    actions.append(complete);
    if (researcher) actions.append(cancel, alternative, next, finish);
    panel.append(collapse, title, meta, instruction, list, actions, status);
    if (researcher) panel.append(debug);
    shadow.append(style, panel);
    mountOverlayForDocumentLifecycle();

    const render = (): void => {
        const step = taskSteps[currentStepIndex];
        meta.textContent = researcher
            ? `Пункт ${currentStepIndex + 1} із ${taskSteps.length} · Path ${currentPathIndex}`
            : `Пункт ${currentStepIndex + 1} із ${taskSteps.length}`;
        instruction.textContent = step?.instruction ?? "Усі пункти зафіксовано. Натисніть «Завершити еталон».";
        list.hidden = instructionMode !== "FullTask";
        list.replaceChildren(...taskSteps.map((item, index) => {
            const li = document.createElement("li"); li.textContent = item.instruction;
            if (index === currentStepIndex) li.className = "active";
            return li;
        }));
        complete.disabled = !step;
        currentReferenceStepRecorded = false;
        finish.disabled = currentStepIndex < taskSteps.length;
        alternative.hidden = true; next.hidden = true;
        status.textContent = researcher
            ? step ? "Виконайте пункт на сайті та зафіксуйте правильний стан." : "Запис готовий до збереження."
            : "Після виконання натисніть перевірку.";
        stepStartState = captureSanitizedPageState();
        stepMeaningfulActions = [];
        stepStartedAt = performance.now();
        verificationAttempt = 0;
        awaitingAlternativePathStart = false;
        alternative.textContent = "+ Альтернативний шлях";
    };
    render();

    collapse.addEventListener("click", () => {
        const collapsed = panel.classList.toggle("collapsed");
        for (const child of Array.from(panel.children)) if (child !== collapse && child !== title)
            (child as HTMLElement).hidden = collapsed;
        collapse.textContent = collapsed ? "+" : "−";
    });
    cancel.addEventListener("click", () => {
        publishPrivacySafeBrowserEvent("state-changed", { kind: "reference-recording-cancelled",
            stepId: taskSteps[currentStepIndex]?.id, pathIndex: currentPathIndex });
        status.textContent = "Запис цього шляху скасовано.";
    });
    complete.addEventListener("click", () => {
        const step = taskSteps[currentStepIndex];
        if (!step || !tracker) return;
        const after = captureSanitizedPageState();
        if (researcher) {
            const detected = detectCompletionSignature(stepStartState!, after);
            publishPrivacySafeBrowserEvent("state-changed", { kind: "reference-step-checkpoint", logicalStateId: `step:${step.id}`, stepId: step.id,
                    pathIndex: currentPathIndex, before: stepStartState, after, semanticActions: stepMeaningfulActions,
                    durationMs: Math.max(0, performance.now() - stepStartedAt), detectedSignature: detected });
            status.textContent = `Еталонний шлях #${currentPathIndex} записано. Completion condition detected (${detected.summary}).`;
            complete.disabled = true; alternative.hidden = false; next.hidden = false;
            currentReferenceStepRecorded = true;
            finish.disabled = currentStepIndex + 1 < taskSteps.length;
        } else if (matchesCompletionSignature(after, step.completionSignatureJson)) {
            publishPrivacySafeBrowserEvent("state-changed", { kind: "participant-step-completed", logicalStateId: `step:${step.id}`, stepId: step.id,
                    semanticActions: stepMeaningfulActions });
            status.textContent = "✓ Пункт виконано.";
            void advanceStep(render);
        } else {
            verificationAttempt += 1;
            publishPrivacySafeBrowserEvent("error", { kind: "failed-completion-attempt", stepId: step.id,
                    severity: "Major", weight: classifyAutomaticSeverity("failed-completion") });
            status.textContent = `Спроба ${verificationAttempt}: результат ще не підтверджено. Перевірте пункт і спробуйте ще раз.`;
        }
    });
    alternative.addEventListener("click", () => {
        if (!awaitingAlternativePathStart) {
            awaitingAlternativePathStart = true;
            alternative.textContent = "Почати альтернативний шлях";
            status.textContent = "Поверніть сайт до початкового стану цього пункту, потім натисніть «Почати альтернативний шлях».";
            next.hidden = true;
            return;
        }
        currentPathIndex += 1;
        currentReferenceStepRecorded = false;
        finish.disabled = true;
        void persistTaskStepProgress();
        complete.disabled = false;
        stepStartState = captureSanitizedPageState();
        stepMeaningfulActions = [];
        stepStartedAt = performance.now();
        awaitingAlternativePathStart = false;
        alternative.textContent = "+ Альтернативний шлях";
        alternative.hidden = true;
        next.hidden = true;
        status.textContent = "Альтернативний шлях записується. Виконайте пункт і зафіксуйте правильний стан.";
        meta.textContent = `Пункт ${currentStepIndex + 1} із ${taskSteps.length} · Path ${currentPathIndex}`;
    });
    next.addEventListener("click", () => {
        currentPathIndex = 1;
        next.disabled = true;
        void advanceStep(render).finally(() => { next.disabled = false; });
    });
    finish.addEventListener("click", () => { void finishReference(finish, status); });

    if (researcher) {
        gazePoint = document.createElement("div");
        Object.assign(gazePoint.style, { display: "none", position: "fixed", width: "12px", height: "12px",
            margin: "-6px", borderRadius: "50%", background: "#ff4f64", boxShadow: "0 0 0 3px #fff8", pointerEvents: "none" });
        shadow.append(gazePoint);
    }
}

async function advanceStep(render: () => void): Promise<void> {
    currentStepIndex += 1;
    await persistTaskStepProgress();
    if (currentStepIndex >= taskSteps.length) {
        render();
        signalCompletion("TaskSteps");
        if (overlayActivity) appendOverlayActivity("all-steps-completed");
        return;
    }
    render();
}

async function persistTaskStepProgress(): Promise<void> {
    if (!activeTaskExecutionId || taskSteps.length === 0) return;
    await sendMessage({
        type: "UPDATE_TASK_STEP_PROGRESS",
        sessionTaskExecutionId: activeTaskExecutionId,
        currentStepIndex,
        currentPathIndex
    });
}

function isTaskStepProgress(
    value: unknown,
    sessionTaskExecutionId: string,
    stepCount: number): value is { sessionTaskExecutionId: string; currentStepIndex: number; currentPathIndex: number } {
    if (!value || typeof value !== "object") return false;
    const progress = value as Record<string, unknown>;
    return progress.sessionTaskExecutionId === sessionTaskExecutionId
        && Number.isInteger(progress.currentStepIndex)
        && Number(progress.currentStepIndex) >= 0
        && Number(progress.currentStepIndex) <= stepCount
        && Number.isInteger(progress.currentPathIndex)
        && Number(progress.currentPathIndex) >= 1;
}

function installResearchOverlay(context: Record<string, unknown>): void {
    overlayHost = document.createElement("div");
    overlayHost.dataset.cognitiveLoadOverlay = "true";
    Object.assign(overlayHost.style, { all: "initial", position: "fixed", zIndex: "2147483647",
        right: "12px", top: "12px", pointerEvents: "none" });
    const shadow = overlayHost.attachShadow({ mode: "closed" });
    const panel = document.createElement("section");
    const manualCompletionButton = `<button type="button" class="finish" data-complete-task data-finish-reference>Завершити еталон</button><div data-finish-status></div>`;
    panel.innerHTML = `<button type="button" class="collapse" data-collapse>−</button><strong>CognitiveLoad Research Mode</strong>
        <dl><dt>Tracking</dt><dd>Active</dd><dt>Gaze</dt><dd data-gaze-status>Unavailable</dd>
        <dt>Task</dt><dd>${escapeHtml(String(context.experimentTaskId ?? "—"))}</dd>
        <dt>URL</dt><dd>${escapeHtml(location.pathname)}</dd></dl><ol></ol>${manualCompletionButton}`;
    const style = document.createElement("style");
    style.textContent = `:host{all:initial}section{pointer-events:auto;width:260px;padding:12px;border-radius:10px;background:#201b18e6;color:#fff;font:12px/1.35 system-ui;box-shadow:0 8px 28px #0006}strong{display:block;margin-bottom:8px;color:#f4c95d}button{font:inherit;color:#fff;border:1px solid #ffffff55;border-radius:6px;cursor:pointer}.collapse{float:right;background:transparent}.finish{display:block;width:100%;margin-top:10px;padding:8px 10px;background:#a4512ccc;border-color:#e9b190aa;font-weight:650}.finish:hover{background:#ba6038ee}.finish:disabled{cursor:default;opacity:.6}dl{display:grid;grid-template-columns:65px 1fr;gap:3px;margin:0}dt{color:#cfc6bd}dd{margin:0;overflow:hidden;text-overflow:ellipsis}ol{max-height:90px;overflow:hidden;padding-left:20px;margin:8px 0 0}`;
    overlayActivity = panel.querySelector("ol") as HTMLElement;
    overlayGazeStatus = panel.querySelector("[data-gaze-status]") as HTMLElement;
    const button = panel.querySelector("[data-collapse]") as HTMLButtonElement;
    button.addEventListener("click", () => {
        const collapsed = panel.classList.toggle("collapsed");
        for (const child of Array.from(panel.children)) if (child !== button && child.tagName !== "STRONG")
            (child as HTMLElement).hidden = collapsed;
        button.textContent = collapsed ? "+" : "−";
    });
    const finishButton = panel.querySelector("[data-complete-task]") as HTMLButtonElement | null;
    finishButton?.addEventListener("click", () => {
        const status = panel.querySelector("[data-finish-status]") as HTMLElement;
        void finishReference(finishButton, status);
    });
    gazePoint = document.createElement("div");
    Object.assign(gazePoint.style, { display: "none", position: "fixed", width: "12px", height: "12px",
        margin: "-6px", borderRadius: "50%", background: "#ff4f64", boxShadow: "0 0 0 3px #fff8",
        pointerEvents: "none" });
    shadow.append(style, panel, gazePoint);
    mountOverlayForDocumentLifecycle();
}

function mountOverlayForDocumentLifecycle(): void {
    const mount = (): void => {
        if (!overlayHost) return;
        const parent = document.body ?? document.documentElement;
        if (parent && overlayHost.parentElement !== parent) {
            parent.append(overlayHost);
        }
    };

    const observeStableParent = (): void => {
        mount();
        const parent = document.body ?? document.documentElement;
        if (!parent) return;
        overlayIntegrityObserver?.disconnect();
        overlayIntegrityObserver = new MutationObserver(mount);
        overlayIntegrityObserver.observe(parent, { childList: true });
    };

    observeStableParent();
    if (document.readyState === "loading") {
        overlayDocumentReadyListener = () => {
            overlayDocumentReadyListener = undefined;
            observeStableParent();
        };
        document.addEventListener("DOMContentLoaded", overlayDocumentReadyListener, { once: true });
    }
}

function appendOverlayActivity(kind: string): void {
    if (!overlayActivity) return;
    const item = document.createElement("li");
    item.textContent = `${new Date().toLocaleTimeString()} ${kind}`;
    overlayActivity.prepend(item);
    while (overlayActivity.children.length > 5) overlayActivity.lastElementChild?.remove();
}

function updateGazePoint(message: Record<string, unknown>): void {
    if (!gazePoint) return;
    const x = Number(message.x), y = Number(message.y);
    const visible = message.visible === true && Number.isFinite(x) && Number.isFinite(y);
    if (overlayGazeStatus) overlayGazeStatus.textContent = visible ? "Active" : "Unavailable";
    gazePoint.style.display = visible ? "block" : "none";
    if (visible) {
        gazePoint.style.left = `${Math.max(0, Math.min(1, x)) * innerWidth}px`;
        gazePoint.style.top = `${Math.max(0, Math.min(1, y)) * innerHeight}px`;
    }
}

function escapeHtml(value: string): string {
    return value.replace(/[&<>"']/g, character => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[character]!);
}

async function sendMessage(message: unknown): Promise<Record<string, unknown> | null> {
    try {
        return await chrome.runtime.sendMessage(message) as Record<string, unknown>;
    } catch {
        return null;
    }
}
