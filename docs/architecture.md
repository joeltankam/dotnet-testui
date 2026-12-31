# Architecture

## Projects

`<Name>` is the solution name.

| Project | Responsibility | References |
| --- | --- | --- |
| `src/<Name>.Core` | Domain and application logic, without web dependencies | none |
| `src/<Name>.Api` | HTTP endpoints and composition root | `<Name>.Core` |
| `tests/<Project>.Tests` | Tests of one project | the project under test |

Hosts depend on libraries, never the reverse. Add an abstraction when a second implementation or a test needs it, not in advance.

## Growing the solution

Keep projects directly under `src/` and `tests/`: explicit project names make subfolders unnecessary. When the list gets long (around 15 projects), group them by area and keep **every project at the same depth**:

```text
src/
├── Billing/
│   ├── <Name>.Billing.Api
│   └── <Name>.Billing.Core
└── Shipping/
    └── <Name>.Shipping.Core
```

Do not leave some projects directly under `src/` once groups exist, and mirror the groups under `tests/`.
