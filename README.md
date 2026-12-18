# DuoVita
Социальная кооперативная игра для знакомств: попробуйте совместную жизнь до решения о реальных отношениях.

**Статус:** инженерный bootstrap, не готовый MVP. Первый вертикальный срез и полный build/deploy — задачи спецификации 001. Демонстрация не предназначена для реальных пользовательских данных.

## Начало работы
1. Windows: Visual Studio 2026 с ASP.NET/web, .NET 10 SDK, GitHub Copilot; PowerShell 7, uv, Node LTS, pnpm, Docker с Linux containers. Android Studio для Android, macOS/Xcode для iOS.
2. Клонировать репозиторий; выполнить `pwsh -File scripts/bootstrap.ps1`. Скрипт ставит закреплённый Spec Kit и обе интеграции, сохраняя конституцию. Проверить diff.
3. Открыть DuoVita.slnx в Visual Studio после реализации T001–T005. До этого доступен минимальный API и статическая демонстрация через Compose.
4. Открыть Copilot Agent Mode, выбрать DuoVita Architect и передать: «Прочитай AGENTS.md, specs/001-platform-foundation/{spec,plan,tasks}.md и выполни первую незавершённую задачу по SDD. Не меняй утверждённые требования».
5. PM работает через ChatGPT → Codex → Spec Kit → PR требований; разработка Copilot; независимая приёмка Codex на staging.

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
