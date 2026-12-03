// Only advertises installation; no credentials or session data cross this bridge.
window.addEventListener("message", event =>
{
	if (event.source !== window || event.origin !== location.origin || event.data?.type !== "COGNITIVELOAD_DISCOVER")
	{
		return;
	}
	window.postMessage({
		type: "COGNITIVELOAD_EXTENSION",
		extensionId: chrome.runtime.id
	}, location.origin);
});
