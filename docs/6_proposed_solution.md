6. Предполагаемая структура решения

```
EventManagement/
 │
 ├── src/
 │   │
 │   ├── EventManagement.Api/
 │   ├── EventManagement.Events/
 │   ├── EventManagement.Registrations/
 │   ├── EventManagement.Users/
 │   ├── EventManagement.Tickets/
 │   └── EventManagement.Contracts/
 │
 ├── tests/
 │   │
 │   ├── EventManagement.UnitTests/
 │   └── EventManagement.IntegrationTests/
 │
 ├── docs/
 │   │
 │   ├── project-scope.md
 │   ├── modules.md
 │   ├── architecture.md
 │   ├── dependencies.md
 │   ├── contracts.md
 │   ├── testing.md
 │   ├── version-control.md
 │   │
 │   └── decisions/
 │       ├── ADR-001-modular-architecture.md
 │       └── ADR-002-module-contracts.md
 │
 ├── .gitignore
 ├── .editorconfig
 ├── README.md
 └── EventManagement.sln
```

---
**Фактическая структура репозитория:** `src/EventManagement.Core` (бизнес-логика, данные, миграции), `src/EventManagement.Desktop` (WPF), `src/EventManagement.Api` (учебный HTTP API), `tests/EventManagement.Tests` (xUnit на PostgreSQL), `db/` (инициализация и обновление БД), `scripts/`, `docs/`. Отдельные проекты `Events/Registrations/Users/Tickets/Contracts` объединены в `Core`.