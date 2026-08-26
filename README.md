# CognitiveLoad

Базовий каркас клієнт-серверної системи для дослідження когнітивного навантаження під час взаємодії з вебінтерфейсами.

На цьому етапі реалізовано лише структуру, технічні залежності та інфраструктурні точки розширення. Формула когнітивного навантаження, експерименти, авторизація, передавання телеметрії, робота з камерою та ML не реалізовані.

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

## Наступні етапи

1. Зафіксувати доменну модель Experiment, Session, RawEvent і SessionMetrics.
2. Додати EF Core migrations та схему PostgreSQL.
3. Визначити версіонований telemetry protocol між extension, Tracking Agent і API.
4. Реалізувати calibration та webcam/eye-tracking provider за окремим інтерфейсом.
5. Додати authentication, authorization та ролі Participant і Researcher.
6. Реалізувати обробку сирих подій, агрегацію метрик і формулу окремими вертикальними зрізами.
