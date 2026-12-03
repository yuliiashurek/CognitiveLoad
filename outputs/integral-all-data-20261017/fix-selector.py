from pathlib import Path
import zipfile
from lxml import etree as E
p=Path(__file__).parent
with zipfile.ZipFile(p/'integral-all-successful-fixed.xlsx') as z:parts={k:z.read(k) for k in z.namelist()}
S='http://schemas.openxmlformats.org/spreadsheetml/2006/main'
q=lambda t:f'{{{S}}}{t}'
w=E.fromstring(parts['xl/workbook.xml']);dn=w.find(q('definedNames'))
if dn is None:
 dn=E.Element(q('definedNames'));w.insert(list(w).index(w.find(q('sheets')))+1, dn)
E.SubElement(dn, q('definedName'), name='MetricChoices').text="'Масштаби та ваги'!$B$5:$B$11"
r=E.fromstring(parts['xl/worksheets/sheet3.xml']);ext=r.find(q('extLst'))
if ext is not None:r.remove(ext)
dvs=E.Element(q('dataValidations'), count='1')
dv=E.SubElement(dvs, q('dataValidation'), type='list', allowBlank='0', showDropDown='0', showErrorMessage='1',
    errorTitle='Виберіть показник', error='Виберіть один із показників у списку.', sqref='B3')
E.SubElement(dv, q('formula1')).text='MetricChoices'
idx=next(
    (i for i,x in enumerate(r) if E.QName(x).localname in ['hyperlinks','printOptions','pageMargins','pageSetup','headerFooter','drawing','legacyDrawing','extLst']),
    len(r))
r.insert(idx, dvs)
parts['xl/workbook.xml']=E.tostring(w, encoding='UTF-8', xml_declaration=True)
parts['xl/worksheets/sheet3.xml']=E.tostring(r, encoding='UTF-8', xml_declaration=True)
with zipfile.ZipFile(p/'integral-all-successful-selectable.xlsx', 'w', zipfile.ZIP_DEFLATED) as z:
 for k,b in parts.items():z.writestr(k, b)
print('Added standard Excel dropdown with named range of seven variable metrics.')
