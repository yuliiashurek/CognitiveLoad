const fs = require('node:fs');
const path = require('node:path');
const ts = require('../browser-extension/node_modules/typescript');
const root = path.resolve(__dirname, '..');
const check = process.argv.includes('--check');
const excluded = new Set(['.git', '.artifacts', 'node_modules', 'bin', 'obj', 'lib', 'dist', 'ort', 'account-test-db']);
function* files(dir)
{
	for (const entry of fs.readdirSync(dir, { withFileTypes: true }))
	{
		const full = path.join(dir, entry.name);
		if (entry.isDirectory() && !excluded.has(entry.name)) { yield* files(full); }
		else if (entry.isFile() && /\.(?:[cm]?js|tsx?|jsx|cshtml|html)$/.test(entry.name)) { yield full; }
	}
}
function width(value) { return value.replace(/\t/g, '    ').length; }
function leaves(node, source)
{
	const children = node.getChildren(source);
	return children.length ? children.flatMap(child => leaves(child, source)) : [node.getText(source)];
}
let changed = 0;
for (const file of files(root))
{
	const original = fs.readFileSync(file, 'utf8');
	let text = original;
	const nl = text.includes('\r\n') ? '\r\n' : '\n';
	for (let pass = 0; pass < 12; pass++)
	{
		const regions = /\.(?:cshtml|html)$/.test(file)
			? [...text.matchAll(/<script\b[^>]*>([\s\S]*?)<\/script>/gi)].map(
				m => ({ text: m[1], offset: m.index + m[0].indexOf('>') + 1 }))
			: [{ text, offset: 0 }];
		const edits = [];
		for (const region of regions)
		{
			const source = ts.createSourceFile(file + '.ts', region.text, ts.ScriptTarget.Latest, true,
				/\.[jt]sx$/.test(file) ? ts.ScriptKind.TSX : ts.ScriptKind.TS);
			function visit(node)
			{
				const items = node.parameters || node.arguments;
				if (items?.length)
				{
					const children = node.getChildren(source);
					const open = children.find(child => child.kind === ts.SyntaxKind.OpenParenToken);
					const close = children.find(child => child.kind === ts.SyntaxKind.CloseParenToken);
					if (open && close)
					{
						let cursor = open.end + region.offset;
						const line = text.lastIndexOf('\n', cursor - 1) + 1;
						const indentWidth = width(text.slice(line).match(/^[\t ]*/)[0]) + 4;
						const indent = '\t'.repeat(Math.floor(indentWidth / 4)) + ' '.repeat(indentWidth % 4);
						let column = width(text.slice(line, cursor));
						const local = [];
						let safe = true;
						for (let i = 0; i < items.length; i++)
						{
							const item = items[i], start = item.getStart(source) + region.offset, end = item.end + region.offset;
							const gap = text.slice(cursor, start), content = text.slice(start, end);
							if (!(i === 0 ? /^\s*$/ : /^\s*,\s*$/).test(gap)) { safe = false; break; }
							let space = i === 0 ? '' : ' ';
							if (i > 0) { column++; }
							if (column + space.length + width(content.split('\n')[0].replace(/\r$/, '')) + 1 > 120) { space = nl + indent; }
							const value = (i === 0 ? '' : ',') + space;
							if (gap !== value) { local.push({ start: cursor, end: start, value }); }
							column = space.includes('\n') ? width(indent) : column + space.length;
							column = content.includes('\n') ? width(content.slice(content.lastIndexOf('\n') + 1)) : column + width(
								content);
							cursor = end;
						}
						const end = close.getStart(source) + region.offset, tail = text.slice(cursor, end);
						if (/^\s*,?\s*$/.test(tail))
						{
							const value = tail.includes(',') ? ',' : '';
							if (tail !== value) { local.push({ start: cursor, end, value }); }
						}
						if (safe) { edits.push(...local); }
					}
				}
				ts.forEachChild(node, visit);
			}
			visit(source);
		}
		if (!edits.length) { break; }
		for (const edit of edits.sort((a, b) => b.start - a.start)) { text = text.slice(0, edit.start) + edit.value + text.slice(
			edit.end); }
	}
	if (text === original) { continue; }
	if (!/\.(?:cshtml|html)$/.test(file))
	{
		const before = ts.createSourceFile(file, original, ts.ScriptTarget.Latest, true);
		const after = ts.createSourceFile(file, text, ts.ScriptTarget.Latest, true);
		if (JSON.stringify(leaves(before, before)) !== JSON.stringify(leaves(after, after))) { throw new Error(
			'Token changes detected: ' + file); }
	}
	changed++;
	if (check) { console.log(path.relative(root, file)); }
	else { fs.writeFileSync(file, text); }
}
console.log(`JavaScript/TypeScript: ${changed} files ${check ? 'need changes' : 'updated'}; token sequences preserved.`);
if (check && changed) { process.exitCode = 1; }
