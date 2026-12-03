from pathlib import Path
import zipfile
from lxml import etree as E
p=Path(__file__).parent
with zipfile.ZipFile(p/'integral-excel-verified.xlsx') as z:parts={k:z.read(k) for k in z.namelist()}
S='http://schemas.openxmlformats.org/spreadsheetml/2006/main'; C='http://schemas.openxmlformats.org/drawingml/2006/chart'
w=E.fromstring(parts['xl/workbook.xml']);dn=w.find('{'+S+'}definedNames')
E.SubElement(dn, '{'+S+'}definedName', name='SelectedMetricValues').text="OFFSET('Розрахунок'!$B$2,0,MATCH('Підшкали TLX'!$B$3,'Масштаби та ваги'!$B$5:$B$11,0)-1,59,1)"
cp=w.find('{'+S+'}calcPr');cp.set('calcMode', 'auto');cp.set('forceFullCalc', '0');cp.set('fullCalcOnLoad', '1')
parts['xl/workbook.xml']=E.tostring(w, encoding='utf-8', xml_declaration=True)
count=0
for k in list(parts):
 if k.startswith('xl/charts/chart') and k.endswith('.xml'):
  r=E.fromstring(parts[k]);f=r.find('.//{'+C+'}xVal/{'+C+'}numRef/{'+C+'}f')
  if f is not None and 'Підшкали TLX' in f.text:
   f.text="'integral-excel-dynamic.xlsx'!SelectedMetricValues";count+=1
   parts[k]=E.tostring(r, encoding='utf-8', xml_declaration=True)
assert count==6
with zipfile.ZipFile(p/'integral-excel-dynamic.xlsx', 'w', zipfile.ZIP_DEFLATED) as z:
 for k,b in parts.items():z.writestr(k, b)
print('6 charts bound to dynamic named range')
