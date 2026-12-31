# AGENTS.md

TestUI: a .NET 10 desktop app to explore and run .NET tests. Read [docs/architecture.md](docs/architecture.md) before adding a project or a reference.

## Layout

- `src/`: application and library projects
- `tests/`: `<Project>.Tests` for the projects in `src/`, and architecture tests
- `samples/`: test projects that integration tests open. Some of their tests fail on purpose; they are not part of the solution
- `docs/`: user guides, reference, architecture and decision records
- `eng/`: packaging and its smoke test. `assets/`: the application icon
- `Directory.Build.props`, `Directory.Packages.props`: shared build settings and package versions
- `artifacts/`: all build output (ignored)

## Commands

Run from the repository root.

```sh
dotnet build                  # warnings are errors
dotnet test                   # all tests
dotnet test --filter "TestCategory!=Integration" --ignore-exit-code 8   # unit tests only
dotnet test --filter "FullyQualifiedName~TestTreeTests" --ignore-exit-code 8
dotnet format                 # CI runs it with --verify-no-changes
dotnet run --project src/TestUI.Avalonia -- samples/NUnitSample   # or src/TestUI.WinUI on Windows
dotnet run eng/smoke.cs       # pack, install and start the tool
```

`--ignore-exit-code 8` stops projects with no matching test from failing a filtered run.

## Working rules

- A change is done when build, tests and `dotnet format --verify-no-changes` pass. Add or update tests with behavior changes.
- Keep both apps alike: a change of a WinUI view usually needs the same change in Avalonia. New commands and texts go to `TestUI.Presentation`.
- Update the page in `docs/` and `CHANGELOG.md` when users will notice a change.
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
