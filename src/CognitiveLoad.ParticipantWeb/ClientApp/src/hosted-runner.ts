import { FetchHostedTransport } from "./hosted-api";
import { HostedTelemetryAdapter } from "./hosted-adapter";
import { HostedIndexedDbOutbox } from "./hosted-indexeddb";
import { acquireHostedRunnerLease, type HostedRunnerLease } from "./hosted-lock";
import { SESSION_CREDENTIAL_KEY, type SessionCredential, type SessionInterface } from "./hosted-model";
import { BrowserGazeRuntime } from "@cognitive-load/browser-gaze-core";
import { CalibrationController, CalibrationQualityError } from "./gaze-calibration";
import { HostedGazeAdapter, type BrowserCalibration } from "./gaze-adapter";
import { gazePolicyDecision, type GazePolicy } from "./gaze-policy";
import { HostedDiagnostics } from "./hosted-diagnostics";
import { confirmWithDialog, humanizeHostedError, setButtonLoading } from "./participant-ui";
import { initializeMetricVerificationInterface } from "./metric-verification";
import { initializeSurveyBuilder } from "./survey-builder";
import { splitSemanticEvent } from "./semantic-event";
import { loadSessionCalibration, saveSessionCalibration } from "./session-calibration";

const host = document.querySelector<HTMLElement>("#hosted-runner");
if (host) {
    const metricRoot = document.querySelector<HTMLElement>("#interface-root.metric-interface");
    if (metricRoot) initializeMetricVerificationInterface(metricRoot);
    const surveyRoot = document.querySelector<HTMLElement>("#interface-root.survey-builder");
    if (surveyRoot) initializeSurveyBuilder(surveyRoot);
    void run(host);
}

async function run(container: HTMLElement): Promise<void> {
    const apiBaseUrl = requiredData(container, "apiBaseUrl").replace(/\/$/, "");
    const executionId = requiredData(container, "executionId");
    const interactionRoot = requiredElement("#interface-root");
    const finishButton = requiredElement<HTMLButtonElement>("#finish-hosted-run");
    const replayButton = requiredElement<HTMLButtonElement>("#replay-hosted-batch");
    const message = requiredElement("#hosted-message");
    const status = requiredElement("#hosted-status");
    const features = requiredElement("#hosted-features");
    const diagnostics = new HostedDiagnostics(
        requiredElement("#hosted-diagnostics"),
        requiredElement("#gaze-debug-dot"),
        requiredElement("#gaze-debug-overlay"));
    let lease: HostedRunnerLease | null = null;

    try {
        const credential = await restoreCredential();
        diagnostics.session(credential.sessionId, executionId);
        diagnostics.lifecycle("authorizing");
        sessionStorage.setItem(SESSION_CREDENTIAL_KEY, JSON.stringify(credential));
        lease = await acquireHostedRunnerLease(executionId);
        if (!lease)
            throw new Error("This Hosted interface is already active in another tab or window.");

        const transport = new FetchHostedTransport(apiBaseUrl);
        const plan = await transport.getPlan(credential);
        const execution = plan.interfaces.find(item => item.executionId === executionId);
        if (!execution) throw new Error("This interface execution does not belong to the active Session.");
        if (execution.deliveryMode !== "Hosted" || !execution.hostedTemplateKey)
            throw new Error("This execution is not a Hosted interface.");

        const gazeSetup = await setupGaze(container, plan.gazeTrackingPolicy, diagnostics, credential.sessionId);
        await waitForMeasuredTaskStart();
        const activeTask = execution.tasks.find(task => task.status === 2)
            ?? execution.tasks.find(task => task.status === 1);
        if (!activeTask) throw new Error("No task is available for this interface execution.");

        const adapter = new HostedTelemetryAdapter(
            credential,
            execution,
            interactionRoot,
            interactionRoot,
            new HostedIndexedDbOutbox(executionId, activeTask.executionId),
            transport,
            {
                onStatus: value => {
                    diagnostics.browserStatus(value);
                    status.textContent = ({preparing:"Підготовка…",capturing:"Запис активний",stopping:"Зберігаємо…",sealed:"Збережено",error:"Помилка збереження"})[value.state];
                    status.classList.toggle("success",value.state==="capturing"||value.state==="sealed");
                },
                onDomFeatureSnapshot: (snapshot, sequence) => {
                    features.textContent = `Snapshot ${sequence}: ${snapshot.features.totalDomNodes} root nodes, ${snapshot.features.visibleDomNodes} visible, ${snapshot.features.interactiveElementsCount} interactive; ${snapshot.extractionDurationMs.toFixed(2)} ms.`;
                    diagnostics.snapshot(snapshot,sequence);
                },
                onBrowserEvent:(event,sequence)=>diagnostics.browserEvent(event,sequence),
                onBatch:(kind,accepted,duplicates)=>diagnostics.batch(kind,accepted,duplicates)
            });
        const gazeAdapter = gazeSetup
            ? new HostedGazeAdapter(credential, execution, transport, gazeSetup.runtime, gazeSetup.calibration,{
                onStatus:(state,streamId)=>diagnostics.gazeStream(state,streamId),
                onSample:(sample,calibrated,sequence)=>diagnostics.gazeSample(sample,calibrated,sequence,gazeSetup.runtime.stats),
                onBatch:(accepted,duplicates)=>diagnostics.batch("gaze",accepted,duplicates)
            }, interactionRoot)
            : null;
        if (gazeAdapter) await gazeAdapter.prepare();
        // This activates the parent interface execution before its task starts.
        await adapter.start();
        if (activeTask.status === 1) {
            await transport.transitionTask(credential, execution.executionId, activeTask.executionId, "start");
            activeTask.status = 2;
        }
        gazeAdapter?.start();
        await adapter.captureSemantic("task-started", { logicalStateId: interactionRoot.getAttribute("data-logical-state-id") ?? undefined });
        container.hidden = false;
        const requiresSuccess = interactionRoot.getAttribute("data-requires-success") === "true";
        let taskSucceeded = !requiresSuccess;
        let savedFinalState: unknown;
        finishButton.disabled = requiresSuccess;
        replayButton.disabled = false;
        message.textContent = "Hosted capture is active. Complete the task, then finish this interface.";
        message.textContent = "Виконайте завдання в тестовому інтерфейсі. Після цього натисніть «Завершити завдання».";
        diagnostics.lifecycle("capturing"); diagnostics.log("Browser tracker started");

        const semanticHandler = (raw: Event) => {
            const detail = (raw as CustomEvent<Record<string, unknown>>).detail;
            if (!detail || typeof detail.eventType !== "string") return;
            const { eventType, finalState, telemetryPayload } = splitSemanticEvent(detail);
            if (eventType === "task-completed") {
                taskSucceeded = detail.taskSuccess !== false;
                savedFinalState = finalState;
                finishButton.disabled = false;
                message.textContent = taskSucceeded ? "Завдання виконано правильно. Натисніть «Завершити завдання»."
                    : "Результат збережено, але він не відповідає умовам. Можна виправити анкету або завершити завдання.";
            }
            void adapter.captureSemantic(eventType as import("@cognitive-load/browser-tracking-core").BrowserEventType, telemetryPayload);
        };
        const focusLost = () => void adapter.captureSemantic("focus-lost", { focusState: "out-of-app" });
        const focusRestored = () => void adapter.captureSemantic("focus-restored", { focusState: "in-app" });
        const visibilityChanged = () => void adapter.captureSemantic("visibility-changed", { visibilityState: document.visibilityState });
        window.addEventListener("cognitive-load:metric-event", semanticHandler);
        window.addEventListener("blur", focusLost);
        window.addEventListener("focus", focusRestored);
        document.addEventListener("visibilitychange", visibilityChanged);
        const initialState = interactionRoot.getAttribute("data-logical-state-id");
        if (initialState) await adapter.captureSemantic("state-changed", { logicalStateId: initialState });

        const removeMetricListeners = () => {
            window.removeEventListener("cognitive-load:metric-event", semanticHandler);
            window.removeEventListener("blur", focusLost);
            window.removeEventListener("focus", focusRestored);
            document.removeEventListener("visibilitychange", visibilityChanged);
        };

        replayButton.addEventListener("click", async () => {
            replayButton.disabled = true;
            try {
                const eventDuplicates = await adapter.replayLastBatch();
                const snapshotDuplicates = await adapter.replayLastSnapshotBatch();
                message.textContent = `Retry verified: ${eventDuplicates} duplicate event(s) and ${snapshotDuplicates} duplicate snapshot(s), without duplicate PostgreSQL rows.`;
            } catch (error) {
                diagnostics.log(`Replay error: ${error instanceof Error ? error.message : error}`);
                showError(message, error);
            } finally {
                replayButton.disabled = false;
            }
        });
        finishButton.addEventListener("click", async () => {
            if (!await confirmFinish()) return;
            setButtonLoading(finishButton,true,"Завершити завдання","Зберігаємо…");
            replayButton.disabled = true;
            message.textContent = "Зберігаємо результати… Не закривайте сторінку.";
            diagnostics.lifecycle("stopping");
            try {
                if (requiresSuccess && !taskSucceeded && !savedFinalState) {
                    message.textContent = "Спочатку правильно виконайте контрольне завдання.";
                    setButtonLoading(finishButton,false,"Завершити завдання","Зберігаємо…");
                    return;
                }
                removeMetricListeners();
                await adapter.stopFlushSeal();
                if (gazeAdapter) await gazeAdapter.stopFlushSeal();
                await finishTasks(transport, credential, execution, taskSucceeded || savedFinalState !== undefined, savedFinalState);
                if (plan.requiresPostTaskAssessment && (taskSucceeded || savedFinalState !== undefined)) {
                    lease?.release();
                    lease = null;
                    message.textContent = "Результати збережено. Відкриваємо коротку анкету після завдання…";
                    location.assign(`/assessment/${activeTask.executionId}`);
                    return;
                }
                const completedPlan = await adapter.completeExecution();
                if (completedPlan.interfaces.every(item => item.status >= 3)) await transport.completeSession(credential);
                lease?.release();
                lease = null;
                message.textContent = "Результати збережено. Відкриваємо сторінку завершення…";
                diagnostics.lifecycle("completed");
                globalThis.setTimeout(() => location.assign("/join"), 500);
            } catch (error) {
                diagnostics.log(`Finish error: ${error instanceof Error ? error.message : error}`);
                showError(message, error);
                setButtonLoading(finishButton,false,"Спробувати ще раз","Зберігаємо…");
            }
        });
    } catch (error) {
        lease?.release();
        diagnostics.log(`Runner error: ${error instanceof Error ? error.message : error}`);
        showError(message, error);
    }
}

async function waitForMeasuredTaskStart():Promise<void>{
    const intro=requiredElement<HTMLElement>("#task-intro");
    const start=requiredElement<HTMLButtonElement>("#start-measured-task");
    intro.hidden=false;
    await new Promise<void>(resolve=>start.addEventListener("click",()=>resolve(),{once:true}));
    intro.hidden=true;
}

async function setupGaze(container:HTMLElement,policy:GazePolicy,diagnostics:HostedDiagnostics,sessionId:string):
    Promise<{runtime:BrowserGazeRuntime;calibration:BrowserCalibration}|null>{
    const decision=gazePolicyDecision(policy); if(!decision.requestCamera)return null;
    const setup=requiredElement<HTMLElement>("#gaze-setup"),preview=requiredElement<HTMLVideoElement>("#gaze-preview");
    const allow=requiredElement<HTMLButtonElement>("#allow-camera"),start=requiredElement<HTMLButtonElement>("#start-calibration");
    const skip=requiredElement<HTMLButtonElement>("#continue-without-gaze"),message=requiredElement("#gaze-message");
    setup.hidden=false; if(decision.allowContinueWithoutGaze)skip.hidden=false;
    return new Promise(resolve=>{
        let runtime:BrowserGazeRuntime|undefined;
        let calibrationResult=loadSessionCalibration(sessionId)??undefined;
        let previewTimer:ReturnType<typeof globalThis.setInterval>|undefined;
        const finishWithout=()=>{if(previewTimer!==undefined)globalThis.clearInterval(previewTimer);runtime?.stop();diagnostics.camera("skipped");setup.hidden=true;container.hidden=false;resolve(null);};
        skip.addEventListener("click",finishWithout,{once:true});
        // Request browser permission immediately on entering camera preparation.
        queueMicrotask(()=>allow.click());
        allow.addEventListener("click",async()=>{
            allow.disabled=true; allow.textContent="Підключення камери…"; message.textContent="Завантажуємо моделі та підключаємо камеру…"; diagnostics.camera("connecting");
            try{
                runtime=new BrowserGazeRuntime(preview,{faceModelUrl:requiredData(container,"faceModelUrl"),gazeModelUrl:requiredData(container,"gazeModelUrl"),wasmPaths:"/js/ort/",samplesPerSecond:8});
                await runtime.initialize(); start.disabled=false; allow.hidden=true;
                if(calibrationResult){
                    start.textContent="Продовжити з наявним калібруванням";
                    message.textContent="Камера готова. Калібрування цієї сесії вже виконано — повторювати 9 точок не потрібно.";
                    diagnostics.calibration("reused for current session");
                }else message.textContent="Камера готова. Переконайтеся, що обличчя видно, і починайте калібрування.";
                diagnostics.camera("connected");
                const faceIndicator=requiredElement("#face-indicator"),cameraState=requiredElement("#camera-state");
                const checkFace=async()=>{try{const sample=await runtime!.sampleOnce();const detected=sample.valid;faceIndicator.textContent=detected?"Обличчя видно":"Розташуйте обличчя перед камерою";faceIndicator.classList.toggle("detected",detected);cameraState.textContent=detected?"✓ Обличчя видно — можна продовжувати":"○ Обличчя поки не визначено";cameraState.classList.toggle("ready",detected);diagnostics.camera(detected?"face-detected":"face-not-detected");}catch{/* next probe retries */}};
                await checkFace(); previewTimer=globalThis.setInterval(()=>void checkFace(),1000);
            }catch(error){
                console.error("Browser gaze initialization failed.",error);
                const code=error instanceof DOMException?error.name:"runtime-initialization";
                message.textContent=code==="NotAllowedError"||code==="SecurityError"
                    ? "Браузер не надав доступ до камери. Перевірте дозвіл для цього сайту."
                    : code==="NotReadableError"
                        ? "Камера зараз зайнята іншою програмою. Закрийте програму, яка використовує камеру, і спробуйте ще раз."
                        : `Камера дозволена, але модуль визначення погляду не запустився (код: ${code}).`;
                runtime?.stop(); runtime=undefined; allow.disabled=false; allow.textContent="Спробувати ще раз"; diagnostics.camera(`error:${code}`); if(policy==="Optional")skip.hidden=false;
            }
        });
        start.addEventListener("click",async()=>{
            if(calibrationResult){setup.hidden=true;container.hidden=false;resolve({runtime:runtime!,calibration:calibrationResult});return;}
            if(!runtime)return; if(previewTimer!==undefined)globalThis.clearInterval(previewTimer); start.disabled=true; message.textContent="Починаємо калібрування…"; diagnostics.calibration("starting");
            try{
                const controller=new CalibrationController(runtime,requiredElement("#calibration-overlay"),requiredElement("#calibration-dot"),requiredElement("#calibration-prompt"),(value)=>diagnostics.calibration(value));
                calibrationResult=await controller.run();
                saveSessionCalibration(sessionId,calibrationResult);
                diagnostics.calibration(`completed; p95=${Number(calibrationResult.quality.p95NormalizedError).toFixed(3)}`); message.textContent="Калібрування завершено. Воно буде використане для наступних завдань цієї сесії."; start.textContent="Почати експеримент"; start.disabled=false;
            }catch(error){
                console.error("Browser gaze calibration failed.",error);
                const detail=error instanceof CalibrationQualityError?error.detail:String(error);
                diagnostics.calibration(`failed: ${detail}`);
                message.textContent="Не вдалося достатньо точно визначити напрямок погляду. Спробуйте ще раз і дивіться точно на точки.";
                start.disabled=false; if(policy==="Optional")skip.hidden=false;
            }
        });
    });
}

function confirmFinish():Promise<boolean>{
    return confirmWithDialog(requiredElement<HTMLDialogElement>("#finish-dialog"));
}

async function restoreCredential(): Promise<SessionCredential> {
    const response = await fetch("/api/hosted/session-credential", {
        method: "GET",
        credentials: "same-origin",
        cache: "no-store",
        redirect: "error",
        signal: AbortSignal.timeout(10000)
    });
    if (!response.ok)
        throw new Error("The participant Session credential is missing or expired. Return to the participant page.");
    const value = await response.json() as {
        sessionId: string;
        sessionAccessToken: string;
        expiresAt: string;
    };
    return { sessionId: value.sessionId, token: value.sessionAccessToken, expiresAt: value.expiresAt };
}

async function finishTasks(
    transport: FetchHostedTransport,
    credential: SessionCredential,
    execution: SessionInterface,
    succeeded = true, finalState?: unknown): Promise<void> {
    for (const task of execution.tasks) {
        if (task.status === 1) {
            await transport.transitionTask(credential, execution.executionId, task.executionId, "start");
            task.status = 2;
        }
        if (task.status === 2) {
            await transport.transitionTask(credential, execution.executionId, task.executionId, succeeded ? "complete" : "fail", finalState);
            task.status = succeeded ? 3 : 4;
        }
    }
}

function requiredData(element: HTMLElement, name: keyof DOMStringMap): string {
    const value = element.dataset[name];
    if (!value) throw new Error(`Missing Hosted runner configuration: ${String(name)}.`);
    return value;
}

function requiredElement<T extends Element = HTMLElement>(selector: string): T {
    const element = document.querySelector<T>(selector);
    if (!element) throw new Error(`Hosted runner element is missing: ${selector}.`);
    return element;
}

function showError(element: Element, error: unknown): void {
    console.error("Hosted runner operation failed.",error);
    element.textContent = humanizeHostedError(error);
    element.classList.add("error");
}

document.querySelector("#demo-add-item")?.addEventListener("click", () => {
    const list = document.querySelector("#demo-items");
    const item = document.createElement("li");
    item.textContent = "Новий динамічно доданий пункт";
    list?.append(item);
});
