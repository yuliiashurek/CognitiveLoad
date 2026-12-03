from pathlib import Path
import zipfile,xml.etree.ElementTree as E,re,json,copy
import openpyxl
p=Path(__file__).parent
sourcebook=openpyxl.load_workbook(p/'integral-all-successful.xlsx', data_only=False)
S='http://schemas.openxmlformats.org/spreadsheetml/2006/main'
R='http://schemas.openxmlformats.org/officeDocument/2006/relationships'
C='http://schemas.openxmlformats.org/drawingml/2006/chart'
E.register_namespace('', S);E.register_namespace('r', R)
q=lambda t:'{'+S+'}'+t
with zipfile.ZipFile(p/'integral-all-successful.xlsx') as z: files={k:z.read(k) for k in z.namelist()}
wb=E.fromstring(files['xl/workbook.xml']);ss=E.fromstring(files['xl/sharedStrings.xml'])
strings=[''.join(x.itertext()) for x in ss]
names=[x.get('name') for x in wb.find(q('sheets'))]
roots={n:E.fromstring(files[f'xl/worksheets/sheet{i+1}.xml']) for i,n in enumerate(names)}
rename={'Усі проходження':'Дані','Параметри':'Масштаби та ваги'}
def col(s):
 v=0
 for c in s:v=v*26+ord(c)-64
 return v
def letter(n):
 s=''
 while n:n,k=divmod(n-1, 26);s=chr(65+k)+s
 return s
def coords(a):
 m=re.fullmatch(r'(\$?)([A-Z]+)(\$?)(\d+)', a);return col(m[2]),int(m[4]),m[1],m[3]
def value(c):
 v=c.find(q('v'))
 return strings[int(v.text)] if c.get('t')=='s' else ''.join(c.find(q('is')).itertext()) if c.get('t')=='inlineStr' else v.text if v is not None else None
keep={'AnonymousCode','StartedAt','FinishedAt','ParticipantAge','TaskCompletionTime','WeightedErrorRate','InteractionOverhead','InactivityRatio','RelativeMousePathLength','RevisitRate','QuadrantGazeDwellDuration','RawNasaTlxScore','NasaMentalDemand','NasaPhysicalDemand','NasaTemporalDemand','NasaPerformance','NasaEffort','NasaFrustration'}
raw=roots['Усі проходження']; rawcols={coords(c.get('r'))[0]:value(c) for c in raw.find(q('sheetData'))[0]}
deleted={k for k,v in rawcols.items() if v not in keep}
def mapping(n, c, r):
 dc=set();dr=set()
 if n=='Усі проходження':dc=deleted
 if n=='Розрахунок':dc={8,17,24,35,43}
 if n=='Параметри':dr={11}
 if n=='Залежності' and 95<=r<=154:dc={7}
 if n=='Кореляції':
  dr={11,23}
  if 16<=r<=24:dc={8}
 if c in dc or r in dr:return None
 return c-sum(x<c for x in dc),r-sum(x<r for x in dr)
def address(a, n):
 c,r,ac,ar=coords(a);v=mapping(n, c, r)
 return ac+letter(v[0])+ar+str(v[1]) if v else '#REF!'
def area(a, n):
 if ':' not in a:return address(a, n)
 a,b=a.split(':');c,r,ac,ar=coords(a);d,s,bc,br=coords(b)
 points=[mapping(n, x, y) for x in range(c, d+1) for y in range(r, s+1)];points=[v for v in points if v]
 if not points:return '#REF!'
 return ac+letter(min(v[0] for v in points))+ar+str(min(v[1] for v in points))+':'+bc+letter(max(v[0] for v in points))+br+str(
     max(v[1] for v in points))
pattern=re.compile(
    r"(?<![\w.])(?:(?:'((?:[^']|'')+)'|([\w ]+))!)?(\$?[A-Z]{1,3}\$?\d+(?::\$?[A-Z]{1,3}\$?\d+)?)(?![\w(])")
def formula(f, n):
 def sub(m):
  sh=m[1].replace("''", "'") if m[1] else m[2];sh=sh or n
  if sh not in roots:return m[0]
  a=area(m[3], sh)
  return ("'"+rename.get(sh, sh)+"'!" if m[1] or m[2] else '')+a
 # Quoted text is not a reference.
 chunks=re.split(r'("(?:[^"]|"")*")', f)
 return ''.join(x if i%2 else pattern.sub(sub, x) for i, x in enumerate(chunks))
def settext(root, addr, text):
 sd=root.find(q('sheetData'));rr=coords(addr)[1];row=next((x for x in sd if x.get('r')==str(rr)), None)
 if row is None:row=E.SubElement(sd, q('row'), r=str(rr))
 cell=next((x for x in row if x.get('r')==addr), None)
 if cell is None:cell=E.SubElement(row, q('c'), r=addr)
 cell.clear();cell.set('r', addr);cell.set('t', 'inlineStr');E.SubElement(E.SubElement(cell, q('is')), q('t')).text=text
settext(roots['Висновки'], 'B21', 'Сім графіків змінних метрик. У Підшкали TLX виберіть показник у B3.')
for row in list(roots['Висновки'].find(q('sheetData'))):
 if 17<=int(row.get('r'))<=20:roots['Висновки'].find(q('sheetData')).remove(row)
for n,root in roots.items():
 for row in list(root.find(q('sheetData'))):
  oldr=int(row.get('r'))
  for cell in list(row):
   old=cell.get('r');c,r,_,_=coords(old);new=mapping(n, c, r)
   if not new or (n=='Усі проходження' and r>=63):row.remove(cell);continue
   f=cell.find(q('f'))
   if f is not None:
    txt=sourcebook[n][old].value.lstrip('=');f.attrib.clear()
    if n=='Розрахунок' and c==25:txt=txt.replace(f'R{r}:X{r})=7', f'R{r}:W{r})=6').replace(f'+X{r}*Параметри!F11', '')
    if n=='Розрахунок' and c==45:txt=txt.replace(f'COUNT(AK{r}:AR{r})=8', f'COUNT(AK{r}:AP{r},AR{r})=7').replace(
        f'+AQ{r}*Параметри!J11', '')
    if n=='Підшкали TLX':txt=txt.replace('>=7', '>=6')
    f.text=formula(txt, n)
    assert '#REF!' not in f.text,(n,old,f.text)
   cell.set('r', letter(new[0])+str(new[1]));cell.attrib.pop('s', None)
  row.attrib.pop('ht', None);row.attrib.pop('customHeight', None);row.attrib.pop('s', None);row.attrib.pop(
      'customFormat', None)
  if len(row):row.set('r', str(coords(row[0].get('r'))[1]))
  else:root.find(q('sheetData')).remove(row)
 for tag in ['mergeCells','conditionalFormatting','cols','pageMargins','pageSetup','printOptions','tableParts']:
  for child in list(root.findall(q(tag))):root.remove(child)
 for view in root.iter(q('sheetView')):view.set('showGridLines', '1');view.attrib.pop('zoomScale', None);view.set(
     'tabSelected', '0')
 for node in root.iter():
  if node.tag.endswith('}formula1') and node.text:node.text=formula(node.text, n)
 for dim in root.findall(q('dimension')):dim.set('ref', 'A1:'+letter(max(coords(c.get('r'))[0] for c in root.iter(q('c'))))+str(max(coords(c.get('r'))[1] for c in root.iter(q('c')))))
 for cell in root.iter(q('c')):
  c,r,_,_=coords(cell.get('r'))
  bold=(n in ['Усі проходження','Розрахунок'] and r==1) or (n=='Параметри' and r in [4,23]) or (n=='Кореляції' and r in [4,15]) or (n=='Залежності' and r==95) or (n=='Підшкали TLX' and r==77) or (n=='Висновки' and r==6)
  cell.set('s', '1' if bold else '2' if n=='Усі проходження' and rawcols[next(k for k in rawcols if mapping(n, k, r)==(c,r))] in ['StartedAt','FinishedAt'] and 2<=r<=60 else '0')
 # Keep useful column widths without colors, fills, or custom fonts.
 cols=E.Element(q('cols'));cols.append(E.Element(q('col'), min='1', max='26', width='16', customWidth='1'));root.insert(
     list(root).index(root.find(q('sheetData'))), cols)
 if n=='Усі проходження':
  cols.clear()
  for i,k in enumerate([v for k,v in sorted(rawcols.items()) if k not in deleted], 1):E.SubElement(cols, q('col'),
      min=str(i), max=str(i), width=str(max(20, len(k)+2)), customWidth='1')
 if n in ['Кореляції','Розрахунок','Параметри']:
  cols[0].set('width', '24')
settext(raw, 'A63', 'Час початку та завершення у UTC. Тривалість завдання та погляду у мілісекундах.')
# Plain Excel styles. Preserve chart formatting in its independent drawing parts.
files['xl/styles.xml']=f'''<styleSheet xmlns="{S}"><numFmts count="1"><numFmt numFmtId="164" formatCode="dd.mm.yyyy hh:mm"/></numFmts><fonts count="2"><font><sz val="11"/><name val="Calibri"/><family val="2"/><scheme val="minor"/></font><font><b/><sz val="11"/><name val="Calibri"/><family val="2"/><scheme val="minor"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border/></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="3"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/><xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>'''.encode()
for i,n in enumerate(names, 1):files[f'xl/worksheets/sheet{i}.xml']=E.tostring(roots[n], encoding='utf-8')
# Update all native chart bindings, removing the constant-outcome chart and its anchor.
removedchart=None
for k in list(files):
 if re.fullmatch(r'xl/charts/chart\d+.xml', k):
  root=E.fromstring(files[k]);refs=list(root.iter('{'+C+'}f'))
  if any('Залежності' in f.text and re.search(r'\$?G\$?96', f.text) for f in refs):removedchart=k;continue
  for f in refs:f.text=formula(f.text, '')
  assert all('#REF!' not in f.text for f in refs)
  files[k]=E.tostring(root, encoding='utf-8')
assert removedchart
for k in list(files):
 if k.startswith('xl/drawings/_rels/') and k.endswith('.rels'):
  rel=E.fromstring(files[k]);bad=[x for x in rel if x.get('Target', '').endswith('/'+removedchart.split('/')[-1])]
  if bad:
   drawing=k.replace('/_rels/', '/').removesuffix('.rels');root=E.fromstring(files[drawing]);ids={x.get('Id') for x in bad}
   for anchor in list(root):
    if any(x.get('{'+R+'}id') in ids for x in anchor.iter()):root.remove(anchor)
   for x in bad:rel.remove(x)
   files[k]=E.tostring(rel, encoding='utf-8');files[drawing]=E.tostring(root, encoding='utf-8')
files.pop(removedchart)
for k in list(files):
 if k.startswith('xl/tables/') and k.endswith('.xml'):
  root=E.fromstring(files[k]);root.set('ref', f'A1:R60');cs=root.find(q('tableColumns'))
  if root.find(q('autoFilter')) is not None:root.find(q('autoFilter')).set('ref', 'A1:R60')
  for x in list(cs):
   if x.get('name') not in keep:cs.remove(x)
  cs.set('count', str(len(cs)))
  for i,x in enumerate(cs, 1):x.set('id', str(i))
  st=root.find(q('tableStyleInfo'))
  if st is not None:root.remove(st)
  files[k]=E.tostring(root, encoding='utf-8')
# Visible provenance is retained separately to avoid misrepresenting in_registry records.
prov=E.Element(q('worksheet'));E.SubElement(prov, q('sheetData'))
pc=E.Element(q('cols'));E.SubElement(pc, q('col'), min='1', max='4', width='40', customWidth='1');prov.insert(0, pc)
for i,t in enumerate(['Код проходження','ID виконання','Походження','Група джерела'], 1):settext(prov, letter(i)+'1', t)
data=json.loads((p/'analysis.json').read_text(encoding='utf-8'))
for r,item in enumerate(data['rows'], 2):
 for i,key in enumerate(['AnonymousCode','SessionTaskExecutionId','DataOrigin','SourceGroup'], 1):settext(prov,
     letter(i)+str(r), str(item[key]))
settext(prov, 'A63', '16 спостережень та 43 пов’язані записи. Це не незалежна перевірка на 59 нових людях.')
settext(prov, 'A65',
    'Позначення I7 та I8 збережено для версій формули. Сталий нульовий доданок неуспіху вилучено, фактично змінних 6 та 7.')
for c in prov.find(q('sheetData'))[0]:c.set('s', '1')
files['xl/worksheets/sheet8.xml']=E.tostring(prov, encoding='utf-8')
sheets=wb.find(q('sheets'));E.SubElement(sheets, q('sheet'), name='Походження', sheetId='8',
    attrib={'{'+R+'}id':'rIdProvenance'})
for sh in sheets:sh.set('name', rename.get(sh.get('name'), sh.get('name')))
order=['Дані','Залежності','Підшкали TLX','Кореляції','Масштаби та ваги','Розрахунок','Висновки','Походження']
sheets[:]=sorted(sheets, key=lambda s:order.index(s.get('name')))
for node in wb.iter(q('definedName')):
 if node.text:node.text=formula(node.text, '')
for view in wb.iter(q('workbookView')):view.set('activeTab', '0')
files['xl/workbook.xml']=E.tostring(wb, encoding='utf-8')
rel=E.fromstring(files['xl/_rels/workbook.xml.rels']);E.SubElement(rel,
    '{http://schemas.openxmlformats.org/package/2006/relationships}Relationship', Id='rIdProvenance',
    Type=R+'/worksheet', Target='worksheets/sheet8.xml');files['xl/_rels/workbook.xml.rels']=E.tostring(rel,
        encoding='utf-8')
ct=E.fromstring(files['[Content_Types].xml']);E.SubElement(ct,
    '{http://schemas.openxmlformats.org/package/2006/content-types}Override', PartName='/xl/worksheets/sheet8.xml',
    ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml')
for node in list(ct):
 if node.get('PartName')=='/'+removedchart:ct.remove(node)
E.register_namespace('', 'http://schemas.openxmlformats.org/package/2006/content-types')
files['[Content_Types].xml']=E.tostring(ct, encoding='utf-8', xml_declaration=True)
with zipfile.ZipFile(p/'integral-all-successful-ordered.xlsx', 'w', zipfile.ZIP_DEFLATED) as z:
 for k,v in files.items():z.writestr(k, v)
print('Saved 8 ordered sheets, 18 source columns, 15 charts; no broken formula references.')
