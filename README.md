# CognitiveLoad

Клієнт-серверна система для дослідження когнітивного навантаження під час взаємодії з вебінтерфейсами. Поточний checkpoint містить domain/persistence model та перший Application/API flow життєвого циклу експерименту. Авторизація, UI дослідження, telemetry, робота з камерою, метрики та ML ще не реалізовані.

## Компоненти

- CognitiveLoad.Domain — предметна модель без залежностей від інфраструктури.
- CognitiveLoad.Contracts — спільні API-контракти для клієнтів, агента та сервера.
- CognitiveLoad.Application — сценарії застосунку та реєстрація application-сервісів.
- CognitiveLoad.Infrastructure — EF Core, PostgreSQL та майбутні зовнішні інтеграції.
- CognitiveLoad.Api — ASP.NET Core API, DI, logging і health checks.
- CognitiveLoad.ParticipantWeb — Razor Pages клієнт для учасника експерименту.
- CognitiveLoad.AdminWeb — Razor Pages панель дослідника або адміністратора.
- CognitiveLoad.TrackingAgent — окремий .NET Worker для майбутньої роботи з webcam та eye tracking.
- browser-extension — Chrome/Edge Manifest V3 extension на TypeScript для DOM, click і scroll telemetry.
- CognitiveLoad.ArchitectureTests — базові перевірки структури solution.

## Залежності між шарами

    Domain             Contracts
       ^                 ^  ^  ^
       |                 |  |  +-- TrackingAgent
       +-- Application --+  +----- ParticipantWeb / AdminWeb
              ^                
              +-- Infrastructure
                       ^
                       +-- Api

Domain і Contracts не залежать від інших проєктів. Infrastructure реалізує технічні деталі для Application. Вебклієнти та Tracking Agent використовують лише спільні контракти й надалі спілкуватимуться з API через HTTP.

## Вимоги

- .NET SDK 10
- Node.js 20 або новіший
- npm
- PostgreSQL 18 або Docker з Compose

## Швидкий старт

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

Admin endpoints поки не мають authentication/authorization:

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

Extension зараз створює мінімальні події dom-ready, click і scroll. Background worker лише виводить їх у debug console. Транспорт до Tracking Agent або API навмисно залишено на наступний етап.

## Конфігурація

Локальний connection string знаходиться у src/CognitiveLoad.Api/appsettings.json і відповідає compose.yaml. Для іншого середовища його слід перевизначити через secret store або змінну середовища:

    ConnectionStrings__CognitiveLoadDatabase

Адреса API для вебклієнтів:

    Api__BaseUrl

Налаштування Tracking Agent:

    TrackingAgent__AgentId
    TrackingAgent__ApiBaseUrl

Паролі production-середовища не повинні зберігатися в репозиторії.

## Tests

    dotnet test CognitiveLoad.sln

Integration tests використовують Testcontainers і потребують запущеного Docker. Для них створюється тимчасова PostgreSQL, до якої автоматично застосовується чинна EF Core migration.
