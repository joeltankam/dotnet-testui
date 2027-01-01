# Open tests

## From the command line

Give the arguments you would give to `dotnet test`. The tests are built and run at once:

```sh
dotnet testui .
dotnet testui MyApp.slnx
dotnet testui --project tests/MyApp.Tests -c Release
```

To see the tests without running them, add `--list-tests`:

```sh
dotnet testui MyApp.slnx --list-tests
```

[Command line](../reference/command-line.md) lists what each argument does.

## From the window

Start `dotnet testui` without arguments, then do one of these:

- press **Ctrl+O** and choose files;
- drop files anywhere on the window;
- choose a file under **Recent**, or in **File > Open recent**.

You can open several files. Their tests share one tree. **File > Close all** starts over.

![The window before anything is open](../images/start-light.png)

## What can be opened

| File | What you see |
| --- | --- |
| Solution: `.slnx`, `.sln` | Its test projects. Other projects are ignored |
| Solution filter: `.slnf` | Only the test projects included in the filter |
| Project: `.csproj`, `.fsproj`, `.vbproj` | Its tests, once per target framework |
| Built test assembly: `.dll`, `.exe` | Its tests. The project is not needed |

A file opened from the window shows the tests of its **last build**. If there is none, the project says *Not built*: press **Ctrl+B** to build it. When a source file of the project is newer than its assembly, the project says *Changed since the last build*.

## One window per repository

A second `dotnet testui` in the same repository uses the open window. In another repository, it opens another one.
