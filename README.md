# DuoVita
Социальная кооперативная игра для знакомств: попробуйте совместную жизнь до решения о реальных отношениях.

**Статус:** платформенный фундамент ([specs/001-platform-foundation](specs/001-platform-foundation/spec.md)) реализован и слит в main как инженерный базовый уровень; это ещё не продуктовый MVP, а часть проверок фундамента остаётся открытой (см. его tasks.md). Демонстрация использует только синтетические данные и не предназначена для реальных пользовательских данных.

## Лицензия
Проприетарное ПО. Все права защищены. Публичный доступ к репозиторию не означает разрешения на использование кода в сторонних проектах. См. [LICENSE](LICENSE). Сторонние компоненты распространяются на условиях их собственных лицензий; см. [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## Начало работы
1. Windows: Visual Studio 2026 с ASP.NET/web и GitHub Copilot; .NET SDK 10 (версия из `global.json` — 10.0.405), установленный системно, а не user-local; GitHub CLI (`gh`); PowerShell 7, uv, Node LTS, pnpm, Docker с Linux containers. Android Studio для Android, macOS/Xcode для iOS. Опционально: Copilot CLI и Codex CLI (`npm install -g @github/copilot @openai/codex`).
2. Клонировать репозиторий; выполнить `pwsh -File scripts/bootstrap.ps1`. Скрипт ставит закреплённый Spec Kit и обе интеграции, сохраняя конституцию. Проверить diff.
3. Открыть репозиторий и DuoVita.slnx в Visual Studio 2026 с актуальной средой Copilot Chat (IDE собирает решение только при системно установленном SDK из `global.json`; в CLI — `dotnet build DuoVita.slnx`); демонстрация через Compose описана ниже.
4. Открыть Copilot Agent Mode, выбрать **Autonomous Delivery** и передать: «Возьми Issue #1 и specs/001-platform-foundation. Проверь текущее состояние, исполни утверждённые задачи SDD; делегируй независимые задачи профильным агентам параллельно, интегрируй результаты, пройди независимую инженерную приёмку и подготовь PR. Не меняй утверждённые требования». Если IDE не поддерживает делегирование, используй Copilot CLI в режиме `/fleet` с тем же агентом. См. [порядок работы](docs/engineering/agents.md).
5. PM работает через ChatGPT → Codex → Spec Kit → PR требований; разработка Copilot с параллельным делегированием; обязательная независимая инженерная приёмка Copilot Acceptance Engineer внутри In Development до коммита (локальный Git hook); после коммита и успешного CI — прямой переход на независимую продуктовую приёмку PM/Codex на staging. Слияние и релиз утверждает человек.

## Демонстрация
Скопировать .env.example в .env, установить локальный пароль БД, выполнить `docker compose up --build -d`; открыть http://localhost:8080 и /api/health. Compose собирает из исходников и запускает PostgreSQL, API (REST и SignalR, Orleans-сило с хранением в PostgreSQL; при старте применяются миграции EF Core), worker (обработка outbox, подключается к сило `api:30000`) и web (Caddy со статическим лендингом Astro RU/EN, собранным React-клиентом на `/app/` и прокси на API; порт публикуется только на `127.0.0.1:8080`). Миграция создаёт синтетические аккаунты: alice и bob — участники мира `demo-world-1`, mallory — участник без мира, admin — роль admin. Синтетический вход `POST /api/auth/login` с `{"userName":"alice"}` (cookie-сессия без пароля) работает только потому, что dev-стек запущен в Development (`AllowSyntheticAuth`); в production-кандидате он по умолчанию выключен (403). Данные только синтетические; не публиковать в интернет. Production-кандидат описан в [infra/README.md](infra/README.md).

### Первая playable-глава (specs/002-first-playable-chapter)
Миграция также сеет главу «Наш первый дом»: синтетический мир `first-home-alice-bob` в стадии `arrival` для пары alice/bob. Войти можно из React-клиента `http://localhost:8080/app/` (вход alice или bob, карточка главы на странице миров) либо напрямую: проекция `GET /api/chapters/first-home-alice-bob` (актор-приватная), приглашения пары `POST /api/invitations` (#50), командные эндпоинты главы описаны в утверждённом контракте [contracts/openapi.json](contracts/openapi.json). Поток: частные желания → атомарное раскрытие → общее предложение без списания → подтверждение партнёром (800 DV + 1 предмет) → взаимное завершение и уникальный keepsake. Публичный синтетический `admin` по умолчанию запрещён (403, #46), API ограничен фиксированным окном 429 + `Retry-After`. NOT VERIFIED: нативные Android/iOS сборки локально (выполняются в CI), живой двухбраузерный прогон на коммите; удержание данных (#52) вне области.
## Документы
- [Конституция](.specify/memory/constitution.md)
- [Архитектура](docs/architecture/overview.md)
- [Продукт](docs/product/vision.md)
- [Backlog](docs/product/backlog.md)
- [Подготовка платформы](specs/001-platform-foundation/spec.md)
- [Deployment](infra/README.md)
- [Агенты](docs/engineering/agents.md)

## Передача задач между ChatGPT/Codex и Copilot
[Регламент и однократная настройка GitHub Delivery](docs/engineering/delivery.md). GitHub CLI + MCP, Issues, Projects, Spec Kit, промпты `take-task`, `take-next-task`, `resume-task`, `fix-defects`, `prepare-release`, `product-acceptance`. После объединения PR настрой доску и метки скриптом `uv run --no-project --python 3.12 python scripts/delivery.py setup`. Запуск разработки остаётся ручным.
