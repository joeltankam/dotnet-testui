# Component

<!-- template:start -->

> [!NOTE]
> This is a template for .NET repositories. Create a repository from it with **Use this template** on GitHub, then rename it:
>
> ```sh
> dotnet run eng/init-template.cs -- Contoso.Billing --author "jane.doe" --company "Contoso"
> ```
>
> Add `--dry-run` to preview. The script renames projects, files and namespaces, removes this note and deletes itself. Then describe your project here and choose a license.

<!-- template:end -->

[![CI](../../actions/workflows/ci.yml/badge.svg)](../../actions/workflows/ci.yml)

A .NET 10 minimal API with its class library and tests.

## What is included

- **Build:** `.slnx` solution, central package management, one `artifacts/` output folder, warnings as errors, .NET analyzers and code style enforced at build time
- **API:** minimal API with OpenAPI, `ProblemDetails` and health checks, published as a container by the .NET SDK
- **Tests:** NUnit and Moq on Microsoft.Testing.Platform, with coverage and TRX reports
- **Automation:** GitHub Actions for CI and CodeQL, Dependabot, issue and pull request templates, dev container
- **AI assistants:** shared instructions, skills and MCP servers

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), or the included dev container
- Docker or Podman, only to run container images

## Getting started

```sh
dotnet build
dotnet test
dotnet run --project src/Component.Api
```

The API listens on `http://localhost:5080` and serves `/greetings/{name}`, `/healthz` and, in development, `/openapi/v1.json`. [Component.Api.http](src/Component.Api/Component.Api.http) has ready-made requests.

## Common tasks

| Task | Command |
| --- | --- |
| Format the code | `dotnet format` |
| Run unit tests only | `dotnet test --filter "TestCategory!=Integration" --ignore-exit-code 8` |
| Collect coverage | `dotnet test --coverage --coverage-output-format cobertura` |
| Build a container image | `dotnet publish src/Component.Api -t:PublishContainer` |
| Save the image without a container runtime | add `-p:ContainerArchiveOutputPath=artifacts/image.tar.gz` |
| Find outdated packages | `dotnet package list --outdated` |

## Repository layout

```text
src/       application and library projects
tests/     one test project per project in src
docs/      architecture and decision records
.github/   workflows, templates and Copilot instructions
.claude/   agent skills
```

## AI assistants

| Asset | Purpose |
| --- | --- |
| [AGENTS.md](AGENTS.md) | Layout, commands and working rules; the single source of truth |
| [CLAUDE.md](CLAUDE.md) | Imports `AGENTS.md` for Claude Code |
| [.github/copilot-instructions.md](.github/copilot-instructions.md) | Points GitHub Copilot to `AGENTS.md` |
| [.github/instructions/](.github/instructions/) | Conventions applied by file path |
| [.claude/skills/](.claude/skills/) | On-demand playbooks: add a project, manage packages, write tests, review a PR, write docs |
| `.mcp.json`, `.vscode/mcp.json` | Microsoft Learn and NuGet MCP servers |

The .NET team publishes deeper skills (MSBuild, diagnostics, upgrades, data access, testing) in [dotnet/skills](https://github.com/dotnet/skills). Install the ones you need instead of copying them here. In Claude Code or Copilot CLI:

```text
/plugin marketplace add dotnet/skills
/plugin install dotnet-msbuild@dotnet-agent-skills
```

In VS Code, add to your user settings:

```json
"chat.plugins.enabled": true,
"chat.plugins.marketplaces": ["dotnet/skills"]
```

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md), the [documentation](docs/README.md) and the [security policy](SECURITY.md).
