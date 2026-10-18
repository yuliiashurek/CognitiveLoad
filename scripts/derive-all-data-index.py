from pathlib import Path
import argparse
import json, math

import numpy as np


def ranks(a):
    return np.array(
        [1 + sum(a < v) + (sum(a == v) - 1) / 2 for v in a],
        dtype=float,
    )


def skew(a):
    a = np.array(a)
    return np.mean(((a - a.mean()) / a.std()) ** 3)


root = Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument(
    '--dataset',
    type=Path,
    default=root / 'artifacts/analysis/current-index-dataset.json',
)
parser.add_argument('--sources', type=Path, default=root / 'artifacts/synthetic')
parser.add_argument(
    '--output',
    type=Path,
    default=root / 'outputs/integral-all-data-20261017',
)
args = parser.parse_args()
out = args.output
out.mkdir(parents=True, exist_ok=True)

data = json.loads(args.dataset.read_text(encoding='utf-8-sig'))
rows = sorted(
    [r for r in data if r['TaskResult'] == 'Success' and not r['IsVerification']],
    key=lambda r: r['StartedAt'] or '',
)
sources = {
    s['sessionId']: s
    for file in ['manifest.json', 'age-scenarios-manifest.json']
    for s in json.loads(
        (args.sources / file).read_text(encoding='utf-8-sig')
    )['sessions']
}

for r in rows:
    s = sources.get(r['SessionId'])
    r['DataOrigin'] = 'Змодельоване' if s else 'Спостереження'
    source = s['sourceSessionId'] if s else r['SessionId']
    while source in sources:
        source = sources[source]['sourceSessionId']
    r['SourceGroup'] = source

keys = [
    'TaskCompletionTime',
    'WeightedErrorRate',
    'InteractionOverhead',
    'InactivityRatio',
    'RelativeMousePathLength',
    'RevisitRate',
    'TaskSuccess',
    'QuadrantGazeDwellDuration',
]
labels = [
    'Час, с',
    'Зважені помилки',
    'Надлишкові дії',
    'Бездіяльність',
    'Відносний шлях миші',
    'Повернення',
    'Неуспіх',
    'Погляд, мс',
]
targets = [
    'RawNasaTlxScore',
    'NasaMentalDemand',
    'NasaPhysicalDemand',
    'NasaTemporalDemand',
    'NasaPerformance',
    'NasaEffort',
    'NasaFrustration',
]


def raw(r, p):
    a = [r[k] for k in keys[:p]]
    if any(v is None for v in a):
        return None
    a[0] /= 1000
    a[6] = 1 - int(a[6])
    return a


def vector(r, p, mode):
    a = raw(r, p)
    if mode == 'log':
        a[0] = math.log(a[0])
        for j in [2, 4]:
            a[j] = math.copysign(math.log1p(abs(a[j])), a[j])
        if p == 8:
            a[7] = math.log1p(a[7])
    return a


grid = [0.001, .003, .01, .03, .1, .3, 1, 3, 10, 30, 100]


def fit(rs, p, mode, lam, onlytime=False):
    x = np.array([vector(r, p, mode) for r in rs])
    x = x[:, :1] if onlytime else x
    y = np.array([r['RawNasaTlxScore'] for r in rs])
    mu = x.mean(axis=0)
    sd = x.std(axis=0)
    safe = np.where(sd > 1e-12, sd, 1)
    z = (x - mu) / safe

    b = np.linalg.solve(
        z.T @ z / len(y) + lam * np.eye(x.shape[1]),
        z.T @ (y - y.mean()) / len(y),
    )

    return dict(
        p=p,
        mode=mode,
        lambda_=lam,
        mean=mu.tolist(),
        scale=sd.tolist(),
        beta=b.tolist(),
        intercept=float(y.mean()),
        onlytime=onlytime,
    )


def predict(m, rs):
    x = np.array([vector(r, m['p'], m['mode']) for r in rs])
    x = x[:, :1] if m['onlytime'] else x
    sd = np.array(m['scale'])
    z = (x - np.array(m['mean'])) / np.where(sd > 1e-12, sd, 1)
    return np.clip(m['intercept'] + z @ np.array(m['beta']), 0, 100)


def metrics(rs, pred):
    y = np.array([r['RawNasaTlxScore'] for r in rs])
    d = pred - y
    return dict(
        n=len(y),
        mae=float(abs(d).mean()),
        rmse=float(np.sqrt((d * d).mean())),
        bias=float(d.mean()),
        r2=float(1 - (d * d).sum() / ((y - y.mean()) ** 2).sum()),
    )


def choose(rs, p, onlytime=False):
    groups = sorted(set(r['SourceGroup'] for r in rs))
    scores = []

    for mode in ['raw', 'log']:
        for lam in grid:
            errors = []

            for g in groups:
                train = [r for r in rs if r['SourceGroup'] != g]
                test = [r for r in rs if r['SourceGroup'] == g]

                pred = predict(
                    fit(train, p, mode, lam, onlytime),
                    test,
                )
                errors.extend(
                    (
                        pred
                        - np.array([r['RawNasaTlxScore'] for r in test])
                    ) ** 2
                )

            scores.append(
                dict(
                    mode=mode,
                    lambda_=lam,
                    rmse=float(np.sqrt(np.mean(errors))),
                )
            )

    best = min(scores, key=lambda s: s['rmse'])
    return (
        fit(rs, p, best['mode'], best['lambda_'], onlytime),
        scores,
    )


def evaluate(rs, p, onlytime=False):
    model, tuning = choose(rs, p, onlytime)
    pred = np.zeros(len(rs))
    base = np.zeros(len(rs))
    folds = []

    for g in sorted(set(r['SourceGroup'] for r in rs)):
        train = [r for r in rs if r['SourceGroup'] != g]
        ix = [i for i, r in enumerate(rs) if r['SourceGroup'] == g]
        outer, _ = choose(train, p, onlytime)
        test = [rs[i] for i in ix]
        pred[ix] = predict(outer, test)
        base[ix] = np.mean([r['RawNasaTlxScore'] for r in train])
        folds.append(
            dict(
                group=g,
                n=len(test),
                mode=outer['mode'],
                lambda_=outer['lambda_'],
            )
        )

    fitted = predict(model, rs)
    return dict(
        model=model,
        tuning=tuning,
        apparent=metrics(rs, fitted),
        nested=metrics(rs, pred),
        baseline=metrics(rs, base),
        folds=folds,
        predictions=[
            dict(
                id=r['SessionTaskExecutionId'],
                fitted=float(a),
                heldout=float(b),
                baseline=float(c),
            )
            for r, a, b, c in zip(rs, fitted, pred, base)
        ],
        groups=len(folds),
    )


eligible7 = [
    r for r in rows
    if r['RawNasaTlxScore'] is not None
    and raw(r, 7) is not None
    and not r['TechnicalFailure']
]
eligible8 = [
    r for r in eligible7
    if raw(r, 8) is not None
    and r['ValidGazeSampleCount'] is not None
    and r['ValidGazeSampleCount'] > 0
]
results = {}

for name, rs, p, time in [
    ('seven', eligible7, 7, False),
    ('eight', eligible8, 8, False),
    ('seven_paired', eligible8, 7, False),
    ('time', eligible7, 7, True),
]:
    results[name] = evaluate(rs, p, time)
    print(
        name,
        results[name]['model']['mode'],
        results[name]['model']['lambda_'],
        results[name]['nested'],
        flush=True,
    )


def correlation(rs, k, t, rank=False):
    a = np.array(
        [(r[k], r[t]) for r in rs if r[k] is not None and r[t] is not None],
        dtype=float,
    )
    if len(a) < 3 or a[:, 0].std() < 1e-12 or a[:, 1].std() < 1e-12:
        return None, len(a)
    return (
        float(
            np.corrcoef(ranks(a[:, 0]), ranks(a[:, 1]))[0, 1]
            if rank else np.corrcoef(a.T)[0, 1]
        ),
        len(a),
    )


correlations = [
    dict(
        metric=k,
        label=l,
        pearson=[correlation(rows, k, t)[0] for t in targets],
        spearman=correlation(rows, k, targets[0], True)[0],
        n=[correlation(rows, k, t)[1] for t in targets],
    )
    for k, l in zip(keys, labels)
]
redundancy = [[correlation(rows, a, b)[0] for b in keys] for a in keys]

for name in ['seven', 'eight']:
    res = results[name]
    rs = eligible7 if name == 'seven' else eligible8
    byid = {p['id']: p for p in res['predictions']}

    res['by_origin'] = {
        origin: metrics(
            sub,
            np.array([byid[r['SessionTaskExecutionId']]['heldout'] for r in sub]),
        )
        for origin in sorted(set(r['DataOrigin'] for r in rs))
        if len(sub := [r for r in rs if r['DataOrigin'] == origin]) > 1
    }
    res['by_interface'] = {
        interface: metrics(
            sub,
            np.array([byid[r['SessionTaskExecutionId']]['heldout'] for r in sub]),
        )
        for interface in sorted(set(r['InterfaceCondition'] for r in rs))
        if len(sub := [r for r in rs if r['InterfaceCondition'] == interface]) > 1
    }

report = dict(
    rows=rows,
    keys=keys,
    labels=labels,
    targets=targets,
    results=results,
    correlations=correlations,
    redundancy=redundancy,
    counts=dict(
        success=len(rows),
        seven=len(eligible7),
        eight=len(eligible8),
        observed=sum(r['DataOrigin'] == 'Спостереження' for r in rows),
        simulated=sum(r['DataOrigin'] == 'Змодельоване' for r in rows),
    ),
    skew=[
        dict(
            metric=k,
            raw=float(skew([raw(r, 8)[j] for r in eligible8])),
            log=float(skew([vector(r, 8, 'log')[j] for r in eligible8])),
        )
        if j != 6 else dict(metric=k, raw=None, log=None)
        for j, k in enumerate(keys)
    ],
)
(out / 'analysis.json').write_text(
    json.dumps(report, ensure_ascii=False, indent=2, allow_nan=False),
    encoding='utf-8',
)
