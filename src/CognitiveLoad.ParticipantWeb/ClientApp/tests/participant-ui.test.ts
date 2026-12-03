import assert from "node:assert/strict";
import test from "node:test";
import { sanitizeDiagnosticText } from "../src/hosted-diagnostics";
import { confirmWithDialog, humanizeHostedError, setButtonLoading } from "../src/participant-ui";

test("loading state disables the primary action and exposes aria-busy", () =>
{
	const attributes = new Map<string, string>();
	const button = {
		disabled: false,
		textContent: "",
		setAttribute: (key: string, value: string) => attributes.set(key, value)
	} as unknown as HTMLButtonElement;
	setButtonLoading(button, true, "Завершити завдання", "Зберігаємо…");
	assert.equal(button.disabled, true);
	assert.equal(button.textContent, "Зберігаємо…");
	assert.equal(attributes.get("aria-busy"), "true");
	setButtonLoading(button, false, "Спробувати ще раз", "Зберігаємо…");
	assert.equal(button.disabled, false);
	assert.equal(button.textContent, "Спробувати ще раз");
});

test("finish confirmation resolves only for explicit confirm", async () =>
{
	class FakeDialog
		extends EventTarget
	{
		public returnValue = "";
		public opened = false;
		public showModal()
		{
			this.opened = true;
		}
	}
	const dialog = new FakeDialog();
	const result = confirmWithDialog(dialog as unknown as HTMLDialogElement);
	assert.equal(dialog.opened, true);
	dialog.returnValue = "cancel";
	dialog.dispatchEvent(new Event("close"));
	assert.equal(await result, false);
});

test("user errors stay human while diagnostics redact all credential values", () =>
{
	assert.match(humanizeHostedError(new Error("HTTP telemetry flush failed")), /Не вдалося зберегти/);
	assert.match(humanizeHostedError(new Error("This Hosted interface is already active in another tab or window.")),
		/вже відкрите в іншій вкладці/);
	assert.match(humanizeHostedError(new Error("This browser does not support the Web Locks API required for safe Hosted capture.")),
		/не підтримує безпечний запуск/);
	const value = sanitizeDiagnosticText("rawToken=secret sessionAccessToken:abc producerCredential=xyz");
	assert.equal(value.includes("secret"), false);
	assert.equal(value.includes(":abc"), false);
	assert.equal(value.includes("=xyz"), false);
	assert.match(value, /\[redacted\]/);
});
