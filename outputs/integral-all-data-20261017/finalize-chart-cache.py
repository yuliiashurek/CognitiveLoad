"""Complete native chart caches omitted by the exporter, preserving cell bindings."""
from pathlib import Path
import zipfile,xml.etree.ElementTree as E,re
p=Path(__file__).parent/'integral-all-successful.xlsx'
S='http://schemas.openxmlformats.org/spreadsheetml/2006/main'
C='http://schemas.openxmlformats.org/drawingml/2006/chart'
A='http://schemas.openxmlformats.org/drawingml/2006/main'
E.register_namespace('', S);E.register_namespace('c', C);E.register_namespace('a', A)
with zipfile.ZipFile(p) as z:files={n:z.read(n) for n in z.namelist()}
names=['Висновки','Залежності','Підшкали TLX','Кореляції','Параметри','Розрахунок','Усі проходження']
values={}
for idx,name in enumerate(names, 1):
    key=f'xl/worksheets/sheet{idx}.xml';root=E.fromstring(files[key]);vals={}
    for cell in root.iter('{'+S+'}c'):
        addr=cell.get('r');f=cell.find('{'+S+'}f');v=cell.find('{'+S+'}v');r=int(re.search(r'\d+', addr)[0])
        charthelper=(idx==1 and 75<=r<=133 and re.match('[A-C][0-9]', addr)) or (idx==2 and 96<=r<=154 and re.match(
            '[A-I][0-9]', addr)) or (idx==3 and 78<=r<=136 and re.match('[A-G][0-9]', addr))
        if charthelper and f is not None:
            f.text=f.text.replace(',""', ',NA()')
            if v is None or v.text in [None,''] or cell.get('t') in ['str','inlineStr','s','e']:
                cell.set('t', 'e')
                for child in list(cell):
                    if child.tag in ['{'+S+'}v','{'+S+'}is']:cell.remove(child)
                E.SubElement(cell, '{'+S+'}v').text='#N/A';v=cell.find('{'+S+'}v')
        try: vals[addr]=float(v.text) if v is not None and cell.get('t') not in ['s','str','inlineStr','e'] else None
        except (ValueError,TypeError):vals[addr]=None
    values[name]=vals
    files[key]=E.tostring(root, encoding='utf-8', xml_declaration=True)
def points(formula):
    name,area=formula.rsplit('!', 1);name=name.strip("'").replace("''", "'");a,b=area.replace('$', '').split(':')
    col=re.match('[A-Z]+', a)[0];start=int(re.search(r'\d+', a)[0]);end=int(re.search(r'\d+', b)[0]);return [values[name].get(
        f'{col}{r}') for r in range(start, end+1)]
for key in list(files):
    if '/charts/chart' not in key or not key.endswith('.xml'):continue
    root=E.fromstring(files[key]);style=root.find('.//{'+C+'}scatterStyle');style.set('val', 'marker')
    for series in root.iter('{'+C+'}ser'):
        xr=series.find('{'+C+'}xVal/{'+C+'}numRef');yr=series.find('{'+C+'}yVal/{'+C+'}numRef')
        assert xr is not None and yr is not None
        xs=points(xr.find('{'+C+'}f').text);ys=points(yr.find('{'+C+'}f').text)
        assert len(xs)==len(ys)
        valid=[i for i,(x,y) in enumerate(zip(xs, ys)) if x is not None and y is not None]
        for ref,nums in [(xr,xs),(yr,ys)]:
            for old in list(ref):
                if old.tag=='{'+C+'}numCache':ref.remove(old)
            cache=E.SubElement(ref, '{'+C+'}numCache');E.SubElement(cache, '{'+C+'}formatCode').text='General';E.SubElement(
                cache, '{'+C+'}ptCount', {'val':str(len(nums))})
            for i in valid:E.SubElement(E.SubElement(cache, '{'+C+'}pt', {'idx':str(i)}), '{'+C+'}v').text=str(nums[i])
        sp=E.Element('{'+C+'}spPr');E.SubElement(E.SubElement(sp, '{'+A+'}ln'), '{'+A+'}noFill');series.insert(3, sp)
        marker=E.Element('{'+C+'}marker');E.SubElement(marker, '{'+C+'}symbol', {'val':'circle'});E.SubElement(marker,
            '{'+C+'}size', {'val':'5'});series.insert(4, marker)
    files[key]=E.tostring(root, encoding='utf-8', xml_declaration=True)
temp=p.with_suffix('.writing.xlsx')
with zipfile.ZipFile(temp, 'w', zipfile.ZIP_DEFLATED) as z:
    for name,content in files.items():z.writestr(name, content)
temp.replace(p)
print('Completed numeric chart caches with paired valid observations and marker-only style.')
