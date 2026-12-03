import { build } from "esbuild";
import { cp, mkdir, readdir } from "node:fs/promises";
import path from "node:path";

await build({
	entryPoints: ["src/hosted-runner.ts"],
	bundle: true,
	outfile: "../wwwroot/js/hosted-runner.js",
	format: "iife",
	platform: "browser",
	target: "chrome102",
	sourcemap: false,
	logLevel: "info"
});

await build({
	entryPoints: ["src/reference-runner.ts"],
	bundle: true,
	outfile: "../wwwroot/js/reference-runner.js",
	format: "iife",
	platform: "browser",
	target: "chrome102",
	sourcemap: false,
	logLevel: "info"
});

const ortSource = "node_modules/@cognitive-load/browser-gaze-core/node_modules/onnxruntime-web/dist";
await build({
	entryPoints: ["../../../browser-gaze-core/src/frame-worker.ts"],
	bundle: true,
	outfile: "../wwwroot/js/gaze-frame-worker.js",
	format: "iife",
	platform: "browser",
	target: "chrome120",
	logLevel: "info"
});
await build({
	entryPoints: ["src/external-gaze.ts"],
	bundle: true,
	outfile: "../wwwroot/js/external-gaze.js",
	format: "iife",
	platform: "browser",
	target: "chrome102",
	logLevel: "info"
});
const ortTarget = "../wwwroot/js/ort";
await mkdir(ortTarget, { recursive: true });
for (const name of await readdir(ortSource))
{
	if (/^ort-wasm.*\.(mjs|wasm)$/.test(name))
	{
		await cp(path.join(ortSource, name), path.join(ortTarget, name));
	}
}
