# Command line

```text
dotnet testui                             Open an empty window
dotnet testui <arguments of dotnet test>  Open a window and run the tests
dotnet testui --help                      Show the help
dotnet testui --version                   Show the version
```

The command returns as soon as the window is started. Its exit code is 0 unless the window could not start. It does not report failed tests: use `dotnet test` in scripts and CI.

## Tests to open

| Argument | Meaning |
| --- | --- |
| A folder, such as `.` | The solution or project in it. There must be only one |
| A solution, project or assembly | That file. Several are allowed |
| `--project`, `--solution`, `--test-modules` | The same, as an option. `--test-modules` takes paths, not patterns |
| None, but other arguments are given | The current folder |

## Options for the build

| Option | |
| --- | --- |
| `-c`, `--configuration` | Configuration, such as `Release` |
| `-f`, `--framework` | Runs only this target framework |
| `-r`, `--runtime`, `-a`, `--arch`, `--os` | Target system |
| `-p`, `--property` | MSBuild property |
| `--artifacts-path` | Folder of the build output |
| `--no-build`, `--no-restore`, `--no-dependencies` | Skips a part of the build |
| `-v`, `--verbosity` | Detail of the build messages |

They apply to the opened files until you open them again with other options.

## Options for the run

| Option | |
| --- | --- |
| `--filter`, `--filter-*`, `--treenode-filter` | Runs only some tests. Applies to the run started by the command line, and to its repetition |
| `-t`, `--list-tests` | Shows the tests without running them |
| `-e`, `--environment` | Environment variable `NAME=VALUE` |
| `--max-parallel-test-modules` | Number of test applications that run at the same time |
| Everything else, and everything after `--` | Given to the test application |

Options that only change the text in the terminal, such as `--output` and `--no-progress`, are accepted and ignored.

Some options belong to the SDK and mean nothing to a test application, for example `--root-directory` and `--device`. With them, TestUI runs the real `dotnet test` and listens to it. [ADR 2](../adr/0002-test-backends.md) explains how. The status bar shows which way is used.

## Examples

```sh
dotnet testui .
dotnet testui MyApp.slnx -c Release --no-build
dotnet testui --project tests/MyApp.Tests --filter "Name~Order"
dotnet testui tests/MyApp.Tests -f net10.0 -e ASPNETCORE_ENVIRONMENT=Test
dotnet testui artifacts/bin/MyApp.Tests/debug/MyApp.Tests.dll
```

When every argument is a test results file (`.trx`) or a saved session (`.testuisession`), TestUI opens the files instead of running `dotnet test`: `dotnet testui TestResults/run.trx`.
