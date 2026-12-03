// Keep form state in the lifecycle API only, never in privacy-safe raw telemetry.
export function splitSemanticEvent(detail: Record<string, unknown>):
	{
		eventType: string;
		finalState: unknown;
		telemetryPayload: Record<string, unknown>
	}
{
	const { eventType, finalState, ...telemetryPayload } = detail;
	return {
		eventType: String(eventType),
		finalState,
		telemetryPayload
	};
}
