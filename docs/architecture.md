# Architecture

TestUI shows and runs .NET tests. Finding and running them is always done by the official platforms, Microsoft.Testing.Platform (MTP) and VSTest.

```text
UI views -> Presentation -> Contracts <- Engine <- Backends -> dotnet, test applications
```

## Projects

| Project | Responsibility | References |
| --- | --- | --- |
| `TestUI.Contracts` | Commands, events and the data they carry. All of it can be serialized | none |
| `TestUI.Engine` | Workspace, sessions, runs. Defines what a backend must do | Contracts |
| `TestUI.Backends` | Talks to `dotnet` and to test applications | Engine. Copies the three small programs below |
| `TestUI.Presentation` | View models and the test tree, without any UI framework | Contracts |
| `TestUI.Hosting` | Assembles the parts above for both apps, saves settings, finds and starts code editors | all of the above |
| `TestUI.Avalonia` | Views for macOS and Linux, and a fallback on Windows | Hosting |
| `TestUI.WinUI` | Views for Windows | Hosting |
| `TestUI.Tool` | The `dotnet testui` command | Hosting |
| `TestUI.Relay`, `TestUI.TestLogger`, `TestUI.Collector` | Small programs that `dotnet test` loads or starts to report live progress | none |

Architecture tests check these references.

## Rules

- **Presentation never references Engine.** They exchange messages through `IEngineConnection`. A test sends every message through JSON, so the engine can move to another process without redesign.
- **A backend declares what it can do.** Other code never checks which backend is used.
- **Protocol types stay in their backend.**
- **A test is identified by its module and the id given by its framework**, never by its display name.
- **State has one owner.** The workspace and each session process their messages one at a time, so they need no locks.
- **Views contain layout only.** Behavior goes to Presentation, where both apps share it and tests can reach it.

## How a run flows

1. A view model sends `StartRun`.
2. The session asks a backend to run each module, up to a limit at the same time.
3. The backend reports tests through a bounded channel. When the session is busy, the backend waits instead of filling memory.
4. The session merges changes and sends at most ten `TestsUpdated` batches per second.
5. The test tree updates the changed rows and their parents.

Output and stack traces stay in the engine. The details of a test are sent only when it is selected. The engine then adds what needs the disk: the files of the stack trace that exist, and the code around the failure.

## Views

Both apps have the same parts: a window with menus, session tabs and a toolbar for the selected session, a start page, the tests, the details and the settings. Commands are `UserAction` objects of the presentation layer. A menu item, a toolbar button and a shortcut for the same command share one object, so they always agree on its name, its icon and whether it is available. Tab context menus use shared parameterized commands to target a session without selecting it. All sessions share one tree and its view state.

On Windows the views use only the controls, brushes and icons of WinUI, so they follow the theme, the accent color and high contrast. The Avalonia views imitate them with their own styles in `Styles.axaml` and icons in `Assets/Icons.axaml`.

## Decision records

- [Record architecture decisions](adr/0001-record-architecture-decisions.md)
- [Use the official platforms through replaceable backends](adr/0002-test-backends.md)
- [Separate the UI and the engine with serializable messages](adr/0003-message-boundary.md)
- [WinUI 3 on Windows, Avalonia elsewhere](adr/0004-ui-frameworks.md)
- [One flat, shared test tree](adr/0005-test-tree.md)
- [One tool package per system, published without an API key](adr/0006-packaging-and-publishing.md)
