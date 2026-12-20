# DuoVita
Социальная кооперативная игра для знакомств: попробуйте совместную жизнь до решения о реальных отношениях.

**Статус:** инженерный bootstrap, не готовый MVP. Первый вертикальный срез и полный build/deploy — задачи спецификации 001. Демонстрация не предназначена для реальных пользовательских данных.

## Начало работы
1. Windows: Visual Studio 2026 с ASP.NET/web, .NET 10 SDK, GitHub Copilot; PowerShell 7, uv, Node LTS, pnpm, Docker с Linux containers. Android Studio для Android, macOS/Xcode для iOS.
2. Клонировать репозиторий; выполнить `pwsh -File scripts/bootstrap.ps1`. Скрипт ставит закреплённый Spec Kit и обе интеграции, сохраняя конституцию. Проверить diff.
3. Открыть репозиторий и DuoVita.slnx в Visual Studio 2026 с актуальной средой Copilot Chat; первоначально доступен минимальный API и статическая демонстрация через Compose.
4. Открыть Copilot Agent Mode, выбрать **Autonomous Delivery** и передать: «Возьми Issue #1 и specs/001-platform-foundation. Проверь текущее состояние, исполни утверждённые задачи SDD; делегируй независимые задачи профильным агентам параллельно, интегрируй результаты, пройди независимую инженерную приёмку и подготовь PR. Не меняй утверждённые требования». Если IDE не поддерживает делегирование, используй Copilot CLI в режиме `/fleet` с тем же агентом. См. [порядок работы](docs/engineering/agents.md).
5. PM работает через ChatGPT → Codex → Spec Kit → PR требований; разработка Copilot с параллельным делегированием; обязательная независимая инженерная приёмка Copilot Acceptance Engineer внутри In Development до коммита (локальный Git hook); после коммита и успешного CI — прямой переход на независимую продуктовую приёмку PM/Codex на staging. Слияние и релиз утверждает человек.

## Демонстрация
Скопировать .env.example в .env, установить локальный пароль БД, выполнить `docker compose up --build -d`; открыть http://localhost:8080 и /api/health. Это только smoke scaffold, не готовые Orleans/EF/Aspire/React приложения. Не публиковать в интернет.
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
