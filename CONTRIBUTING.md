# Contributing

Thank you for helping. Small fixes can go straight to a pull request. For anything larger, please open an issue first, so that nobody works in vain.

## Prepare

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). The Windows app only builds on Windows; everything else builds on every system.

```sh
git clone https://github.com/joeltankam/dotnet-testui
cd dotnet-testui
dotnet build
dotnet test
```

## Try your change

Start the app with any arguments of `dotnet test`:

```sh
dotnet run --project src/TestUI.WinUI -- samples/Samples.slnx      # Windows
dotnet run --project src/TestUI.Avalonia -- samples/Samples.slnx   # macOS, Linux, and Windows
```

The [samples](samples) contain one small project per framework, each with passed, failed, skipped and slow tests.

To check the packaged tool, as CI does:

```sh
dotnet run eng/smoke.cs
```

It opens a window on your screen for about a minute.

## Find your way

[Architecture](docs/architecture.md) explains the projects and their rules. The most important ones:

- Behavior belongs to `TestUI.Presentation`, not to a view. Both apps then have it, and tests can reach it.
- A change of a view usually concerns both apps.
- Texts are in `src/TestUI.Presentation/Strings.resx`.

The Avalonia tests save pictures of the window to `artifacts/screenshots`. Add before and after pictures to a pull request that changes how the app looks.

## Before you open a pull request

```sh
dotnet format
dotnet build
dotnet test
```

1. Keep the change focused, and add tests for changed behavior.
2. Add a line to **Unreleased** in [CHANGELOG.md](CHANGELOG.md) when users will notice the change.
3. Describe what changed, why, and how you verified it.

Layout, commands and working rules are in [AGENTS.md](AGENTS.md). They apply to people and AI assistants alike. Review AI-generated changes as carefully as your own before submitting them.
