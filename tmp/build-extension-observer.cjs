const fs = require("node:fs");
const path = require("node:path");
const root = path.resolve(__dirname, "..");
const extension = path.join(root, "browser-extension");
process.env.ESBUILD_BINARY_PATH = path.join(extension, "node_modules/@esbuild/win32-x64/esbuild.exe");
const esbuild = require(path.join(extension, "node_modules/esbuild/lib/main.js"));
const participantOrigin = new URL(process.env.PARTICIPANT_WEB_ORIGIN || "https://localhost:7016");
if (participantOrigin.protocol !== "https:" || participantOrigin.username || participantOrigin.password || participantOrigin.pathname !== "/" || participantOrigin.search || participantOrigin.hash) throw new Error("Expected public HTTPS participant origin.");
const workspaceFiles = {
  name: "explicit-workspace-files",
  setup(build) {
    build.onResolve({ filter: /.*/ }, args => {
      let target = args.path === "@cognitive-load/browser-tracking-core" ? path.join(root, "browser-tracking-core/src/index.ts") : undefined;
      if (!target && (args.kind === "entry-point" || args.path.startsWith("."))) target = path.resolve(args.importer ? path.dirname(args.importer) : extension, args.path);
      if (!target || !target.toLowerCase().startsWith(root.toLowerCase() + path.sep)) return { errors: [{ text: "Unmapped workspace import: " + args.path }] };
      const file = [target, target + ".ts", target + ".js", path.join(target, "index.ts")].find(x => fs.existsSync(x) && fs.statSync(x).isFile());
      return file ? { path: file, namespace: "workspace-files" } : { errors: [{ text: "Missing workspace file: " + target }] };
    });
    build.onLoad({ filter: /.*/, namespace: "workspace-files" }, args => ({ contents: fs.readFileSync(args.path, "utf8"), loader: args.path.endsWith(".ts") ? "ts" : "js" }));
  }
};
(async () => {
  const result = await esbuild.build({
    entryPoints: { background: "src/background.ts", discovery: "src/discovery.ts", content: "src/content.ts", permission: "src/permission.ts" },
    define: { __PARTICIPANT_WEB_ORIGIN__: JSON.stringify(participantOrigin.origin) },
    bundle: true, outdir: "dist", format: "iife", platform: "browser", target: "chrome102", sourcemap: true,
    absWorkingDir: extension, tsconfigRaw: {}, plugins: [workspaceFiles], write: false, logLevel: "warning"
  });
  fs.mkdirSync(path.join(extension, "dist"), { recursive: true });
  for (const file of result.outputFiles) {
    if (!file.path.toLowerCase().startsWith(path.join(extension, "dist").toLowerCase() + path.sep)) throw new Error("Unexpected build output: " + file.path);
    fs.writeFileSync(file.path, file.contents);
    console.log(path.basename(file.path) + ": " + file.contents.length + " bytes");
  }
})().catch(error => { console.error(error); process.exitCode = 1; }).finally(() => esbuild.stop());
