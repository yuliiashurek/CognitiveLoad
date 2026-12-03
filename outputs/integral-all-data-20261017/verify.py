import zipfile,xml.etree.ElementTree as E,json
from pathlib import Path
p=Path(__file__).parent
z=zipfile.ZipFile(p/'integral-all-successful.xlsx')
ns={'c':'http://schemas.openxmlformats.org/drawingml/2006/chart','s':'http://schemas.openxmlformats.org/spreadsheetml/2006/main'}
charts=[n for n in z.namelist() if '/charts/chart' in n and n.endswith('.xml')]
assert len(charts)==16
for n in charts:
    root=E.fromstring(z.read(n))
    assert len(root.findall('.//c:f', ns))>=2
    style=root.find('.//c:scatterStyle', ns)
    print(n.split('/')[-1], style.attrib if style is not None else None, 'points',
        len(root.findall('.//c:xVal//c:pt', ns)), len(root.findall('.//c:yVal//c:pt', ns)))
errors=[]
for n in z.namelist():
    if n.startswith('xl/worksheets/sheet') and n.endswith('.xml'):
        for c in E.fromstring(z.read(n)).findall('.//s:c', ns):
            if c.get('t')=='e':
                value=c.find('s:v', ns).text
                address=c.get('r');row_number=int(''.join(x for x in address if x.isdigit()))
                deliberate=(value=='#N/A' and ((n.endswith('sheet1.xml') and 75<=row_number<=133) or (n.endswith(
                    'sheet2.xml') and 96<=row_number<=154) or (n.endswith('sheet3.xml') and 78<=row_number<=136)))
                if not deliberate:errors.append((n,address,value))
assert not errors,errors
ss=E.fromstring(z.read('xl/worksheets/sheet7.xml'))
for cell in ['E2','F2']:
    c=next(c for c in ss.findall('.//s:c', ns) if c.get('r')==cell)
    assert c.get('t')!='s' and float(c.find('s:v', ns).text)>45000
d=json.loads((p/'analysis.json').read_text());v=json.loads((p/'formula-values.json').read_text())
ix={r['SessionTaskExecutionId']:i for i,r in enumerate(d['rows'])}
for name in ['seven','eight']:
    err=max(abs(v[name][ix[r['id']]][0]-r['fitted']) for r in d['results'][name]['predictions'])
    assert err<1e-9
    print(name, 'maximum Excel difference', err)
print('All export checks passed.')
