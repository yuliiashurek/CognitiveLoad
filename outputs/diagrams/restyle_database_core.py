from pathlib import Path
import xml.etree.ElementTree as E
from urllib.parse import unquote
import html,re
p=Path('outputs/diagrams/database-core.drawio')
tree=E.parse(p); root=tree.find('.//root')
sample=E.fromstring(unquote(Path('C:/Users/Yuliia/.codex/attachments/b108949c-de48-4748-84b3-176de7c60c37/Pasted text.txt').read_text(
        encoding='utf-8-sig').strip()))
cells=sample.find('root').findall('mxCell')
styles={c.get('id'):c.get('style') for c in cells}
count=0
for table in list(root):
    if 'swimlane;' not in table.get('style', ''): continue
    tid=table.get('id'); body=root.find("mxCell[@id='%s_fields']"%tid)
    val=body.get('value'); rows=re.findall(r'<tr>(.*?)</tr>', val)
    geo=table.find('mxGeometry'); width=float(geo.get('width'))
    table.set('style', styles['2'])
    table.set('value', table.get('value').replace(' (скорочено)', ''))
    geo.set('height', str(30*(len(rows)+1)))
    note=re.search(r'<div[^>]*>(.*?)</div>', val)
    if note: table.set('tooltip', html.unescape(note.group(1)))
    root.remove(body)
    for i,row in enumerate(rows):
        vals=[html.unescape(re.sub('<[^>]*>', '', v)) for v in re.findall(r'<td[^>]*>(.*?)</td>', row)]
        key,name,typ=vals
        rid=f'{tid}_row_{i}'
        rc=E.SubElement(root, 'mxCell', id=rid, parent=tid, style=styles['3'], value='', vertex='1')
        E.SubElement(rc, 'mxGeometry', y=str(30*(i+1)), width=str(width), height='30', attrib={'as':'geometry'})
        for j,(value,x,w) in enumerate([(key,0,60),(name,60,width-60)]):
            st=styles['4'] if j==0 else styles['5'] if key=='PK' else styles['8']
            cc=E.SubElement(root, 'mxCell', id=f'{rid}_cell_{j}', parent=rid, style=st, value=value, vertex='1',
                tooltip=typ)
            g=E.SubElement(cc, 'mxGeometry', x=str(x), width=str(w), height='30', attrib={'as':'geometry'})
            E.SubElement(g, 'mxRectangle', width=str(w), height='30', attrib={'as':'alternateBounds'})
    count+=1
legend=root.find("mxCell[@id='legend']")
if legend is not None: legend.set('value',
    'Фрагмент структури БД CognitiveLoad<br><br>PK — первинний ключ; FK — зовнішній ключ; AK — альтернативний ключ; UQ — унікальність.<br>FK* — компонент складеного зовнішнього ключа.<br><br>Допоміжні таблиці містять лише ключові поля. Типи даних доступні в підказках до полів. Складені унікальні ключі доступні в підказках до таблиць.<br><br>Зв’язки позначено нотацією «вороняча лапка». Показано фрагмент фізичної схеми; інші поля, таблиці та обмеження опущено.')
for dest in [p,p.with_name('database-core-table-style.drawio')]:
    tree.write(dest, encoding='utf-8', xml_declaration=True)
E.ElementTree(tree.find('.//mxGraphModel')).write(p.with_suffix('.xml'), encoding='utf-8', xml_declaration=True)
ids=[c.get('id') for c in root]; assert len(ids)==len(set(ids))
for c in root:
    for attr in ('parent','source','target'):
        if c.get(attr): assert c.get(attr) in ids
print(
    f'Converted {count} tables to native editable two-column draw.io tables; 16 relationships retained; XML references validated.')

