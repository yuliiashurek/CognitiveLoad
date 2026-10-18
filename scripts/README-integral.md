# Навчання формули інтегрального показника

Скрипт `derive-all-data-index.py` визначає параметри двох формул ridge-регресії та виконує вкладену перевірку за групами джерела. Потрібні Python 3.10 або новіший і NumPy.

## Запуск у PowerShell

```powershell
cd C:\Users\Yuliia\Documents\CognitiveLoad
py -m venv .venv-analytics
.\.venv-analytics\Scripts\python.exe -m pip install -r scripts\requirements-integral.txt
.\.venv-analytics\Scripts\python.exe scripts\derive-all-data-index.py --output outputs\integral-new-run
```

Створення середовища та встановлення залежностей потрібні лише вперше. Якщо команда `py` відсутня, встановіть Python або використайте шлях до наявного `python.exe`.

## Вхідні дані

- `artifacts/analysis/current-index-dataset.json` — збережене вивантаження проходжень. Скрипт не звертається до бази даних і не оновлює це вивантаження.
- `artifacts/synthetic/manifest.json` та `artifacts/synthetic/age-scenarios-manifest.json` — походження записів і групи споріднених проходжень для перевірки.

Інший файл даних можна вказати через `--dataset`, папку маніфестів через `--sources`, вихідну папку через `--output`. Відносні шляхи параметрів задаються від поточної папки. Стандартні шляхи визначаються від кореня проєкту.

## Результат

Команда вище створює `outputs/integral-new-run/analysis.json`. Повторний запуск у ту саму папку перезаписує цей JSON. Без `--output` використовується історична папка `outputs/integral-all-data-20261017`.

У `results.seven.model` та `results.eight.model` містяться `beta`, `intercept`, `mean`, `scale`, `mode` та `lambda_`. Розділ `nested` містить результати вкладеної перевірки. Варіанти `seven_paired` і `time` потрібні для порівняння.

Скрипт не змінює Excel, базу даних або коефіцієнти в C# автоматично. Параметри програми зберігаються окремо в `src/CognitiveLoad.Application/Analytics/IntegralWorkloadIndex.cs`.

Поточна навчальна вибірка містить спостережені та змодельовані записи. Отримані оцінки не є незалежним підтвердженням точності для нових реальних учасників.
