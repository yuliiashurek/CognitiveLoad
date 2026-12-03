export type GazePolicy = "Disabled" | "Optional" | "Required";
export function gazePolicyDecision(policy: GazePolicy):
	{
		requestCamera: boolean;
		allowContinueWithoutGaze: boolean
	}
{
	return {
		requestCamera: policy !== "Disabled",
		allowContinueWithoutGaze: policy === "Optional"
	};
}
