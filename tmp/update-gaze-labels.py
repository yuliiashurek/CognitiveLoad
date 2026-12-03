from pathlib import Path
p = Path('src/CognitiveLoad.Infrastructure/Metrics/TaskMetricService.cs')
s = p.read_text(encoding='utf-8-sig')
lines = s.splitlines()
for i, line in enumerate(lines):
    if '70%' in line:
        lines[i] = '\t\t\t"Мінімум 50% покриття й 30 придатних зразків; 50–70% — обмежене покриття. Медіана ≤ 200 мс, P90 ≤ 250 мс. Пропуски понад 250 мс не заповнюються.",'
        assert 'new(), Names(flags, MetricQualityFlag.LowGazeCoverage)' in lines[i+1]
        lines[i+1] = lines[i+1].replace('MetricQualityFlag.LowGazeCoverage)', 'MetricQualityFlag.LowGazeCoverage, MetricQualityFlag.PartialGazeCoverage)')
p.write_text('\n'.join(lines)+'\n', encoding='utf-8')
p = Path('src/CognitiveLoad.AdminWeb/Pages/ExperimentDataset.cshtml')
s = p.read_text(encoding='utf-8-sig')
old = 'Погляд @(row.GazeEligibleForAnalysis == true ? "якість запису достатня" : "якість не підтверджено")'
new = 'Погляд @(row.GazeEligibleForAnalysis == true ? (row.QualityFlags.Contains("PartialGazeCoverage") ? "враховується з обмеженим покриттям" : "якість запису достатня") : "якість не підтверджено")'
assert old in s
p.write_text(s.replace(old,new), encoding='utf-8')
