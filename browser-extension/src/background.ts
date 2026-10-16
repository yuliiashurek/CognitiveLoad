import { hostPermissionPattern } from "./permissions";
import {
    WEB_GATEWAY_ORIGIN,
    acknowledge,
    acknowledgeDomFeatureSnapshots,
    BATCH_SIZE,
    emptyOutbox,
    enqueue,
    enqueueDomFeatureSnapshot,
    post,
    reconcileOutbox,
    retryDelay,
    TransportError
} from "./outbox";
import {
    EXTENSION_VERSION,
    PROTOCOL_VERSION,
    isRecord,
    isUuid,
    negotiateProtocolVersion,
    parseExternalRequest
} from "./protocol";
import {
    SerializedExecutor,
    appendCapturedEvent,
    appendDomFeatureSnapshot,
    createPreparedState,
    normalizeExtensionState,
    type ExtensionSessionState,
    SESSION_STATE_KEY
} from "./state";
import type { BrowserEventType, CapturedBrowserEvent, ClientTimestamp } from "./telemetry-model";
import { createDomFeatureFingerprint } from "@cognitive-load/browser-tracking-core";
import { isCapturedDomFeatureSnapshot } from "./dom-feature-model";
import { sameOriginActiveSuccessorTabId } from "./tab-navigation";

const allowedParticipantOrigins = new Set([
    "http://localhost:5297",
    WEB_GATEWAY_ORIGIN
]);
const dynamicContentScriptId = "cognitive-load-active-target";
const stateExecutor = new SerializedExecutor();
let pumping = false;
chrome.alarms.onAlarm.addListener(alarm => { if (alarm.name === "telemetry-flush") void pump(); });
void chrome.alarms.create("telemetry-flush", { periodInMinutes: 0.5 });
setInterval(() => void pump(), 1000);
void pump();
const browserEventTypes = new Set<BrowserEventType>([
    "document-start", "document-ready", "document-stop", "page-navigation",
    "viewport-change", "click", "scroll", "pointer", "meaningful-interaction",
    "state-changed", "error", "focus-lost", "focus-restored", "visibility-changed",
    "task-started", "task-completed", "task-failed", "technical-delay-start",
    "technical-delay-end", "technical-failure"
]);

chrome.runtime.onMessageExternal.addListener((message, sender, sendResponse) => {
    if (!isAllowedParticipant(sender.url)) {
        sendResponse({ ok: false, error: "sender-not-allowed" });
        return false;
    }

    void handleExternalMessage(message, sender)
        .then(sendResponse)
        .catch(error => sendResponse(errorResponse(error)));
    return true;
});

chrome.runtime.onMessage.addListener((message, sender, sendResponse) => {
    void handleInternalMessage(message, sender)
        .then(sendResponse)
        .catch(error => sendResponse(errorResponse(error)));
    return true;
});

chrome.tabs.onRemoved.addListener(tabId => {
    void stateExecutor.run(async () => {
        const state = await readState();
        if (state?.targetTabId !== tabId) {
            return;
        }

        await writeState({
            ...state,
            targetTabId: undefined,
            activated: false,
            observing: false,
            currentDocumentInstanceId: undefined
        });
        await unregisterDynamicContentScript();
    });
});

chrome.tabs.onActivated.addListener(({ tabId }) => {
    void stateExecutor.run(async () => {
        const state = await readState();
        if (!state?.activated || state.outbox.stopping || state.outbox.sealed || state.targetTabId === tabId) {
            return;
        }

        void chrome.tabs.sendMessage(tabId, { type: "ACTIVATE_CAPTURE" }).catch(() => undefined);
    });
});

chrome.permissions.onRemoved.addListener(permissions => {
    if ((permissions.origins?.length ?? 0) === 0) {
        return;
    }

    void stateExecutor.run(async () => {
        const state = await readState();
        if (!state || !permissions.origins?.includes(hostPermissionPattern(state.context.targetOrigin))) {
            return;
        }

        await writeState({ ...state, permissionGranted: false, activated: false, observing: false });
        await unregisterDynamicContentScript();
    });
});

async function handleExternalMessage(message: unknown, sender: chrome.runtime.MessageSender): Promise<unknown> {
    const request = parseExternalRequest(message);
    if (!request) {
        return { ok: false, error: "malformed-message" };
    }

    if (request.type === "HELLO") {
        const negotiated = negotiateProtocolVersion(request.supportedProtocolVersions);
        return negotiated === null
            ? {
                ok: false,
                type: "HELLO_ACK",
                requestId: request.requestId,
                compatible: false,
                extensionVersion: EXTENSION_VERSION,
                supportedProtocolVersions: [PROTOCOL_VERSION]
            }
            : {
                ok: true,
                type: "HELLO_ACK",
                requestId: request.requestId,
                compatible: true,
                protocolVersion: negotiated,
                extensionVersion: EXTENSION_VERSION,
                capabilities: ["runtime-host-permission", "click", "scroll", "pointer", "page-context", "rendered-dom-features-v1"]
            };
    }

    switch (request.type) {
        case "CONNECT_PRODUCER":
            return stateExecutor.run(async () => {
                const state = await readRequiredState();
                const connection = request.connection;
                if (connection.sessionId !== state.context.sessionId || connection.sessionInterfaceExecutionId !== state.context.sessionInterfaceExecutionId)
                    throw new Error("credential-context-mismatch");
                const adopting = connection.producerStreamId !== state.producerStreamId;
                if (adopting && (state.outbox.items.length > 0 || state.outbox.highestCommitted > 0
                    || state.outbox.snapshots.length > 0 || state.outbox.highestSnapshotCommitted > 0
                    || state.recentEvents.length > 0 || state.domFeatureSnapshots.length > 0))
                    throw new Error("cannot-adopt-stream-with-local-events");
                const highest = request.highestAcceptedSequence ?? 0;
                const snapshotHighest = request.highestAcceptedDomSnapshotSequence ?? 0;
                const connected = {
                    ...state,
                    producerStreamId: connection.producerStreamId,
                    nextSequenceNumber: adopting ? highest + 1 : Math.max(state.nextSequenceNumber, highest + 1),
                    nextDomFeatureSnapshotSequence: adopting
                        ? snapshotHighest + 1
                        : Math.max(state.nextDomFeatureSnapshotSequence, snapshotHighest + 1),
                    recentEvents: adopting ? [] : state.recentEvents,
                    domFeatureSnapshots: adopting ? [] : state.domFeatureSnapshots,
                    outbox: reconcileOutbox(state.outbox, highest, snapshotHighest)
                };
                await writeState({ ...connected, connection });
                return { ok: true, connected: true };
            });
        case "STOP_TELEMETRY":
            await stopCapture();
            void pump();
            return { ok: true, stopping: true };
        case "REPLAY_LAST_BATCH": {
            const state = await readRequiredState();
            if (!state.connection || !state.outbox.lastBatch.length) throw new Error("no-committed-batch");
            const acknowledgement = await post(state.connection, "browser-batches", { items: state.outbox.lastBatch });
            return { ok: true, acknowledgement };
        }
        case "REPLAY_LAST_DOM_FEATURE_BATCH": {
            const state = await readRequiredState();
            if (!state.connection || !state.outbox.lastSnapshotBatch.length)
                throw new Error("no-committed-dom-feature-batch");
            const acknowledgement = await post(
                state.connection,
                "dom-feature-batches",
                { items: state.outbox.lastSnapshotBatch });
            return { ok: true, acknowledgement };
        }
        case "PREPARE_SESSION_CONTEXT":
            return stateExecutor.run(async () => {
                const existing = await readState();
                if (existing?.context.sessionInterfaceExecutionId === request.context.sessionInterfaceExecutionId) {
                    if (existing.context.sessionId !== request.context.sessionId || existing.context.targetOrigin !== request.context.targetOrigin)
                        throw new Error("execution-context-conflict");
                    const updated = existing.context.sessionTaskExecutionId === request.context.sessionTaskExecutionId
                        ? existing
                        : { ...existing, context: request.context, completionSignal: undefined, taskStepProgress: undefined };
                    const prepared = { ...updated, participantTabId: sender.tab?.id ?? updated.participantTabId };
                    await writeState(prepared);
                    return stateResponse(request.requestId, prepared);
                }
                if (existing?.connection && !existing.outbox.sealed && existing.context.sessionInterfaceExecutionId !== request.context.sessionInterfaceExecutionId)
                    throw new Error("seal-current-stream-first");
                const state = createPreparedState(request.context, existing ?? undefined);
                state.permissionGranted = await containsTargetPermission(state);
                await unregisterDynamicContentScript();
                const prepared: ExtensionSessionState = {
                    ...state,
                    activated: false,
                    observing: false,
                    targetTabId: undefined,
                    participantTabId: sender.tab?.id,
                    currentDocumentInstanceId: undefined
                };
                await writeState(prepared);
                return stateResponse(request.requestId, prepared);
            });

        case "UPDATE_GAZE_POINT": {
            const state = await readRequiredState();
            if (state.context.trackingMode === "participant" || state.targetTabId === undefined)
                return { ok: true, visible: false };
            void chrome.tabs.sendMessage(state.targetTabId, {
                type: "UPDATE_GAZE_POINT", x: request.x, y: request.y, visible: request.visible
            }).catch(() => undefined);
            return { ok: true, visible: request.visible };
        }

        case "OPEN_PERMISSION_UI":
            await readRequiredState();
            await chrome.tabs.create({ url: chrome.runtime.getURL("permission.html"), active: true });
            return { ok: true, requestId: request.requestId, permissionUiOpened: true };

        case "GET_STATE":
            return stateExecutor.run(async () => {
                const state = await readRequiredState();
                const current = { ...state, permissionGranted: await containsTargetPermission(state) };
                await writeState(current);
                const target = current.targetTabId === undefined ? null : await chrome.tabs.get(current.targetTabId).catch(() => null);
                const targetWindow = target ? await chrome.windows.get(target.windowId).catch(() => null) : null;
                const participant = current.participantTabId === undefined ? null : await chrome.tabs.get(current.participantTabId).catch(() => null);
                const viewport = [...current.recentEvents].reverse().find(event =>
                    typeof event.payload.viewportWidth === "number" && typeof event.payload.viewportHeight === "number")?.payload;
                return { ...stateResponse(request.requestId, current), targetMeasurement: {
                    active: !!target?.active && !!targetWindow?.focused && target.windowId === participant?.windowId && !!current.activated && !current.outbox.stopping,
                    width: viewport?.viewportWidth ?? 0, height: viewport?.viewportHeight ?? 0,
                    scrollX: viewport?.scrollX ?? 0, scrollY: viewport?.scrollY ?? 0
                } };
            });

        case "ACTIVATE_AND_OPEN":
            return stateExecutor.run(async () => {
                const state = await readRequiredState();
                if (!await containsTargetPermission(state)) {
                    throw new Error("target-origin-permission-missing");
                }
                if (!state.connection || state.outbox.stopping || state.outbox.sealed) throw new Error("producer-not-ready");

                await unregisterDynamicContentScript();
                await chrome.scripting.registerContentScripts([{
                    id: dynamicContentScriptId,
                    matches: [hostPermissionPattern(state.context.targetOrigin)],
                    js: ["dist/content.js"],
                    runAt: "document_start",
                    allFrames: false,
                    persistAcrossSessions: false
                }]);

                const tab = await chrome.tabs.create({ url: "about:blank", active: true });
                if (tab.id === undefined) {
                    throw new Error("target-tab-not-created");
                }

                const activeState: ExtensionSessionState = {
                    ...state,
                    permissionGranted: true,
                    activated: true,
                    observing: false,
                    targetTabId: tab.id,
                    currentDocumentInstanceId: undefined
                };
                await writeState(activeState);
                await chrome.tabs.update(tab.id, { url: state.context.targetUrl });
                return stateResponse(request.requestId, activeState);
            });

        case "GET_RECENT_EVENTS": {
            const state = await readRequiredState();
            const after = request.afterSequenceNumber ?? 0;
            return {
                ok: true,
                requestId: request.requestId,
                producerStreamId: state.producerStreamId,
                events: state.recentEvents.filter(item => item.sequenceNumber > after)
            };
        }
        case "GET_DOM_FEATURE_SNAPSHOTS": {
            const state = await readRequiredState();
            const after = request.afterSnapshotSequenceNumber ?? 0;
            return {
                ok: true,
                requestId: request.requestId,
                producerStreamId: state.producerStreamId,
                snapshots: state.domFeatureSnapshots.filter(item => item.snapshotSequenceNumber > after),
                droppedFromBoundedStorage: state.domFeatureSnapshotsDropped
            };
        }
    }
}

async function handleInternalMessage(
    message: unknown,
    sender: chrome.runtime.MessageSender): Promise<unknown> {
    if (!isRecord(message) || typeof message.type !== "string") {
        return { ok: false, error: "malformed-message" };
    }

    switch (message.type) {
        case "CLOCK_PROBE": {
            const state = await stateExecutor.run(readRequiredState);
            if (!state.connection || !isAuthorizedContentSender(state, sender) || message.documentInstanceId !== state.currentDocumentInstanceId)
                return { ok: false };
            const epoch = state.outbox.epochs[String(message.documentInstanceId)];
            if (!epoch) return { ok: false };
            await post(state.connection, "epochs", epoch);
            const reply = await post(state.connection, "clock-probes", { id: message.id, clockEpochId: epoch.id,
                clientSentAt: message.clientSentAt, clientSentMonotonicUs: message.clientSentMonotonicUs });
            return { ok: true, reply };
        }
        case "CLOCK_ACK": {
            const state = await stateExecutor.run(readRequiredState);
            if (!state.connection || !isUuid(message.id) || !isAuthorizedContentSender(state, sender) || message.documentInstanceId !== state.currentDocumentInstanceId)
                return { ok: false };
            await post(state.connection, "clock-probes/" + message.id + "/ack", { clientReceivedAt: message.clientReceivedAt,
                clientReceivedMonotonicUs: message.clientReceivedMonotonicUs });
            return { ok: true };
        }
        case "GET_PERMISSION_CONTEXT": {
            const state = await readRequiredState();
            return { ok: true, targetOrigin: state.context.targetOrigin };
        }
        case "PERMISSION_RESULT":
            return stateExecutor.run(async () => {
                const state = await readRequiredState();
                const permissionGranted = message.granted === true && await containsTargetPermission(state);
                await writeState({ ...state, permissionGranted });
                return { ok: true, permissionGranted };
            });
        case "CONTENT_ATTACH":
            return stateExecutor.run(async () => {
                const state = await readRequiredState();
                const adoptedTabId = sameOriginActiveSuccessorTabId({
                    activated: state.activated,
                    stopping: state.outbox.stopping,
                    sealed: state.outbox.sealed,
                    targetTabId: state.targetTabId,
                    targetOrigin: state.context.targetOrigin
                }, {
                    id: sender.tab?.id,
                    openerTabId: sender.tab?.openerTabId,
                    active: sender.tab?.active,
                    url: sender.url
                });
                if ((!isAuthorizedContentSender(state, sender) && adoptedTabId === null)
                    || !isUuid(message.documentInstanceId)) {
                    return { ok: false, accepted: false };
                }

                const attachedState = adoptedTabId === null ? state : { ...state, targetTabId: adoptedTabId };
                const initialDomFeatureTrigger = state.nextDomFeatureSnapshotSequence === 1
                    ? "execution-start"
                    : "document-ready";
                await writeState({
                    ...attachedState,
                    observing: true,
                    currentDocumentInstanceId: message.documentInstanceId
                });
                if (adoptedTabId !== null && state.targetTabId !== undefined)
                    void chrome.tabs.sendMessage(state.targetTabId, { type: "STOP_CAPTURE" }).catch(() => undefined);
                return {
                    ok: true,
                    accepted: true,
                    initialDomFeatureTrigger,
                    trackingMode: state.context.trackingMode,
                    sessionId: state.context.sessionId,
                    sessionTaskExecutionId: state.context.sessionTaskExecutionId,
                    experimentId: state.context.experimentId,
                    experimentTaskId: state.context.experimentTaskId,
                    conditionVariant: state.context.conditionVariant,
                    completionRule: state.context.completionRule
                    , significantActions: state.context.significantActions
                    , errorDefinitions: state.context.errorDefinitions
                    , instructionMode: state.context.instructionMode
                    , experimentTitle: state.context.experimentTitle
                    , taskTitle: state.context.taskTitle
                    , taskInstruction: state.context.taskInstruction
                    , taskSteps: state.context.taskSteps ?? []
                    , taskStepProgress: state.taskStepProgress?.sessionTaskExecutionId === state.context.sessionTaskExecutionId
                        ? state.taskStepProgress
                        : null
                };
            });
        case "UPDATE_TASK_STEP_PROGRESS":
            return stateExecutor.run(async () => {
                const state = await readRequiredState();
                const stepCount = state.context.taskSteps?.length ?? 0;
                const currentStepIndex = message.currentStepIndex;
                const currentPathIndex = message.currentPathIndex;
                if (!isAuthorizedContentSender(state, sender)
                    || message.sessionTaskExecutionId !== state.context.sessionTaskExecutionId
                    || typeof currentStepIndex !== "number"
                    || !Number.isInteger(currentStepIndex)
                    || currentStepIndex < 0
                    || currentStepIndex > stepCount
                    || typeof currentPathIndex !== "number"
                    || !Number.isInteger(currentPathIndex)
                    || currentPathIndex < 1) {
                    return { ok: false, accepted: false };
                }

                await writeState({
                    ...state,
                    taskStepProgress: {
                        sessionTaskExecutionId: state.context.sessionTaskExecutionId,
                        currentStepIndex,
                        currentPathIndex,
                        // Content sender is scoped to the active execution/tab above. Keep
                        // bounded evidence across full-document navigations and worker restarts.
                        ...(message.automaticBaseline && JSON.stringify(message.automaticBaseline).length <= 300000
                            ? { automaticBaseline: message.automaticBaseline as import("./result-verification").VerificationState } : {}),
                        ...(Array.isArray(message.automaticActions) && message.automaticActions.length <= 100
                            && message.automaticActions.every((x: unknown) => typeof x === "string" && /^[a-f0-9]{64}$/.test(x))
                            ? { automaticActions: message.automaticActions } : {})
                    }
                });
                return { ok: true, accepted: true };
            });
        case "COMPLETION_SIGNAL": {
            const result = await stateExecutor.run(async () => {
                const state = await readRequiredState();
                const referenceFinish = message.rule === "ReferenceFinished"
                    && ["verification", "reference", "researcher"].includes(state.context.trackingMode);
                if (!(referenceFinish ? isTargetContentSender(state, sender) : isAuthorizedContentSender(state, sender))
                    || message.sessionTaskExecutionId !== state.context.sessionTaskExecutionId
                    || typeof message.rule !== "string" || typeof message.url !== "string")
                    return { ok: false, accepted: false };
                if (state.completionSignal) return { ok: true, accepted: true };
                const completionSignal = {
                    rule: message.rule,
                    url: message.url.slice(0, 2048),
                    clientTimestamp: new Date().toISOString(),
                    completedStepIds: Array.isArray(message.completedStepIds)
                        ? message.completedStepIds.filter(isUuid).slice(0, 100) : []
                };
                await writeState({ ...state, completionSignal });
                return { ok: true, accepted: true };
            });
            // Bring the controller page forward so its completion/flush polling runs
            // even when the target website was the active tab.
            if (result.accepted && message.rule === "ReferenceFinished") {
                const state = await stateExecutor.run(readRequiredState);
                if (state.participantTabId !== undefined)
                    await chrome.tabs.update(state.participantTabId, { active: true }).catch(() => undefined);
            }
            return result;
        }
        case "DOM_FEATURE_SNAPSHOT":
            return stateExecutor.run(async () => {
                const state = await readRequiredState();
                if (!isAuthorizedContentSender(state, sender)
                    || !isCapturedDomFeatureSnapshot(message.snapshot)
                    || message.snapshot.documentInstanceId !== state.currentDocumentInstanceId
                    || message.snapshot.origin !== state.context.targetOrigin) {
                    return { ok: false, accepted: false };
                }
                const fingerprint = await createDomFeatureFingerprint(message.snapshot);
                const next = appendDomFeatureSnapshot(state, message.snapshot);
                next.outbox = enqueueDomFeatureSnapshot(
                    state.outbox,
                    next.domFeatureSnapshots.at(-1)!,
                    fingerprint);
                await writeState(next);
                return {
                    ok: true,
                    accepted: true,
                    snapshotSequenceNumber: next.nextDomFeatureSnapshotSequence - 1
                };
            });
        case "CAPTURE_EVENT":
            return stateExecutor.run(async () => {
                const state = await readRequiredState();
                const captured = parseCapturedEvent(message);
                if (!captured
                    || !isAuthorizedContentSender(state, sender)
                    || state.currentDocumentInstanceId !== captured.documentInstanceId) {
                    return { ok: false, accepted: false };
                }

                const appended = appendCapturedEvent(state, captured, EXTENSION_VERSION);
                const nextState = captured.eventType === "document-stop"
                    ? { ...appended.state, observing: false }
                    : appended.state;
                nextState.outbox = enqueue(state.outbox, appended.envelope);
                await writeState(nextState);
                return { ok: true, accepted: true, sequenceNumber: appended.envelope.sequenceNumber };
            });
        default:
            return { ok: false, error: "unknown-message" };
    }
}

function parseCapturedEvent(message: Record<string, unknown>): CapturedBrowserEvent | null {
    if (!isUuid(message.documentInstanceId)
        || typeof message.eventType !== "string"
        || !browserEventTypes.has(message.eventType as BrowserEventType)
        || !isClientTimestamp(message.clientTimestamp)
        || !isRecord(message.payload)) {
        return null;
    }

    return {
        documentInstanceId: message.documentInstanceId,
        eventType: message.eventType as BrowserEventType,
        clientTimestamp: message.clientTimestamp,
        payload: message.payload
    };
}

function isClientTimestamp(value: unknown): value is ClientTimestamp {
    return isRecord(value)
        && typeof value.unixTimeMs === "number" && Number.isFinite(value.unixTimeMs)
        && typeof value.timeOriginMs === "number" && Number.isFinite(value.timeOriginMs)
        && typeof value.monotonicOffsetMs === "number" && Number.isFinite(value.monotonicOffsetMs);
}

function isAllowedParticipant(senderUrl?: string): boolean {
    if (!senderUrl) {
        return false;
    }

    try {
        return allowedParticipantOrigins.has(new URL(senderUrl).origin);
    } catch {
        return false;
    }
}

function isTargetContentSender(
    state: ExtensionSessionState,
    sender: chrome.runtime.MessageSender): boolean {
    if (sender.tab?.id !== state.targetTabId || !sender.url) {
        return false;
    }

    try {
        return new URL(sender.url).origin === state.context.targetOrigin;
    } catch {
        return false;
    }
}

function isAuthorizedContentSender(state: ExtensionSessionState, sender: chrome.runtime.MessageSender): boolean {
    return state.activated && !state.outbox.stopping && !state.outbox.sealed
        && isTargetContentSender(state, sender);
}

async function containsTargetPermission(state: ExtensionSessionState): Promise<boolean> {
    return chrome.permissions.contains({ origins: [hostPermissionPattern(state.context.targetOrigin)] });
}

async function readState(): Promise<ExtensionSessionState | null> {
    const result = await chrome.storage.session.get(SESSION_STATE_KEY);
    const state = result[SESSION_STATE_KEY] as ExtensionSessionState | undefined;
    if (state && !state.outbox) return normalizeExtensionState({ ...state, activated: false, observing: false, outbox: emptyOutbox() });
    return state ? normalizeExtensionState(state) : null;
}

async function readRequiredState(): Promise<ExtensionSessionState> {
    return await readState() ?? Promise.reject(new Error("session-context-missing"));
}

async function writeState(state: ExtensionSessionState): Promise<void> {
    await chrome.storage.session.set({ [SESSION_STATE_KEY]: state });
}

async function unregisterDynamicContentScript(): Promise<void> {
    const scripts = await chrome.scripting.getRegisteredContentScripts({ ids: [dynamicContentScriptId] });
    if (scripts.length > 0) {
        await chrome.scripting.unregisterContentScripts({ ids: [dynamicContentScriptId] });
    }
}

function stateResponse(requestId: string, state: ExtensionSessionState): Record<string, unknown> {
    return {
        ok: true,
        requestId,
        extensionVersion: EXTENSION_VERSION,
        protocolVersion: PROTOCOL_VERSION,
        permissionGranted: state.permissionGranted,
        activated: state.activated,
        observing: state.observing,
        producerStreamId: state.producerStreamId,
        targetOrigin: state.context.targetOrigin,
        targetTabId: state.targetTabId ?? null,
        currentDocumentInstanceId: state.currentDocumentInstanceId ?? null,
        context: state.context,
        completionSignal: state.completionSignal ?? null,
        nextSequenceNumber: state.nextSequenceNumber,
        domFeatureSnapshotCount: state.domFeatureSnapshots.length,
        nextDomFeatureSnapshotSequence: state.nextDomFeatureSnapshotSequence,
        domFeatureSnapshotsDropped: state.domFeatureSnapshotsDropped,
        connected: !!state.connection, stopping: state.outbox.stopping, queued: state.outbox.items.length, dropped: state.outbox.dropped, sealed: state.outbox.sealed,
        highestCommitted: state.outbox.highestCommitted, transportError: state.outbox.error ?? null,
        queuedDomFeatureSnapshots: state.outbox.snapshots.length,
        highestCommittedDomFeatureSnapshotSequence: state.outbox.highestSnapshotCommitted,
        droppedDomFeatureSnapshots: state.outbox.snapshotDropped
    };
}

function errorResponse(error: unknown): unknown {
    return {
        ok: false,
        error: error instanceof Error ? error.message : "extension-error"
    };
}

async function stopCapture(): Promise<void> {
    await stateExecutor.run(async () => {
        const state = await readRequiredState();
        await writeState({ ...state, activated: false, observing: false, outbox: { ...state.outbox, stopping: true } });
        await unregisterDynamicContentScript();
        if (state.targetTabId !== undefined)
            void chrome.tabs.sendMessage(state.targetTabId, { type: "STOP_CAPTURE" }).catch(() => undefined);
    });
}

// Only state transitions hold the gate. Network latency never blocks capture/sequence allocation.
async function pump(): Promise<void> {
    if (pumping) return;
    pumping = true;
    let snapshot: ExtensionSessionState | null = null;
    try {
        snapshot = await stateExecutor.run(readState);
        if (!snapshot?.connection || snapshot.outbox.sealed || snapshot.outbox.error || Date.now() < snapshot.outbox.retryAt) return;
        const connection = snapshot.connection;
        const state = await post(connection, "heartbeat", {});
        if (state.status === "Revoked" || state.status === "Sealed") {
            await stopCapture();
            await stateExecutor.run(async () => {
                const current = await readRequiredState();
                await writeState({ ...current, outbox: { ...current.outbox, sealed: state.status === "Sealed", error: state.status === "Revoked" ? "stream-revoked" : undefined } });
            });
            return;
        }
        if (state.directive === "stop") await stopCapture();
        if (state.directive === "wait") return;
        snapshot = await stateExecutor.run(readRequiredState);
        const batch = snapshot.outbox.items.slice(0, BATCH_SIZE);
        const snapshotBatch = snapshot.outbox.snapshots.slice(0, BATCH_SIZE);
        if (batch.length) {
            for (const epochId of new Set(batch.map(x => x.clockEpochId)))
                await post(connection, "epochs", snapshot.outbox.epochs[epochId]);
            const ack = await post(connection, "browser-batches", { items: batch });
            await stateExecutor.run(async () => {
                const current = await readRequiredState();
                if (current.producerStreamId !== connection.producerStreamId) return;
                await writeState({ ...current, outbox: acknowledge(current.outbox, batch, ack.highestAcceptedSequence) });
            });
            if (ack.directive === "stop") await stopCapture();
        }
        if (snapshotBatch.length) {
            for (const epochId of new Set(snapshotBatch.map(x => x.clockEpochId)))
                await post(connection, "epochs", snapshot.outbox.epochs[epochId]);
            const ack = await post(connection, "dom-feature-batches", { items: snapshotBatch });
            await stateExecutor.run(async () => {
                const current = await readRequiredState();
                if (current.producerStreamId !== connection.producerStreamId) return;
                await writeState({
                    ...current,
                    outbox: acknowledgeDomFeatureSnapshots(
                        current.outbox,
                        snapshotBatch,
                        ack.highestAcceptedSnapshotSequence)
                });
            });
            if (ack.directive === "stop") await stopCapture();
        }
        const current = await stateExecutor.run(readRequiredState);
        if (current.outbox.stopping && !current.outbox.items.length && !current.outbox.snapshots.length) {
            await post(connection, "seal", {
                finalSequenceNumber: current.outbox.highestCommitted,
                isIncomplete: current.outbox.dropped > 0,
                finalDomSnapshotSequenceNumber: current.outbox.highestSnapshotCommitted,
                domSnapshotsIncomplete: current.outbox.snapshotDropped > 0
            });
            await stateExecutor.run(async () => {
                const latest = await readRequiredState();
                await writeState({ ...latest, outbox: { ...latest.outbox, sealed: true } });
            });
        }
    } catch (error) {
        if (snapshot?.connection) await stateExecutor.run(async () => {
            const current = await readRequiredState();
            if (current.producerStreamId !== snapshot!.producerStreamId) return;
            if (current.connection?.rawToken !== snapshot!.connection?.rawToken) return;
            const terminal = error instanceof TransportError && [400, 401, 403, 404, 409, 410, 413].includes(error.status);
            await writeState({ ...current, activated: terminal ? false : current.activated, outbox: {
                ...current.outbox, failures: current.outbox.failures + 1,
                retryAt: Date.now() + retryDelay(current.outbox.failures),
                error: terminal ? error.message : undefined
            } });
        });
    } finally { pumping = false; }
}
