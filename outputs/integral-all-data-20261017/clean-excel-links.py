from pathlib import Path
import zipfile
from lxml import etree as E
p=Path(__file__).parent
with zipfile.ZipFile(p/'integral-all-successful-selectable.xlsx') as z:parts={k:z.read(k) for k in z.namelist()}
S='http://schemas.openxmlformats.org/spreadsheetml/2006/main'
removed={k for k in parts if k.startswith('xl/externalLinks/') or k=='xl/calcChain.xml'}
for k,b in list(parts.items()):
 if k in removed:continue
 if k.endswith(('.xml','.rels')):
  r=E.fromstring(b)
  if k=='xl/workbook.xml':
   for x in r.findall('{'+S+'}externalReferences'):r.remove(x)
   cp=r.find('{'+S+'}calcPr');cp.set('calcMode', 'auto');cp.set('fullCalcOnLoad', '1')
  if k.endswith('.rels'):
   for x in list(r):
    if x.get('Type', '').endswith(('/externalLink','/calcChain')):r.remove(x)
  if k=='[Content_Types].xml':
   for x in list(r):
    if x.get('PartName', '').lstrip('/') in removed:r.remove(x)
  parts[k]=E.tostring(r, encoding='UTF-8', xml_declaration=True)
for k in removed:parts.pop(k)
with zipfile.ZipFile(p/'integral-excel-verified.xlsx', 'w', zipfile.ZIP_DEFLATED) as z:
 for k,b in parts.items():z.writestr(k, b)
print('Removed obsolete external link and calculation chain; automatic calculation enabled.')
