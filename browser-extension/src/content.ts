import { observeScreenVisits } from "./screen-visits";
import { configureTableCell, pickTableCell, tableRules, type PickedCell, type TableOperator } from "./result-verification";
import { confirmedStepFailure, installFormErrors } from "./confirmed-errors";
import { ReferenceClock, makePanelMovable, matchesResultSearch } from "./reference-controls";
import
{
	BrowserTracker,
	createClientTimestamp,
	createPrivacySafePageContext,
	type CapturedBrowserEvent,
	type CapturedDomFeatureSnapshot,
	type DomFeatureTrigger
} from "@cognitive-load/browser-tracking-core";
import { isElementVisiblyRendered, matchesUrlCompletion } from "./completion-rules";
import { type ExternalTaskStepContext } from "./external-step-tracking";
import
{
	captureVerificationState, evaluateResult, proposeResults, recommendResults, resultCandidates, elementCandidates,
	type Candidate, type ResultRule,
	type VerificationState
} from "./result-verification";

import { verifiedActivationFingerprint, actionFingerprint, featureHash, evaluateAutomaticJson, screenSimilarity, type ScreenModel, type AutomaticRule } from "./automatic-result";

let cancelResultPicker: (() => void) | undefined;
let removeFormErrors: (() => void) | undefined;
let errorTimer: number | undefined;
const errorEpisodes = new Map<string, {
	since: number;
	emitted: boolean
}>();
let lastWorkingActionAt = 0;
let actionHashTail: Promise<void> = Promise.resolve();
let stopScreenVisits: (() => void) | undefined;
let tracker: BrowserTracker | undefined;
let clockProbeTimeout: number | undefined;
let clockProbeInterval: number | undefined;
let completionObserver: MutationObserver | undefined;
let completionClickListener: ((event: Event) => void) | undefined;
let completionSent = false;
let referenceMode = false;
let currentReferenceStepRecorded = false;
let activeTaskExecutionId = "";
let completionRule: {
	type: string;
	configuration: Record<string, unknown>
} | undefined;
let overlayHost: HTMLElement | undefined;
let overlayDocumentReadyListener: (() => void) | undefined;
let overlayIntegrityObserver: MutationObserver | undefined;
let overlayActivity: HTMLElement | undefined;
let gazePoint: HTMLElement | undefined;
let developerGazeEnabled = false;
let lastGazePoint: Record<string, unknown> | undefined;
let lastGazeAt = 0;
let gazeExpiry: number | undefined;
let lastPointerPreviewAt = 0;
let overlayGazeStatus: HTMLElement | undefined;
let semanticClickListener: ((event: Event) => void) | undefined;
let semanticChangeListener: ((event: Event) => void) | undefined;
const recentFormActivation = new WeakMap<HTMLFormElement, number>();
const lastFieldValues = new WeakMap<Element, string>();
let semanticDropListener: ((event: Event) => void) | undefined;
let semanticBlurListener: ((event: Event) => void) | undefined;
let semanticFocusListener: ((event: Event) => void) | undefined;
let semanticSubmitListener: ((event: Event) => void) | undefined;
let significantActions: Array<{
	selector: string;
	action: string;
	logicalStateId?: string
}> = [];
let errorDefinitions: Array<{
	selector: string;
	severity: string;
	description?: string;
	trigger?: "click" | "visible"
}> = [];
let taskSteps: ExternalTaskStepContext[] = [];
let currentStepIndex = 0;
let currentPathIndex = 1;
let stepStartState: Promise<VerificationState> | undefined;
const actionLabels = new Map<string, string>();
let stepMeaningfulActions: Array<Record<string, unknown>> = [];
let stepStartedAt = 0;
let stepAdvanceInFlight = false;
const referenceClock = new ReferenceClock();
let refreshPauseUi: (() => void) | undefined;
function setReferencePause(reason: string, paused: boolean): void
{
	const changed = referenceClock.has(reason) !== paused;
	referenceClock.set(reason, paused, performance.now());
	refreshPauseUi?.();
	if (changed && referenceMode && tracker) void persistTaskStepProgress(true);
}
let restoredBaseline: VerificationState | undefined;
let restoredActionKeys: string[] = [];
let restoredReferenceTiming: import("./state").TaskStepProgress["referenceTiming"];
let referenceProgressTimer: number | undefined;
window.addEventListener("pagehide", () =>
{
	if (referenceMode && tracker && currentStepIndex < taskSteps.length) void persistTaskStepProgress(true);
});
let awaitingAlternativePathStart = false;
let instructionMode: "FullTask" | "StepByStep" = "FullTask";
let semanticPublishTail: Promise<void> = Promise.resolve();
let initializeRunning = false;
let initializeRequestedAfterActivation = false;

chrome.runtime.onMessage.addListener(message =>
{
	if (message?.type === "STOP_CAPTURE")
	{
		stopCapture();
	}
	if (message?.type === "UPDATE_GAZE_POINT")
	{
		updateGazePoint(message);
	}
	if (message?.type === "ACTIVATE_CAPTURE" && !tracker)
	{
		if (initializeRunning)
		{
			initializeRequestedAfterActivation = true;
		}
		else
		{
			void initialize();
		}
	}
});

void initialize();

async function initialize(): Promise<void>
{
	if (initializeRunning || tracker)
	{
		return;
	}
	initializeRunning = true;
	try
	{
		tracker = await BrowserTracker.create({
			onBrowserEvent: publishBrowserEvent,
			onDomFeatureSnapshot: publishDomFeatureSnapshot
		});

		const attachResponse = await attachToActiveExecution(tracker.documentInstanceId);
		if (attachResponse?.accepted !== true)
		{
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
		if (isTaskStepProgress(restoredProgress, activeTaskExecutionId, taskSteps.length))
		{
			currentStepIndex = restoredProgress.currentStepIndex;
			currentPathIndex = restoredProgress.currentPathIndex;
			restoredBaseline = restoredProgress.automaticBaseline;
			restoredActionKeys = restoredProgress.automaticActions ?? [];
			restoredReferenceTiming = restoredProgress.referenceTiming;
		}
		if (taskSteps.length > 0)
		{
			installStepOverlay(attachResponse);
		}
		else if (attachResponse.trackingMode !== "participant")
		{
			installResearchOverlay(attachResponse);
		}
		installCompletionRule();
		installSemanticRules();
		errorTimer = window.setInterval(checkConfiguredErrorStates, 250);

		const initialSnapshotTrigger: DomFeatureTrigger = attachResponse.initialDomFeatureTrigger === "execution-start"
			? "execution-start"
			: "document-ready";
		tracker.start(initialSnapshotTrigger);
		stopScreenVisits = observeScreenVisits(document, activeTaskExecutionId,
			payload => publishPrivacySafeBrowserEvent("state-changed", payload));
		clockProbeTimeout = window.setTimeout(() => void probeClock(), 1500);
		clockProbeInterval = window.setInterval(() => void probeClock(), 30000);
	}
	finally
	{
		initializeRunning = false;
		if (initializeRequestedAfterActivation && !tracker)
		{
			initializeRequestedAfterActivation = false;
			void initialize();
		}
	}
}

async function attachToActiveExecution(documentInstanceId: string): Promise<Record<string, unknown> | null | undefined>
{
	const retryDelays = [0, 100, 300];
	let response: Record<string, unknown> | null | undefined;
	for (const delay of retryDelays)
	{
		if (delay > 0)
		{
			await new Promise(resolve => window.setTimeout(resolve, delay));
		}
		response = await sendMessage({
			type: "CONTENT_ATTACH",
			documentInstanceId
		});
		if (response?.accepted === true)
		{
			return response;
		}
	}
	return response;
}

function publishBrowserEvent(event: CapturedBrowserEvent): Promise<void>
{
	if (referenceMode && referenceClock.paused && event.eventType !== "state-changed")
	{
		return Promise.resolve();
	}
	const step = taskSteps[currentStepIndex];
	if (step)
	{
		event = { ...event, payload: { ...event.payload, stepId: event.payload.stepId ?? step.id,
			...(referenceMode ? { pathIndex: event.payload.pathIndex ?? currentPathIndex } : {}) } };
	}
	const delivery = sendMessage({
		type: "CAPTURE_EVENT",
		...event
	});
	const observerHealth = event.eventType === "state-changed" && event.payload.kind === "screen-observer-health";
	if (!observerHealth && (["click", "scroll", "page-navigation", "meaningful-interaction", "error", "input-activity", "state-changed"].includes(
		event.eventType)
		|| event.eventType === "pointer" && performance.now() - lastPointerPreviewAt > 500))
	{
		if (event.eventType === "pointer")
		{
			lastPointerPreviewAt = performance.now();
		}
		appendOverlayActivity(event.eventType);
	}
	if (event.eventType === "page-navigation")
	{
		checkUrlCompletion();
	}
	return delivery.then(() => undefined);
}

function publishDomFeatureSnapshot(snapshot: CapturedDomFeatureSnapshot): void
{
	if (referenceMode && referenceClock.paused)
	{
		return;
	}
	void sendMessage({
		type: "DOM_FEATURE_SNAPSHOT",
		snapshot
	});
}

async function probeClock(): Promise<void>
{
	if (!tracker)
	{
		return;
	}
	try
	{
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
		if (response?.ok)
		{
			await sendMessage({
				type: "CLOCK_ACK",
				id,
				documentInstanceId,
				clientReceivedAt,
				clientReceivedMonotonicUs
			});
		}
	}
	catch
	{
		// A lost probe remains explicitly unacknowledged; no fabricated clock offset.
	}
}

function stopCapture(): void
{
	if (referenceProgressTimer !== undefined) window.clearInterval(referenceProgressTimer);
	referenceProgressTimer = undefined;
	stopScreenVisits?.();
	stopScreenVisits = undefined;
	removeFormErrors?.();
	removeFormErrors = undefined;
	referenceClock.clear(performance.now());
	refreshPauseUi = undefined;
	cancelResultPicker?.();
	if (errorTimer !== undefined)
	{
		window.clearInterval(errorTimer);
	}
	errorTimer = undefined;
	errorEpisodes.clear();
	tracker?.stop();
	tracker = undefined;
	if (clockProbeTimeout !== undefined)
	{
		window.clearTimeout(clockProbeTimeout);
	}
	if (clockProbeInterval !== undefined)
	{
		window.clearInterval(clockProbeInterval);
	}
	clockProbeTimeout = undefined;
	clockProbeInterval = undefined;
	completionObserver?.disconnect();
	completionObserver = undefined;
	if (completionClickListener)
	{
		document.removeEventListener("click", completionClickListener, true);
	}
	completionClickListener = undefined;
	if (semanticClickListener)
	{
		document.removeEventListener("click", semanticClickListener, true);
	}
	semanticClickListener = undefined;
	if (semanticFocusListener)
	{
		document.removeEventListener("focusin", semanticFocusListener, true);
	}
	semanticFocusListener = undefined;
	if (semanticDropListener)
	{
		document.removeEventListener("drop", semanticDropListener, true);
	}
	if (semanticBlurListener)
	{
		document.removeEventListener("focusout", semanticBlurListener, true);
	}
	semanticDropListener = semanticBlurListener = undefined;
	if (semanticChangeListener)
	{
		document.removeEventListener("change", semanticChangeListener, true);
	}
	if (semanticSubmitListener)
	{
		document.removeEventListener("submit", semanticSubmitListener, true);
	}
	semanticChangeListener = undefined;
	semanticSubmitListener = undefined;
	if (overlayDocumentReadyListener)
	{
		document.removeEventListener("DOMContentLoaded", overlayDocumentReadyListener);
	}
	overlayDocumentReadyListener = undefined;
	overlayIntegrityObserver?.disconnect();
	overlayIntegrityObserver = undefined;
	overlayHost?.remove();
	overlayHost = undefined;
	gazePoint = undefined;
	overlayGazeStatus = undefined;
	overlayActivity = undefined;
	lastGazePoint = undefined;
	if (gazeExpiry !== undefined)
	{
		clearTimeout(gazeExpiry);
	}
}

function installSemanticRules(): void
{
	removeFormErrors = installFormErrors(document, () =>
	{
		if (referenceMode || completionSent || !tracker)
		{
			return;
		}
		publishPrivacySafeBrowserEvent("error", {
			severity: "Minor",
			errorType: "form-validation",
			description: "Explicit form submission rejected by native field validation",
			...(taskSteps[currentStepIndex] ? { stepId: taskSteps[currentStepIndex].id } : {})
		});
	});
	semanticClickListener = event =>
	{
		const path = event.composedPath();
		if (path.some(item => item instanceof Element && item.hasAttribute("data-cognitive-load-overlay")))
		{
			return;
		}
		const target = path.find(item => item instanceof Element) as Element | undefined;
		if (!target || !tracker)
		{
			return;
		}
		const documentInstanceId = tracker.documentInstanceId;
		if (target.closest("[data-cognitive-load-overlay]"))
		{
			return;
		}
		const customToggle = target.closest("[role=checkbox],[role=radio],[role=switch],[role=option]");
		if (customToggle && !customToggle.matches("input,option"))
		{
			const before = fieldState(customToggle);
			queueMicrotask(() =>
			{
				const value = fieldState(customToggle);
				if (!tracker || value === before || lastFieldValues.get(customToggle) === value)
				{
					return;
				}
				lastFieldValues.set(customToggle, value);
				publishAutomaticSemanticEvent(customToggle, "field-change", tracker.documentInstanceId);
			});
			return;
		}
		const configured = significantActions.find(definition => definition?.selector && safeClosest(target, definition.selector));
		const control = target.closest(
			"button,a[href],input[type=button],input[type=submit],input[type=reset],[role=button],[role=link],[role=tab],[role=menuitem],[role=treeitem],[role=option]");
		let custom: Element | undefined;
		if (!control)
		{
			for (let el: Element | null = target; el && el.tagName !== "BODY"; el = el.parentElement)
			{
				if ((el.hasAttribute("title") || el.hasAttribute("aria-label"))
					&& (el.hasAttribute("onclick") || getComputedStyle(el).cursor === "pointer"))
				{
					custom = el;
					break;
				}
			}
		}
		// A field focus, label activation or background click is not a committed action.
		if (configured || control || custom)
		{
			const actual = control ?? custom ?? target;
			if (!actual.matches(":disabled,[aria-disabled=true]"))
			{
				publishAutomaticSemanticEvent(actual, configured?.action || "control-click", documentInstanceId,
					event.isTrusted);
				if ((actual instanceof HTMLButtonElement || actual instanceof HTMLInputElement) && actual.type === "submit" && actual.form)
				{
					recentFormActivation.set(actual.form, performance.now());
				}
				if (configured?.logicalStateId)
				{
					publishPrivacySafeBrowserEvent("state-changed", { logicalStateId: configured.logicalStateId });
				}
			}
		}
		void publishConfiguredSemanticEvents(target, documentInstanceId);
	};
	document.addEventListener("click", semanticClickListener, true);
	semanticFocusListener = event =>
	{
		const target = event.target;
		if (target instanceof Element && target.matches("input,textarea,select,[contenteditable=true]"))
		{
			lastFieldValues.set(target, fieldState(target));
		}
	};
	document.addEventListener("focusin", semanticFocusListener, true);
	semanticChangeListener = event =>
	{
		if (event.composedPath().some(item => item instanceof Element && item.hasAttribute("data-cognitive-load-overlay")))
		{
			return;
		}
		const target = event.target instanceof Element ? event.target : null;
		if (target && tracker && target.matches(
			"input,select,textarea,[contenteditable=true],[role=checkbox],[role=radio],[role=switch],[role=slider]"))
		{
			const value = fieldState(target);
			if (lastFieldValues.get(target) === value)
			{
				return;
			}
			lastFieldValues.set(target, value);
			publishAutomaticSemanticEvent(target, "field-change", tracker.documentInstanceId);
		}
	};
	semanticSubmitListener = event =>
	{
		if (event.composedPath().some(item => item instanceof Element && item.hasAttribute("data-cognitive-load-overlay")))
		{
			return;
		}
		const target = event.target instanceof Element ? event.target : null;
		if (target instanceof HTMLFormElement && tracker)
		{
			const activated = recentFormActivation.get(target);
			recentFormActivation.delete(target);
			if (activated !== undefined && performance.now() - activated < 1000)
			{
				return;
			}
			publishAutomaticSemanticEvent(target, "form-submit", tracker.documentInstanceId);
		}
	};
	semanticBlurListener = event =>
	{
		if (event.target instanceof Element && event.target.matches("[contenteditable=true]"))
		{
			semanticChangeListener?.(event);
		}
	};
	semanticDropListener = event =>
	{
		if (event.composedPath().some(item => item instanceof Element && item.hasAttribute("data-cognitive-load-overlay")))
		{
			return;
		}
		const target = event.target instanceof Element ? event.target : null;
		// Only an accepted HTML drop (preventDefault by the application) is a completed operation.
		queueMicrotask(() =>
		{
			if (target && tracker && event.defaultPrevented)
			{
				publishAutomaticSemanticEvent(target, "drop", tracker.documentInstanceId);
			}
		});
	};
	document.addEventListener("focusout", semanticBlurListener, true);
	document.addEventListener("drop", semanticDropListener, true);
	document.addEventListener("change", semanticChangeListener, true);
	document.addEventListener("submit", semanticSubmitListener, true);
}

function fieldState(target: Element): string
{
	if (target.matches("[role=checkbox],[role=radio],[role=switch]"))
	{
		return target.getAttribute("aria-checked") ?? "";
	}
	if (target.matches("[role=option]"))
	{
		return target.getAttribute("aria-selected") ?? "";
	}
	if (target instanceof HTMLInputElement && /^(checkbox|radio)$/.test(target.type))
	{
		return String(target.checked);
	}
	if (target instanceof HTMLSelectElement)
	{
		return JSON.stringify(Array.from(target.selectedOptions).map(x => x.value));
	}
	return "value" in target ? String(target.value) : target.textContent ?? "";
}

function publishAutomaticSemanticEvent(target: Element, action: string, documentInstanceId: string,
	trustedActivation = false): void
{
	if (referenceMode && referenceClock.paused)
	{
		return;
	}
	action = action.slice(0, 64);
	// document_start may precede the application's initial render. Learn the actual
	// starting screen synchronously at the first working action, before its handler.
	if (referenceMode && taskSteps.length && !stepMeaningfulActions.length && !currentReferenceStepRecorded)
	{
		stepStartState = captureVerificationState(document, true);
	}
	const actual = target.closest("button,a[href],input,select,textarea,[role]") ?? target;
	const payload = {
		action,
		tag: actual.tagName.toLowerCase().slice(0, 32),
		role: actual.getAttribute("role")?.slice(0, 64) ?? null,
		inputType: actual instanceof HTMLInputElement ? actual.type.slice(0, 32) : null
	};
	lastWorkingActionAt = performance.now();
	const actionList = stepMeaningfulActions;
	actionList.push(payload);
	if (actionList.length > 1000)
	{
		actionList.shift();
	}
	const localLabel = (actual.getAttribute("aria-label") || actual.getAttribute("title") || actual.textContent || "Кнопка без підпису").replace(
		/\s+/g, " ").trim().slice(0, 160);
	const hash = trustedActivation ? verifiedActivationFingerprint(actual) : Promise.resolve(null);
	actionHashTail = actionHashTail.then(async () =>
	{
		const verifiedKey = await hash;
		const targetKey = verifiedKey ?? await actionFingerprint(actual, action);
		Object.assign(payload, { targetKey });
		if (verifiedKey)
		{
			actionLabels.set(targetKey, localLabel);
		}
		if (actionList === stepMeaningfulActions)
		{
			await persistTaskStepProgress(true);
		}
	}).catch(() => undefined);
	publishPrivacySafeBrowserEvent("meaningful-interaction", payload, documentInstanceId);
}

function publishPrivacySafeBrowserEvent(eventType: CapturedBrowserEvent["eventType"], payload: Record<string, unknown>,
	documentInstanceId = tracker?.documentInstanceId): void
{
	if (!documentInstanceId)
	{
		return;
	}
	const clientTimestamp = createClientTimestamp();
	semanticPublishTail = semanticPublishTail.then(async () =>
	{
		if (!tracker || tracker.documentInstanceId !== documentInstanceId)
		{
			return;
		}
		const page = await createPrivacySafePageContext(location.href);
		await publishBrowserEvent({
			documentInstanceId,
			eventType,
			clientTimestamp,
			payload: {
				...page,
				...payload
			}
		});
	});
}

async function publishConfiguredSemanticEvents(target: Element, documentInstanceId: string): Promise<void>
{
	const page = await createPrivacySafePageContext(location.href);
	for (const definition of errorDefinitions)
	{
		if (definition.trigger === "visible")
		{
			continue;
		}
		if (!definition?.selector || !safeClosest(target, definition.selector))
		{
			continue;
		}
		publishBrowserEvent({
			documentInstanceId,
			eventType: "error",
			clientTimestamp: createClientTimestamp(),
			payload: {
				...page,
				severity: ["Minor", "Major", "Critical"].includes(definition.severity) ? definition.severity : "Minor",
				description: String(definition.description || "configured-error").slice(0, 500),
				...(taskSteps[currentStepIndex] ? { stepId: taskSteps[currentStepIndex].id } : {})
			}
		});
	}
}

function checkConfiguredErrorStates(): void
{
	if (!tracker || referenceMode || document.visibilityState !== "visible")
	{
		return;
	}
	for (const definition of errorDefinitions.filter(x => x.trigger === "visible"))
	{
		const key = `${currentStepIndex}:${definition.selector}`;
		const element = safeQuery(definition.selector);
		if (!element || !isElementVisiblyRendered(element))
		{
			errorEpisodes.delete(key);
			continue;
		}
		let episode = errorEpisodes.get(key);
		if (!episode)
		{
			episode = {
				since: performance.now(),
				emitted: false
			};
			errorEpisodes.set(key, episode);
		}
		if (episode.emitted || performance.now() - episode.since < 500)
		{
			continue;
		}
		episode.emitted = true;
		publishPrivacySafeBrowserEvent("error", {
			severity: ["Minor", "Major", "Critical"].includes(definition.severity) ? definition.severity : "Minor",
			description: String(definition.description || "configured-error-state").slice(0, 500),
			...(taskSteps[currentStepIndex] ? { stepId: taskSteps[currentStepIndex].id } : {})
		});
	}
}

function installCompletionRule(): void
{
	if (!completionRule)
	{
		return;
	}
	if (completionRule.type === "Url")
	{
		checkUrlCompletion();
	}
	if (completionRule.type === "ElementClick")
	{
		completionClickListener = event =>
		{
			const selector = stringConfiguration("selector");
			const target = event.target instanceof Element ? event.target : null;
			if (selector && target && safeClosest(target, selector))
			{
				signalCompletion("ElementClick");
			}
		};
		document.addEventListener("click", completionClickListener, true);
	}
	if (completionRule.type === "ElementVisible")
	{
		const check = (): void =>
		{
			const selector = stringConfiguration("selector");
			const element = selector ? safeQuery(selector) : null;
			if (element && isElementVisible(element))
			{
				signalCompletion("ElementVisible");
			}
		};
		completionObserver = new MutationObserver(check);
		completionObserver.observe(document.documentElement, {
			childList: true,
			subtree: true,
			attributes: true,
			attributeFilter: ["class", "style", "hidden", "aria-hidden"]
		});
		check();
	}
}

function checkUrlCompletion(): void
{
	if (completionRule?.type !== "Url")
	{
		return;
	}
	if (matchesUrlCompletion(completionRule.configuration, location.origin, location.pathname))
	{
		signalCompletion("Url");
	}
}

function signalCompletion(rule: string): void
{
	// Reference recording must remain open for alternative paths until the
	// researcher explicitly finishes it, even if a normal completion rule fires.
	if (referenceMode)
	{
		return;
	}
	if (taskSteps.length > 0 && currentStepIndex < taskSteps.length)
	{
		return;
	}
	if (completionSent || !activeTaskExecutionId)
	{
		return;
	}
	completionSent = true;
	void sendMessage({
		type: "COMPLETION_SIGNAL",
		rule,
		sessionTaskExecutionId: activeTaskExecutionId,
		url: `${location.origin}${location.pathname}`,
		completedStepIds: taskSteps.length > 0 ? taskSteps.slice(0, currentStepIndex).map(step => step.id) : []
	});
	appendOverlayActivity(`completed:${rule}`);
}

async function finishReference(button: HTMLButtonElement, status: HTMLElement): Promise<void>
{
	if (completionSent || !activeTaskExecutionId)
	{
		return;
	}
	const completedCount = Math.min(taskSteps.length, currentStepIndex + (currentReferenceStepRecorded ? 1 : 0));
	if (taskSteps.length > 0 && completedCount < taskSteps.length)
	{
		status.textContent = "Спочатку зафіксуйте всі пункти еталона.";
		return;
	}
	button.disabled = true;
	button.textContent = "Зберігаємо еталон…";
	await semanticPublishTail;
	const response = await sendMessage({
		type: "COMPLETION_SIGNAL",
		rule: "ReferenceFinished",
		sessionTaskExecutionId: activeTaskExecutionId,
		url: `${location.origin}${location.pathname}`,
		completedStepIds: taskSteps.slice(0, completedCount).map(step => step.id)
	});
	if (response?.ok !== true || response.accepted === false)
	{
		button.disabled = false;
		button.textContent = "Завершити еталон";
		status.textContent = response?.error
			? `Не вдалося завершити еталон ${String(response.error)}`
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

function stringConfiguration(name: string): string
{
	const value = completionRule?.configuration?.[name];
	return typeof value === "string" ? value : "";
}

function safeClosest(element: Element, selector: string): Element | null
{
	try
	{
		return element.closest(selector);
	}
	catch
	{
		return null;
	}
}

function safeQuery(selector: string): Element | null
{
	try
	{
		return document.querySelector(selector);
	}
	catch
	{
		return null;
	}
}

function isElementVisible(element: Element): boolean
{
	return isElementVisiblyRendered(element);
}

function installStepOverlay(context: Record<string, unknown>): void
{
	const researcher = context.trackingMode !== "participant";
	overlayHost = document.createElement("div");
	overlayHost.dataset.cognitiveLoadOverlay = "true";
	Object.assign(overlayHost.style, {
		all: "initial",
		position: "fixed",
		zIndex: "2147483647",
		right: "12px",
		top: "12px",
		pointerEvents: "none"
	});
	const shadow = overlayHost.attachShadow({ mode: "closed" });
	const style = document.createElement("style");
	style.textContent = `:host{all:initial}section{pointer-events:auto;width:300px;max-height:70vh;overflow:auto;padding:12px;border-radius:10px;background:#201b18ed;color:#fff;font:13px/1.4 system-ui;box-shadow:0 8px 28px #0007}strong{display:block;color:#f4c95d;margin-right:24px}.meta{color:#cfc6bd;font-size:11px;margin:5px 0}.instruction{margin:10px 0;padding:9px;background:#ffffff12;border-radius:7px}.all{padding-left:20px}.all li{margin:4px 0}.all li.active{color:#f4c95d;font-weight:700}button{font:inherit;padding:7px 9px;color:#fff;border:1px solid #ffffff55;border-radius:6px;background:#a4512c;cursor:pointer}.collapse{float:right;padding:1px 7px;background:transparent}.actions{display:flex;gap:6px;flex-wrap:wrap}.secondary{background:#ffffff18}.status{margin-top:8px;font-size:12px}.debug{margin-top:8px;padding-top:7px;border-top:1px solid #ffffff33;color:#ddd}`;
	style.textContent += `[hidden]{display:none!important}section{width:460px;height:50vh;display:flex;flex-direction:column;gap:5px;overflow:hidden}section>strong,.actions,.meta,.instruction{flex-shrink:0}.instruction{margin:0;padding:7px;max-height:60px;overflow:auto}.all{margin:0;max-height:18%;min-height:28px;overflow:auto;flex-shrink:1}.debug{flex-shrink:0;font-size:11px;margin-top:auto}.debug ol{max-height:48px;overflow:auto;margin:3px 0}.status{font-size:11px;margin:0;max-height:36px;overflow:auto}[data-result-review]{min-height:0;overflow:auto;flex:1}.tabs{display:flex;gap:5px;margin:5px 0}.tabs button{flex:1}.tabs button[aria-selected=true],button[aria-pressed=true]{background:#a4512c;border-color:#f4c95d}.selection-row{display:flex;gap:5px;align-items:center;padding:5px;background:#ffffff12;margin:3px 0;border-radius:5px}.selection-row span{flex:1;overflow-wrap:anywhere}.selection-row button{padding:1px 6px}.result-tools{display:flex;gap:4px;flex-wrap:wrap}.result-tools button{font-size:12px;padding:5px}.review-footer{display:flex;gap:6px;margin-top:8px;position:sticky;bottom:0;background:#29221f;padding:5px 0}.review-footer button:last-child{margin-left:auto}input[type=search]{width:100%}section.collapsed{height:auto!important}.experiment-title{font-weight:600}`;
	style.textContent += `.collapse{position:absolute;right:12px;top:10px;width:25px!important;height:24px;margin:0!important}.overview{flex:0 1 28%;min-height:48px;overflow:auto}.overview .meta{margin:2px 0}.overview .all{max-height:65px;min-height:22px}.overview .instruction{max-height:40px;font-size:12px}[data-result-review]{flex:1 1 120px;min-height:90px}[data-result-review]:empty{display:none}.debug{max-height:65px;overflow:auto}.debug ol{max-height:35px}.tabs{position:sticky;top:0;background:#29221f;z-index:1;padding:0!important;margin:0!important}.tabs legend{font-size:12px}.tabs button{padding:5px}.review-footer{bottom:0}.result-tools{margin:5px 0}.result-tools+div{font-size:12px}p{margin:6px 0}`;
	style.textContent += `.status:empty{display:none}.review-footer button{font-size:12px;white-space:nowrap;padding:5px 7px}[data-result-review]{min-height:120px}.debug{max-height:45px}.debug ol{max-height:18px}.tabs legend{display:none}`;
	style.textContent += `[data-result-review].editing{display:flex;flex-direction:column;overflow:hidden;min-height:120px}.tabs{position:static;flex:none;border-bottom:1px solid #ffffff45!important;gap:0}.tabs button{border:0;border-radius:0;background:transparent!important;color:#cfc6bd;border-bottom:3px solid transparent;padding:7px 12px}.tabs button[aria-selected=true]{color:#f4c95d;border-bottom-color:#f4c95d;background:#ffffff08!important}.tabs button:focus-visible{outline:2px solid #f4c95d;outline-offset:-2px}.result-pane{display:flex;flex-direction:column;flex:1;min-height:0;overflow:hidden}.action-pane{flex:1;min-height:0;overflow:auto}.result-tools{flex:none;margin:5px 0}.result-scroll{flex:1;min-height:0;overflow:auto}.review-footer{position:static;flex:none;margin-top:4px}`;
	const panel = document.createElement("section");
	panel.classList.toggle("participant-panel", !researcher);
	panel.classList.toggle("reference-panel", researcher);
	style.textContent += `.reference-panel{height:auto;max-height:calc(100vh - 24px)}.reference-panel .overview{flex:0 0 auto;min-height:0;max-height:40vh}.reference-panel .overview .instruction{max-height:80px}.reference-panel .overview .all{max-height:140px;min-height:0}.reference-panel [data-result-review]{flex:0 1 auto;min-height:0;max-height:50vh;overflow:auto}.reference-panel [data-result-review]:empty{display:none}.reference-panel:has([data-result-review].editing:not(:empty)){height:65vh}.reference-panel [data-result-review].editing:not(:empty){flex:1;min-height:120px;overflow:hidden}`;
	style.textContent += `.selection-row.table-condition-row{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1.2fr) 28px;gap:7px;padding:10px;margin:8px 0;border:1px solid #ffffff25;border-radius:9px;background:#ffffff08}.table-condition-row .table-condition-label{grid-column:1/-1;font-size:12px;line-height:1.4;color:#f6eadf}.table-condition-row select,.table-condition-row .table-condition-value{box-sizing:border-box;min-width:0;width:100%;height:36px;padding:6px 9px;border:1px solid #8c776b;border-radius:6px;background:#fffaf6;color:#29221f;font:inherit;font-size:12px}.table-condition-row select{grid-column:1;grid-row:2}.table-condition-row .table-condition-value{grid-column:2;grid-row:2}.table-condition-row:has(.table-condition-value[hidden]) select{grid-column:1/3}.table-condition-row select:focus-visible,.table-condition-row .table-condition-value:focus-visible{outline:2px solid #f4c95d;outline-offset:2px}.table-condition-row [aria-invalid=true]{border-color:#d85555}.table-condition-row button{grid-column:3;grid-row:2;align-self:center;width:28px;height:28px;border-radius:6px}.table-condition-row span[role=status]{grid-column:1/-1;font-size:11px}`;
	const collapse = document.createElement("button");
	collapse.className = "collapse";
	collapse.textContent = "−";
	const title = document.createElement("strong");
	title.textContent = researcher ? "CognitiveLoad - запис еталона" : "CognitiveLoad - завдання";
	const meta = document.createElement("div");
	meta.className = "meta";
	const instruction = document.createElement("div");
	instruction.className = "instruction";
	const list = document.createElement("ol");
	list.className = "all";
	const actions = document.createElement("div");
	actions.className = "actions";
	const complete = document.createElement("button");
	complete.dataset.referenceCheckpoint = "true";
	complete.textContent = "Завершити пункт";
	const automatic = document.createElement("button");
	automatic.textContent = "Визначити автоматично";
	automatic.dataset.automaticResult = "true";
	const pause = document.createElement("button");
	pause.className = "secondary";
	pause.dataset.pauseReference = "true";
	const pauseStatus = document.createElement("div");
	pauseStatus.className = "meta";
	refreshPauseUi = () =>
	{
		const paused = referenceClock.has("manual") || referenceClock.has("review");
		pause.textContent = paused ? "▶" : "Ⅱ";
		pause.title = paused ? "Продовжити запис" : "Пауза запису";
		pause.setAttribute("aria-label", pause.title);
		if (debug.firstChild)
		{
			debug.firstChild.textContent = referenceClock.paused ? "Recording Ⅱ Paused · Gaze " : "Recording ● Active · Gaze ";
		}
		pauseStatus.textContent = `${(referenceClock.elapsed(performance.now()) / 1000).toFixed(1)} с активного часу · ${referenceClock.paused ? "Пауза" : "Запис триває"}`;
	};
	pause.addEventListener("click", () =>
	{
		if (referenceClock.has("manual") || referenceClock.has("review"))
		{
			setReferencePause("manual", false);
			setReferencePause("review", false);
			setReferencePause("panel", false);
		}
		else
		{
			setReferencePause("manual", true);
		}
	});
	const cancel = document.createElement("button");
	cancel.className = "secondary";
	cancel.textContent = "Скасувати запис";
	const alternative = document.createElement("button");
	alternative.className = "secondary";
	alternative.textContent = "+ Альтернативний шлях";
	alternative.hidden = true;
	const next = document.createElement("button");
	next.className = "secondary";
	next.textContent = "Наступний пункт";
	next.hidden = true;
	next.dataset.nextReferenceStep = "true";
	const status = document.createElement("div");
	status.className = "status";
	const review = document.createElement("div");
	review.dataset.resultReview = "true";
	const finish = document.createElement("button");
	finish.textContent = "Завершити еталон";
	finish.dataset.finishReference = "true";
	finish.disabled = currentStepIndex < taskSteps.length;
	const debug = document.createElement("div");
	debug.className = "debug";
	let reviewMode: "result" | "action" | "both" = "result";
	let reviewAction = "";
	const reviewSelected = new Map<string, Candidate>();
	const tableSelected: PickedCell[] = [];
	let checking = false;
	let generation = 0;
	let pendingScreen: ScreenModel | undefined;
	let stableSamples = 0;
	let matchingSamples = 0;
	let resultWasConfirmed = false;


	overlayActivity = document.createElement("ol");
	if (researcher)
	{
		debug.textContent = `Recording ● Active · Gaze `;
		overlayGazeStatus = document.createElement("span");
		overlayGazeStatus.textContent = "Unavailable";
		debug.append(overlayGazeStatus, overlayActivity);
	}
	const undo = document.createElement("button");
	undo.className = "secondary";
	undo.textContent = "↶";
	undo.title = "Прибрати останню записану дію";
	undo.setAttribute("aria-label", undo.title);
	undo.dataset.undoReference = "true";
	if (researcher)
	{
		actions.append(pause, undo, complete);
	}
	else
	{
		actions.append(complete);
	}
	const experimentTitle = document.createElement("div");
	experimentTitle.className = "experiment-title";
	experimentTitle.textContent = String(
		context.experimentTitle || context.experimentName || context.taskTitle || "Запис еталона");
	const overview = document.createElement("div");
	overview.className = "overview";
	overview.append(experimentTitle, meta, instruction, list);
	panel.append(collapse, title, overview, actions, status, review);
	if (researcher)
	{
		panel.addEventListener("pointerenter", () => setReferencePause("panel", true));
		panel.addEventListener("pointerleave", () => setReferencePause("panel", false));
	}
	if (!researcher)
	{
		style.textContent += `.participant-panel{height:65vh;max-height:calc(100vh - 24px);box-sizing:border-box}.participant-panel .overview{flex:1;min-height:0;display:flex;flex-direction:column;overflow:hidden}.participant-panel .instruction{flex:1;max-height:none;min-height:0;overflow:auto;white-space:pre-wrap}.participant-panel .overview:has(.all:not([hidden])) .instruction{flex:0 1 auto;max-height:35%}.participant-panel .all{flex:1;max-height:none;min-height:0;overflow:auto}.participant-panel .actions{order:5;flex:none}.participant-panel .status{order:3;flex:none}`;
		overlayActivity!.hidden = true;
		developerGazeEnabled = false;
	}
	shadow.append(style, panel);
	makePanelMovable(overlayHost, panel, title, active =>
	{
		if (researcher)
		{
			setReferencePause("panel-resize", active);
		}
	});
	mountOverlayForDocumentLifecycle();

	const render = (): void =>
	{
		cancelResultPicker?.();
		generation += 1;
		pendingScreen = undefined;
		stableSamples = 0;
		matchingSamples = 0;
		resultWasConfirmed = false;
		const step = taskSteps[currentStepIndex];
		const displayedStep = Math.min(taskSteps.length, currentStepIndex + 1);
		meta.textContent = researcher
			? `Пункт ${displayedStep} із ${taskSteps.length} · Path ${currentPathIndex}`
			: `Пункт ${displayedStep} із ${taskSteps.length}`;
		instruction.textContent = step?.instruction ?? (researcher
			? "Усі пункти зафіксовано. Натисніть «Завершити еталон»."
			: "Усі пункти виконано. Зберігаємо результат і повертаємося на сторінку учасника…");
		list.hidden = !researcher && instructionMode !== "FullTask";
		list.replaceChildren(...taskSteps.map((item, index) =>
		{
			const li = document.createElement("li");
			li.textContent = item.instruction;
			if (index < currentStepIndex)
			{
				li.textContent = "✓ " + item.instruction;
			}
			if (index === currentStepIndex)
			{
				li.className = "active";
			}
			return li;
		}));
		complete.disabled = !step;
		currentReferenceStepRecorded = false;
		finish.disabled = currentStepIndex < taskSteps.length;
		alternative.hidden = true;
		next.hidden = true;
		finish.hidden = true;
		status.textContent = researcher
			? step ? "Виконайте пункт на сайті та зафіксуйте правильний стан." : "Запис готовий до збереження."
			: "Виконайте дії та натисніть «Завершити пункт».";
		review.replaceChildren();
		reviewMode = "result";
		reviewAction = "";
		reviewSelected.clear();
		tableSelected.length = 0;
		stepStartState = researcher ? (restoredBaseline ? Promise.resolve(restoredBaseline) : captureVerificationState(
			document, true)) : undefined;
		restoredBaseline = undefined;
		stepMeaningfulActions = restoredActionKeys.map(targetKey => ({ targetKey }));
		restoredActionKeys = [];
		stepStartedAt = performance.now();
		referenceClock.clear(stepStartedAt);
		if (restoredReferenceTiming?.policy === "active-reference-v2")
		{
			const timing = restoredReferenceTiming;
			referenceClock.restore(stepStartedAt, timing.activeMs + (timing.paused ? 0 : Math.max(0, Date.now() - timing.savedAt)), timing.paused);
			restoredReferenceTiming = undefined;
		}
		refreshPauseUi?.();

		awaitingAlternativePathStart = false;
		alternative.textContent = "+ Альтернативний шлях";
	};
	render();
	if (referenceMode)
	{
		if (referenceProgressTimer !== undefined) window.clearInterval(referenceProgressTimer);
		referenceProgressTimer = window.setInterval(() =>
		{
			if (tracker && currentStepIndex < taskSteps.length) void persistTaskStepProgress(true);
			refreshPauseUi?.();
		}, 1000);
	}

	const collapsedVisibility = new Map<HTMLElement, boolean>();
	collapse.addEventListener("click", () =>
	{
		const collapsed = panel.classList.toggle("collapsed");
		for (const child of Array.from(panel.children))
			if (child !== collapse && child !== title)
			{
				const element = child as HTMLElement;
				if (collapsed)
				{
					collapsedVisibility.set(element, element.hidden);
					element.hidden = true;
				}
				else
				{
					element.hidden = collapsedVisibility.get(element) ?? false;
				}
			}
		collapse.textContent = collapsed ? "+" : "−";
	});
	cancel.addEventListener("click", () =>
	{
		publishPrivacySafeBrowserEvent("state-changed", {
			kind: "reference-recording-cancelled",
			stepId: taskSteps[currentStepIndex]?.id,
			pathIndex: currentPathIndex
		});
		status.textContent = "Запис цього шляху скасовано.";
	});
	const check = async (manual: boolean, autoSelect = false): Promise<void> =>
	{
		const step = taskSteps[currentStepIndex];
		if (!step || !tracker || checking || currentReferenceStepRecorded)
		{
			return;
		}
		if (!manual && (researcher || document.visibilityState === "hidden" || performance.now() - lastWorkingActionAt < 250))
		{
			return;
		}
		if (researcher)
		{
			setReferencePause("review", true);
		}
		checking = true;
		complete.disabled = true;
		status.textContent = researcher ? "Готуємо умови завершення…" : "Перевіряємо результат…";
		const attemptGeneration = generation;
		const stillCurrent = () => !!tracker && generation === attemptGeneration && taskSteps[currentStepIndex]?.id === step.id && panel.isConnected;
		try
		{
			// Let the button feedback paint before expensive DOM reads.
			await new Promise(resolve => setTimeout(resolve, 50));
			// Require fresh confirmation before advancing a participant.
			const settleDelay = 600 - (performance.now() - lastWorkingActionAt);
			if (researcher && settleDelay > 0)
			{
				await new Promise(resolve => setTimeout(resolve, settleDelay));
			}
			let after = await captureVerificationState(document, researcher || !/"version"\s*:\s*3/.test(step.completionSignatureJson || ""), step.completionSignatureJson);
			if (researcher)
			{
				// Learn a settled reference, not the frame between a click and render.
				for (let attempt = 0; attempt < 6; attempt++)
				{
					await new Promise(resolve => setTimeout(resolve, 250));
					if (!stillCurrent())
					{
						return;
					}
					const candidate = await captureVerificationState(document, true);
					const settled = candidate.ready && candidate.screen && after.screen
						&& screenSimilarity(candidate.screen, after.screen) >= .94
						&& screenSimilarity(after.screen, candidate.screen) >= .94;
					after = candidate;
					if (settled)
					{
						break;
					}
				}
			}
			await actionHashTail;
			if (!stillCurrent())
			{
				return;
			}
			const actionKeys = stepMeaningfulActions.map(x => x.targetKey).filter(
				(x): x is string => typeof x === "string").slice(-100);
			if (researcher)
			{
				const before = await stepStartState!;
				if (!stillCurrent() || !before.screen || !after.screen)
				{
					return;
				}
				if (!after.ready || after.truncated)
				{
					status.textContent = "Сторінка ще завантажується або дані неповні. Повторіть перевірку після завантаження.";
					return;
				}
				const referenceDuration = referenceClock.elapsed(performance.now());
				const resultObservedAt = new Date().toISOString();
				const recordedActions = stepMeaningfulActions.slice(-1000).map(x => ({ ...x }));
				const selected = reviewSelected;
				const choices = document.createElement("div");
				choices.style.cssText = "max-height:240px;overflow:auto;text-align:left";
				const hint = document.createElement("p");
				hint.textContent = "Позначте лише ознаки, які доводять правильний результат цього пункту. Усі вибрані умови мають виконуватись одночасно. Після перезавантаження перевірте їх повторно.";
				const save = document.createElement("button");
				save.textContent = "Підтвердити завершення";
				save.dataset.confirmResult = "true";
				save.disabled = true;
				const search = document.createElement("input");
				search.type = "search";
				search.placeholder = "Пошук елементів за назвою або ознакою";
				search.setAttribute("aria-label", "Пошук ознак результату");
				search.dataset.resultSearch = "true";
				search.style.cssText = "box-sizing:border-box;width:100%;padding:8px;margin:6px 0;font:inherit;color:#fff;background:#ffffff15;border:1px solid #ffffff55;border-radius:6px";
				const searchCount = document.createElement("div");
				searchCount.className = "meta";
				searchCount.setAttribute("aria-live", "polite");
				const rows: Array<{
					element: HTMLElement;
					label: string
				}> = [];
				const filter = () =>
				{
					let count = 0;
					for (const row of rows)
					{
						const match = matchesResultSearch(row.label, search.value);
						row.element.style.display = match ? "block" : "none";
						if (match)
						{
							count++;
						}
					}
					searchCount.textContent = `Знайдено ${count}. Вибрано ${selected.size}.` + (count ? "" : " Спробуйте іншу назву або виберіть елемент на сторінці.");
				};
				let mode: "result" | "action" | "both" = reviewMode;
				const modeField = document.createElement("fieldset");
				modeField.style.cssText = "border:0;padding:0;margin:8px 0";
				const legend = document.createElement("legend");
				legend.textContent = "Що підтверджує виконання?";
				modeField.append(legend);
				const resultArea = document.createElement("div");
				resultArea.className = "result-pane";
				resultArea.setAttribute("role", "tabpanel");
				resultArea.id = "result-tab-panel";
				const actionArea = document.createElement("div");
				actionArea.className = "action-pane";
				actionArea.setAttribute("role", "tabpanel");
				actionArea.id = "action-tab-panel";
				const actionHint = document.createElement("p");
				actionHint.textContent = "Виберіть потрібне натискання з дій цього пункту. Це підтверджує активацію кнопки, а не фактичний друк або завантаження.";
				const actionChoice = document.createElement("select");
				actionChoice.setAttribute("aria-label", "Обов’язкова дія");
				actionChoice.dataset.actionCondition = "true";
				actionChoice.style.cssText = "width:100%;padding:8px;box-sizing:border-box;font:inherit";
				const placeholder = document.createElement("option");
				placeholder.value = "";
				placeholder.textContent = "Оберіть виконану дію";
				actionChoice.append(placeholder);
				for (const key of [...new Set(actionKeys)])
				{
					const label = actionLabels.get(key);
					if (!label)
					{
						continue;
					}
					const option = document.createElement("option");
					option.value = key;
					option.textContent = label;
					actionChoice.append(option);
				}
				actionChoice.value = reviewAction;
				const actionEmpty = document.createElement("p");
				actionEmpty.textContent = "Якщо потрібної дії немає натисніть «Продовжити запис», виконайте її на сайті й знову відкрийте налаштування завершення.";
				actionArea.append(actionHint, actionChoice, actionEmpty);
				const selectedList = document.createElement("div");
				selectedList.dataset.selectedResults = "true";
				const checkboxes = new Map<string, HTMLInputElement>();
				const cellDrafts = new Map<PickedCell, { operator: TableOperator; operand: string; revision: number; valid: boolean }>();
				let comparisonRevision = 0;
				const resultCount = () => selected.size + tableSelected.length;
				const canSave = () => (resultCount() > 0 || !!actionChoice.value) && resultCount() <= 100
					&& tableSelected.every(cell => cellDrafts.get(cell)?.valid !== false);
				const updateMode = () =>
				{
					reviewMode = mode;
					reviewAction = actionChoice.value;
					resultArea.hidden = mode === "action";
					actionArea.hidden = mode !== "action";
					save.disabled = !canSave();
					selectedList.replaceChildren();
					if (!resultCount())
					{
						selectedList.textContent = "Ознак результату ще немає. Виберіть їх на сторінці або визначте автоматично.";
					}
					for (const [id, item] of selected)
					{
						const row = document.createElement("div");
						row.className = "selection-row";
						const text = document.createElement("span");
						text.textContent = item.label;
						const remove = document.createElement("button");
						remove.textContent = "×";
						remove.title = "Прибрати умову";
						remove.addEventListener("click", () =>
						{
							selected.delete(id);
							updateMode();
							filter();
						});
						row.append(text, remove);
						selectedList.append(row);
					}
					const rowIds = new Map<Element, number>();
					for (const item of tableSelected)
					{
						if (!rowIds.has(item.row))
						{
							rowIds.set(item.row, rowIds.size + 1);
						}
						const row = document.createElement("div");
						row.className = "selection-row";
						const label = document.createElement("span");
						label.textContent = `Група рядка ${rowIds.get(item.row)} · ${item.columnLabel}`;
						row.classList.add("table-condition-row");
						label.className = "table-condition-label";
						const draft = cellDrafts.get(item);
						const comparison = document.createElement("select");
						comparison.dataset.tableComparison = "true";
						comparison.setAttribute("aria-label", `Умова для ${item.columnLabel}`);
						for (const [value, text] of [["equals", "Дорівнює"], ["not-empty", "Не пусто"], ["empty", "Пусто"],
							["starts-with", "Починається з"], ["ends-with", "Закінчується на"], ["length-equals", "Довжина дорівнює"]])
						{
							const option = document.createElement("option");
							option.value = value;
							option.textContent = text;
							comparison.append(option);
						}
						comparison.value = draft?.operator ?? item.operator ?? "equals";
						const operand = document.createElement("input");
						operand.dataset.tableOperand = "true";
						operand.className = "table-condition-value";
						operand.value = draft?.operand ?? item.operand ?? item.text;
						operand.title = "Зайві пробіли прибираються; довжина рахується в символах після цього.";
						const error = document.createElement("span");
						error.style.cssText = "flex-basis:100%;color:#ffb4b4";
						error.setAttribute("role", "status");
						const displayOperand = () =>
						{
							operand.hidden = ["not-empty", "empty"].includes(comparison.value);
							operand.type = comparison.value === "length-equals" ? "number" : "text";
							operand.min = "0"; operand.max = "4096"; operand.step = "1";
							operand.setAttribute("aria-label", comparison.value === "length-equals" ? "Кількість символів" : "Текст для порівняння");
						};
						displayOperand();
						const changeComparison = async () =>
						{
							const revision = ++comparisonRevision;
							const draft = { operator: comparison.value as TableOperator, operand: operand.value, revision, valid: false };
							cellDrafts.set(item, draft);
							save.disabled = true;
							try
							{
								const configured = { ...item };
								await configureTableCell(configured, draft.operator, draft.operand);
								if (cellDrafts.get(item)?.revision !== revision) return;
								Object.assign(item, configured);
								draft.valid = true;
								error.textContent = "";
							}
							catch (reason)
							{
								if (cellDrafts.get(item)?.revision !== revision) return;
								error.textContent = reason instanceof Error ? reason.message : "Перевірте умову.";
							}
							operand.setAttribute("aria-invalid", String(!draft.valid));
							save.disabled = !canSave();
						};
						comparison.addEventListener("change", () =>
						{
							operand.type = "text";
							operand.value = comparison.value === "length-equals" ? String(Array.from(item.text).length) : item.text;
							displayOperand();
							void changeComparison();
						});
						operand.addEventListener("input", () => { void changeComparison(); });
						const remove = document.createElement("button");
						remove.textContent = "×";
						remove.title = "Прибрати клітинку";
						remove.onclick = () =>
						{
							tableSelected.splice(tableSelected.indexOf(item), 1);
							updateMode();
						};
						row.append(label, comparison, operand, remove, error);
						selectedList.append(row);
					}
					for (const [id, box] of checkboxes)
						box.checked = selected.has(id);
					for (const tab of Array.from(modeField.querySelectorAll<HTMLButtonElement>("button")))
					{
						tab.setAttribute("aria-selected", String(tab.value === mode));
						tab.tabIndex = tab.value === mode ? 0 : -1;
						tab.textContent = tab.value === "action" ? `Дія${actionChoice.value ? " · 1" : ""}` : `Результат${resultCount() ? ` · ${resultCount()}` : ""}`;
					}
				};
				modeField.className = "tabs";
				modeField.setAttribute("role", "tablist");
				legend.textContent = "Завершити пункт";
				for (const [value, label] of [["action", "Дія"], ["result", "Результат"]] as const)
				{
					const tab = document.createElement("button");
					tab.type = "button";
					tab.value = value;
					tab.textContent = label;
					tab.className = "secondary";
					tab.setAttribute("role", "tab");
					tab.dataset.completionMode = value;
					tab.id = `${value}-tab`;
					tab.setAttribute("aria-controls", `${value}-tab-panel`);
					(value === "action" ? actionArea : resultArea).setAttribute("aria-labelledby", tab.id);
					tab.addEventListener("keydown", event =>
					{
						if (!["ArrowLeft", "ArrowRight", "Home", "End"].includes(event.key))
						{
							return;
						}
						event.preventDefault();
						mode = event.key === "Home" ? "action" : event.key === "End" ? "result" : mode === "action" ? "result" : "action";
						updateMode();
						modeField.querySelector<HTMLButtonElement>(`[value=${mode}]`)?.focus();
					});
					tab.addEventListener("click", () =>
					{
						mode = value;
						updateMode();
					});
					modeField.append(tab);
				}
				actionChoice.addEventListener("change", updateMode);
				const makeRule = (): ResultRule => ({
					version: 2,
					origin: after.origin,
					pageIdentity: after.pageIdentity,
					reviewed: true,
					mode: actionChoice.value ? resultCount() ? "both" : "action" : "result",
					actions: actionChoice.value ? [actionChoice.value] : [],
					tables: tableRules(tableSelected),
					assertions: [...selected.values()].map(({ key, property, value }) => ({
						key,
						property,
						value
					}))
				});
				const added = new Set<string>();
				const recommended = autoSelect ? recommendResults(before, after) : [];
				const add = (items: Candidate[]) =>
				{
					for (const item of items)
					{
						const id = `${item.key}:${item.property}`;
						if (added.has(id))
						{
							continue;
						}
						added.add(id);
						const row = document.createElement("label");
						row.style.display = "block";
						const checkbox = document.createElement("input");
						checkbox.type = "checkbox";
						if (recommended.some(x => x.key === item.key && x.property === item.property))
						{
							checkbox.checked = true;
							selected.set(id, item);
							save.disabled = false;
						}
						checkbox.dataset.resultCondition = "true";
						checkboxes.set(id, checkbox);
						checkbox.checked = selected.has(id);
						checkbox.addEventListener("change", () =>
						{
							if (checkbox.checked)
							{
								selected.set(id, item);
							}
							else
							{
								selected.delete(id);
							}
							updateMode();
							filter();
						});
						row.append(checkbox, document.createTextNode(item.label));
						choices.append(row);
						rows.push({
							element: row,
							label: item.label
						});
					}
				};
				if (autoSelect)
				{
					for (const item of recommended)
						selected.set(`${item.key}:${item.property}`, item);
				}
				filter();
				search.addEventListener("input", () =>
				{
					add(resultCandidates(after));
					filter();
				});
				const all = document.createElement("button");
				all.className = "secondary";
				all.textContent = "Вибрати вручну";
				all.dataset.allResultConditions = "true";
				const manualArea = document.createElement("div");
				manualArea.hidden = true;
				manualArea.append(search, searchCount, choices);
				all.addEventListener("click", () =>
				{
					manualArea.hidden = !manualArea.hidden;
					if (!manualArea.hidden)
					{
						add(resultCandidates(after));
						filter();
					}
				});
				const pick = document.createElement("button");
				pick.className = "secondary";
				pick.textContent = "Вибрати на сторінці";
				pick.setAttribute("aria-pressed", "false");
				const tablePick = document.createElement("button");
				tablePick.className = "secondary";
				tablePick.textContent = "Вибрати в режимі таблиці";
				tablePick.dataset.tablePicker = "true";
				tablePick.setAttribute("aria-pressed", "false");
				const startPicker = (tableMode: boolean) =>
				{
					const activeButton = tableMode ? tablePick : pick;
					const wasPicking = activeButton.getAttribute("aria-pressed") === "true";
					cancelResultPicker?.();
					if (wasPicking)
					{
						return;
					}
					activeButton.setAttribute("aria-pressed", "true");
					status.textContent = "Натисніть потрібний елемент. Цей клік не виконає дію сайту і не потрапить у метрики. Escape - скасувати.";
					const cleanup = () =>
					{
						window.removeEventListener("click", choose, true);
						window.removeEventListener("keydown", escape, true);
						cancelResultPicker = undefined;
						activeButton.setAttribute("aria-pressed", "false");
					};
					const escape = (event: KeyboardEvent) =>
					{
						if (event.key === "Escape")
						{
							cleanup();
						}
					};
					const choose = (event: MouseEvent) =>
					{
						if (event.composedPath().some(x => x instanceof Element && x.hasAttribute("data-cognitive-load-overlay")))
						{
							return;
						}
						event.preventDefault();
						event.stopImmediatePropagation();
						const target = event.composedPath().find(x => x instanceof Element) as Element | undefined;
						if (!target)
						{
							return;
						}
						if (tableMode)
						{
							void pickTableCell(target).then(cell =>
							{
								if (!stillCurrent() || !cell)
								{
									status.textContent = "Не вдалося визначити колонку й рядок. Виберіть клітинку всередині таблиці.";
									return;
								}
								const old = tableSelected.findIndex(
									x => x.table === cell.table && x.row === cell.row && x.column === cell.column);
								if (old >= 0)
								{
									tableSelected[old] = cell;
								}
								else
								{
									tableSelected.push(cell);
								}
								updateMode();
								status.textContent = "Клітинку додано. Клітинки однієї групи мають бути в одному рядку. Escape - завершити вибір.";
							});
							return;
						}
						void captureVerificationState(document, true).then(async current =>
						{
							after = current;
							return elementCandidates(target, current);
						}).then(items =>
						{
							if (!stillCurrent())
							{
								return;
							}
							const first = items[0];
							const chosen = first ? items.filter(
								x => x.key === first.key && (x.property === "visible" && x.value === true || x.property === "text" || x.property === "selected" && x.value === true || x.property === "loaded" && x.value === true)) : [];
							for (const item of chosen)
								selected.set(`${item.key}:${item.property}`, item);
							updateMode();
							filter();
							status.textContent = chosen.length ? "Ознаки додано. Можна вибрати ще елемент або натиснути Escape." : "Елемент не має однозначних ознак. Виберіть його підпис, контейнер зі стабільним ID або інший доказ результату.";
						});
					};
					cancelResultPicker = cleanup;
					window.addEventListener("click", choose, true);
					window.addEventListener("keydown", escape, true);
				};
				pick.onclick = () => startPicker(false);
				tablePick.onclick = () => startPicker(true);
				save.addEventListener("click", async () =>
				{
					if (!stillCurrent() || !canSave() || currentReferenceStepRecorded)
					{
						return;
					}
					cancelResultPicker?.();
					save.disabled = true;
					const rule = makeRule();
					const json = JSON.stringify(rule);
					// Re-read twice a stale or transient result cannot become a confirmed reference.
					for (let attempt = 0; attempt < 2; attempt++)
					{
						await new Promise(resolve => setTimeout(resolve, 300));
						const current = await captureVerificationState(document, true, json);
						if (!stillCurrent())
						{
							return;
						}
						if (evaluateResult(current, json, actionKeys) !== "matched")
						{
							status.textContent = "Вибрані умови вже не підтверджуються. Повторно визначте ознаки результату.";
							save.disabled = false;
							return;
						}
					}
					publishPrivacySafeBrowserEvent("state-changed", {
						kind: "reference-step-checkpoint",
						stepId: step.id,
						pathIndex: currentPathIndex,
						before: {
							...before,
							tables: undefined,
							observations: before.observations.filter(x => rule.assertions.some(a => a.key === x.key)).slice(
								0, 500)
						},
						after: {
							...after,
							tables: undefined,
							observations: after.observations.filter(x => rule.assertions.some(a => a.key === x.key)).slice(
								0, 500)
						},
						semanticActions: recordedActions,
						resultObservedAt,
						durationMs: referenceDuration,
						timingPolicy: "active-reference-v2",
						detectedSignature: {
							rule,
							summary: "reviewed-result-v2"
						}
					});
					status.textContent = `Еталонний шлях #${currentPathIndex} записано з підтвердженими умовами результату.`;
					alternative.hidden = false;
					next.hidden = currentStepIndex + 1 >= taskSteps.length;
					finish.hidden = currentStepIndex + 1 < taskSteps.length;
					currentReferenceStepRecorded = true;
					complete.disabled = true;
					finish.disabled = currentStepIndex + 1 < taskSteps.length;
					const confirmed = document.createElement("p");
					confirmed.textContent = "✓ Пункт підтверджено";
					const summary = document.createElement("div");
					if (actionChoice.value)
					{
						const line = document.createElement("p");
						line.textContent = "Дія " + actionChoice.selectedOptions[0].textContent;
						summary.append(line);
					}
					for (const item of [...selected.values(), ...tableSelected])
					{
						const line = document.createElement("div");
						line.textContent = item.label;
						summary.append(line);
					}
					review.classList.remove("editing");
					review.replaceChildren(confirmed, summary, next, finish, alternative);
				});
				const testRule = document.createElement("button");
				testRule.className = "secondary";
				testRule.textContent = "Перевірити умови";
				testRule.addEventListener("click", async () =>
				{
					if (!canSave())
					{
						status.textContent = "Спочатку виберіть умови.";
						return;
					}
					const rule = makeRule();
					const outcome = evaluateResult(await captureVerificationState(document, true, JSON.stringify(rule)), JSON.stringify(rule),
						actionKeys);
					if (!stillCurrent())
					{
						return;
					}
					status.textContent = outcome === "matched" ? "Умови виконані. Якщо це неправильний стан, уточніть критерії - вони ще недостатні."
						: outcome === "not-matched" ? "Умови не виконані. Для запису поверніть сайт у правильний стан."
							: "Перевірка невизначена бракує однозначних даних. Це не помилка учасника.";
				});
				hint.textContent += " Перевірте також схожий неправильний стан кнопкою перевірки; перед записом поверніться до правильного результату.";
				const tools = document.createElement("div");
				tools.className = "result-tools";
				tools.append(pick, tablePick, automatic, all);
				automatic.onclick = () =>
				{
					for (const item of recommendResults(before, after))
						selected.set(`${item.key}:${item.property}`, item);
					updateMode();
					filter();
				};
				const resultNote = document.createElement("p");
				resultNote.textContent = "Усі вибрані умови мають виконуватись одночасно.";
				const resultScroll = document.createElement("div");
				resultScroll.className = "result-scroll";
				resultScroll.append(selectedList, resultNote, manualArea);
				resultArea.append(tools, resultScroll);
				const footer = document.createElement("div");
				footer.className = "review-footer";
				footer.append(testRule, save);
				review.classList.add("editing");
				review.replaceChildren(modeField, actionArea, resultArea, footer);
				updateMode();
				status.textContent = "";
				return;
			}
			if (!after.ready || !after.screen)
			{
				pendingScreen = undefined;
				stableSamples = 0;
				matchingSamples = 0;
				resultWasConfirmed = false;
				return;
			}
			stableSamples = pendingScreen && screenSimilarity(pendingScreen, after.screen) >= .94
				&& screenSimilarity(after.screen, pendingScreen) >= .94 ? stableSamples + 1 : 1;
			pendingScreen = after.screen;
			const evidence = evaluateAutomaticJson(step.completionSignatureJson, after.origin, after.screen, actionKeys);
			const outcome = evidence?.outcome ?? evaluateResult(after, step.completionSignatureJson, actionKeys);
			matchingSamples = outcome === "matched" ? matchingSamples + 1 : 0;
			if (outcome !== "matched")
			{
				resultWasConfirmed = false;
			}
			if (!stillCurrent())
			{
				return;
			}
			if (matchingSamples >= 2 && stableSamples >= 2 && !resultWasConfirmed)
			{
				resultWasConfirmed = true;
				publishPrivacySafeBrowserEvent("result-confirmed", {
					stepId: step.id,
					durationMs: Math.max(0, performance.now() - stepStartedAt)
				});
			}
			if (outcome === "matched")
			{
				if (!manual)
				{
					return;
				}
				if (matchingSamples < 2 || stableSamples < 2)
				{
					await new Promise(resolve => setTimeout(resolve, 300));
					const confirmed = await captureVerificationState(document, !evidence, step.completionSignatureJson);
					if (!stillCurrent() || !confirmed.ready || !confirmed.screen
						|| (evaluateAutomaticJson(step.completionSignatureJson, confirmed.origin, confirmed.screen,
							actionKeys)?.outcome
							?? evaluateResult(confirmed, step.completionSignatureJson, actionKeys)) !== "matched")
					{
						if (stillCurrent())
						{
							status.textContent = "Результат змінився під час перевірки. Повторно натисніть «Завершити пункт», коли сторінка буде готова.";
						}
						return;
					}
					matchingSamples = 2;
					stableSamples = 2;
				}
				if (matchingSamples < 2 || stableSamples < 2)
				{
					return;
				}
				if (!resultWasConfirmed)
				{
					resultWasConfirmed = true;
					publishPrivacySafeBrowserEvent("result-confirmed", {
						stepId: step.id,
						durationMs: Math.max(0, performance.now() - stepStartedAt)
					});
				}
				publishPrivacySafeBrowserEvent("state-changed", {
					kind: "participant-step-completed",
					stepId: step.id,
					durationMs: Math.max(0, performance.now() - stepStartedAt),
					verificationMethod: evidence?.method ?? "reviewed-assertions",
					verificationScore: evidence?.score ?? 1,
					semanticActions: stepMeaningfulActions.slice(-1000)
				});
				status.textContent = "Пункт завершено.";
				// Flush the proof before signalling the final task completion.
				await semanticPublishTail;
				if (stillCurrent())
				{
					await advanceStep(render);
				}
			}
			else if (manual)
			{
				let second: ReturnType<typeof evaluateResult> = "inconclusive";
				if (!evidence && outcome === "not-matched")
				{
					await new Promise(resolve => setTimeout(resolve, 300));
					const checked = await captureVerificationState(document, true, step.completionSignatureJson);
					if (!stillCurrent())
					{
						return;
					}
					second = evaluateResult(checked, step.completionSignatureJson, actionKeys);
				}
				if (confirmedStepFailure(manual, !!evidence, outcome, second))
				{
					publishPrivacySafeBrowserEvent("error", {
						kind: "failed-completion-attempt",
						stepId: step.id,
						severity: "Minor",
						errorType: "step-validation",
						description: "Explicit completion rejected by reviewed criteria twice"
					});
					status.textContent = "Завдання не виконане.";
				}
				else
				{
					publishPrivacySafeBrowserEvent("state-changed", {
						kind: "verification-unconfirmed",
						stepId: step.id
					});
					status.textContent = "Завдання не виконане.";
				}
			}
		}
		catch
		{
			if (stillCurrent() && manual)
			{
				status.textContent = "Стан поки недоступний. Після завантаження сторінки знову натисніть «Завершити пункт». Помилку не зараховано.";
			}
		}
		finally
		{
			checking = false;
			if (panel.isConnected)
			{
				complete.disabled = !taskSteps[currentStepIndex] || currentReferenceStepRecorded;
			}
		}
	};
	undo.addEventListener("click", async () =>
	{
		if (currentReferenceStepRecorded)
		{
			status.textContent = "Пункт уже підтверджено. Додайте альтернативний шлях.";
			return;
		}
		await actionHashTail;
		const removed = stepMeaningfulActions.pop();
		if (!removed)
		{
			status.textContent = "Немає записаних дій для скасування.";
			return;
		}
		cancelResultPicker?.();
		generation++;
		if (reviewAction === removed.targetKey)
		{
			reviewAction = "";
		}
		review.replaceChildren();
		await persistTaskStepProgress(true);
		status.textContent = "Останню дію прибрано з еталонного шляху. Стан самого сайту не змінено.";
		appendOverlayActivity("↶ Дію прибрано з еталона");
	});
	complete.addEventListener("click", () =>
	{
		void check(true);
	});

	// Participant verification is explicitly requested; no full-page polling while working.
	alternative.addEventListener("click", () =>
	{
		if (!awaitingAlternativePathStart)
		{
			awaitingAlternativePathStart = true;
			alternative.textContent = "Почати альтернативний шлях";
			status.textContent = "Поверніть сайт до початкового стану цього пункту, потім натисніть «Почати альтернативний шлях».";
			next.hidden = true;
			return;
		}
		generation += 1;
		currentPathIndex += 1;
		currentReferenceStepRecorded = false;
		finish.disabled = true;
		void persistTaskStepProgress();
		complete.disabled = false;
		review.replaceChildren();
		reviewMode = "result";
		reviewAction = "";
		reviewSelected.clear();
		tableSelected.length = 0;
		stepStartState = captureVerificationState(document, true);
		stepMeaningfulActions = [];
		stepStartedAt = performance.now();
		referenceClock.clear(stepStartedAt);
		refreshPauseUi?.();
		awaitingAlternativePathStart = false;
		alternative.textContent = "+ Альтернативний шлях";
		alternative.hidden = true;
		next.hidden = true;
		status.textContent = "Альтернативний шлях записується. Виконайте пункт і зафіксуйте правильний стан.";
		meta.textContent = `Пункт ${Math.min(taskSteps.length, currentStepIndex + 1)} із ${taskSteps.length} · Path ${currentPathIndex}`;
	});
	next.addEventListener("click", () =>
	{
		currentPathIndex = 1;
		next.disabled = true;
		void advanceStep(render).finally(() =>
		{
			next.disabled = false;
		});
	});
	finish.addEventListener("click", () =>
	{
		void finishReference(finish, status);
	});

	{
		gazePoint = document.createElement("div");
		Object.assign(gazePoint.style, {
			display: "none",
			position: "fixed",
			width: "12px",
			height: "12px",
			margin: "-6px",
			borderRadius: "50%",
			background: "#ff4f64",
			boxShadow: "0 0 0 3px #fff8",
			pointerEvents: "none"
		});
		gazePoint.dataset.gazePoint = "true";
		gazePoint.style.zIndex = "2147483647";
		shadow.append(gazePoint);
		if (!researcher)
		{
			void chrome.storage?.local?.get(["participantDeveloperGaze", "participantDeveloperEvents"]).then(saved =>
			{
				if (!panel.isConnected)
				{
					return;
				}
				for (const [selector, key] of [["[data-developer-gaze]", "participantDeveloperGaze"], ["[data-developer-events]", "participantDeveloperEvents"]])
				{
					const box = shadow.querySelector<HTMLInputElement>(selector);
					if (box && saved[key] === true)
					{
						box.checked = true;
						box.dispatchEvent(new Event("change"));
					}
				}
			}).catch(() =>
			{
			});
		}
	}
}

async function advanceStep(render: () => void): Promise<void>
{
	if (stepAdvanceInFlight || currentStepIndex >= taskSteps.length)
	{
		return;
	}
	stepAdvanceInFlight = true;
	try
	{
		currentStepIndex = Math.min(taskSteps.length, currentStepIndex + 1);
		await persistTaskStepProgress();
		render();
		if (currentStepIndex >= taskSteps.length)
		{
			signalCompletion("TaskSteps");
			if (overlayActivity)
			{
				appendOverlayActivity("all-steps-completed");
			}
		}
	}
	finally
	{
		stepAdvanceInFlight = false;
	}
}

async function persistTaskStepProgress(includeEvidence = false): Promise<void>
{
	if (includeEvidence && stepAdvanceInFlight) return;
	if (!activeTaskExecutionId || taskSteps.length === 0)
	{
		return;
	}
	const index = currentStepIndex;
	const execution = activeTaskExecutionId;
	const baseline = includeEvidence ? await stepStartState : undefined;
	if (currentStepIndex !== index || activeTaskExecutionId !== execution)
	{
		return;
	}
	await sendMessage({
		...(referenceMode ? { referenceTiming: { policy: "active-reference-v2", activeMs: includeEvidence ? referenceClock.elapsed(performance.now()) : 0,
			savedAt: Date.now(), paused: includeEvidence && referenceClock.paused } } : {}),
		...(baseline ? {
			automaticBaseline: baseline,
			automaticActions: stepMeaningfulActions.map(x => x.targetKey).filter(x => typeof x === "string").slice(-100)
		} : {}),
		type: "UPDATE_TASK_STEP_PROGRESS",
		sessionTaskExecutionId: activeTaskExecutionId,
		currentStepIndex,
		currentPathIndex
	});
}

function isTaskStepProgress(value: unknown, sessionTaskExecutionId: string, stepCount: number): value is import("./state").TaskStepProgress
{
	if (!value || typeof value !== "object")
	{
		return false;
	}
	const progress = value as Record<string, unknown>;
	return progress.sessionTaskExecutionId === sessionTaskExecutionId
		&& Number.isInteger(progress.currentStepIndex)
		&& Number(progress.currentStepIndex) >= 0
		&& Number(progress.currentStepIndex) <= stepCount
		&& Number.isInteger(progress.currentPathIndex)
		&& Number(progress.currentPathIndex) >= 1;
}

function installResearchOverlay(context: Record<string, unknown>): void
{
	overlayHost = document.createElement("div");
	overlayHost.dataset.cognitiveLoadOverlay = "true";
	Object.assign(overlayHost.style, {
		all: "initial",
		position: "fixed",
		zIndex: "2147483647",
		right: "12px",
		top: "12px",
		pointerEvents: "none"
	});
	const shadow = overlayHost.attachShadow({ mode: "closed" });
	const panel = document.createElement("section");
	const manualCompletionButton = `<button type="button" class="finish" data-complete-task data-finish-reference>Завершити еталон</button><div data-finish-status></div>`;
	panel.innerHTML = `<button type="button" class="collapse" data-collapse>−</button><strong>CognitiveLoad Research Mode</strong>
        <dl><dt>Tracking</dt><dd>Active</dd><dt>Gaze</dt><dd data-gaze-status>Unavailable</dd>
        <dt>Task</dt><dd>${escapeHtml(String(context.experimentTaskId ?? "-"))}</dd>
        <dt>URL</dt><dd>${escapeHtml(location.pathname)}</dd></dl><ol></ol>${manualCompletionButton}`;
	const style = document.createElement("style");
	style.textContent = `:host{all:initial}section{pointer-events:auto;width:260px;padding:12px;border-radius:10px;background:#201b18e6;color:#fff;font:12px/1.35 system-ui;box-shadow:0 8px 28px #0006}strong{display:block;margin-bottom:8px;color:#f4c95d}button{font:inherit;color:#fff;border:1px solid #ffffff55;border-radius:6px;cursor:pointer}.collapse{float:right;background:transparent}.finish{display:block;width:100%;margin-top:10px;padding:8px 10px;background:#a4512ccc;border-color:#e9b190aa;font-weight:650}.finish:hover{background:#ba6038ee}.finish:disabled{cursor:default;opacity:.6}dl{display:grid;grid-template-columns:65px 1fr;gap:3px;margin:0}dt{color:#cfc6bd}dd{margin:0;overflow:hidden;text-overflow:ellipsis}ol{max-height:90px;overflow:hidden;padding-left:20px;margin:8px 0 0}`;
	overlayActivity = panel.querySelector("ol") as HTMLElement;
	overlayGazeStatus = panel.querySelector("[data-gaze-status]") as HTMLElement;
	const button = panel.querySelector("[data-collapse]") as HTMLButtonElement;
	button.addEventListener("click", () =>
	{
		const collapsed = panel.classList.toggle("collapsed");
		for (const child of Array.from(panel.children))
			if (child !== button && child.tagName !== "STRONG")
			{
				(child as HTMLElement).hidden = collapsed;
			}
		button.textContent = collapsed ? "+" : "−";
	});
	const finishButton = panel.querySelector("[data-complete-task]") as HTMLButtonElement | null;
	finishButton?.addEventListener("click", () =>
	{
		const status = panel.querySelector("[data-finish-status]") as HTMLElement;
		void finishReference(finishButton, status);
	});
	gazePoint = document.createElement("div");
	Object.assign(gazePoint.style, {
		display: "none",
		position: "fixed",
		width: "12px",
		height: "12px",
		margin: "-6px",
		borderRadius: "50%",
		background: "#ff4f64",
		boxShadow: "0 0 0 3px #fff8",
		pointerEvents: "none"
	});
	shadow.append(style, panel, gazePoint);
	mountOverlayForDocumentLifecycle();
}

function mountOverlayForDocumentLifecycle(): void
{
	const mount = (): void =>
	{
		if (!overlayHost)
		{
			return;
		}
		const parent = document.body ?? document.documentElement;
		if (parent && overlayHost.parentElement !== parent)
		{
			parent.append(overlayHost);
		}
	};

	const observeStableParent = (): void =>
	{
		mount();
		const parent = document.body ?? document.documentElement;
		if (!parent)
		{
			return;
		}
		overlayIntegrityObserver?.disconnect();
		overlayIntegrityObserver = new MutationObserver(mount);
		overlayIntegrityObserver.observe(parent, { childList: true });
	};

	observeStableParent();
	if (document.readyState === "loading")
	{
		overlayDocumentReadyListener = () =>
		{
			overlayDocumentReadyListener = undefined;
			observeStableParent();
		};
		document.addEventListener("DOMContentLoaded", overlayDocumentReadyListener, { once: true });
	}
}

function appendOverlayActivity(kind: string): void
{
	if (!overlayActivity)
	{
		return;
	}
	const item = document.createElement("li");
	item.textContent = `${new Date().toLocaleTimeString()} ${kind}`;
	overlayActivity.prepend(item);
	while (overlayActivity.children.length > 12)
		overlayActivity.lastElementChild?.remove();
}

function updateGazePoint(message: Record<string, unknown>): void
{
	lastGazePoint = message;
	lastGazeAt = performance.now();
	if (!gazePoint)
	{
		return;
	}
	const x = Number(message.x), y = Number(message.y);
	const visible = (referenceMode || developerGazeEnabled) && message.visible === true && Number.isFinite(x) && Number.isFinite(
		y);
	if (overlayGazeStatus)
	{
		overlayGazeStatus.textContent = visible ? "Погляд надходить" : developerGazeEnabled ? "Немає поточного сигналу погляду" : "Точку вимкнено";
	}
	gazePoint.style.display = visible ? "block" : "none";
	if (visible)
	{
		gazePoint.style.left = `${Math.max(6, Math.min(innerWidth - 6, x * innerWidth))}px`;
		gazePoint.style.top = `${Math.max(6, Math.min(innerHeight - 6, y * innerHeight))}px`;
	}
	if (gazeExpiry !== undefined)
	{
		clearTimeout(gazeExpiry);
	}
	gazeExpiry = window.setTimeout(() =>
	{
		if (gazePoint)
		{
			gazePoint.style.display = "none";
		}
		if (developerGazeEnabled && overlayGazeStatus)
		{
			overlayGazeStatus.textContent = "Очікування нового сигналу погляду";
		}
	}, 2000);
}

function escapeHtml(value: string): string
{
	return value.replace(/[&<>"']/g, character => ({
		"&": "&amp;",
		"<": "&lt;",
		">": "&gt;",
		'"': "&quot;",
		"'": "&#39;"
	})[character]!);
}

async function sendMessage(message: unknown): Promise<Record<string, unknown> | null>
{
	try
	{
		return await chrome.runtime.sendMessage(message) as Record<string, unknown>;
	}
	catch
	{
		return null;
	}
}
