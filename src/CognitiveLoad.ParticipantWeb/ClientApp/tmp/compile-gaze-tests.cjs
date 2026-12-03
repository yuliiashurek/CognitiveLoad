const fs = require('node:fs');
const path = require('node:path');
const ts = require('../node_modules/typescript');
const root = 'tmp/gaze-capture-check';
const core = path.resolve('../../../browser-gaze-core/tmp/recovery-check/src/index.js').replaceAll('\\','/');
for (const file of ['src/gaze-adapter.ts', 'src/gaze-geometry.ts', 'tests/gaze-adapter.test.ts', 'tests/gaze-geometry.test.ts']) {
  let output = ts.transpileModule(fs.readFileSync(file, 'utf8'), {compilerOptions:{target:ts.ScriptTarget.ES2022,module:ts.ModuleKind.CommonJS,esModuleInterop:true}}).outputText;
  output = output.replaceAll('require("@cognitive-load/browser-gaze-core")', 'require('+JSON.stringify(core)+')');
  fs.writeFileSync(path.join(root,file.replace(/\.ts$/, '.js')),output);
}

