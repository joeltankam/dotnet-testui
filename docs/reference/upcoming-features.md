# Upcoming features

These are features we would like to add. The list is not a commitment or a release schedule.

| Area | What you can do now | What we would like to add |
| --- | --- | --- |
| [Session controls](../how-to/run-tests.md#session-options) | Use independent tabs and choose the active session's configuration, target framework and build policy from the Test menu | Open settings directly from the session toolbar, and pin or lock sessions |
| [Running and debugging](../how-to/run-tests.md) | Run selected, failed or filtered tests; repeat a run or run until a failure | Run tests under a debugger, rerun automatically on a build or save, and remember which categories to exclude |
| [Finding tests](../how-to/open-tests.md) | Open a solution, project or built test assembly and use the built-in grouping options | Open a folder in the app and discover test projects; choose your own grouping levels |
| [Live runs](../how-to/run-tests.md) | See running tests and get an indicator when a test may be hanging | Follow the running test in the tree and inspect individual retry attempts |
| [Run history](../how-to/open-tests.md) | Compare runs manually by switching tabs, save sessions to reopen later, or open a TRX file as read-only results | Show what changed between runs, keep a run history, and spot tests that pass and fail inconsistently |
| [Coverage](../how-to/investigate-failures.md) | Open source from test failures and inspect test attachments | View coverage by project and source file in TestUI |
| Interface language | Use TestUI in English | Use the interface in other languages |

## Under investigation

- **Faster reruns:** Can reusing test processes save time without leaving stale code loaded?
- **Live test output:** Can the test platforms stream output reliably for each test, even when several tests run in parallel?

If one of these would help you, [open an issue](https://github.com/joeltankam/dotnet-testui/issues) and describe the workflow you want to improve.
