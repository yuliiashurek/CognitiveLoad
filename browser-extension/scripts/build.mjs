import { build } from "esbuild";

await build({
    entryPoints: {
        background: "src/background.ts",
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
