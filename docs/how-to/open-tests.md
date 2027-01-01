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
| Test results: `.trx` | The results of an earlier run, in a session of their own |
| Saved session: `.testuisession` | The session, with its sources, options and results. See [Save and share a session](run-tests.md#save-and-share-a-session) |

A file opened from the window shows the tests of its **last build**. If there is none, the project says *Not built*: press **Ctrl+B** to build it. When a source file of the project is newer than its assembly, the project says *Changed since the last build*.

## Results of an earlier run

A `.trx` file, written by `dotnet test --logger trx` or `--report-trx`, opens in a new session named after the file. It shows each test with its outcome, duration, message, stack trace and output, as they were when the file was written.

The session is read-only: its tests cannot run, because they only exist in the file. Open the project or the solution to run them again.

`dotnet testui results.trx` opens the file the same way.

## One window per repository

A second `dotnet testui` in the same repository uses the open window. Its run goes to a new session, so the results of the first one stay in theirs; an empty session is reused. In another repository, it opens another window.
