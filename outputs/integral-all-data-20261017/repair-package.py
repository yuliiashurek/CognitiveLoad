from pathlib import Path
from lxml import etree as E
import zipfile
p=Path(__file__).parent
with zipfile.ZipFile(p/'integral-all-successful-ordered.xlsx') as z:parts={k:z.read(k) for k in z.namelist()}
with zipfile.ZipFile(p/'integral-all-successful.xlsx') as z:original={k:z.read(k) for k in z.namelist()}
removed={k for k in parts if k=='xl/calcChain.xml' or k.startswith('xl/tables/')}
MC='http://schemas.openxmlformats.org/markup-compatibility/2006'
fixed=0
for k,b in list(parts.items()):
 if not k.endswith(('.xml','.rels')):continue
 root=E.fromstring(b)
 if k in original:
  old=E.fromstring(original[k]);ns=dict(root.nsmap)
  for prefix,uri in old.nsmap.items():
   if prefix not in ns:ns[prefix]=uri
  if ns!=root.nsmap:
   new=E.Element(root.tag, nsmap=ns);new.attrib.update(root.attrib);new.text=root.text;new.extend(root);root=new;fixed+=1
 for node in root.iter():
  for attr in [f'{{{MC}}}Ignorable','Requires']:
   if node.get(attr):
    assert all(prefix in node.nsmap for prefix in node.get(attr).split()),(k,node.get(attr))
 if k.endswith('.rels'):
  for child in list(root):
   if child.get('Type', '').endswith(('/calcChain','/table')):root.remove(child)
 if k=='[Content_Types].xml':
  for child in list(root):
   if child.get('PartName', '').lstrip('/') in removed:root.remove(child)
 if k=='xl/workbook.xml':
  cp=root.find('{http://schemas.openxmlformats.org/spreadsheetml/2006/main}calcPr');cp.set('fullCalcOnLoad', '1');cp.set(
      'forceFullCalc', '1')
 parts[k]=E.tostring(root, encoding='UTF-8', xml_declaration=True)
for k in removed:parts.pop(k, None)
out=p/'integral-all-successful-fixed.xlsx'
with zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED) as z:
 for k,b in parts.items():z.writestr(k, b)
print(f'Restored namespace declarations in {fixed} parts; removed obsolete calculation chain and orphan tables.')
