const fs = require('node:fs');
const path = require('node:path');
const ts = require('../browser-extension/node_modules/typescript');
const root = path.resolve(__dirname, '..');
const fix = process.argv.includes('--fix');
const excluded = new Set(['.git', '.local', '.artifacts', 'node_modules', 'bin', 'obj', 'lib', 'dist', 'ort']);
function* files(dir) {
	for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
		const full = path.join(dir, entry.name);
		if (entry.isDirectory() && !excluded.has(entry.name)) { yield* files(full); }
		else if (entry.isFile() && /\.(?:[cm]?js|tsx?|jsx|cshtml|html)$/.test(entry.name)) { yield full; }
	}
}
let total = 0;
let changed = 0;
for (const file of files(root)) {
	let text = fs.readFileSync(file, 'utf8');
	const regions = /\.(?:cshtml|html)$/.test(file)
		? [...text.matchAll(/<script\b[^>]*>([\s\S]*?)<\/script>/gi)].map(
			m => ({ text: m[1], offset: m.index + m[0].indexOf('>') + 1 }))
		: [{ text, offset: 0 }];
	const edits = [];
	for (const region of regions) {
		const source = ts.createSourceFile(file + '.ts', region.text, ts.ScriptTarget.Latest, true,
			/\.tsx$/.test(file) ? ts.ScriptKind.TSX : ts.ScriptKind.TS);
		function wrap(node) {
			if (!node || ts.isBlock(node)) { return; }
			total++;
			const start = node.getStart(source) + region.offset;
			const end = node.end + region.offset;
			const indent = text.slice(text.lastIndexOf('\n', start - 1) + 1).match(/^[\t ]*/)[0];
			const nl = text.includes('\r\n') ? '\r\n' : '\n';
			edits.push({ pos: start, text: '{' + nl + indent + '\t' }, { pos: end, text: nl + indent + '}' });
		}
		function visit(node) {
			if (ts.isIfStatement(node)) {
				wrap(node.thenStatement);
				if (node.elseStatement && !ts.isIfStatement(node.elseStatement)) { wrap(node.elseStatement); }
			}
			ts.forEachChild(node, visit);
		}
		visit(source);
	}
	if (!edits.length) { continue; }
	if (!fix) { console.error(path.relative(root, file) + ': ' + edits.length / 2); continue; }
	for (const edit of edits.sort((a, b) => b.pos - a.pos)) { text = text.slice(0, edit.pos) + edit.text + text.slice(
		edit.pos); }
	fs.writeFileSync(file, text);
	changed++;
}
console.log(`JavaScript/TypeScript: ${total} unbraced branches; ${changed} files updated.`);
if (!fix && total) { process.exitCode = 1; }
