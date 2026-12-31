# Run tests

| To run | Do this |
| --- | --- |
| Every test | **Run all**, or Ctrl+Shift+R |
| A test, class, namespace or project | Select it, then **Run selected**, or Ctrl+R |
| The tests that failed | **Run failed**, or Ctrl+Shift+F |
| The last selection again | **Repeat last run**, or Ctrl+T |

The same commands are in the **Test** menu.

Results of tests that are not part of a run stay visible, so you can fix failures one by one and keep the whole picture.

## After a code change

A run started from the window uses the last build. Build first with **Ctrl+B**. The tree is refreshed after the build, and keeps your selection and the known results.

If you build somewhere else, for example in your editor, press **F5** to find the tests again.

## Find a test that sometimes fails

1. Select the test, or a group.
2. Choose **Run until failure**.

The tests run again and again until one fails. The status bar shows the repetition. Press **Stop** to give up.

Then look at the failure as usual: its details are those of the repetition that failed.

## Stop a run

Press **Stop**, or Ctrl+. (Ctrl and the period key).

- The test application is asked to stop. Tests in progress may still finish.
- The button becomes **Force stop**. Press it to end the processes at once.

Tests that did not finish are shown as *Aborted*. When the status bar says `dotnet test`, for example with VSTest, stopping always ends the processes at once.

## Show only some tests

Click the counters above the tree to show only passed, failed or skipped tests. Combine them, and add a [search](../reference/search.md).

**Group** changes the levels of the tree: namespace, class or category. **Sort** can put the slowest tests first.
