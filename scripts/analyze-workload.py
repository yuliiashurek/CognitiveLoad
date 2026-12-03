# -*- coding: utf-8 -*-
"""Exploratory analysis of real observations only; no additional records."""
import json, math, itertools, statistics, html
from pathlib import Path

rows=json.loads(Path('artifacts/analysis/real-data.json').read_text(encoding='utf-8'))
allowlist=json.loads(Path('artifacts/analysis/real-execution-allowlist.json').read_text(encoding='utf-8'))
real_ids={r['session_task_execution_id'] for r in allowlist['executions'] if r['assessed']}
assert {r['session_task_execution_id'] for r in rows}==real_ids
fields=[('task_completion_time_ms','Час виконання'),('weighted_error_rate','Зважені помилки'),
        ('interaction_overhead','Надлишкові дії'),('inactivity_ratio','Бездіяльність'),
        ('relative_mouse_path_length','Відносний шлях миші'),('revisit_rate','Revisits'),
        ('quadrant_gaze_dwell_mean_ms','Середнє перебування погляду у квадранті')]
scales=['mental_demand','physical_demand','temporal_demand','performance','effort','frustration']
def ranks(v):
    ordered=sorted(v)
    return [(ordered.index(x)+len(ordered)-ordered[::-1].index(x)+1)/2 for x in v]
def corr(x, y):
    a=statistics.mean(x);b=statistics.mean(y)
    den=math.sqrt(sum((v-a)**2 for v in x)*sum((v-b)**2 for v in y))
    return sum((u-a)*(v-b) for u, v in zip(x, y))/den if den else None
def rho(x, y):return corr(ranks(x), ranks(y))
results=[]
for field,label in fields:
    data=[r for r in rows if r.get(field) is not None]
    x=[r[field] for r in data];y=[r['assessment']['raw_score'] for r in data]
    estimate=rho(x, y);p=None
    if estimate is not None:
        rx,ry=ranks(x),ranks(y)
        ps=list(itertools.permutations(ry))
        p=sum(abs(corr(rx, q))>=abs(estimate)-1e-12 for q in ps)/len(ps)
    leave=[rho(x[:i]+x[i+1:], y[:i]+y[i+1:]) for i in range(len(x))] if len(x)>3 else []
    leave=[a for a in leave if a is not None]
    results.append(dict(field=field, label=label, n=len(x), rho=estimate, p=p,
        leave_one_out=[min(leave),max(leave)] if leave else None,
        subscales={s:rho(x, [r['assessment'][s] for r in data]) for s in scales}))
valid=sorted([r for r in results if r['p'] is not None], key=lambda r:r['p'])
previous=0
for i,r in enumerate(valid):previous=max(previous, min(1, r['p']*(len(valid)-i)));r['holm_p']=previous
def f(x):return '—' if x is None else '{:.3f}'.format(x)
table=''.join('<tr><td>{}</td><td>{}</td><td>{}</td><td>{}</td><td>{}</td><td>{}</td></tr>'.format(r['label'], r['n'],
    f(r['rho']), f(r['p']), f(r.get('holm_p')),
    '…'.join(f(v) for v in r['leave_one_out']) if r['leave_one_out'] else '—') for r in results)
subtable=''.join(
    '<tr><td>'+r['label']+'</td>'+''.join('<td>'+f(r['subscales'][s])+'</td>' for s in scales)+'</tr>' for r in results)
observations=''.join('<tr><td>{}</td><td>{}</td><td>{:.1f}</td><td>{:.2f}</td><td>{}</td><td>{}</td></tr>'.format(
    r['participant'], html.escape(r['started_at']), r['task_completion_time_ms']/1000, r['assessment']['raw_score'],
    r['inputs_json'].get('GazeEligibleForAnalysis'), r['inputs_json'].get('RevisitEligibleForAnalysis')) for r in rows)
assert all(abs(sum(r['assessment'][s] for s in scales)/6-r['assessment']['raw_score'])<1e-8 for r in rows)

time = [r['task_completion_time_ms'] for r in rows]
mouse = [r['relative_mouse_path_length'] for r in rows]
tlx = [r['assessment']['raw_score'] for r in rows]
mouse_time, mouse_tlx, time_tlx = rho(mouse, time), rho(mouse, tlx), rho(time, tlx)
partial = (mouse_tlx-mouse_time*time_tlx)/math.sqrt((1-mouse_time**2)*(1-time_tlx**2))
confounding = ('Найсильніший описовий зв’язок мають шлях миші (ρ={}) та час (ρ={}). '
    'Між самими часом і шляхом миші ρ={}. Часткова кореляція рангів шляху миші з TLX '
    'після контролю часу становить {}. Це лише діагностика на семи записах: вона не '
    'контролює досвід, порядок спроб, версію збору чи відмінності людей і не є вагою формули. '
    'Зв’язки помилок, бездіяльності, revisits і погляду поки нестійкі або слабкі; '
    'це не доказ їхньої непотрібності.').format(f(mouse_tlx), f(time_tlx), f(mouse_time), f(partial))
document='''<!doctype html><html lang="uk"><meta charset="utf-8"><title>Попередній аналіз NASA-TLX</title>
<style>body{font:16px/1.65 system-ui;max-width:1120px;margin:40px auto;padding:0 24px;color:#24221f}h1,h2{line-height:1.2}table{border-collapse:collapse;width:100%;font-size:14px}th,td{border-bottom:1px solid #ddd;padding:9px;text-align:left}th{background:#f3efe9}.notice{padding:18px;background:#fff1d6;border-left:4px solid #a46125}a{color:#754a29}code{background:#f3efe9;padding:3px} @media print{body{margin:15px;font-size:11px}table{font-size:10px}}</style>
<h1>NASA-TLX і поведінкові показники</h1><p>Основне тестування · аналіз 16.10.2026</p>
<p class="notice">Це розвідувальний аналіз 7 реальних оцінених проходжень. 23 додаткові сесії виключено. Числові ваги валідованого інтегрального показника за цими даними визначити неможливо.</p>
<h2>Що є в даних</h2><p>Усі 7 записів належать одному обліковому запису juliysik, але мають різні анонімні коди. Неможливо встановити, чи це 7 людей, одна людина з повторними спробами або спільний обліковий запис. Кількість незалежних респондентів не підтверджена. Для частини проходжень змінювалися правила погляду та revisits; об'єднання таких показників може створити залежність від версії вимірювання.</p>
<table><tr><th>Код</th><th>Початок UTC</th><th>Час, с</th><th>Raw TLX</th><th>Якість погляду</th><th>Якість revisits</th></tr>OBSERVATIONS</table>
<p>Перевірено: Raw TLX дорівнює середньому шести шкал у кожному записі. Високий Performance у цьому інтерфейсі означає гіршу оцінку результату; шкала спрямована в той самий бік, що й решта.</p>
<h2>Зв'язки з Raw NASA-TLX</h2><p>Spearman ρ оцінює монотонний зв'язок. p отримано точною перестановкою оцінок; Holm враховує сім одночасних перевірок. Діапазон leave-one-out показує зміну ρ після вилучення одного запису. Ці p умовні: перестановочний тест припускає обмінність незалежних спостережень, яка тут не підтверджена. Це не причинний аналіз і не оцінка внеску кожної змінної при фіксації решти.</p>
<table><tr><th>Показник</th><th>n</th><th>ρ</th><th>p</th><th>p Holm</th><th>ρ без одного запису</th></tr>TABLE</table>
<p>Кореляції погляду та revisits наведені лише для діагностики. Їх не використовуємо для визначення ваг: низьке покриття, змінена обробка і крайова проєкція роблять порівняння неоднорідним. Значення 0 revisits за неповного спостереження не доводить відсутності повернень.</p>
<h2>Шість складових оцінки</h2><p>Нижче наведені описові кореляції без тестування гіпотез. Перебір окремих шкал не є способом знайти «значущий» результат.</p>
<table><tr><th>Показник</th><th>Mental</th><th>Physical</th><th>Temporal</th><th>Performance</th><th>Effort</th><th>Frustration</th></tr>SUBTABLE</table>
<h2>Чому не можна просто вирівняти оцінки кожної людини до 0–100</h2>
<p>Оцінки 95–100 можуть означати і високе навантаження, і звичний стиль відповіді. З одного проходження на людину ці пояснення не розділити. Мінімакс-нормалізація штучно перетворить різницю 95→100 на весь діапазон шкали, а стандартизація може прибрати справжні міжособистісні відмінності. Таку корекцію автоматично не застосовано.</p>
<p>Для наступного дослідження потрібен стабільний псевдонім респондента і кілька спільних завдань різної складності на кожного, однакові пояснення шкал та чергування порядку умов. Тоді можна окремо оцінювати зв'язки всередині людини і між людьми. Модель з випадковим перехопленням дозволить різні базові рівні оцінювання; вона не відокремлює стиль відповіді від справжнього рівня навантаження без додаткових опорних завдань. Різний розмах шкали потребує окремого аналізу чутливості та достатньої кількості повторів.</p>
<h2>Як будувати інтегральний показник далі</h2>
<ol><li>Зафіксувати версію збору й визначення показників. Зберігати якість та частку притиснутих точок як діагностику, а не трактувати їх як навантаження.</li>
<li>Визначити ціль: Raw TLX вимірює суб'єктивне загальне навантаження, а не тільки когнітивне. Mental Demand аналізувати окремо як вторинну ціль, не називати змінену суму стандартним NASA-TLX.</li>
<li>Заздалегідь обрати небагато кандидатів, наприклад log часу, надлишкові дії і зважені помилки. Не додавати одночасно всі похідні одного лічильника. На 7 записах багатофакторну модель не оцінювати.</li>
<li>Для повторів оцінювати модель виду yᵢⱼ = α + bᵢ + βᵀz(xᵢⱼ) + ефект завдання + ефект порядку + εᵢⱼ. Якщо повторів немає, bᵢ від оцінки людини неідентифікований. Масштабування ознак виконувати лише на навчальній частині.</li>
<li>Оцінювати прогноз на відкладених людях, не на випадково перемішаних спробах тих самих людей. Порівнювати з простими базовими моделями: середнє TLX і час виконання. Звітувати MAE, R² поза навчанням, похибку калібрування та невизначеність.</li>
<li>Порівняти висновки без погляду/revisits, з ними та лише на записах достатньої якості. Лише після стабільної перевірки фіксувати β й перетворення на шкалу 0–100. Кількість 30 сама по собі не гарантує достатності вибірки.</li></ol>
<p>Не виведено «правильну формулу» із додаткових балів: така формула відтворювала б припущення генератора. Додаткові сесії призначені для перевірки експорту, інтерфейсів, обчислень і майбутнього аналітичного коду.</p>
<h2>Джерела</h2><ul>
<li><a href="https://www.nasa.gov/human-systems-integration-division/nasa-task-load-index-tlx/">NASA: Task Load Index</a> — суб'єктивний багатовимірний характер оцінки.</li>
<li><a href="https://humanfactors.arc.nasa.gov/groups/tlx/downloads/HFES_2006_Paper.pdf">Hart, 2006: NASA-TLX, 20 years later</a> — Raw TLX і наслідки модифікації шкал.</li>
<li><a href="https://www.frontiersin.org/journals/psychology/articles/10.3389/fpsyg.2017.00456/full">Bakdash & Marusich, 2017: Repeated Measures Correlation</a> — внутрішньоособистісні залежності при повторних вимірюваннях.</li>
<li><a href="https://onlinelibrary.wiley.com/doi/10.1002/sim.7993">Riley et al., 2019</a> — розмір вибірки для прогнозу неперервного результату залежить від кількості параметрів, сигналу та допустимого перенавчання.</li></ul></html>'''
document=document.replace('OBSERVATIONS', observations).replace('SUBTABLE', subtable).replace('TABLE', table)
document=document.replace('<h2>Шість складових оцінки</h2>', '<p>'+confounding+'</p><h2>Шість складових оцінки</h2>')
Path('artifacts/analysis/workload-report.html').write_text(document, encoding='utf-8')
Path('artifacts/analysis/statistics.json').write_text(json.dumps(results, ensure_ascii=False, indent=2),
    encoding='utf-8')
print(json.dumps(results, ensure_ascii=False, indent=2))
