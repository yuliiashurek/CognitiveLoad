declare namespace chrome.runtime {
    function sendMessage(message: unknown): void;

    const onMessage: {
        addListener(callback: (message: unknown) => void): void;
    };
}
