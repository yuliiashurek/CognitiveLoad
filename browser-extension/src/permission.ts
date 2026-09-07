import { hostPermissionPattern } from "./permissions";

void initialize();

async function initialize(): Promise<void> {
    const originElement = document.querySelector<HTMLElement>("#target-origin");
    const grantButton = document.querySelector<HTMLButtonElement>("#grant-button");
    const statusElement = document.querySelector<HTMLElement>("#status");

    if (!originElement || !grantButton || !statusElement) {
        throw new Error("Permission page markup is incomplete.");
    }

    const context = await chrome.runtime.sendMessage({ type: "GET_PERMISSION_CONTEXT" }) as {
        ok: boolean;
        targetOrigin?: string;
    };

    if (!context.ok || !context.targetOrigin) {
        originElement.textContent = "No pending experiment target.";
        statusElement.textContent = "Return to Participant Web and prepare a Session first.";
        return;
    }

    originElement.textContent = context.targetOrigin;
    grantButton.disabled = false;
    grantButton.addEventListener("click", async () => {
        grantButton.disabled = true;
        const granted = await chrome.permissions.request({
            origins: [hostPermissionPattern(context.targetOrigin!)]
        });
        await chrome.runtime.sendMessage({ type: "PERMISSION_RESULT", granted });
        statusElement.textContent = granted
            ? "Access granted. Return to Participant Web to start the interface."
            : "Access was not granted.";
        if (!granted) {
            grantButton.disabled = false;
        }
    });
}
