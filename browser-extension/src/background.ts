(() => {
    chrome.runtime.onMessage.addListener(message => {
        // Transport to the local Tracking Agent or server will be added later.
        console.debug("Cognitive Load telemetry event", message);
    });
})();
