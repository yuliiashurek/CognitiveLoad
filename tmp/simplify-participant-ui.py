from pathlib import Path
import re

root = Path(__file__).resolve().parents[1]
def edit(path, fn):
    p = root / path
    old = p.read_text(encoding='utf-8-sig')
    new = fn(old)
    if new != old:
        p.write_text(new, encoding='utf-8')

def join(s):
    s = s.replace('<p id="experiment-title">', '<p id="experiment-title" hidden>')
    s = s.replace('<p id="experiment-description" class="muted">', '<p id="experiment-description" class="muted" hidden>')
    s = s.replace('<div class="step-label">Крок 1 · Вступ</div><h2>Перед початком</h2><p>Вам буде запропоновано виконати кілька дій у тестовому вебінтерфейсі. Під час роботи ми фіксуємо лише технічні взаємодії рух вказівника, натискання та прокручування.</p>', '<div class="step-label">Крок 1</div>')
    s = s.replace('<div class="step-label">Ваше завдання</div>', '<div class="step-label">Завдання</div>')
    s = s.replace('<div class="task-intro">', '<div class="task-intro" hidden>')
    s = s.replace('Розташуйте обличчя навпроти камери та забезпечте рівне освітлення. Під час калібрування не змінюйте положення голови.', 'Забезпечте якісне освітлення.')
    s = s.replace('<p>Відео та кадри не зберігаються. Під час тестування залиште цю вкладку відкритою.</p>', '<p>Відео та кадри не зберігаються.</p>')
    s = s.replace('<div class="step-label">Перевірка готовності</div>', '')
    s = s.replace('Для цього зовнішнього сайту потрібне розширення CognitiveLoad.', 'Потрібне розширення CognitiveLoad.')
    s = s.replace('Перед початком ознайомтеся з інструкцією. Виконуйте завдання без перерв і залишайте цю вкладку відкритою.', 'Залишайте цю вкладку відкритою.')
    s = s.replace('Почати завдання →', 'Почати завдання')
    s = s.replace('<details id="participant-diagnostics" class="diagnostics"><summary><span>Для розробника</span><span class="diagnostics-badge">Діагностика</span></summary>', '<div id="participant-diagnostics" hidden>')
    s = s.replace('</div></details>', '</div></div>')
    return s
edit('src/CognitiveLoad.ParticipantWeb/Pages/Join.cshtml', join)

def assessment(s):
    s = s.replace('<section class="flow-card journey-card">', '''<div class="preparation-page assessment-page">
    <ol class="preparation-steps" aria-label="Етапи проходження">
        <li><span>1</span> Підготовка</li>
        <li><span>2</span> Виконання завдання</li>
        <li aria-current="step"><span>3</span> Анкета NASA-TLX</li>
    </ol>
<section class="flow-card journey-card">''')
    s = s.replace('\t<div class="step-label">Після завдання</div>\n', '')
    s = s.replace('\t<p>@Model.TaskTitle</p>\n', '')
    s = s.replace(' Вона не є автоматичною метрикою.', '')
    s = re.sub(r'\n\t<p><strong>0</strong>.*?</p>', '', s)
    s = s.replace('<div asp-validation-summary="All" class="notice notice-error"></div>', '@if (!ViewData.ModelState.IsValid) { <div asp-validation-summary="All" class="notice notice-error"></div> }')
    return s + '\n</div>\n<link rel="stylesheet" href="~/css/preparation.css" asp-append-version="true">\n'
edit('src/CognitiveLoad.ParticipantWeb/Pages/Assessment.cshtml', assessment)

def flow(s):
    s = s.replace('const element = byId("flow-message");', 'const element = byId("flow-message");\n\t\telement.hidden = !isError && !loading;')
    s = s.replace('Ви можете увімкнути камеру для вимірювання погляду або продовжити без неї. Це необов’язково.', 'Можете увімкнути камеру для вимірювання погляду або продовжити без неї.')
    for a,b in [('"Checking…"','"Перевіряємо…"'),('"Installed"','"встановлено"'),('"Compatible"','"сумісне"'),('"Incompatible"','"несумісне"'),('"Not installed/reachable"','"не підключено"'),('"Not checked"','"не перевірено"')]:
        s = s.replace(a,b)
    return s
edit('src/CognitiveLoad.ParticipantWeb/wwwroot/js/participant-flow.js', flow)

def comparison(s):
    s = s.replace('\tvar paired = ExperimentComparison.CompleteSets(source, variants.Select(v => v.Id).ToArray());\n', '')
    s = re.sub(r'\n<p>.*?</p>', '', s)
    s = s.replace('@foreach (var pairedOnly in new[] { true, false })\n{\n\tvar rows = pairedOnly ? paired : eligible;\n\t<h3>@(pairedOnly ? "Ті самі проходження - усі варіанти завершені" : "Усі доступні результати")</h3>\n\t<p>Проходжень @rows.Select(r => r.SessionId).Distinct().Count().</p>\n', '')
    s = re.sub(r'\t\t\t// For paired comparison.*?== variants.Length\).ToArray\(\) : rows;\n', '', s, flags=re.S)
    s = s.replace('metricRows.Where', 'eligible.Where')
    # The only remaining standalone brace after the table was the duplicated-table loop.
    s = s.replace('</table></div>\n}', '</table></div>')
    return s
edit('src/CognitiveLoad.AdminWeb/Pages/_ExperimentComparison.cshtml', comparison)

def results(s):
    s = s.replace('<span aria-hidden="true">◧</span> ', '').replace('<span aria-hidden="true">↗</span> ', '')
    s = re.sub(r'\n\s*<p class="field-help">Практична шкала інтерпретації:.*?</p>', '', s)
    return s
edit('src/CognitiveLoad.AdminWeb/Pages/_ExperimentResults.cshtml', results)
edit('src/CognitiveLoad.ParticipantWeb/ClientApp/src/hosted-runner.ts', lambda s: s.replace('Калібрування завершено. Воно буде використане для наступних завдань цієї сесії.', 'Калібрування успішно завершено.'))

def extension(s):
    start = s.index('\t\tconst developer = document.createElement("details");')
    end = s.index('\n\t\tpanel.append(developer);', start) + len('\n\t\tpanel.append(developer);')
    s = s[:start] + '\t\toverlayActivity!.hidden = true;\n\t\tdeveloperGazeEnabled = false;' + s[end:]
    s = re.sub(r'\.developer-menu\{.*?\.developer-menu ol\{[^}]*\}', '', s)
    return s
edit('browser-extension/src/content.ts', extension)
