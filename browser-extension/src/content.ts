(() => {
    const publish = (event: TelemetryEvent): void => chrome.runtime.sendMessage(event);

    publish(createTelemetryEvent("dom-ready", {
        elementCount: document.querySelectorAll("*").length
    }));

    document.addEventListener("click", event => {
        const target = event.target instanceof Element ? event.target : null;
        publish(createTelemetryEvent("click", {
            tagName: target?.tagName ?? null,
            elementId: target?.id || null
        }));
    }, { capture: true });

    document.addEventListener("scroll", () => {
        publish(createTelemetryEvent("scroll", {
            scrollX: window.scrollX,
            scrollY: window.scrollY
        }));
    }, { passive: true });
})();
