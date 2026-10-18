import { build } from "esbuild";

const webOrigin = new URL(process.env.PARTICIPANT_WEB_ORIGIN ?? "https://localhost:7016");
if (webOrigin.protocol !== "https:" || webOrigin.username || webOrigin.password || webOrigin.pathname !== "/" || webOrigin.search || webOrigin.hash)
    throw new Error("PARTICIPANT_WEB_ORIGIN must be a public HTTPS origin without credentials or a path.");
await build({
    define: { __PARTICIPANT_WEB_ORIGIN__: JSON.stringify(webOrigin.origin) },
    entryPoints: {
        background: "src/background.ts",
        discovery: "src/discovery.ts",
        content: "src/content.ts",
        permission: "src/permission.ts"
    },
    bundle: true,
    outdir: "dist",
    format: "iife",
    platform: "browser",
    target: "chrome102",
    sourcemap: true,
    logLevel: "info"
});
