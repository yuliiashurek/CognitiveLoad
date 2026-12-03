const fs = require('node:fs');
const path = require('node:path');
const Module = require('node:module');
const root = path.resolve(__dirname, '..');
const client = path.join(root, 'src/CognitiveLoad.ParticipantWeb/ClientApp');
const esbuild = require(path.join(client, 'node_modules/esbuild'));
const ts = require(path.join(client, 'node_modules/typescript'));
const aliases = {
  '@cognitive-load/browser-gaze-core': path.join(root, 'browser-gaze-core/src/index.ts'),
  '@cognitive-load/browser-tracking-core': path.join(root, 'browser-tracking-core/src/index.ts'),
  'onnxruntime-web': path.join(root, 'browser-gaze-core/node_modules/onnxruntime-web/dist/ort.bundle.min.mjs')
};
const virtualFiles = {
  name: 'read-authorized-source-files',
  setup(build) {
    build.onResolve({filter: /.*/}, args => {
      if (args.path.startsWith('node:')) return {path: args.path, external: true};
      let file = aliases[args.path];
      if (!file && (args.kind === 'entry-point' || args.path.startsWith('.') || path.isAbsolute(args.path))) {
        const base = path.resolve(args.resolveDir || process.cwd(), args.path);
        file = [base, base+'.ts', base+'.js', base+'.mjs', path.join(base,'index.ts')].find(p => {
          try { return fs.statSync(p).isFile(); } catch { return false; }
        });
      }
      if (!file) file = Module.createRequire(path.join(args.resolveDir || client,'package.json')).resolve(args.path);
      return {path:file, namespace:'source'};
    });
    build.onLoad({filter:/.*/, namespace:'source'}, args => ({
      contents: fs.readFileSync(args.path,'utf8'), resolveDir:path.dirname(args.path),
      loader: args.path.endsWith('.ts') ? 'ts' : args.path.endsWith('.json') ? 'json' : 'js'
    }));
  }
};

async function main() {
  if (process.argv[2] === 'build') {
    for (const [input, output] of [
      ['src/CognitiveLoad.ParticipantWeb/ClientApp/src/external-gaze.ts','src/CognitiveLoad.ParticipantWeb/wwwroot/js/external-gaze.js'],
      ['src/CognitiveLoad.ParticipantWeb/ClientApp/src/hosted-runner.ts','src/CognitiveLoad.ParticipantWeb/wwwroot/js/hosted-runner.js'],
      ['browser-extension/src/content.ts','browser-extension/dist/content.js']
    ]) {
      await esbuild.build({entryPoints:[path.join(root,input)],outfile:path.join(root,output),bundle:true,
        format:'iife',platform:'browser',target:'chrome102',tsconfigRaw:{},plugins:[virtualFiles],logLevel:'info'});
    }
    return;
  }
  // Compile TypeScript tests in memory; no tsx user-profile lookup is needed.
  const originalResolve = Module._resolveFilename;
  Module._resolveFilename = function(request,parent,...rest) {
    if (request === 'onnxruntime-web') return path.join(root,'browser-gaze-core/node_modules/onnxruntime-web/dist/ort.node.min.js');
    return originalResolve.call(this, aliases[request] || request,parent,...rest);
  };
  Module._extensions['.ts'] = (module, file) => module._compile(ts.transpileModule(fs.readFileSync(file,'utf8'), {
    compilerOptions:{target:ts.ScriptTarget.ES2022,module:ts.ModuleKind.CommonJS,esModuleInterop:true}
  }).outputText,file);
  for (const name of ['session-calibration','calibration-collection']) require(path.join(client,'tests',name+'.test.ts'));
  // Keep fixture plugins first so their camera mocks take precedence.
  const buildWrapper = options => esbuild.build({...options,absWorkingDir:client,tsconfigRaw:{},plugins:[...(options.plugins||[]),virtualFiles]});
  const fixtureSource = fs.readFileSync(path.join(client,'tests/external-gaze.test.mjs'),'utf8');
  const compiled = ts.transpileModule(fixtureSource.replace('import { build } from \'esbuild\';','const build = globalThis.fixtureBuild;'),{
    compilerOptions:{target:ts.ScriptTarget.ES2022,module:ts.ModuleKind.CommonJS,esModuleInterop:true}
  }).outputText;
  globalThis.fixtureBuild = buildWrapper;
  process.chdir(client);
  const fixtureModule = new Module(path.join(client,'tests/external-gaze.test.cjs'),module);
  fixtureModule.filename = path.join(client,'tests/external-gaze.test.cjs');
  fixtureModule.paths = Module._nodeModulePaths(path.join(client,'tests'));
  fixtureModule._compile(compiled,fixtureModule.filename);
}
main().catch(error => {console.error(error);process.exitCode=1;});
