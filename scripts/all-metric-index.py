# -*- coding: utf-8 -*-
"""An explicit all-metric hypothesis; no fitted or validated weight claims."""
import json, math, html
from pathlib import Path

folder=Path('artifacts/analysis')
rows=json.loads((folder/'real-data.json').read_text(encoding='utf-8-sig'))
allowlist=json.loads((folder/'real-execution-allowlist.json').read_text(encoding='utf-8'))
real_ids={r['session_task_execution_id'] for r in allowlist['executions'] if r['assessed']}
assert len(rows)==7 and {r['session_task_execution_id'] for r in rows}==real_ids
weights={'time':.20,'errors':.20,'overhead':.15,'inactivity':.10,'mouse':.15,'revisits':.10,'failure':.10}
assert abs(sum(weights.values())-1)<1e-12

def quantile(values, p):
    values=sorted(values);index=(len(values)-1)*p;lo=int(index);hi=min(lo+1, len(values)-1)
    return values[lo]+(values[hi]-values[lo])*(index-lo)

transforms={
    'time':lambda r: math.log(r['task_completion_time_ms']/1000),
    'errors':lambda r: max(0, r['weighted_error_rate']),
    'overhead':lambda r: math.log1p(max(0, r['interaction_overhead'])),
    'mouse':lambda r: math.log(max(1, r['relative_mouse_path_length']))}
normalizers={key:dict(lower=quantile([fn(r) for r in rows], .1) if key=='time' else 0,
    upper=quantile([fn(r) for r in rows], .9)) for key,fn in transforms.items()}
assert all(x['upper']>x['lower'] for x in normalizers.values())

def candidate(components, gaze=None):
    if any(components.get(k) is None for k in weights):
        return {'status':'missing_required_metric','score':None}
    if any(not 0<=components[k]<=1 for k in weights):raise ValueError('Components must be normalized to [0,1].')
    base=sum(weights[k]*components[k] for k in weights)
    if gaze is not None and not 0<=gaze<=1:raise ValueError('Gaze must be normalized to [0,1].')
    return {'status':'unvalidated_hypothesis','score':100*(base if gaze is None else .9*base+.1*gaze)}

assert candidate({k:0 for k in weights})['score']==0
assert abs(candidate({k:1 for k in weights}, 1)['score']-100)<1e-10
assert candidate({k:.5 for k in weights})['score']==50
assert abs(candidate({k:.5 for k in weights}, .5)['score']-50)<1e-10
example={k:.5 for k in weights};example['failure']=0
assert abs(candidate(example)['score']-45)<1e-10
assert abs(candidate(example, .7)['score']-47.5)<1e-10

def table(headers, items):
    return '<table><tr>'+''.join('<th>'+html.escape(v)+'</th>' for v in headers)+'</tr>'+''.join('<tr>'+''.join('<td>'+html.escape(str(v))+'</td>' for v in row)+'</tr>' for row in items)+'</table>'
labels={'time':'Час T','errors':'Зважені помилки E','overhead':'Надлишкові дії O','inactivity':'Бездіяльність D','mouse':'Відносний шлях миші M','revisits':'Revisits R','failure':'Неуспіх F'}
weight_table=table(['Компонент','Без погляду','З придатним поглядом'],
    [[labels[k],f'{w*100:g}%',f'{w*90:g}%'] for k,w in weights.items()]+[['Погляд G','не використовується','10%']])
scale_table=table(['Компонент','Перетворення h(x)','a','b (90-й процентиль)'], [
    [labels[k],{'time':'ln(T у секундах)','errors':'E ≥ 0','overhead':'ln(1 + max(0,O))','mouse':'ln(max(1,M))'}[k],f'{v["lower"]:.6f}',f'{v["upper"]:.6f}'] for k,v in normalizers.items()])
fixtures=json.loads((folder/'quality-fixtures.json').read_text(encoding='utf-8-sig'))
fixture_table=table(
    ['Додатковий код','Покриття погляду','Медіана / p90, мс','Покриття навігації','Візити / повернення','Якість G / R'],
    [
    [r['participant'],f'{r["gaze_coverage"]:.1%}',f'{r["median_ms"]:.1f} / {r["p90_ms"]:.1f}',f'{r["screen_coverage"]:.1%}',f'{r["visits"]} / {r["revisits"]}',f'{r["gaze_eligible"]} / {r["revisit_eligible"]}'] for r in fixtures])
report='''<!doctype html><html lang="uk"><meta charset="utf-8"><title>Індекс з усіх метрик</title>
<style>body{font:16px/1.65 system-ui;max-width:1160px;margin:36px auto;padding:0 24px;color:#24221f}table{width:100%;border-collapse:collapse;font-size:14px;margin:18px 0}td,th{padding:9px;border-bottom:1px solid #ddd;text-align:left}th{background:#f3efe9}.notice{background:#fff1d6;border-left:4px solid #a46125;padding:18px}code{display:block;background:#f3efe9;padding:14px;overflow:auto}a{color:#754a29}</style>
<h1>Індекс з усіх метрик: прозора початкова гіпотеза</h1>
<p class="notice">Наведені ваги запропоновані, а не оцінені з даних. Вони не є результатом регресії на семи проходженнях. Масштабування чотирьох компонентів розраховане тільки за реальними записами. Додаткові сесії не використовувалися ні для ваг, ні для масштабування, ні для перевірки точності.</p>
<h2>1. Формула</h2>
<code>B = 0,20·t + 0,20·e + 0,15·o + 0,10·d + 0,15·m + 0,10·r + 0,10·f<br>I₀ = 100·B<br>I₁ = 100·(0,90·B + 0,10·g)</code>
<p>Усі компоненти — від 0 до 1, більший бал означає більшу вираженість відповідної ознаки. I₀ застосовується без погляду. I₁ — тільки з придатним поглядом і визначеним масштабуванням g. Це операційна гіпотеза про труднощі виконання, а не доведена шкала когнітивного навантаження.</p>WEIGHTS
<p>Час і підтверджені помилки отримали початково по 20%, дії та шлях по 15%, решта по 10%. Це прозорий вибір конструкції для подальшої перевірки, не науково встановлені внески. Наприклад, якщо шість поведінкових компонентів дорівнюють 0,5, а завдання успішне (f=0), I₀=45. Якщо g=0,7, I₁=47,5.</p>
<h2>2. Масштабування на реальних записах</h2>
<code>q(x) = clip₀₋₁((h(x) − a)/(b − a))</code>
SCALES
<p>Для часу a — 10-й процентиль log часу, b — 90-й. Для помилок, зайвих дій та шляху a=0. Процентилі розраховано лінійною інтерполяцією на семи реальних оцінених проходженнях. Це нестійкі попередні орієнтири для одного завдання; значення за межами діапазону насичуються, і цю втрату розрізнення треба перевірити. Для іншого завдання ці пороги не переносити автоматично.</p>
<p>d = InactivityRatio; r = RevisitRate = (V−U)/V. f=1 лише для підтвердженого неуспішного виконання, f=0 для успішного. Технічний збій не слід перетворювати на когнітивний неуспіх. Коли неуспіх уже породив автоматичний критичний штраф у E, для індексу слід виключити цей похідний штраф із e та залишити його у f; інакше одна подія врахується двічі. У семи оцінених реальних записах усі завдання успішні, тому це не змінює наведене масштабування E.</p>
<p>g = q(log(1 + G)), де G — середня тривалість перебування погляду у квадранті, а a і b — 10-й та 90-й процентилі лише придатних реальних спостережень. Зараз таких записів немає, тож a_G і b_G не визначені. Їх не можна взяти зі додаткових сценаріїв. Припущення «довше перебування → більше навантаження» треба перевірити: це не точні фіксації ока, і напрям зв’язку не гарантований.</p>
<h2>3. Опціональність, пропуски та якість</h2>
<p>Якщо камера вимкнена або запис непридатний, застосовується I₀. Відсутній погляд не замінюється нулем. Якщо обов’язковий поведінковий показник відсутній або непридатний, повний індекс не можна подавати як надійний; можна окремо показати попередню часову модель з іншою назвою. Значення 0 revisits при поганому покритті не означає доведену відсутність повернень.</p>
<p>Зараз GazeEligibleForAnalysis і RevisitEligibleForAnalysis хибні для всіх семи реальних оцінених записів. У них можна обчислити лише дослідницький чернетковий бал із ненадійним r, але не підтверджений індекс з усіх метрик. Успішність незмінна, тому її вагу також неможливо навчити. Запропоновані ненульові ваги не усувають цих обмежень.</p>
<p>Шкали I₀ та I₁ обидві мають межі 0–100, але це ще не доводить їхню зіставність із NASA-TLX чи одна з одною. Після збору даних потрібне окреме калібрування: ŷ₀=clip₀₋₁₀₀(a₀+b₀I₀), ŷ₁=clip₀₋₁₀₀(a₁+b₁I₁). Наразі ці параметри не оцінюємо. Відключення погляду може змінювати бал; цей перехід треба перевірити, а не вважати автоматично виправленим перерозподілом ваг.</p>
<h2>4. Як перевірити точність</h2>
<ol>
<li><strong>Визначити ціль.</strong> Raw NASA-TLX — суб’єктивне загальне навантаження. Mental Demand можна заздалегідь визначити вторинною ціллю. Не називати прогноз TLX об’єктивною істиною про когнітивне навантаження.</li>
<li><strong>Зафіксувати збір.</strong> Одна версія метрик, стабільний анонімний ID людини, завдання та порядок умов; кілька спільних завдань різної складності з чергуванням порядку. Кількість 30 сама по собі не гарантує достатності для восьми компонентів.</li>
<li><strong>Заздалегідь зафіксувати протокол.</strong> Ваги вище, перетворення, критерії якості, основна похибка та мінімально корисне покращення визначаються до перегляду нових результатів. Quality flags не включати як компонент навантаження.</li>
<li><strong>Ділити за людьми.</strong> Усі повтори людини належать одному блоку. На навчальних блоках розраховуються процентилі, обираються параметри, навчаються ваги чи калібрування; зовнішній блок не використовується в цих діях. Для добору параметрів потрібен внутрішній цикл групової перевірки. На нинішніх семи рядках справжні групи невідомі.</li>
<li><strong>Порівняти моделі.</strong> Середній TLX навчальної вибірки, часова модель, незмінна формула з усіх метрик, регуляризована модель з навченими вагами. Навчання багатьох ваг робити лише після розрахунку потрібної вибірки; не підганяти вісім коефіцієнтів на семи записах.</li>
<li><strong>Звітувати точність.</strong> MAE і RMSE у балах TLX, R² поза навчанням (може бути від’ємним), середня помилка, нахил та перехоплення калібрування. Інтервали невизначеності рахувати з повторним вибором цілих людей. Кореляція сама по собі не вимірює точність.</li>
<li><strong>Перевірити погляд окремо.</strong> На тих самих відкладених людях із придатним поглядом порівняти I₀ та I₁, зокрема парну різницю абсолютних помилок. Окремо перевірити реальні тести без камери та випадки поганої якості. Якщо погляд не покращує прогноз, не примушувати модель використовувати ненульову вагу.</li>
<li><strong>Перевірити стійкість.</strong> Вилучення компонентів по одному, зміни початкових ваг, інші інтерфейси та складність завдань. Особливо перевірити дублювання часу/миші, помилок/неуспіху. Високий TLX одного респондента не виправляти довільним min–max нормуванням його відповідей.</li>
</ol>
<p>Для повторів можна оцінювати випадковий особистий рівень і окремо внутрішньоособистісні та міжособистісні зв’язки. Це не розділить стиль оцінювання і справжню складність без повторів та спільних умов. Особисту поправку для нового учасника не можна отримувати з його майбутньої відповіді TLX.</p>
<h2>5. Два додаткові сценарії для перевірки обчислень</h2>FIXTURES
<p>Оновлено існуючі P-AC48F5DB784B і P-508C1BB36092, загальна кількість додаткових сесій залишається 23. Є пропуски кадрів, епізоди втрати обличчя, невеликі коливання часових інтервалів, рідкі точки за екраном і перерви навігаційного спостереження. Метрики та прапорці якості обчислені з журналів, а не встановлені вручну. Це перевірка програмного алгоритму, не доказ реалізму фізіологічної моделі або точності індексу для людей.</p>
<p>Відсутній історичний еталон для відносного шляху та надлишкових дій цих додаткових сесій не підмінено. Тому навіть добрі G і R не роблять їх повним емпіричним набором для навчання всіх ваг. Позначки in_registry, коди та відкритий реєстр ID збережені.</p>
<h2>Джерела</h2><p><a href="https://www.nasa.gov/human-systems-integration-division/nasa-task-load-index-tlx/">NASA TLX</a> — характер цільової оцінки.
<a href="https://www.bmj.com/content/386/bmj-2023-078276">Розроблення прогнозних моделей</a> — відокремлення навчання й оцінювання.
<a href="https://www.bmj.com/content/380/bmj-2022-071058">TRIPOD-Cluster</a> — залежні спостереження. Ці джерела підтримують принципи перевірки, а не запропоновані числові ваги.</p></html>'''
comparisons=[]
for row in rows:
    components={key:max(0, min(1, (fn(row)-normalizers[key]['lower'])/(normalizers[key]['upper']-normalizers[key]['lower']))) for key,fn in transforms.items()}
    components.update(inactivity=row['inactivity_ratio'], revisits=row['revisit_rate'],
        failure=0 if row['task_success'] else 1)
    score=candidate(components)['score']
    measured=row['assessment']['raw_score']
    comparisons.append(dict(participant=row['participant'], session_task_execution_id=row['session_task_execution_id'],
        recorded_tlx=measured, calculated_index=score, difference=score-measured, components=components,
        status='exploratory_unconfirmed_revisit_quality', gaze_included=False))
comparison_table=table(['Проходження','Записаний Raw NASA-TLX','Чернетковий індекс I₀','I₀ − TLX'], [
    [r['participant'],f"{r['recorded_tlx']:.2f}",f"{r['calculated_index']:.2f}",f"{r['difference']:+.2f}"] for r in comparisons])
mae=sum(abs(r['difference']) for r in comparisons)/len(comparisons)
rmse=math.sqrt(sum(r['difference']**2 for r in comparisons)/len(comparisons))
report=report.replace('<h2>5. Два додаткові сценарії',
    '<h2>5. Записаний TLX і розрахунок для реальних проходжень</h2>'+comparison_table+
    f'<p>Описова різниця на цих семи записах: MAE={mae:.2f}, RMSE={rmse:.2f} бала. Це не незалежна перевірка точності: масштаби отримані з тих самих рядків, а вага revisits застосована до запису з непідтвердженим покриттям. Погляд не включено. Восьме завершене реальне проходження не має TLX і частини обов’язкових метрик, тому порівняння для нього не визначено.</p><h2>6. Два додаткові сценарії')
report=report.replace('Позначки in_registry, коди та відкритий реєстр ID збережені.',
    'Це історичні коди тестових сценаріїв до очищення позначок у БД. Для емпіричного аналізу використовується окремий список відомих реальних ID; резервна копія збережена.')
for key,val in {'WEIGHTS':weight_table,'SCALES':scale_table,'FIXTURES':fixture_table}.items():report=report.replace(key,
    val)
(folder/'all-metric-index.html').write_text(report, encoding='utf-8')
(folder/'all-metric-index.json').write_text(json.dumps(dict(status='hypothesis_not_fitted_or_validated', base_weights=weights, gaze_weight=.1,
        real_training_codes=[r['participant'] for r in rows], normalizers=normalizers, gaze_normalizer=None,
        quality_fixtures=fixtures, comparisons=comparisons, descriptive_mae=mae, descriptive_rmse=rmse), ensure_ascii=False, indent=2), encoding='utf-8')
print(json.dumps(dict(comparisons=comparisons, mae=mae, rmse=rmse), ensure_ascii=False, indent=2))
print(json.dumps(normalizers, indent=2))
