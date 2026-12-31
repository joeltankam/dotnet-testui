# AGENTS.md

.NET 10 solution: a minimal API, a class library and their NUnit tests.

## Layout

- `src/`: application and library projects
- `tests/`: one `<Project>.Tests` per project in `src/`
- `docs/`: architecture and decision records
- `Directory.Build.props`, `Directory.Packages.props`: shared build settings and package versions
- `artifacts/`: all build output (ignored)

## Commands

Run from the repository root.

```sh
dotnet build                  # warnings are errors
dotnet test                   # all tests
dotnet test --filter "TestCategory!=Integration" --ignore-exit-code 8   # unit tests only
dotnet test --filter "FullyQualifiedName~GreetingServiceTests" --ignore-exit-code 8
dotnet format                 # CI runs it with --verify-no-changes
dotnet run --project src/Component.Api
```

`--ignore-exit-code 8` stops projects with no matching test from failing a filtered run.

## Working rules

- A change is done when build, tests and `dotnet format --verify-no-changes` pass. Add or update tests with behavior changes.
- Keep diffs focused; do not reformat or refactor unrelated code.
- Ask before adding a dependency, changing the target framework or SDK, or editing CI workflows.
- Never commit secrets; use user secrets or environment variables.

## Detailed guidance

Read the matching file before editing:

| Editing | Read |
| --- | --- |
| `*.cs` | `.github/instructions/csharp.instructions.md` |
| `tests/**` | also `.github/instructions/tests.instructions.md` |
| `*.csproj`, `*.props`, `*.slnx` | `.github/instructions/msbuild.instructions.md` |

Task playbooks are in `.claude/skills/<name>/SKILL.md`: `add-project`, `manage-packages`, `write-tests`, `review-pr`, `write-docs`.
