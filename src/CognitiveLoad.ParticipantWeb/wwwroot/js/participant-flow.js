(() => {
    "use strict";

    const protocolVersion = 2;
    const sessionStorageKey = "cognitive-load.session-credential";
    let sessionCredential = JSON.parse(sessionStorage.getItem(sessionStorageKey) || "null");
    let finishing = false;
    let finishRequest = null;
    let stopAcknowledged = false;
    const accessTokenStorageKey = "cognitive-load.bootstrap-token";
    const extensionIdStorageKey = "cognitive-load.extension-id";
    const root = document.querySelector("#participant-flow");
    if (!root) return;

    const apiBaseUrl = root.dataset.apiBaseUrl.replace(/\/$/, "");
    const configuredExtensionId = root.dataset.extensionId || "";
    let rawToken = readBootstrapToken();
    let session = null;
    let selectedInterface = null;
    let lastDirectGazeAt = -Infinity;
    window.addEventListener("external-gaze-point", event => {
        if (!selectedInterface || selectedInterface.deliveryMode !== "External") return;
        const point = event.detail;
        void sendExtension({ type: "UPDATE_GAZE_POINT", requestId: crypto.randomUUID(), protocolVersion,
            x: point.x, y: point.y, visible: point.visible }).then(() => {
                lastDirectGazeAt = performance.now();
            }).catch(() => {});
    });
    let extensionId = sessionStorage.getItem(extensionIdStorageKey) || configuredExtensionId;
    let extensionCompatible = false;
    let interfaceStarted = false;
    let lastSequenceNumber = 0;
    let lastDomSnapshotSequenceNumber = 0;
    let domFeatureSnapshots = [];
    let domFeatureSnapshotsDropped = 0;
    let pollingTimer = null;
    let autoCompleting = false;
    let extensionCheck = null;
    let discoveryAttempts = 0;
    const discoveryTimer = window.setInterval(() => {
        window.postMessage({type:"COGNITIVELOAD_DISCOVER"},location.origin);
        if (++discoveryAttempts >= 20) window.clearInterval(discoveryTimer);
    }, 500);

    const byId = id => document.getElementById(id);
    const setText = (id, value) => { byId(id).textContent = value; };
    const show = id => { byId(id).hidden = false; };
    const log = message => {
        const list = byId("participant-live-log");
        if (!list) return;
        const item = document.createElement("li");
        item.textContent = `${new Date().toLocaleTimeString()} ${String(message).replace(/\b(?:accessToken|sessionAccessToken|rawToken|producerCredential|credential|token)\b\s*[:=]\s*\S+/gi, "credential=[redacted]")}`;
        list.append(item);
        while (list.children.length > 120) list.firstElementChild.remove();
        list.scrollTop = list.scrollHeight;
    };
    const humanError = message => {
        if (/Configure significant action selectors/.test(message)) return "Записані дані збережені, але еталон ще не створено на цьому сайті не розпізнано значущих дій. Потрібно налаштувати, які натискання зараховувати. Повторення проходження без зміни налаштувань не допоможе.";
        if (/Extension handshake timed out|not installed or not reachable|extension messaging is unavailable/i.test(message)) return "Втрачено зв’язок із розширенням. Залиште цю сторінку відкритою завершення буде повторено після відновлення зв’язку. Перевірте, чи розширення ввімкнене.";
        if (/Дані ще не збережено:/.test(message)) return message;
        if (/seal-current-stream-first/.test(message)) return "Розширення підключене, але ще зберігає попереднє проходження. Завершіть його у попередній вкладці або натисніть «Завершити попередній запис» нижче.";
        if (/sender-not-allowed/.test(message)) return "Розширення не дозволяє підключення з цієї адреси. Відкрийте сторінку учасника на https://localhost:7016.";
        if (/cannot-adopt-stream-with-local-events|execution-context-conflict/.test(message)) return "У розширенні є дані іншого запису. Поверніться до попереднього проходження та завершіть його, щоб зберегти дані.";
        if (/camera|камер/i.test(message)) return "Не вдалося підключити камеру. Перевірте дозвіл браузера та спробуйте ще раз.";
        if (/extension|розшир/i.test(message)) return "Не вдалося підключити розширення CognitiveLoad. Перевірте, чи воно встановлене, та спробуйте ще раз.";
        if (/access|token|credential|401|403/i.test(message)) return "Посилання або доступ до сесії більше не дійсні. Відкрийте нове посилання учасника.";
        return "Не вдалося виконати дію. Перевірте підключення та спробуйте ще раз.";
    };
    const setMessage = (message, isError = false, loading = false) => {
        const element = byId("flow-message");
        setText("flow-message-text", isError ? humanError(message) : message);
        element.className = `notice ${isError ? "notice-error" : "notice-info"}${loading ? " loading" : ""}`;
        if (isError) log(`ERROR ${message}`); else log(message);
    };

    window.addEventListener("message", event => {
        if(event.source!==window || event.origin!==location.origin || event.data?.type!=="COGNITIVELOAD_EXTENSION" || !/^[a-p]{32}$/.test(event.data.extensionId))return;
        extensionId=event.data.extensionId;byId("extension-id").value=extensionId;
        window.clearInterval(discoveryTimer);
        sessionStorage.setItem(extensionIdStorageKey,extensionId);
        if(session && selectedInterface?.deliveryMode!=="Hosted")void checkExtension();
    });
    window.postMessage({type:"COGNITIVELOAD_DISCOVER"},location.origin);
    byId("extension-id").value = extensionId;
    byId("start-session").addEventListener("click", startSession);
    byId("check-extension").addEventListener("click", checkExtension);
    byId("request-permission").addEventListener("click", requestPermission);
    byId("open-interface").addEventListener("click", openInterface);
    byId("open-hosted-interface").addEventListener("click", openHostedInterface);
    window.addEventListener("external-gaze-ready", () => { if (session && selectedInterface) void checkExtension(); });
    byId("finish-interface").addEventListener("click", () => void finishInterface().catch(error => { setMessage(error.message, true); }));
    byId("replay-batch").addEventListener("click", async () => {
        const button = byId("replay-batch");
        button.disabled = true;
        button.textContent = "Перевіряємо…";
        try {
            const result = await sendExtension({ type: "REPLAY_LAST_BATCH", requestId: crypto.randomUUID(), protocolVersion });
            button.textContent = `Retry перевірено ${result.acknowledgement.duplicateCount} duplicates`;
            log(`Browser batch replay accepted=${result.acknowledgement.acceptedCount}, duplicates=${result.acknowledgement.duplicateCount}`);
        } catch (error) {
            button.disabled = false;
            button.textContent = "Спробувати ще раз";
            setMessage(error.message, true);
        }
    });
    byId("download-dom-report").addEventListener("click", downloadDomFeatureReport);

    void validateAccess();

    function readBootstrapToken() {
        const fragment = new URLSearchParams(window.location.hash.slice(1));
        const fromFragment = fragment.get("access");
        if (window.location.hash) {
            history.replaceState(null, document.title, `${window.location.pathname}${window.location.search}`);
        }
        if (fromFragment) {
            sessionStorage.setItem(accessTokenStorageKey, fromFragment);
            return fromFragment;
        }
        return sessionStorage.getItem(accessTokenStorageKey);
    }

    async function validateAccess() {
        if (!rawToken && sessionCredential) {
            try { await loadSession(sessionCredential.sessionId); return; }
            catch (error) { setMessage(error.message, true); return; }
        }
        if (!rawToken) {
            setText("experiment-title", "Посилання неповне");
            setMessage("Experiment access token is missing.", true);
            return;
        }

        try {
            const experiment = await apiFetch("/api/public/access", { headers: tokenHeaders() });
            setText("experiment-title", experiment.title);
            setText("experiment-description", experiment.description || "Дотримуйтесь інструкцій на екрані - система проведе вас через усі кроки.");
            setText("interface-count", String(experiment.interfaceCount));
            byId("gaze-intro").hidden = experiment.gazeTrackingPolicy === "Disabled";
            setText("access-expiry", experiment.accessExpiresAt
                ? new Date(experiment.accessExpiresAt).toLocaleString()
                : "без обмеження");
            setMessage("Посилання перевірено. Ознайомтеся з інформацією та продовжуйте.");
            show("access-section");
        } catch (error) {
            setText("experiment-title", "Experiment access unavailable");
            setMessage(error.message, true);
        }
    }

    async function startSession() {
        const startButton = byId("start-session");
        startButton.disabled = true;
        startButton.textContent = "Створюємо сесію…";
        setMessage("Підготовка експерименту…", false, true);
        try {
            const started = await apiFetch("/api/public/sessions", {
                method: "POST",
                headers: tokenHeaders(),
                body: JSON.stringify({ interfacePresentationOrder: null })
            });
            sessionCredential = { sessionId: started.sessionId, token: started.sessionAccessToken, expiresAt: started.expiresAt };
            sessionStorage.setItem(sessionStorageKey, JSON.stringify(sessionCredential));
            rawToken = null;
            sessionStorage.removeItem(accessTokenStorageKey);
            await loadSession(started.sessionId);
        } catch (error) {
            startButton.disabled = false;
            startButton.textContent = "Спробувати ще раз";
            setMessage(error.message, true);
        }
    }

    async function loadSession(sessionId) {
            session = await apiFetch(`/api/public/sessions/${sessionId}`);
            document.body.classList.toggle("reference-mode",session.isVerification);
            if(session.isVerification){setText("experiment-description","Режим адміністратора · Запис еталону. Камера та оцінювання навантаження не потрібні.");document.querySelector(".participant-topbar strong").textContent="Еталонне проходження";}
            byId("access-section").hidden = true;
            selectedInterface = session.interfaces.find(item => item.status === 2) || session.interfaces.find(item => item.status === 1);
            if (!selectedInterface) {
                if (session.status === 1 && session.interfaces.length > 0 && session.interfaces.every(item => item.status >= 3)) {
                    session = await apiFetch(`/api/public/sessions/${sessionId}/complete`, { method: "POST" });
                }
                if (session.status === 2) {
                    byId("session-section").hidden = true; byId("hosted-section").hidden = true; byId("extension-section").hidden = true;
                    show("final-section");
                    setMessage("Результати успішно збережено.");
                    setText("diagnostic-lifecycle", "completed");
                } else setMessage("У сесії немає доступних завдань.");
                return;
            }
            interfaceStarted = selectedInterface.status === 2;
            setText("session-id", session.sessionId);
            setText("interface-execution-id", selectedInterface.executionId);
            setText("interface-name", selectedInterface.name);
            setText("task-progress", `Завдань у цій частині ${selectedInterface.tasks.length}`);
            setText("diagnostic-lifecycle", interfaceStarted ? "execution-active" : "ready");
            const isHosted = selectedInterface.deliveryMode === "Hosted";
            setText("target-origin", isHosted
                ? window.location.origin
                : new URL(selectedInterface.externalStartUrl).origin);
            renderTasks(selectedInterface.tasks);
            const pendingAssessment = session.requiresPostTaskAssessment
                ? selectedInterface.tasks.find(task => task.status === 3 && !task.assessmentCompleted)
                : null;
            byId("open-hosted-interface").textContent = pendingAssessment ? "Заповнити оцінку після завдання" : "Почати завдання";
            show("session-section");
            if (!isHosted) window.cognitiveLoadExternalGaze.configure(sessionCredential, selectedInterface, session.isVerification || selectedInterface.tasks.every(task => task.status >= 3) ? "Disabled" : session.gazeTrackingPolicy, apiBaseUrl);
            byId("external-gaze-offer").hidden=isHosted||session.gazeTrackingPolicy==="Disabled"||session.isVerification;
            setText("external-gaze-description",session.gazeTrackingPolicy==="Required"?"Для цього дослідження потрібна камера й калібрування.":"Ви можете увімкнути камеру для вимірювання погляду або продовжити без неї. Це необов’язково.");
            byId("hosted-section").hidden = !isHosted;
            byId("extension-section").hidden = isHosted;
            byId("ingestion-section").hidden = isHosted;
            if (isHosted) {
                setMessage("Прочитайте інструкцію та починайте, коли будете готові.");
            } else {
                setMessage("Перевірте підключення розширення перед початком.");
                if (extensionId) await checkExtension();
            }
    }

    function checkExtension() {
        if (extensionCheck) return extensionCheck;
        const requestedId = byId("extension-id").value.trim();
        extensionCheck = connectExtension().finally(() => {
            extensionCheck = null;
            if (byId("extension-id").value.trim() !== requestedId) void checkExtension();
        });
        return extensionCheck;
    }

    async function connectExtension() {
        let detected = false;
        extensionId = byId("extension-id").value.trim();
        if (!/^[a-p]{32}$/.test(extensionId)) {
            setMessage("Enter the 32-character Chrome/Edge extension ID.", true);
            return;
        }

        sessionStorage.setItem(extensionIdStorageKey, extensionId);
        byId("open-interface").disabled = true;
        byId("request-permission").disabled = true;
        setText("extension-installed", "Checking…");
        try {
            const hello = await sendExtension({
                type: "HELLO",
                requestId: crypto.randomUUID(),
                supportedProtocolVersions: [protocolVersion]
            });
            setText("extension-installed", "Installed");
            detected = true;
            setText("extension-version", hello.extensionVersion || "Unknown");
            extensionCompatible = hello.ok === true && hello.compatible === true;
            setText("extension-compatible", extensionCompatible ? "Compatible" : "Incompatible");
            if (!extensionCompatible) return;
            if (!session || !selectedInterface) {
                setMessage("Extension detected. Start a Session to continue.");
                return;
            }

            const targetUrl = new URL(selectedInterface.externalStartUrl);
            const activeTask = selectedInterface.tasks.find(task => task.status === 2)
                || selectedInterface.tasks.find(task => task.status === 1);
            if (!activeTask) {
                const state = await sendExtension({ type: "GET_STATE", requestId: crypto.randomUUID(), protocolVersion });
                if (state.context?.sessionId !== session.sessionId
                    || state.context?.sessionInterfaceExecutionId !== selectedInterface.executionId)
                    throw new Error("execution-context-conflict");
                updateExtensionState(state);
                window.cognitiveLoadExternalGaze.measurement(state.targetMeasurement ?? null);
                if (state.transportError && !state.sealed) {
                    const streams = await apiFetch(`/api/public/sessions/${session.sessionId}/telemetry-streams`);
                    const existing = streams.find(item => item.producerStreamId === state.producerStreamId
                        && item.sessionInterfaceExecutionId === selectedInterface.executionId
                        && !["Sealed", "Revoked"].includes(item.status));
                    if (!existing) throw new Error("execution-context-conflict");
                    const connection = await apiFetch(`/api/public/sessions/${session.sessionId}/telemetry-streams/${existing.producerStreamId}/credentials`, { method: "POST" });
                    await sendExtension({ type: "CONNECT_PRODUCER", requestId: crypto.randomUUID(), protocolVersion, connection,
                        highestAcceptedSequence: existing.highestAcceptedSequence || 0,
                        highestAcceptedDomSnapshotSequence: existing.highestAcceptedDomSnapshotSequence || 0 });
                }
                await finishInterface();
                return;
            }
            const prepared = await sendExtension({
                type: "PREPARE_SESSION_CONTEXT",
                requestId: crypto.randomUUID(),
                protocolVersion,
                context: {
                    sessionId: session.sessionId,
                    sessionInterfaceExecutionId: selectedInterface.executionId,
                    sessionTaskExecutionId: activeTask.executionId,
                    experimentId: session.experimentId,
                    experimentInterfaceId: selectedInterface.experimentInterfaceId,
                    experimentTaskId: activeTask.experimentTaskId,
                    conditionVariant: selectedInterface.interfaceCondition || null,
                    trackingMode: session.isVerification ? "verification" : "participant",
                    completionRule: {
                        type: activeTask.completionRuleType || "Manual",
                        configuration: parseObject(activeTask.completionRuleJson)
                    },
                    significantActions: parseArray(activeTask.significantActionsJson),
                    errorDefinitions: parseArray(activeTask.errorDefinitionsJson),
                    instructionMode: activeTask.instructionMode || "FullTask",
                    experimentTitle: document.getElementById("experiment-title")?.textContent || "",
                    taskTitle: activeTask.title,
                    taskInstruction: activeTask.instructions,
                    taskSteps: Array.isArray(activeTask.steps) ? activeTask.steps.map(step => ({
                        id: step.id,
                        order: step.order,
                        instruction: step.instruction,
                        isRequired: step.isRequired,
                        completionSignatureJson: step.completionSignatureJson || null,
                        completionSignatureVersion: step.completionSignatureVersion || null,
                        completionSignatureConfidence: step.completionSignatureConfidence || null
                    })) : [],
                    targetUrl: targetUrl.href,
                    targetOrigin: selectedInterface.allowedOrigin || targetUrl.origin
                }
            });
            updateExtensionState(prepared);
            if (!prepared.sealed) {
                const streams = await apiFetch(`/api/public/sessions/${session.sessionId}/telemetry-streams`);
                const existing = streams.find(x => x.sessionInterfaceExecutionId === selectedInterface.executionId
                    && x.producerType === "Browser" && !["Sealed", "Revoked"].includes(x.status));
                const connection = existing
                    ? await apiFetch(`/api/public/sessions/${session.sessionId}/telemetry-streams/${existing.producerStreamId}/credentials`, { method: "POST" })
                    : await apiFetch(`/api/public/sessions/${session.sessionId}/interfaces/${selectedInterface.executionId}/telemetry-streams`, {
                    method: "POST", body: JSON.stringify({ producerStreamId: prepared.producerStreamId, producerType: "Browser", producerVersion: hello.extensionVersion })
                });
                await sendExtension({ type: "CONNECT_PRODUCER", requestId: crypto.randomUUID(), protocolVersion, connection,
                    highestAcceptedSequence: existing?.highestAcceptedSequence || 0,
                    highestAcceptedDomSnapshotSequence: existing?.highestAcceptedDomSnapshotSequence || 0 });
            }
            byId("request-permission").disabled = prepared.permissionGranted === true;
            byId("open-interface").disabled = prepared.permissionGranted !== true || prepared.activated || prepared.sealed || prepared.stopping || !window.cognitiveLoadExternalGaze.ready();
            finishing = prepared.stopping;
            startPolling();
            setMessage("Extension handshake completed.");
        } catch (error) {
            extensionCompatible = false;
            setText("extension-installed", detected ? "Installed" : "Not installed/reachable");
            setText("extension-compatible", "Not checked");
            if (!detected) setText("extension-version", "-");
            setMessage(error.message, true);
            if (error.message === "seal-current-stream-first") offerPreviousRecordingFinish();
        }
    }

    function offerPreviousRecordingFinish() {
        if (byId("finish-previous-recording")) return;
        const button = document.createElement("button");
        button.id = "finish-previous-recording";
        button.type = "button";
        button.className = "button button-secondary";
        button.textContent = "Завершити попередній запис";
        byId("flow-message").after(button);
        button.addEventListener("click", async () => {
            if (!window.confirm("Завершити попередній запис та зберегти зібрані дані перед новим проходженням?")) return;
            button.disabled = true;
            try {
                await sendExtension({type:"STOP_TELEMETRY", requestId:crypto.randomUUID(), protocolVersion});
                setMessage("Зберігаємо попередній запис…", false, true);
                for (let attempt = 0; attempt < 30; attempt++) {
                    const state = await sendExtension({type:"GET_STATE", requestId:crypto.randomUUID(), protocolVersion});
                    if (state.sealed) { button.remove(); await checkExtension(); return; }
                    await new Promise(resolve => window.setTimeout(resolve, 1000));
                }
                setMessage("Попередній запис ще зберігається. Перевірте підключення до сервера та повторіть спробу.");
            } catch (error) { setMessage(error.message, true); }
            finally { button.disabled = false; }
        });
    }

    async function requestPermission() {
        if (!extensionCompatible) return;
        try {
            await sendExtension({ type: "OPEN_PERMISSION_UI", requestId: crypto.randomUUID(), protocolVersion });
            setMessage("Grant access in the extension page, then return here.");
            startPolling();
        } catch (error) {
            setMessage(error.message, true);
        }
    }

    async function openInterface() {
        byId("open-interface").disabled = true;
        try {
            await window.cognitiveLoadExternalGaze.prepare();
            if (!interfaceStarted) {
                session = await apiFetch(
                    `/api/public/sessions/${session.sessionId}/interfaces/${selectedInterface.executionId}/start`,
                    { method: "POST" });
                interfaceStarted = true;
                selectedInterface = session.interfaces.find(item => item.executionId === selectedInterface.executionId);
                renderTasks(selectedInterface.tasks);
            }
            const pendingTask = selectedInterface.tasks.find(task => task.status === 1);
            if (pendingTask) {
                session = await apiFetch(
                    `/api/public/sessions/${session.sessionId}/interfaces/${selectedInterface.executionId}/tasks/${pendingTask.executionId}/start`,
                    { method: "POST" });
                selectedInterface = session.interfaces.find(item => item.executionId === selectedInterface.executionId);
                renderTasks(selectedInterface.tasks);
            }
            window.cognitiveLoadExternalGaze.update(selectedInterface);
            const state = await sendExtension({
                type: "ACTIVATE_AND_OPEN",
                requestId: crypto.randomUUID(),
                protocolVersion
            });
            updateExtensionState(state);
            window.cognitiveLoadExternalGaze.start();
            show("events-section");
            startPolling();
            setMessage("Target opened. Interact with it, then return here to inspect events.");
        } catch (error) {
            byId("open-interface").disabled = false;
            setMessage(error.message, true);
        }
    }

    async function openHostedInterface() {
        if (!sessionCredential?.expiresAt || !selectedInterface?.hostedRunPath) {
            setMessage("Hosted Session access is incomplete. Start a new Session.", true);
            return;
        }
        const button = byId("open-hosted-interface");
        button.disabled = true;
        button.textContent = "Відкриваємо…";
        setMessage("Відкриваємо підготовку до завдання…", false, true);
        try {
            const response = await fetch("/api/hosted/access", {
                method: "POST",
                credentials: "same-origin",
                cache: "no-store",
                redirect: "error",
                headers: { "Content-Type": "application/json" },
                body: JSON.stringify({
                    sessionId: sessionCredential.sessionId,
                    sessionAccessToken: sessionCredential.token,
                    expiresAt: sessionCredential.expiresAt
                })
            });
            if (!response.ok) {
                const problem = await response.json().catch(() => null);
                throw new Error(problem?.detail || problem?.error || `Hosted access failed with HTTP ${response.status}.`);
            }
            const pendingAssessment = session.requiresPostTaskAssessment
                ? selectedInterface.tasks.find(task => task.status === 3 && !task.assessmentCompleted)
                : null;
            window.location.assign(pendingAssessment
                ? `/assessment/${pendingAssessment.executionId}`
                : selectedInterface.hostedRunPath);
        } catch (error) {
            button.disabled = false;
            button.textContent = "Спробувати ще раз";
            setMessage(error.message, true);
        }
    }

    function startPolling() {
        if (pollingTimer !== null) return;
        let pollingInFlight = false;
        pollingTimer = window.setInterval(async () => {
            if (pollingInFlight) return;
            pollingInFlight = true;
            try {
                const state = await sendExtension({
                    type: "GET_STATE",
                    requestId: crypto.randomUUID(),
                    protocolVersion
                });
                updateExtensionState(state);
                window.cognitiveLoadExternalGaze.measurement(state.targetMeasurement ?? null);
                byId("request-permission").disabled = state.permissionGranted === true;
                byId("open-interface").disabled = state.permissionGranted !== true || state.activated === true || finishing || state.sealed || !window.cognitiveLoadExternalGaze.ready();
                setText("ingestion-status", `Browser queued ${state.queued}; committed sequence ${state.highestCommitted}; dropped ${state.dropped}; sealed ${state.sealed}; ${state.transportError || ""}`);
                if (state.transportError)
                    setMessage(`Дані ще не збережено ${state.transportError}. Черга залишається в розширенні.`, true);
                if (finishing) {
                    await finishInterface();
                    await tryCompleteInterface();
                }
                if (state.completionSignal && !autoCompleting) await completeFromRule(state.completionSignal);
                if (state.activated) {
                    await loadRecentEvents();
                    await relayLatestGaze();
                }
                if ((state.nextDomFeatureSnapshotSequence || 1) - 1 > lastDomSnapshotSequenceNumber) await loadDomFeatureSnapshots();
            } catch (error) {
                if (finishing || error.status === 409) setMessage(error.message, true);
            } finally {
                pollingInFlight = false;
            }
        }, 1000);
    }

    async function completeFromRule(signal) {
        const task = selectedInterface.tasks.find(item => item.executionId === stateTaskId(signal))
            || selectedInterface.tasks.find(item => item.status === 2);
        if (!task || task.status !== 2) return;
        autoCompleting = true;
        try {
            session = await apiFetch(`/api/public/sessions/${session.sessionId}/interfaces/${selectedInterface.executionId}/tasks/${task.executionId}/complete`, {
                method: "POST",
                body: JSON.stringify({ finalState: { completedStepIds: Array.isArray(signal.completedStepIds) ? signal.completedStepIds : [] } })
            });
            selectedInterface = session.interfaces.find(item => item.executionId === selectedInterface.executionId);
            renderTasks(selectedInterface.tasks);
            log(`Task completed automatically by ${signal.rule}`);
            if (selectedInterface.tasks.every(item => item.status >= 3)) {
                await finishInterface();
            } else {
                autoCompleting = false;
                setMessage("Завдання збережено. Почніть наступне завдання.");
            }
        } catch (error) {
            autoCompleting = false;
            setMessage(error.message, true);
        }
    }

    function stateTaskId(signal) {
        return signal?.sessionTaskExecutionId || null;
    }

    function parseObject(json) {
        try {
            const value = JSON.parse(json || "{}");
            return value && typeof value === "object" && !Array.isArray(value) ? value : {};
        } catch { return {}; }
    }

    function parseArray(json) {
        try { const value = JSON.parse(json || "[]"); return Array.isArray(value) ? value : []; }
        catch { return []; }
    }

    async function loadRecentEvents() {
        const response = await sendExtension({
            type: "GET_RECENT_EVENTS",
            requestId: crypto.randomUUID(),
            protocolVersion,
            afterSequenceNumber: Math.max(0, lastSequenceNumber - 19)
        });
        if (!Array.isArray(response.events) || response.events.length === 0) return;
        lastSequenceNumber = Math.max(lastSequenceNumber, ...response.events.map(item => item.sequenceNumber));
        byId("event-preview").textContent = JSON.stringify(response.events.slice(-20), null, 2);
        const latest = response.events.at(-1);
        log(`${latest.eventType} event #${latest.sequenceNumber}`);
        show("events-section");
    }

    async function loadDomFeatureSnapshots() {
        const response = await sendExtension({
            type: "GET_DOM_FEATURE_SNAPSHOTS",
            requestId: crypto.randomUUID(),
            protocolVersion,
            afterSnapshotSequenceNumber: lastDomSnapshotSequenceNumber
        });
        if (!Array.isArray(response.snapshots) || response.snapshots.length === 0) return;
        domFeatureSnapshots = [...domFeatureSnapshots, ...response.snapshots]
            .sort((left, right) => left.snapshotSequenceNumber - right.snapshotSequenceNumber)
            .slice(-100);
        domFeatureSnapshotsDropped = Math.max(domFeatureSnapshotsDropped, response.droppedFromBoundedStorage || 0);
        lastDomSnapshotSequenceNumber = Math.max(
            lastDomSnapshotSequenceNumber,
            ...response.snapshots.map(item => item.snapshotSequenceNumber));
        const latest = domFeatureSnapshots.at(-1);
        setText("dom-features-status", `${domFeatureSnapshots.length} snapshot(s); latest extraction ${latest.extractionDurationMs.toFixed(2)} ms; ${latest.features.totalDomNodes} nodes; bounded-storage drops ${domFeatureSnapshotsDropped}.`);
        byId("dom-features-preview").textContent = JSON.stringify(latest, null, 2);
        byId("download-dom-report").disabled = false;
        log(`DOM snapshot #${latest.snapshotSequenceNumber} ${latest.trigger}`);
        show("dom-features-section");
    }

    function downloadDomFeatureReport() {
        if (domFeatureSnapshots.length === 0) return;
        const report = {
            reportType: "cognitive-load-rendered-dom-feature-spike",
            generatedAt: new Date().toISOString(),
            boundedStorageDropped: domFeatureSnapshotsDropped,
            snapshots: domFeatureSnapshots
        };
        const blob = new Blob([JSON.stringify(report, null, 2)], { type: "application/json" });
        const url = URL.createObjectURL(blob);
        const anchor = document.createElement("a");
        anchor.href = url;
        anchor.download = `dom-features-${session.sessionId}.json`;
        anchor.click();
        URL.revokeObjectURL(url);
    }

    function updateExtensionState(state) {
        setText("permission-state", state.permissionGranted ? "надано" : "потрібен дозвіл");
        setText("producer-stream-id", state.producerStreamId || "-");
        setText("diagnostic-lifecycle", state.sealed ? "sealed" : state.stopping ? "stopping" : state.activated ? "capturing" : "ready");
    }

    async function relayLatestGaze() {
        if (!session || !selectedInterface || selectedInterface.deliveryMode !== "External"
            || performance.now() - lastDirectGazeAt < 2000) return;
        try {
            const response = await fetch(`${apiBaseUrl}/api/public/sessions/${session.sessionId}/interfaces/${selectedInterface.executionId}/latest-gaze`, {
                headers: { Authorization: `Bearer ${sessionCredential.token}` }, cache: "no-store"
            });
            if (response.status === 204) {
                if (performance.now() - lastDirectGazeAt < 2000) return;
                await sendExtension({ type: "UPDATE_GAZE_POINT", requestId: crypto.randomUUID(), protocolVersion,
                    x: 0, y: 0, visible: false });
                return;
            }
            if (!response.ok) return;
            const gaze = await response.json();
            // A live camera message wins over a slower database response.
            if (performance.now() - lastDirectGazeAt < 2000) return;
            const activeTask = selectedInterface.tasks.find(x => x.status === 2);
            const sameTask = !gaze.sessionTaskExecutionId || gaze.sessionTaskExecutionId === activeTask?.executionId;
            const age = Date.now() - Date.parse(gaze.clientWallClockAt);
            const x = gaze.screenXNormalized, y = gaze.screenYNormalized;
            const clampedX = Math.max(0, Math.min(1, x)), clampedY = Math.max(0, Math.min(1, y));
            const valid = Number.isFinite(x) && Number.isFinite(y)
                && Math.hypot(x - clampedX, y - clampedY) <= .15;
            await sendExtension({ type: "UPDATE_GAZE_POINT", requestId: crypto.randomUUID(), protocolVersion,
                x: valid ? clampedX : 0, y: valid ? clampedY : 0,
                visible: sameTask && valid && age >= -1000 && age <= 5000 });
        } catch { /* Debug visualization must never interrupt experiment lifecycle. */ }
    }

    function renderTasks(tasks) {
        window.cognitiveLoadExternalGaze.update(selectedInterface);
        const list = byId("task-list");
        list.replaceChildren(...tasks.map((task, index) => {
            const item = document.createElement("li");
            const number = document.createElement("span");
            number.className = "step-label";
            number.textContent = `Завдання ${index + 1} із ${tasks.length}`;
            const title = document.createElement("strong");
            title.textContent = task.title;
            const instructions = document.createElement("p");
            instructions.textContent = task.instructions;
            item.append(number, title, instructions);
            if (selectedInterface?.deliveryMode === "Hosted") return item;
            for (const transition of ["start", "complete", "fail", "skip"]) {
                const button = document.createElement("button");
                button.className = `button ${transition === "start" || transition === "complete" ? "button-primary" : "button-quiet"}`;
                button.textContent = ({ start: "Почати", complete: session.isVerification ? "Завершити еталон" : "Завершити", fail: "Не вдалося виконати", skip: "Пропустити" })[transition];
                button.disabled = !interfaceStarted || task.status >= 3 || (transition === "start" ? task.status !== 1 : transition !== "skip" && task.status !== 2);
                button.addEventListener("click", async () => {
                    try {
                        if (transition === "start") { await openInterface(); return; }
                        session = await apiFetch(`/api/public/sessions/${session.sessionId}/interfaces/${selectedInterface.executionId}/tasks/${task.executionId}/${transition}`, {
                            method: "POST", body: JSON.stringify({}) });
                        selectedInterface = session.interfaces.find(x => x.executionId === selectedInterface.executionId);
                        renderTasks(selectedInterface.tasks);
                        log(`Task ${task.executionId} → ${transition}`);
                        if (session.isVerification && transition === "complete"
                            && selectedInterface.tasks.every(item => item.status >= 3))
                            await finishInterface();
                    } catch (error) { setMessage(error.message, true); }
                });
                item.append(button);
            }
            return item;
        }));
    }


    async function finishInterface() {
        if (selectedInterface.tasks.some(x => x.status < 3)) throw new Error("Complete, fail or skip each task before finishing.");
        finishing = true;
        startPolling();
        if (stopAcknowledged) return;
        if (finishRequest) return finishRequest;
        finishRequest = (async () => {
            await apiFetch(`/api/public/sessions/${session.sessionId}/interfaces/${selectedInterface.executionId}/telemetry-stop`, { method: "POST" });
            await sendExtension({ type: "STOP_TELEMETRY", requestId: crypto.randomUUID(), protocolVersion });
            await window.cognitiveLoadExternalGaze.stop();
            stopAcknowledged = true;
            setMessage(session.isVerification
                ? "Зберігаємо еталон передаємо дані та закриваємо потоки. Не закривайте сторінку."
                : "Зберігаємо дані та закриваємо потоки. Не закривайте сторінку до завершення збереження.");
        })();
        try { await finishRequest; }
        finally { finishRequest = null; }
    }
    async function tryCompleteInterface() {
        const streams = await apiFetch(`/api/public/sessions/${session.sessionId}/telemetry-streams`);
        if (streams.filter(x => x.sessionInterfaceExecutionId === selectedInterface.executionId).some(x => x.status !== "Sealed" && x.status !== "Revoked")) return;
        const pendingAssessment = session.requiresPostTaskAssessment
            ? selectedInterface.tasks.find(task => task.status === 3 && !task.assessmentCompleted)
            : null;
        if (pendingAssessment) {
            finishing = false;
            const response = await fetch("/api/hosted/access", {
                method: "POST", credentials: "same-origin", cache: "no-store",
                headers: { "Content-Type": "application/json" },
                body: JSON.stringify({ sessionId: sessionCredential.sessionId,
                    sessionAccessToken: sessionCredential.token, expiresAt: sessionCredential.expiresAt })
            });
            if (!response.ok) throw new Error("Unable to open the post-task assessment.");
            window.location.assign(`/assessment/${pendingAssessment.executionId}`);
            return;
        }
        try {
            session = await apiFetch(`/api/public/sessions/${session.sessionId}/interfaces/${selectedInterface.executionId}/complete`, { method: "POST" });
        } catch (error) {
            // A rejected reference needs a configuration/data fix, not one identical request per second.
            if (error.status === 409) {
                finishing = false;
                autoCompleting = true;
            }
            throw error;
        }
        if (session.interfaces.every(x => x.status >= 3)) {
            session = await apiFetch(`/api/public/sessions/${session.sessionId}/complete`, { method: "POST" });
            clearInterval(pollingTimer); pollingTimer = null;
            finishing = false;
            await loadSession(session.sessionId);
            setMessage(session.isVerification
                ? "Еталон збережено. Поверніться до панелі дослідника, щоб переглянути та підтвердити його."
                : "Проходження завершено. Дані збережено.");
        } else {
            finishing = false;
            stopAcknowledged = false;
            autoCompleting = false;
            lastSequenceNumber = 0;
            lastDomSnapshotSequenceNumber = 0;
            domFeatureSnapshots = [];
            domFeatureSnapshotsDropped = 0;
            await loadSession(session.sessionId);
        }
    }

    function tokenHeaders() {
        return { "X-Experiment-Access-Token": rawToken };
    }

    async function apiFetch(path, options = {}) {
        const headers = { "Content-Type": "application/json", ...(options.headers || {}) };
        if (sessionCredential && path.startsWith(`/api/public/sessions/${sessionCredential.sessionId}`))
            headers.Authorization = `Bearer ${sessionCredential.token}`;
        const response = await fetch(`${apiBaseUrl}${path}`, { ...options, credentials: "include", headers });
        if (!response.ok) {
            const problem = await response.json().catch(() => null);
            const error = new Error(problem?.detail || `API request failed with HTTP ${response.status}.`);
            error.status = response.status;
            throw error;
        }
        return response.json();
    }

    function sendExtension(message) {
        return new Promise((resolve, reject) => {
            if (!globalThis.chrome?.runtime?.sendMessage) {
                reject(new Error("Chrome/Edge extension messaging is unavailable in this browser."));
                return;
            }
            const timeout = window.setTimeout(() => reject(new Error("Extension handshake timed out.")), 15000);
            chrome.runtime.sendMessage(extensionId, message, response => {
                window.clearTimeout(timeout);
                if (chrome.runtime.lastError) {
                    reject(new Error("CognitiveLoad extension is not installed or not reachable."));
                } else if (!response?.ok) {
                    reject(new Error(response?.error || "Extension rejected the message."));
                } else {
                    resolve(response);
                }
            });
        });
    }
})();
