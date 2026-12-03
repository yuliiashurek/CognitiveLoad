const fs = require("node:fs");
const path = require("node:path");
const projectRoot = path.resolve(__dirname, "..");
const clientRoot = path.join(projectRoot, "src/CognitiveLoad.ParticipantWeb/ClientApp");
process.env.ESBUILD_BINARY_PATH = path.join(clientRoot, "node_modules/@esbuild/win32-x64/esbuild.exe");
const esbuild = require(path.join(clientRoot, "node_modules/esbuild/lib/main.js"));
const aliases = {
  "@cognitive-load/browser-gaze-core": path.join(projectRoot, "browser-gaze-core/src/index.ts"),
  "@cognitive-load/browser-tracking-core": path.join(projectRoot, "browser-tracking-core/src/index.ts"),
  "onnxruntime-web": path.join(projectRoot, "browser-gaze-core/node_modules/onnxruntime-web/dist/ort.bundle.min.mjs")
};

// Feed permitted workspace files explicitly. Native directory discovery otherwise
// probes the user's unrelated profile ancestors in this restricted environment.
const workspaceFiles = {
  name: "explicit-workspace-files",
  setup(build) {
    build.onResolve({ filter: /.*/ }, args => {
      let target = aliases[args.path];
      if (!target && (args.kind === "entry-point" || args.path.startsWith("."))) {
        target = path.resolve(args.importer ? path.dirname(args.importer) : clientRoot, args.path);
      }
      if (!target) return { errors: [{ text: "Unmapped build import: " + args.path }] };
      const rootPrefix = projectRoot.toLowerCase() + path.sep;
      if (!target.toLowerCase().startsWith(rootPrefix)) throw new Error("Build import outside project: " + target);
      const candidates = [target, target + ".ts", target + ".js", target + ".mjs", path.join(target, "index.ts")];
      const file = candidates.find(candidate => fs.existsSync(candidate) && fs.statSync(candidate).isFile());
      return file ? { path: file, namespace: "workspace-files" } : { errors: [{ text: "Missing build file: " + target }] };
    });
    build.onLoad({ filter: /.*/, namespace: "workspace-files" }, args => ({
      contents: fs.readFileSync(args.path, "utf8"),
      loader: args.path.endsWith(".ts") ? "ts" : args.path.endsWith(".json") ? "json" : "js"
    }));
  }
};

(async () => {
  for (const [entry, output, target] of [
    ["src/hosted-runner.ts", "hosted-runner.js", "chrome102"],
    ["src/reference-runner.ts", "reference-runner.js", "chrome102"],
    ["../../../browser-gaze-core/src/frame-worker.ts", "gaze-frame-worker.js", "chrome120"],
    ["src/external-gaze.ts", "external-gaze.js", "chrome102"]
  ]) {
    const result = await esbuild.build({
      entryPoints: [entry], bundle: true, format: "iife", platform: "browser", target,
      absWorkingDir: clientRoot, tsconfigRaw: {}, plugins: [workspaceFiles], write: false,
      outfile: output, sourcemap: false, logLevel: "warning"
    });
    const destination = path.join(clientRoot, "../wwwroot/js", output);
    fs.writeFileSync(destination, result.outputFiles[0].contents);
    console.log(output + ": " + result.outputFiles[0].contents.length + " bytes");
  }
  const ortRoot = path.join(projectRoot, "browser-gaze-core/node_modules/onnxruntime-web/dist");
  const ortTarget = path.join(clientRoot, "../wwwroot/js/ort");
  fs.mkdirSync(ortTarget, { recursive: true });
  let copied = 0;
  for (const name of fs.readdirSync(ortRoot)) {
    if (/^ort-wasm.*\.(mjs|wasm)$/.test(name)) {
      fs.copyFileSync(path.join(ortRoot, name), path.join(ortTarget, name));
      copied++;
    }
  }
  console.log("ORT assets: " + copied);
})().catch(error => { console.error(error); process.exitCode = 1; }).finally(() => esbuild.stop());
