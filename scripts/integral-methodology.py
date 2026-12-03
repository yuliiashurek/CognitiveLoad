"""Reproducible descriptive analysis, without changing observations or model weights."""
import csv, html, json, math
from pathlib import Path
import numpy as np

out=Path('artifacts/analysis')
rows=json.loads((out/'current-index-dataset.json').read_text(encoding='utf-8-sig'))
rows=[r for r in rows if not r['IsVerification'] and r['TaskResult']=='Success']
rows.sort(key=lambda r:r['StartedAt'] or '')
fit=json.loads((out/'fitted-all-metric-index.json').read_text(encoding='utf-8-sig'))
m7=fit['model']['model']; m8=fit['optional_gaze']['model']['model']
keys=['TaskCompletionTime','WeightedErrorRate','InteractionOverhead','InactivityRatio','RelativeMousePathLength','RevisitRate','TaskSuccess','QuadrantGazeDwellDuration']
labels=['Час виконання, мс','Зважені помилки','Надлишкові дії','Частка бездіяльності','Відносний шлях миші','Частка повернень','Успішність','Тривалість погляду, мс']
targets=['RawNasaTlxScore','NasaMentalDemand','NasaPhysicalDemand','NasaTemporalDemand','NasaPerformance','NasaEffort','NasaFrustration']
tl=['Raw NASA-TLX','Розумові вимоги','Фізичні вимоги','Часові вимоги','Незадоволеність результатом','Зусилля','Фрустрація']
in_registry={}
for name in ['manifest.json','age-scenarios-manifest.json']:
    for s in json.loads((Path('artifacts/passages')/name).read_text(encoding='utf-8-sig'))['sessions']:
        in_registry[s['sessionId']]=s
for r in rows:
    s=in_registry.get(r['SessionId'])
    r['DataOrigin']='scenario' if s else 'observed'
    r['SourceCluster']=s['sourceSessionId'] if s else r['SessionId']
    r['ScenarioAge']=s.get('age', 25) if s else 25

def corr(data, x, y):
    a=np.array([(float(r[x]),float(r[y])) for r in data if r.get(x) is not None and r.get(y) is not None])
    if len(a)<3 or np.std(a[:,0])<1e-12 or np.std(a[:,1])<1e-12:return None,len(a)
    return float(np.corrcoef(a.T)[0,1]),len(a)
def fmt(x): return 'не визначено' if x is None else f'{x:.3f}'
def errors(data):
    p=[r for r in data if r['IntegralIndex'] is not None and r['RawNasaTlxScore'] is not None]
    y=np.array([r['RawNasaTlxScore'] for r in p]);d=np.array([r['IntegralIndex'] for r in p])-y
    return dict(n=len(p), mae=float(np.mean(abs(d))), rmse=float(np.sqrt(np.mean(d*d))), bias=float(np.mean(d)),
        r2=float(1-sum(d*d)/sum((y-y.mean())**2))) if p else {}
erp=[r for r in rows if r['InterfaceCondition']=='ERP']
summary={'successful':len(rows),'assessed':sum(r['RawNasaTlxScore'] is not None for r in rows),'erp':len(erp),'all':errors(
    rows),'erp_errors':errors(erp),'observed':errors([r for r in rows if r['DataOrigin']=='observed']),'in_registry':errors(
        [r for r in rows if r['DataOrigin']=='scenario']), 'correlations':{k:dict(zip(['r','n'], corr(rows, k, 'RawNasaTlxScore'))) for k in keys}}
for r in rows:
    if r['IntegralIndex'] is None: continue
    model=m8 if r['IntegralIndexMetricCount']==8 else m7
    values=[math.log(r['TaskCompletionTime']/1000),r['WeightedErrorRate'],math.log1p(max(0, r['InteractionOverhead'])),r['InactivityRatio'],math.log(
        max(1, r['RelativeMousePathLength'])),r['RevisitRate'],1-int(r['TaskSuccess'])]
    if len(model['beta'])==8: values.append(math.log1p(r['QuadrantGazeDwellDuration']))
    predicted=max(0, min(100, model['intercept']+sum(b*(v-m)/s if s else 0 for v, m, s, b in zip(values, model['means'], model['scales'], model['beta']))))
    assert abs(predicted-r['IntegralIndex'])<1e-8, r['SessionTaskExecutionId']
(out/'integral-methodology-summary.json').write_text(json.dumps(summary, ensure_ascii=False, indent=2),
    encoding='utf-8')
columns=['AnonymousCode','SessionTaskExecutionId','ExperimentId','InterfaceCondition','StartedAt','ParticipantAge','ParticipantActivity','ScenarioAge','DataOrigin','SourceCluster']+keys+targets+['IntegralIndex','IntegralIndexMetricCount','IntegralIndexDifference','GazeEligibleForAnalysis','RevisitEligibleForAnalysis','QualityFlags']
with (out/'integral-analysis-excel.csv').open('w', encoding='utf-8-sig', newline='') as f:
    w=csv.writer(f, delimiter=';');w.writerow(columns)
    for r in rows:w.writerow(
        ['' if r.get(k) is None else str(int(r[k])) if isinstance(r[k], bool) else str(r[k]).replace('.', ',') if isinstance(
            r[k], float) else r[k] for k in columns])
with (out/'integral-model-parameters.csv').open('w', encoding='utf-8-sig', newline='') as f:
    w=csv.writer(f, delimiter=';');w.writerow(['j','metric','transform','mean','scale','beta7','beta8'])
    transforms=['LN(T/1000)','E','LN(1+MAX(0;O))','D','LN(MAX(1;M))','R','1-success','LN(1+G)']
    for j,k in enumerate(keys):w.writerow(
        [j+1,k,transforms[j]]+[str(x).replace('.', ',') for x in [m8['means'][j],m8['scales'][j],m7['beta'][j] if j<7 else 0,m8['beta'][j]]])
def table(headers, body):return '<div class="scroll"><table><thead><tr>'+''.join(
    '<th>'+html.escape(str(h))+'</th>' for h in headers)+'</tr></thead><tbody>'+''.join('<tr>'+''.join('<td>'+html.escape(str(c))+'</td>' for c in line)+'</tr>' for line in body)+'</tbody></table></div>'
def scatter(key, label):
    points=[r for r in rows if r.get(key) is not None and r['RawNasaTlxScore'] is not None]
    xs=[float(r[key]) for r in points];lo=min(xs);hi=max(xs)
    if hi==lo:lo-=.5;hi+=.5
    svg='<svg viewBox="0 0 600 300" role="img" aria-label="'+label+' та NASA-TLX">'
    for t in range(0, 101, 25):svg+=f'<line x1="55" x2="575" y1="{255-2.2*t}" y2="{255-2.2*t}" stroke="#ddd"/><text x="12" y="{260-2.2*t}">{t}</text>'
    for r in points:
        x=55+(float(r[key])-lo)/(hi-lo)*520;y=255-r['RawNasaTlxScore']*2.2
        svg+=f'<circle cx="{x:.2f}" cy="{y:.2f}" r="4" opacity=".65" fill="'+('#b45309' if r['DataOrigin']=='scenario' else '#0369a1')+'"><title>'+html.escape(
            r['AnonymousCode']+f' · X={r[key]} · TLX={r["RawNasaTlxScore"]:.2f}')+'</title></circle>'
    svg+=f'<text x="55" y="280">{lo:.3g}</text><text x="520" y="280">{hi:.3g}</text></svg>'
    return '<article><h3>'+label+'</h3>'+svg+'<p>r='+fmt(corr(rows, key, 'RawNasaTlxScore')[0])+f' · n={len(points)}</p></article>'

parts=['''<!doctype html><html lang="uk"><meta charset="utf-8"><title>Виведення інтегрального показника</title><style>
body{font:17px/1.6 system-ui;color:#292524;max-width:1180px;margin:40px auto;padding:0 24px}h1,h2,h3{line-height:1.25}h2{margin-top:42px}table{border-collapse:collapse;width:100%;font-size:14px}th,td{padding:10px;border-bottom:1px solid #ddd;text-align:left}th{background:#f5f5f4}.scroll{overflow:auto}.plots{display:grid;grid-template-columns:1fr 1fr;gap:18px}article{border:1px solid #ddd;border-radius:12px;padding:16px}svg{width:100%}svg text{font:12px sans-serif}pre{white-space:pre-wrap;background:#f5f5f4;padding:18px}a{color:#9a3412}.note{border-left:4px solid #b45309;padding:12px 20px;background:#fff7ed}@media(max-width:750px){.plots{grid-template-columns:1fr}}</style>
<h1>Як обґрунтувати інтегральний показник навантаження</h1>
<p>Відтворювана методика та результати актуального набору. Формула системи збережена без зміни ваг.</p>''']
parts.append(
    f'''<h2>1. Визначаємо ціль і вибірку</h2><p>Ціль Y є середнім шести відповідей Raw NASA-TLX на шкалі 0–100. Це самооцінка суб’єктивного навантаження, а не безпосередньо виміряне «справжнє» когнітивне навантаження. Performance в цій анкеті вже спрямований від доброго результату до поганого, тому повторно інвертувати його не потрібно.</p>
<pre>Y = (Mental + Physical + Temporal + Performance + Effort + Frustration) / 6</pre>
<p>Включено всі {len(rows)} успішних проходжень учасників у доступних експериментах. NASA-TLX є у {summary['assessed']}, індекс також у {sum(r['IntegralIndex'] is not None for r in rows)}. Один запис без оцінки збережено у таблиці, але пара для кореляції з нього не утворюється. Еталони та незавершені проходження не є спостереженнями учасників. ERP містить {len(erp)} успішних проходжень. Результати всього набору та ERP подано окремо, оскільки змішування різних завдань може створювати залежність через складність завдання.</p>
<p class="note">Усі успішні записи включено без вилучення додаткових записів. Водночас походження збережено в аналітичному експорті. Пов’язані записи, зокрема записи з раніше узгодженими з індексом оцінками TLX, не є незалежним підтвердженням моделі. Поточні ваги фактично отримано на семи первинних проходженнях. Аналіз більшого набору нижче є перевіркою сумісності з даними, а не новою історією отримання цих ваг.</p>''')
parts.append(
    '''<h2>2. Готуємо Excel</h2><ol><li>Відкрийте <a href="integral-analysis-excel.csv">таблицю проходжень</a> через Дані → З тексту/CSV. Виберіть UTF-8 і роздільник «крапка з комою». Десятковий роздільник у файлі є комою. Для стовпців чисел задайте десятковий тип з українською локаллю, для кодів і дат збережіть текст.</li>
<li>Назвіть аркуш <b>Дані</b>. Один рядок означає одне проходження завдання. Не об’єднуйте кілька проходжень однієї людини в одну незалежну особу.</li><li>Стовпці K–R містять вісім поведінкових показників, S містить загальний Raw NASA-TLX, T–Y містять шість відповідей, Z містить поточний індекс, AA кількість метрик, AB різницю. Порожні клітинки залишайте порожніми.</li>
<li>Спочатку побудуйте точкову діаграму XY для кожної метрики окремо. Вставлення → Точкова → Лише маркери. Через «Вибрати дані» задайте X зі стовпця K, Y зі стовпця S, рядки від 2 до останнього. Повторіть для L–R. Для кожної підшкали замініть S на T, U, V, W, X чи Y. Значення по осях мають бути числами, а не порядковими номерами рядків.</li>
<li>Для початкового графіка залежності метрики від NASA-TLX можете поміняти осі місцями. Кореляція від цього не зміниться. Для прогнозної моделі надалі X означає поведінкові метрики, Y означає NASA-TLX.</li>
<li>Додайте лінійну лінію тренду та R², але не вважайте її багатофакторною формулою. Для пар без пропусків використайте CORREL(X_range;Y_range). Не з’єднуйте випадковий порядок учасників лінією.</li>
<li>Для віку або сфери діяльності створіть зведену таблицю із середнім та кількістю спостережень у кожній групі, потім стовпчикову діаграму. ParticipantAge є записаним віком, ScenarioAge є окремим припущенням 15/25/35. Це різні змінні.</li></ol>''')
parts.append(
    '<h2>3. Що насправді показують графіки</h2><p>Вісь Y на всіх графіках є Raw NASA-TLX. Сині точки є спостереженнями, помаранчеві є додатковими записами. Включено весь набір з наявними парами.</p><div class="plots">'+''.join(
        scatter(k, l) for k, l in zip(keys, labels))+'</div>')
parts.append(table(['Метрика','r з TLX, усі','n','r з TLX, ERP'], [[l,fmt(corr(rows, k, 'RawNasaTlxScore')[0]),corr(rows, k, 'RawNasaTlxScore')[1],fmt(corr(erp, k, 'RawNasaTlxScore')[0])] for k,l in zip(keys, labels)]))
parts.append('<h3>Зв’язок із кожною підшкалою</h3>'+table(['Метрика']+tl,
    [[l]+[fmt(corr(rows, k, t)[0]) for t in targets] for k,l in zip(keys, labels)]))
parts.append(
    f'''<p>За полями якості лише {sum(r['GazeEligibleForAnalysis'] is True for r in rows)} із {len(rows)} записів мають погляд, придатний для аналізу, і лише {sum(r['RevisitEligibleForAnalysis'] is True for r in rows)} мають придатні повернення. Усі записи залишено в основному аналізі на ваше прохання, проте слабкий зв’язок може бути наслідком похибки вимірювання. Для погляду у первинних семи навчальних записах придатних за поточними критеріями записів не було. Це суттєва причина не називати вагу погляду валідованою.</p>
<p>У записаних анкетах базової групи вік дорівнює 21, а не 25; 23 записи не мають збереженого віку. ScenarioAge дозволяє окремо переглянути ваше припущення про 25 років. Серед відомих сфер діяльності у цьому наборі є лише «it», тому порівняти різні сфери на цих даних поки неможливо.</p>''')
parts.append(
    '''<p>Логічний висновок такий. Спостерігаються асоціації між поведінкою та самооцінкою. Однак сила парної кореляції не дорівнює вазі показника в багатофакторній формулі, бо метрики можуть дублювати інформацію одна одної. Тому не складаємо абсолютні кореляції як ваги, а оцінюємо спільну регресію. Для успішності кореляція не визначена, оскільки вона в усіх відібраних рядках дорівнює 1.</p>
<h2>4. Обираємо перетворення і стандартизацію</h2><p>Час, траєкторія миші та тривалість погляду мають різні одиниці й можуть бути асиметричними. Логарифми зменшують вплив дуже великих значень. Частки лишаємо у вихідній шкалі. Це модельні припущення, які треба порівнювати з альтернативами у внутрішній перевірці, а не проголошувати доведеними самим графіком.</p>
<pre>x = [ln(T/1000), E, ln(1+max(0,O)), D, ln(max(1,M)), R, 1-success, ln(1+G)]
z_j = (x_j − μ_j) / σ_j
якщо σ_j = 0, то z_j = 0</pre><p>T і G зберігаються в мілісекундах. E є зваженою частотою помилок, O надлишковими діями, D часткою бездіяльності, M відносним шляхом миші, R часткою повернень. Важлива особливість наявної моделі є ln(max(1,M)), а не ln(1+M). Усі M≤1 стають нулем. Це втрата розрізнення невеликих значень, яку слід перевірити в наступній версії. Тут відтворено саме чинну формулу.</p>
<h2>5. Переходимо від графіків до спільної моделі</h2><p>Проста лінійна регресія з сімома або вісьмома змінними нестійка на семи первинних навчальних записах. Тому застосовано ridge-регресію. Вона зменшує великі коефіцієнти і допускає розв’язок за сильно пов’язаних ознак, але не створює нових незалежних даних.</p>
<pre>мінімізуємо (1/n) Σᵢ (Yᵢ − b₀ − Σⱼ βⱼzᵢⱼ)² + λ Σⱼ βⱼ²
b₀ = середнє Y навчальної частини
β = (ZᵀZ/n + λI)⁻¹ Zᵀ(Y − b₀)/n</pre>
<p>Вільний член не штрафується. У початковому розрахунку перевірено λ із набору 0,1; 0,3; 1; 3; 10; 30; 100. Внутрішня leave-one-out перевірка обрала λ=0,1 для обох моделей. Середні і стандартні відхилення перераховувалися лише на навчальній частині кожного розбиття. Для оцінки похибки використано зовнішню leave-one-out перевірку, всередині якої заново обиралося λ.</p>
<h2>6. Отримуємо чинні ваги</h2><p>Наведені параметри є точним відтворенням навчання на семи первинних записах. Їх не переоцінено під поточні графіки. Для точного розрахунку імпортуйте <a href="integral-model-parameters.csv">повну таблицю параметрів</a>. Нижче числа округлено для читання.</p>''')
parts.append(table(['j','Метрика','Перетворення','μ','σ','β₇','β₈'],
    [[j+1,labels[j],transforms[j],f"{m8['means'][j]:.9f}",f"{m8['scales'][j]:.9f}",f"{m7['beta'][j]:.9f}" if j<7 else 'не входить',f"{m8['beta'][j]:.9f}"] for j in range(
        8)]))
parts.append('''<pre>I₇ = clip₀₋₁₀₀(49,476190476 + 11,449758585z₁ + 2,248034219z₂
      + 5,320377764z₃ − 3,567604966z₄ + 6,364521427z₅ − 5,214042109z₆ + 0z₇)
I₈ = clip₀₋₁₀₀(49,476190476 + 10,524540368z₁ + 3,422815501z₂
      + 3,839101587z₃ − 3,631588511z₄ + 6,374539336z₅ − 4,714709602z₆ + 0z₇ + 2,590538980z₈)</pre>
<p>Це регресійні коефіцієнти в пунктах TLX на одне стандартне відхилення ознаки, а не відсоткові ваги. Їх сума не повинна дорівнювати 1. Від’ємні ваги бездіяльності та повернень означають умовний зв’язок у цій навчальній вибірці за фіксованих інших метрик. Вони не доводять, що паузи чи повернення зменшують навантаження. Нульова вага неуспіху є наслідком відсутності неуспішних навчальних прикладів.</p>
<h2>7. Визначаємо правило опціонального погляду</h2><p>Якщо камера не потрібна або є опціональною і калібрування не пройдено, система використовує I₇. Якщо камера обов’язкова або опціональна і калібрування пройдено, використовується I₈. За відсутності потрібних даних погляду восьмиметрична формула не підставляє нуль, а повертає причину відсутності результату. Це дві окремо навчені моделі. Просто прибрати доданок погляду з I₈ не означає отримати I₇.</p>
<h2>8. Відтворюємо обчислення в Excel</h2><p>Імпортуйте параметри на аркуш «Параметри», заголовки залиште в рядку 1, вісім метрик у рядках 2–9. Колонки D і E містять μ і σ, F містить β₇, G містить β₈. На аркуші «Дані» використайте вільні стовпці AF–AM для x₁–x₈, AN–AU для z₁–z₈, AV для I₇, AW для I₈, AX для вибраного індексу, AY для залишку.</p>
<pre>AF2 = LN(K2/1000)
AG2 = L2
AH2 = LN(1+MAX(0;M2))
AI2 = N2
AJ2 = LN(MAX(1;O2))
AK2 = P2
AL2 = 1-Q2
AM2 = IF(R2="";"";LN(1+R2))
AN2 = IF('Параметри'!$E$2=0;0;(AF2-'Параметри'!$D$2)/'Параметри'!$E$2)
для AO–AU змініть AF на AG–AM, а рядок параметрів на 3–9
для AU додатково перевірте AM2="", щоб пропуск погляду не став нулем
AV2 = MAX(0;MIN(100;49,476190476190474+SUMPRODUCT(AN2:AT2;TRANSPOSE('Параметри'!$F$2:$F$8))))
AW2 = IF(AM2="";"";MAX(0;MIN(100;49,476190476190474+SUMPRODUCT(AN2:AU2;TRANSPOSE('Параметри'!$G$2:$G$9)))))
AX2 = IF(AA2=8;AW2;AV2)
AY2 = IF(OR(S2="";AX2="");"";AX2-S2)</pre><p>Застосовуйте ці формули лише до рядків з усіма потрібними метриками. Для нечислових або відсутніх K–Q результат залишайте порожнім. AA відтворює вибір моделі системою, а не наявність випадкового числа в R. Назви функцій наведено міжнародні, у локалізованому Excel вони можуть відображатися перекладеними.</p>
<h2>9. Перевіряємо відповідність і точність</h2><pre>MAE = середнє |I − Y|
RMSE = √(середнє (I − Y)²)
Bias = середнє (I − Y)
R² = 1 − Σ(I − Y)² / Σ(Y − середнє Y)²</pre><p>Нижче наведено відповідність чинної формули поточним даним. Це не незалежна тестова точність, оскільки частина рядків була навчальною, а частина пов’язана.</p>''')
parts.append(table(['Набір','Пар','MAE','RMSE','Bias','R²'], [[name,e['n'],fmt(e['mae']),fmt(e['rmse']),fmt(e['bias']),fmt(e['r2'])] for name,e in [('Усі успішні',summary['all']),('ERP',summary['erp_errors']),('Спостереження',summary['observed']),('Додаткові записи',summary['in_registry'])]]))
old8=fit['optional_gaze']['model']
parts.append(table(['Початкова перевірка на 7 записах','MAE','RMSE'], [['I₇ на навчальних рядках',fmt(fit['model']['apparent']['mae']),fmt(fit['model']['apparent']['rmse'])],['I₇ вкладена перевірка по рядках',fmt(fit['model']['nested_row_loo']['mae']),fmt(fit['model']['nested_row_loo']['rmse'])],['I₈ вкладена перевірка по рядках',fmt(old8['nested_row_loo']['mae']),fmt(old8['nested_row_loo']['rmse'])]]))
parts.append(
    '''<p>Для переконливої перевірки треба зафіксувати формулу до збору нових проходжень і оцінити її на нових людях. Усі проходження однієї людини мають потрапляти в одне розбиття. Копії та додаткові записи від одного джерела теж мають бути в одній групі. Ідентичність повторного учасника нині невідома, тому перевірку за рядками не можна називати точною перевіркою для нових людей.</p><p>Порівняйте I₇ та I₈ на тих самих придатних до аналізу записах погляду. Окремо перевірте якісні і проблемні записи, залишки за віком та інтерфейсом, похибку відносно константного прогнозу середнього TLX та моделі лише часу. Довірчі інтервали оцінюйте повторною вибіркою незалежних людей, а не пов’язаних рядків. Прийнятну похибку в пунктах TLX потрібно обрати до перегляду тестового результату.</p>
<h2>10. Враховуємо відмінності самооцінювання</h2><p>За одним результатом людини не можна відокремити схильність давати високі оцінки від справді високого навантаження. Не нормуйте кожну людину до шкали 0–100 за одним чи двома проходженнями. Для цього потрібні кілька спільних завдань різної складності для кожного учасника і стабільний анонімний ідентифікатор.</p><pre>Yᵢₜ = b₀ + Σβⱼzᵢₜⱼ + uᵢ + vₜ + εᵢₜ</pre><p>Тут uᵢ відображає відмінності рівня оцінок між людьми, vₜ відмінності завдань. Таку змішану модель можна оцінювати лише за достатньої кількості незалежних людей та повторів. Для нової людини невідомий персональний ефект не підбирають за її тестовою відповіддю. Поки що чинний індекс прогнозує абсолютний Raw TLX з усіма обмеженнями цієї цілі.</p>
<h2>11. Висновок, який можна захищати</h2><p>На основі поведінкових метрик побудовано попередню регуляризовану регресійну модель прогнозування Raw NASA-TLX. Застосовано перетворення ознак, стандартизацію, ridge-регресію та окремі конфігурації з поглядом і без нього. Описовий аналіз охоплює всі успішні проходження. Водночас обсяг первинної навчальної вибірки, залежність частини записів від спільних джерел, якість погляду та відсутність варіації успішності обмежують узагальнення. Тому відповідність поточній вибірці не є доказом універсальної формули когнітивного навантаження.</p>
<h2>Джерела методики</h2><ul><li><a href="https://humanfactors.arc.nasa.gov/groups/tlx/downloads/HFES_2006_Paper.pdf">Hart, 2006. NASA-TLX, 20 years later</a>. Відмінність зваженого NASA-TLX та Raw TLX.</li><li><a href="https://scikit-learn.org/stable/modules/linear_model.html#ridge-regression-and-classification">Ridge-регресія</a>. Штраф L2 та стійкість оцінок.</li><li><a href="https://scikit-learn.org/stable/common_pitfalls.html">Попередження витоку даних</a>. Навчання перетворень лише на навчальній частині.</li><li><a href="https://scikit-learn.org/stable/modules/cross_validation.html">Перехресна перевірка</a>. Групування залежних спостережень.</li></ul>
<h2>Порівняння кожного успішного проходження</h2><p>NASA-TLX є відповіддю анкети. Δ є індекс мінус TLX. Порожній результат означає відсутні дані.</p>''')
parts.append(table(['Код','Інтерфейс','Походження','NASA-TLX','Індекс','Метрик','Δ'],
    [[r['AnonymousCode'],r['InterfaceCondition'],r['DataOrigin'],fmt(r['RawNasaTlxScore']),fmt(r['IntegralIndex']),r['IntegralIndexMetricCount'],fmt(
        r['IntegralIndexDifference'])] for r in rows]))
parts.append('</html>')
(out/'integral-methodology.html').write_text(''.join(parts).replace('\u2013', '-').replace('\u2014', '-'),
    encoding='utf-8')
print(json.dumps(summary, ensure_ascii=True, indent=2))
