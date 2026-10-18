# CognitiveLoad

Клієнт-серверна система для дослідження когнітивного навантаження під час взаємодії з вебінтерфейсами. Розширення та браузерний модуль камери надсилають телеметрію через вебшлюз до внутрішнього API.

Локальний `CognitiveLoad.TrackingAgent` і його тести вилучені з активного solution: поточне проходження використовує браузерний модуль погляду. C# код агента та його тестів закоментований як архів реалізації. Каталог його моделей залишається потрібним браузерному модулю, тому його не видалено. Спільні контракти та серверна обробка погляду також залишаються активними.

Інтерфейс і CSV показують усі проходження вибраного набору без окремої ознаки походження. Для емпіричного аналізу використовується локальний перелік відомих реальних виконань `artifacts/analysis/real-execution-allowlist.json`. Видалення ознаки не змінює походження історичних записів. Старий генератор закоментований; резервні копії збережені локально.

## Компоненти

- CognitiveLoad.Domain — предметна модель без залежностей від інфраструктури.
- CognitiveLoad.Contracts — спільні API-контракти для клієнтів, агента та сервера.
- CognitiveLoad.Application — сценарії застосунку та реєстрація application-сервісів.
- CognitiveLoad.Infrastructure — EF Core, PostgreSQL та майбутні зовнішні інтеграції.
- CognitiveLoad.Api — внутрішній ASP.NET Core API, logging і health checks.
- CognitiveLoad.Bootstrapper — композиція та реєстрація серверних залежностей.
- CognitiveLoad.ParticipantWeb — Razor Pages клієнт для учасника експерименту.
- CognitiveLoad.AdminWeb — Razor Pages панель дослідника або адміністратора.
- CognitiveLoad.TrackingAgent — локальний .NET Worker для CPU-first webcam gaze spike, calibration і quantitative validation.
- browser-extension — Chrome/Edge Manifest V3 extension на TypeScript для DOM, click і scroll telemetry.
- CognitiveLoad.ArchitectureTests — базові перевірки структури solution.

## Залежності між шарами

```text
Application → Domain
Infrastructure → Application, Domain
Bootstrapper → Application, Infrastructure
Api → Application, Contracts, Bootstrapper
AdminWeb → Contracts
ParticipantWeb → Application, Contracts, Domain
TrackingAgent → Contracts
```

Domain і Contracts не мають залежностей від інших проєктів. Application використовує власні моделі та інтерфейси; API перетворює транспортні DTO. Bootstrapper реєструє реалізації Infrastructure.

Браузер, розширення та Tracking Agent надсилають запити на публічний вебсервер. AdminWeb і ParticipantWeb передають їх внутрішньому API зі своєї серверної частини. Налаштування описано в [архітектурі вебшлюзу](docs/web-gateway-architecture.md).

## Вимоги

- .NET SDK 10
- Node.js 20 або новіший
- npm
- PostgreSQL 18 або Docker з Compose

## Швидкий старт

Для локального development найпростіше запустити PostgreSQL, зібрати клієнт і solution та відкрити API, Participant Web і Admin Web однією командою:

       powershell -ExecutionPolicy Bypass -File scripts/start-development.ps1

Сервіси запускаються у фоні; журнали зберігаються в `artifacts/development`. Внутрішній API захищений тимчасовим серверним ключем, який не записується у файли. Admin відкривається за `https://localhost:7073`; кнопка **Створити й отримати посилання** готує повний Hosted demo experiment без ручного копіювання ID.

Альтернативний покроковий запуск:

1. Запустити PostgreSQL:

       docker compose up -d postgres

2. Відновити й зібрати .NET solution:

       dotnet restore CognitiveLoad.sln
       dotnet build CognitiveLoad.sln --no-restore

3. Запустити API:

       dotnet run --project src/CognitiveLoad.Api

4. Перевірити endpoints:

       /health/live   — процес API працює
       /health/ready  — API може підключитися до PostgreSQL
       /health        — повна перевірка

## Experiment lifecycle API

Admin endpoints потребують підтвердженого акаунта з роллю Administrator та перевіряють власника ресурсу. Реєстрація доступна на `/Account?screen=register`; конфігурація пошти, спільного входу та перехід наявних даних описані в [модулі акаунтів](docs/accounts.md).

    POST /api/admin/experiments
    GET  /api/admin/experiments
    GET  /api/admin/experiments/{experimentId}
    POST /api/admin/experiments/{experimentId}/interfaces
    POST /api/admin/experiments/{experimentId}/interfaces/{interfaceId}/tasks
    POST /api/admin/experiments/{experimentId}/publish
    POST /api/admin/experiments/{experimentId}/access-links
    POST /api/admin/experiments/{experimentId}/close

Participant endpoints:

    GET  /api/public/access
    POST /api/public/sessions
    GET  /api/public/sessions/{sessionId}
    POST /api/public/sessions/{sessionId}/interfaces/{executionId}/start
    POST /api/public/sessions/{sessionId}/interfaces/{executionId}/complete
    POST /api/public/sessions/{sessionId}/interfaces/{executionId}/tasks/{taskExecutionId}/start
    POST /api/public/sessions/{sessionId}/interfaces/{executionId}/tasks/{taskExecutionId}/complete
    POST /api/public/sessions/{sessionId}/interfaces/{executionId}/tasks/{taskExecutionId}/fail
    POST /api/public/sessions/{sessionId}/interfaces/{executionId}/tasks/{taskExecutionId}/skip
    POST /api/public/sessions/{sessionId}/complete
    POST /api/public/sessions/{sessionId}/abandon

Raw access token передається лише через HTTP header `X-Experiment-Access-Token`. У PostgreSQL зберігається тільки SHA-256 hash.

5. Запустити вебклієнти або Tracking Agent окремими командами:

       dotnet run --project src/CognitiveLoad.ParticipantWeb
       dotnet run --project src/CognitiveLoad.AdminWeb
       dotnet run --project src/CognitiveLoad.TrackingAgent

## Browser extension

Встановити залежності та зібрати TypeScript:

    cd browser-extension
    npm install
    npm run build

Для локальної перевірки відкрити chrome://extensions або edge://extensions, увімкнути Developer mode та завантажити папку browser-extension через Load unpacked.

Відкрити `chrome://extensions` або `edge://extensions`, увімкнути Developer mode і завантажити папку `browser-extension` через Load unpacked. Скопіювати отриманий extension ID у Participant Web.

Participant link використовує fragment, який не надсилається вебсерверу:

    http://localhost:5297/join#access=<raw-access-token>

Participant Web одразу прибирає fragment з адресного рядка. Після створення Session reusable Experiment token видаляється і не передається extension.

Extension запитує host permission лише для HTTPS origin поточного `ExperimentInterface.StartUrl`, інжектить content script тільки для target tab і збирає bounded click, scroll, sampled pointer та page-context events. Події пакетно надсилаються в API і зберігаються в PostgreSQL ідемпотентно. Extension v0.4.0 також локально обчислює versioned privacy-safe rendered-DOM feature snapshots; вони поки не надсилаються на server і не мають EF persistence.

Extension scripts:

    npm run typecheck
    npm test
    npm run build

Rendered DOM spike architecture, exact feature definitions, privacy rules and three real Chrome measurements: [rendered DOM feature report](docs/rendered-dom-feature-spike-2026-09-07.md).

## Webcam gaze technical spike

Tracking Agent використовує OpenCvSharp5 для webcam/face detection та ONNX Runtime CPUExecutionProvider для appearance-based gaze direction. Перед першим запуском завантажити локальні model artifacts із перевіркою SHA-256:

    powershell -ExecutionPolicy Bypass -File scripts/download-tracking-models.ps1

Model binaries навмисно не відстежуються Git. Джерела, commits/releases, license caveats, tensor contracts, preprocessing і checksums зафіксовані в `src/CognitiveLoad.TrackingAgent/models/manifest.json`.

Запуск:

    dotnet run --project src/CognitiveLoad.TrackingAgent

Керування preview:

    C       9-point calibration + independent 6-point validation
    1       normal lighting, 10-second labeled sample
    2       lower lighting
    3       small head turn
    4       forward/back position change
    5       glasses, if available
    6       temporary face loss and return
    Q/Esc   finish and write the numerical report

Preview показує face bounding box, raw yaw/pitch, gaze vector, calibrated normalized screen point, confidence та inference latency. Webcam frames не зберігаються і не надсилаються на server. Локальний JSON report зберігає лише числові calibration/validation/runtime metrics у `artifacts/tracking-agent`.

Це дослідницький baseline, а не hardware eye tracker. Screen coordinates є приблизними й потребують персональної calibration. Agent не вимірює pupil diameter і не створює fixation/saccade або cognitive-load metrics.

Calibration display diagnostic (без камери, inference або accuracy report):

    dotnet run --project src/CognitiveLoad.TrackingAgent -- --TrackingAgent:DisplayDiagnosticOnly=true

Усі HighGUI window calls виконуються одним виділеним OS thread. Countdown не залежить від webcam frames: кожне число показується щонайменше секунду після UI event-pump acknowledgement. Acquisition починається після показу target і stabilization; acknowledgement підтверджує обробку команди вікном, а не фізичну видимість точки для учасника. Будь-який run із невидимими/пропущеними targets непридатний для accuracy/repeatability висновків. Два незалежні clean runs підтверджені учасницею 2026-09-02; порівняння й обмеження: [calibration repeatability report](docs/calibration-repeatability-2026-09-02.md).

QC зберігає per-point statistics, причини відхилень і повтори; spatial anomaly перевіряється leave-one-point-out affine residual. Поточні пороги є exploratory engineering settings, не науково валідованими критеріями, і не змінюються між repeatability runs. Виправлено обчислення radial MAD: центр визначається відсортованими медіанами yaw/pitch, а не середніми за позицією samples у часовому ряді.

## Конфігурація

Локальний connection string знаходиться у src/CognitiveLoad.Api/appsettings.json і відповідає compose.yaml. Для іншого середовища його слід перевизначити через secret store або змінну середовища:

    ConnectionStrings__CognitiveLoadDatabase

Адреса API для вебклієнтів:

    Api__InternalBaseUrl

Налаштування Tracking Agent:

    TrackingAgent__AgentId
    TrackingAgent__ApiBaseUrl
    TrackingAgent__CameraIndex
    TrackingAgent__RequestedWidth
    TrackingAgent__RequestedHeight
    TrackingAgent__RequestedFps
    TrackingAgent__MinimumFaceConfidence

Паролі production-середовища не повинні зберігатися в репозиторії.

## Raw telemetry ingestion checkpoint

Session-scoped participant authorization, independent opaque producer credentials, HTTP batch ingestion and immutable raw telemetry persistence are implemented. CalibrationRun is Session-scoped and reusable across interface executions; camera frames are never stored. Browser extension v0.3.0 uses protocol v2 and must be rebuilt/reloaded.

Architecture, schema, endpoint inventory, limits and security caveats: [raw telemetry checkpoint](docs/raw-telemetry-ingestion-2026-09-02.md). Exact results of the completed real run: [live verification report](docs/raw-telemetry-live-verification-2026-09-07.md).

Temporary Agent bootstrap (credential is entered into a hidden prompt, never a command argument):

    ./scripts/start-telemetry-agent.ps1 -ScreenWidth 1536 -ScreenHeight 864

Read-only PostgreSQL verification:

    Get-Content scripts/verify-telemetry.sql -Raw | docker compose exec -T postgres psql -U cognitive_load -d cognitive_load

## Tests

    dotnet test CognitiveLoad.sln

Integration tests використовують Testcontainers і потребують запущеного Docker. Для них створюється тимчасова PostgreSQL, до якої автоматично застосовується чинна EF Core migration.

## Пілотне дослідження A/B

У Development-режимі Admin (`http://localhost:5180`) кнопка «Створити пілотний A/B experiment» створює опублікований Hosted experiment з двома умовами одного logical task `request-a104-update-v1`. Умови мають однакову інструкцію й очікуваний результат, але окремі reference route/action count/mouse path. Reference mouse paths (A: 1000, B: 1900) — попередні значення для пілота; перед основним збором даних їх потрібно валідовувати. Порядок A/B чергується за атомарним ordinal учасника та зберігається як `PresentationOrder` у `SessionInterfaceExecution`. Створений experiment позначено `IsPilot`; у Dataset Preview доступний фільтр Pilot/Main/All.

Для локального запуску спочатку запустіть `docker compose up -d`, потім в окремих терміналах `dotnet run --project src/CognitiveLoad.Api --launch-profile https`, `dotnet run --project src/CognitiveLoad.AdminWeb --launch-profile http` і `dotnet run --project src/CognitiveLoad.ParticipantWeb --launch-profile https`. У Admin створіть пілот і відкрийте одноразово показане participant link. Учасник проходить вступ, інструкцію, натискає «Почати завдання», налаштовує камеру й калібрування, виконує умову A або B, завершує завдання та заповнює Raw NASA-TLX; потім повторює це для другої умови. Після фінального екрана Admin → Experiment Dataset показує два рядки на завершену Session, Metrics Review та Export CSV. Експеримент не можна завершити, доки required assessment після виконаного завдання не збережено.

Raw NASA-TLX (`NASA-TLX-RAW-1.0`) зберігає шість окремих цілих відповідей 0–100: Mental Demand, Physical Demand, Temporal Demand, Performance, Effort, Frustration. Для Performance 0 означає «дуже добре», 100 — «дуже погано»; значення не інвертується приховано. `RawScore = (MentalDemand + PhysicalDemand + TemporalDemand + Performance + Effort + Frustration) / 6`. Це суб'єктивний reference criterion, не ground truth cognitive load і не дев'ята автоматична метрика. CSV містить один рядок на `SessionTaskExecution`, включно з незавершеними/неякісними виконаннями; відсутні результати метрик експортуються порожніми, а не нулями. Нормалізацію, відсікання outliers, добір метрик, статистичні ваги й інтегральний CognitiveLoadScore тут не реалізовано.


## Web gateway and project boundaries

Client traffic follows **browser / extension / telemetry agent → AdminWeb or ParticipantWeb → API → PostgreSQL**.
The public web applications forward `/api/*` to the configured internal API; existing Razor Pages operations also use a server-side HttpClient.
Only `Api:InternalBaseUrl` in server configuration contains the application server address. Browser pages use their own web origin.
For deployment settings, authentication, gateway protection, and project dependencies see [deployment and architecture](docs/web-gateway-architecture.md).
