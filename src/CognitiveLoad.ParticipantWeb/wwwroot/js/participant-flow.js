(() => {
    "use strict";

    const protocolVersion = 2;
    const sessionStorageKey = "cognitive-load.session-credential";
    let sessionCredential = JSON.parse(sessionStorage.getItem(sessionStorageKey) || "null");
    let finishing = false;
    const accessTokenStorageKey = "cognitive-load.bootstrap-token";
    const extensionIdStorageKey = "cognitive-load.extension-id";
    const root = document.querySelector("#participant-flow");
    if (!root) return;

    const apiBaseUrl = root.dataset.apiBaseUrl.replace(/\/$/, "");
    const configuredExtensionId = root.dataset.extensionId || "";
    let rawToken = readBootstrapToken();
    let session = null;
    let selectedInterface = null;
    let extensionId = sessionStorage.getItem(extensionIdStorageKey) || configuredExtensionId;
    let extensionCompatible = false;
    let interfaceStarted = false;
    let lastSequenceNumber = 0;
    let lastDomSnapshotSequenceNumber = 0;
    let domFeatureSnapshots = [];
    let domFeatureSnapshotsDropped = 0;
    let pollingTimer = null;

    const byId = id => document.getElementById(id);
    const setText = (id, value) => { byId(id).textContent = value; };
    const show = id => { byId(id).hidden = false; };
    const setMessage = (message, isError = false) => {
        const element = byId("flow-message");
        element.textContent = message;
        element.classList.toggle("error", isError);
    };

    byId("extension-id").value = extensionId;
    byId("start-session").addEventListener("click", startSession);
    byId("check-extension").addEventListener("click", checkExtension);
    byId("request-permission").addEventListener("click", requestPermission);
    byId("open-interface").addEventListener("click", openInterface);
    byId("agent-bundle").addEventListener("click", () => void createAgentBundle().catch(error => setMessage(error.message, true)));
    byId("clear-bundle").addEventListener("click", () => { byId("connection-bundle").value = ""; });
    byId("finish-interface").addEventListener("click", () => void finishInterface().catch(error => { finishing = false; setMessage(error.message, true); }));
    byId("replay-batch").addEventListener("click", async () => {
        const button = byId("replay-batch");
        button.disabled = true;
        button.textContent = "Checking committed retry…";
        try {
            const result = await sendExtension({ type: "REPLAY_LAST_BATCH", requestId: crypto.randomUUID(), protocolVersion });
            button.textContent = `Retry verified: ${result.acknowledgement.duplicateCount} duplicates`;
            setMessage(`Committed batch replay: accepted=${result.acknowledgement.acceptedCount}, duplicates=${result.acknowledgement.duplicateCount}`);
        } catch (error) {
            button.disabled = false;
            button.textContent = "Retry failed — try again";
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
            setText("experiment-title", "Experiment link is incomplete");
            setMessage("Open the complete participant link supplied by the researcher.", true);
            return;
        }

        try {
            const experiment = await apiFetch("/api/public/access", { headers: tokenHeaders() });
            setText("experiment-title", experiment.title);
            setText("experiment-description", experiment.description || "No additional description.");
            setText("interface-count", String(experiment.interfaceCount));
            setText("access-expiry", experiment.accessExpiresAt
                ? new Date(experiment.accessExpiresAt).toLocaleString()
                : "No fixed expiry");
            setMessage("Access validated. You can start a new session.");
            show("access-section");
        } catch (error) {
            setText("experiment-title", "Experiment access unavailable");
            setMessage(error.message, true);
        }
    }

    async function startSession() {
        byId("start-session").disabled = true;
        try {
            const started = await apiFetch("/api/public/sessions", {
                method: "POST",
                headers: tokenHeaders(),
                body: JSON.stringify({ interfacePresentationOrder: null })
            });
            sessionCredential = { sessionId: started.sessionId, token: started.sessionAccessToken };
            sessionStorage.setItem(sessionStorageKey, JSON.stringify(sessionCredential));
            rawToken = null;
            sessionStorage.removeItem(accessTokenStorageKey);
            await loadSession(started.sessionId);
        } catch (error) {
            byId("start-session").disabled = false;
            setMessage(error.message, true);
        }
    }

    async function loadSession(sessionId) {
            session = await apiFetch(`/api/public/sessions/${sessionId}`);
            selectedInterface = session.interfaces.find(item => item.status === 2) || session.interfaces.find(item => item.status === 1);
            if (!selectedInterface) { setMessage("Session has no remaining interfaces."); return; }
            interfaceStarted = selectedInterface.status === 2;
            setText("session-id", session.sessionId);
            setText("interface-execution-id", selectedInterface.executionId);
            setText("interface-name", selectedInterface.name);
            setText("target-origin", new URL(selectedInterface.startUrl).origin);
            renderTasks(selectedInterface.tasks);
            show("session-section");
            show("extension-section");
            show("ingestion-section");
            setMessage("Session started. Check the CognitiveLoad extension.");
            if (extensionId) await checkExtension();
    }

    async function checkExtension() {
        extensionId = byId("extension-id").value.trim();
        if (!/^[a-p]{32}$/.test(extensionId)) {
            setMessage("Enter the 32-character Chrome/Edge extension ID.", true);
            return;
        }

        sessionStorage.setItem(extensionIdStorageKey, extensionId);
        setText("extension-installed", "Checking…");
        try {
            const hello = await sendExtension({
                type: "HELLO",
                requestId: crypto.randomUUID(),
                supportedProtocolVersions: [protocolVersion]
            });
            setText("extension-installed", "Installed");
            setText("extension-version", hello.extensionVersion || "Unknown");
            extensionCompatible = hello.ok === true && hello.compatible === true;
            setText("extension-compatible", extensionCompatible ? "Compatible" : "Incompatible");
            if (!extensionCompatible) return;
            if (!session || !selectedInterface) {
                setMessage("Extension detected. Start a Session to continue.");
                return;
            }

            const targetUrl = new URL(selectedInterface.startUrl);
            const prepared = await sendExtension({
                type: "PREPARE_SESSION_CONTEXT",
                requestId: crypto.randomUUID(),
                protocolVersion,
                context: {
                    sessionId: session.sessionId,
                    sessionInterfaceExecutionId: selectedInterface.executionId,
                    experimentInterfaceId: selectedInterface.experimentInterfaceId,
                    targetUrl: targetUrl.href,
                    targetOrigin: targetUrl.origin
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
                    highestAcceptedSequence: existing?.highestAcceptedSequence || 0 });
            }
            byId("request-permission").disabled = prepared.permissionGranted === true;
            byId("open-interface").disabled = prepared.permissionGranted !== true || prepared.activated || prepared.sealed || prepared.stopping;
            finishing = prepared.stopping;
            startPolling();
            setMessage("Extension handshake completed.");
        } catch (error) {
            extensionCompatible = false;
            setText("extension-installed", "Not installed/reachable");
            setText("extension-compatible", "Not checked");
            setText("extension-version", "—");
            setMessage(error.message, true);
        }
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
            if (!interfaceStarted) {
                session = await apiFetch(
                    `/api/public/sessions/${session.sessionId}/interfaces/${selectedInterface.executionId}/start`,
                    { method: "POST" });
                interfaceStarted = true;
                selectedInterface = session.interfaces.find(item => item.executionId === selectedInterface.executionId);
                renderTasks(selectedInterface.tasks);
            }
            const state = await sendExtension({
                type: "ACTIVATE_AND_OPEN",
                requestId: crypto.randomUUID(),
                protocolVersion
            });
            updateExtensionState(state);
            show("events-section");
            startPolling();
            setMessage("Target opened. Interact with it, then return here to inspect events.");
        } catch (error) {
            byId("open-interface").disabled = false;
            setMessage(error.message, true);
        }
    }

    function startPolling() {
        if (pollingTimer !== null) return;
        pollingTimer = window.setInterval(async () => {
            try {
                const state = await sendExtension({
                    type: "GET_STATE",
                    requestId: crypto.randomUUID(),
                    protocolVersion
                });
                updateExtensionState(state);
                byId("request-permission").disabled = state.permissionGranted === true;
                byId("open-interface").disabled = state.permissionGranted !== true || state.activated === true || finishing || state.sealed;
                setText("ingestion-status", `Browser queued: ${state.queued}; committed sequence: ${state.highestCommitted}; dropped: ${state.dropped}; sealed: ${state.sealed}; ${state.transportError || ""}`);
                if (finishing) await tryCompleteInterface();
                if (state.activated) await loadRecentEvents();
                if ((state.nextDomFeatureSnapshotSequence || 1) - 1 > lastDomSnapshotSequenceNumber) await loadDomFeatureSnapshots();
            } catch {
                // A sleeping or reloading extension will be retried by the next poll.
            }
        }, 1000);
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
        setText("dom-features-status", `${domFeatureSnapshots.length} snapshot(s); latest extraction ${latest.extractionDurationMs.toFixed(2)} ms; ${latest.features.totalDomNodes} nodes; bounded-storage drops: ${domFeatureSnapshotsDropped}.`);
        byId("dom-features-preview").textContent = JSON.stringify(latest, null, 2);
        byId("download-dom-report").disabled = false;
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
        setText("permission-state", state.permissionGranted ? "Granted" : "Missing");
        setText("producer-stream-id", state.producerStreamId || "—");
    }

    function renderTasks(tasks) {
        const list = byId("task-list");
        list.replaceChildren(...tasks.map(task => {
            const item = document.createElement("li");
            const title = document.createElement("strong");
            title.textContent = task.title;
            const instructions = document.createElement("p");
            instructions.textContent = task.instructions;
            item.append(title, instructions);
            for (const transition of ["start", "complete", "fail", "skip"]) {
                const button = document.createElement("button");
                button.textContent = transition;
                button.disabled = !interfaceStarted || task.status >= 3 || (transition === "start" ? task.status !== 1 : transition !== "skip" && task.status !== 2);
                button.addEventListener("click", async () => {
                    try {
                        session = await apiFetch(`/api/public/sessions/${session.sessionId}/interfaces/${selectedInterface.executionId}/tasks/${task.executionId}/${transition}`, { method: "POST" });
                        selectedInterface = session.interfaces.find(x => x.executionId === selectedInterface.executionId);
                        renderTasks(selectedInterface.tasks);
                    } catch (error) { setMessage(error.message, true); }
                });
                item.append(button);
            }
            return item;
        }));
    }


    async function createAgentBundle() {
        const streams = await apiFetch(`/api/public/sessions/${session.sessionId}/telemetry-streams`);
        const previous = streams.find(x => x.sessionInterfaceExecutionId === selectedInterface.executionId && x.producerType === "EyeTracking" && !["Sealed", "Revoked"].includes(x.status));
        const connection = previous
            ? await apiFetch(`/api/public/sessions/${session.sessionId}/telemetry-streams/${previous.producerStreamId}/credentials`, { method: "POST" })
            : await apiFetch(`/api/public/sessions/${session.sessionId}/interfaces/${selectedInterface.executionId}/telemetry-streams`, {
                method: "POST", body: JSON.stringify({ producerStreamId: crypto.randomUUID(), producerType: "EyeTracking", producerVersion: "agent-ingestion-v1" })
            });
        byId("connection-bundle").value = JSON.stringify({ apiBaseUrl, ...connection });
        window.setTimeout(() => { byId("connection-bundle").value = ""; }, 120000);
    }
    async function finishInterface() {
        if (selectedInterface.tasks.some(x => x.status < 3)) throw new Error("Complete, fail or skip each task before finishing.");
        await apiFetch(`/api/public/sessions/${session.sessionId}/interfaces/${selectedInterface.executionId}/telemetry-stop`, { method: "POST" });
        finishing = true;
        await sendExtension({ type: "STOP_TELEMETRY", requestId: crypto.randomUUID(), protocolVersion });
        setMessage("Stopping capture and waiting for both producers to flush and seal. Keep the Agent running.");
        startPolling();
    }
    async function tryCompleteInterface() {
        const streams = await apiFetch(`/api/public/sessions/${session.sessionId}/telemetry-streams`);
        if (streams.filter(x => x.sessionInterfaceExecutionId === selectedInterface.executionId).some(x => x.status !== "Sealed")) return;
        finishing = false;
        session = await apiFetch(`/api/public/sessions/${session.sessionId}/interfaces/${selectedInterface.executionId}/complete`, { method: "POST" });
        if (session.interfaces.every(x => x.status >= 3)) {
            await apiFetch(`/api/public/sessions/${session.sessionId}/complete`, { method: "POST" });
            clearInterval(pollingTimer); pollingTimer = null;
            setMessage("Session completed. Both telemetry streams are sealed in PostgreSQL.");
        } else {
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
        const response = await fetch(`${apiBaseUrl}${path}`, { ...options, headers });
        if (!response.ok) {
            const problem = await response.json().catch(() => null);
            throw new Error(problem?.detail || `API request failed with HTTP ${response.status}.`);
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
