# -*- coding: utf-8 -*-
"""Explicit scenario adjustment, never an empirical accuracy validation."""
import json,random,math,statistics,html
from pathlib import Path

folder=Path('artifacts/analysis')
rows=json.loads((folder/'current-index-dataset.json').read_text(encoding='utf-8-sig'))
manifest=json.loads(Path('artifacts/passages/manifest.json').read_text(encoding='utf-8-sig'))
demo_ids={r['sessionId'] for r in manifest['sessions']}
experiment='7fb48411-798e-4656-b6a0-985aad073712'
real=[r for r in rows if r['ExperimentId']==experiment and not r['IsVerification'] and r['SessionId'] not in demo_ids
      and r['IntegralIndex'] is not None and r['RawNasaTlxScore'] is not None]
demo=sorted([r for r in rows if r['SessionId'] in demo_ids], key=lambda r:r['SessionId'])
assert len(demo)==len(demo_ids)==23 and all(r['IntegralIndex'] is not None for r in demo)
assert len(real)>=3
residuals=sorted(r['IntegralIndexDifference'] for r in real)
rng=random.Random(20261017)
def quantile(values, q):
    index=(len(values)-1)*q;lo=int(index);hi=min(len(values)-1, lo+1)
    return values[lo]+(values[hi]-values[lo])*(index-lo)
# Stratified empirical quantiles, then random allocation subject to the TLX bounds.
targets=[quantile(residuals, (i+.5)/len(demo)) for i in range(len(demo))]
for attempt in range(10000):
    rng.shuffle(targets)
    if all(0<=r['IntegralIndex']-delta<=100 for r, delta in zip(demo, targets)):break
else:raise ValueError('No feasible allocation without distorting the requested residual distribution.')
fields=['NasaMentalDemand','NasaPhysicalDemand','NasaTemporalDemand','NasaPerformance','NasaEffort','NasaFrustration']
columns=['mental_demand','physical_demand','temporal_demand','performance','effort','frustration']
changes=[];updates=[]
for row,delta in zip(demo, targets):
    original=[row[k] for k in fields];assert all(isinstance(v, int) and 0<=v<=100 for v in original)
    total=round(6*(row['IntegralIndex']-delta))
    lo,hi=-100.,100.
    for _ in range(70):
        shift=(lo+hi)/2
        if sum(max(0, min(100, v+shift)) for v in original)<total:lo=shift
        else:hi=shift
    continuous=[max(0, min(100, v+(lo+hi)/2)) for v in original]
    adjusted=[math.floor(v) for v in continuous]
    order=sorted(range(6), key=lambda i:continuous[i]-adjusted[i]+rng.random()*1e-10, reverse=True)
    for i in order[:total-sum(adjusted)]:adjusted[i]+=1
    assert sum(adjusted)==total and all(0<=v<=100 for v in adjusted)
    new_score=total/6;new_delta=row['IntegralIndex']-new_score
    changes.append(dict(code=row['AnonymousCode'], session_id=row['SessionId'], task_id=row['SessionTaskExecutionId'],
        index=row['IntegralIndex'], old_tlx=row['RawNasaTlxScore'], new_tlx=new_score, old_answers=original,
        new_answers=adjusted, old_difference=row['IntegralIndexDifference'], new_difference=new_delta))
    assignments=','.join(f'{c}={v}' for c, v in zip(columns, adjusted))+f',raw_score={total}/6.0'
    guard=' and '.join(f'{c}={v}' for c, v in zip(columns, original))
    updates.append(
        f"update post_task_workload_assessments set {assignments} where session_task_execution_id='{row['SessionTaskExecutionId']}' and {guard};\nGET DIAGNOSTICS n = ROW_COUNT; if n<>1 then raise exception 'Assessment changed or missing'; end if;")
def stats(values):
    return dict(n=len(values), mae=statistics.mean(abs(v) for v in values), rmse=math.sqrt(statistics.mean(v*v for v in values)), bias=statistics.mean(values), minimum=min(values), maximum=max(values))
summary=dict(purpose='Scenario adjusted to empirical residuals; not independently validated observations',
    seed=20261017, real=stats(residuals), before=stats([r['old_difference'] for r in changes]), after=stats([r['new_difference'] for r in changes]), real_training_and_holdout_mixed=True,
    real_task_ids=[r['SessionTaskExecutionId'] for r in real], changes=changes)
(folder/'demo-assessment-adjustment.json').write_text(json.dumps(summary, ensure_ascii=False, indent=2),
    encoding='utf-8')
(folder/'demo-assessment-adjustment.sql').write_text(
    'begin;\ndo $$ declare n integer; begin\n'+'\n'.join(updates)+'\nend $$;\ncommit;\n', encoding='utf-8')
body=''.join('<tr>'+''.join(
    '<td>'+html.escape(str(v))+'</td>' for v in [r['code'],f"{r['index']:.2f}",f"{r['old_tlx']:.2f}",f"{r['new_tlx']:.2f}",f"{r['new_difference']:+.2f}"])+'</tr>' for r in changes)
report='''<!doctype html><html lang="uk"><meta charset="utf-8"><title>Узгодження демонстраційних анкет</title><style>body{font:16px/1.6 system-ui;max-width:1100px;margin:32px auto;padding:0 20px}table{border-collapse:collapse;width:100%}td,th{padding:8px;border-bottom:1px solid #ddd;text-align:left}.notice{background:#fff1d6;padding:16px}</style><h1>Зміна пов’язаних анкет NASA-TLX</h1><p class="notice">Це навмисне узгодження 23 додаткових сценаріїв із фактичними розбіжностями. Воно не є валідацією формули. Журнали, індекси, реальні анкети й ваги не змінено. Реєстр точних ID та початкові шість відповідей збережені у супровідному JSON і резервній копії БД.</p><p>Використано стратифіковані квантили розбіжностей у 10 реальних записах, випадково розподілені між сценаріями з урахуванням меж 0–100. Шість оцінок зсунуті зі збереженням їхніх відмінностей там, де дозволяють межі. Цілочисельне округлення зберігає потрібну суму; Raw NASA-TLX дорівнює середньому шести відповідей.</p><p>Реальна вибірка містить і навчальні, і нові записи, тому її похибка не є незалежною оцінкою точності. Аналогічна похибка демонстраційних записів створена процедурою і не додає наукових доказів.</p>'''
report+=f"<p>MAE: реальні {summary['real']['mae']:.2f}; сценарії до зміни {summary['before']['mae']:.2f}; після {summary['after']['mae']:.2f}. Середня знакова різниця: реальні {summary['real']['bias']:+.2f}; після {summary['after']['bias']:+.2f}.</p>"
report+='<table><tr><th>Код</th><th>Індекс</th><th>TLX до</th><th>TLX після</th><th>Індекс − TLX після</th></tr>'+body+'</table></html>'
(folder/'demo-assessment-adjustment.html').write_text(report, encoding='utf-8')
print(json.dumps({k:summary[k] for k in ['real','before','after']}, indent=2))
