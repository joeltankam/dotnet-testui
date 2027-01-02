# Run tests

| To run | Do this |
| --- | --- |
| Every test | **Run all**, or Ctrl+Shift+R |
| A test, class, namespace or project | Select it, then **Run selected**, or Ctrl+R |
| Several of them | Select them with Ctrl+click or Shift+click, then **Run selected** |
| The tests that failed | **Run failed**, or Ctrl+Shift+F |
| The last selection again | **Repeat last run**, or Ctrl+T |

The same commands are in the **Test** menu. The toolbar keeps the labels for the three actions you use most, **Run all**, **Run failed** and **Stop**, and shows the others as icons with a tooltip. The labels disappear when the window is narrow.

Results of tests that are not part of a run stay visible, so you can fix failures one by one and keep the whole picture.

## Tests that may hang

A test that runs for more than a minute gets the note **May be hanging**, in the tree and in its details. The note disappears when the test finishes. TestUI does not stop the test for you: use **Stop** when you are sure.

## After a code change

A run started from the window uses the last build. Build first with **Ctrl+B**. The tree is refreshed after the build, and keeps your selection and the known results. Build errors and warnings go to the log, with a link that opens the file at the line.

If you build somewhere else, for example in your editor, press **F5** to find the tests again.

## Find a test that sometimes fails

1. Select the test, or a group.
2. Choose **Run until failure**.

The tests run again and again until one fails. The status bar shows the repetition. Press **Stop** to give up.

Then look at the failure as usual: its details are those of the repetition that failed.

## Work in several sessions

A session keeps its own results. Use sessions to compare two runs, or to run a slow group while you work on another one. Sessions can run at the same time.

- The compact tabs above the toolbar show your sessions. Click a tab to show its results; the toolbar acts on that session. The selected tab is highlighted, and running sessions have a progress indicator.
- Click **+** to the right of the tabs, or press Ctrl+N, to add an empty session.
- Drag tabs to reorder them. Ctrl+Tab and Ctrl+Shift+Tab switch to the next or previous tab, wrapping at the ends. These two shortcuts use Ctrl on macOS too.
- **Run in new session**, in the **Test** menu or the tree's context menu, runs the selection in a new session.
- **Remove from session**, in the tree's context menu, forgets the results of the selected tests.
- Double-click a tab name, or right-click it and choose **Rename session**, to rename it inline. Enter or leaving the field keeps the name; Escape cancels.
- Click a tab's **×**, middle-click it, or press Ctrl+W for the selected tab, to close it. TestUI always keeps one session.

Right-click a tab for **Duplicate session**, **Save session…**, **Run all**, **Stop**, **Close session**, **Close other sessions** and **Close sessions to the right**. These actions target the clicked tab, even when another session is selected. **Run all** selects that tab and runs all tests, regardless of the search filter.

Duplicate an idle session to copy its retained results, output, run options and last run into a new tab. A duplicate of a read-only results session stays read-only. Attachment links still point to the original files.

Closing a running session asks for confirmation before stopping its run and discarding its unsaved results. Closing several tabs asks once if any of them are running.

**Stop** on the toolbar stops the shown session. **Build** and **Refresh** affect the shared workspace and wait until no session runs. Search, status filters, grouping and sorting are shared across tabs. Tabs and the toolbar are hidden on the start page and the settings page.

### Save and share a session

Sessions last as long as the window: TestUI does not save them by itself. Save the ones you want to keep.

**Save session…**, in the **Test** menu or a tab's context menu, writes that session to a `.testuisession` file: its name, its options, the opened sources and the results with their messages and output.

Open the file like a solution, with Ctrl+O, a drop or `dotnet testui saved.testuisession`. It adds the sources and restores the session, which can run again.

Keep the file in the repository to share it: paths under the folder of the file follow it, so a teammate who opens it from their clone gets their own paths.

### Session options

The **Test** menu sets how the shown session runs. Each session keeps its own choices, from its next run on.

| Menu | Choices |
| --- | --- |
| **Configuration** | *Of the sources*, the configuration of the command line or of the last build; **Debug**; **Release**. A configuration that was never built asks for a build: choose **Build first**, or build it from a terminal |
| **Framework** | *All frameworks*, or one target framework of the opened projects. Tests of the other frameworks do not run |
| **Before a run** | **Use the last build**, or **Build first** to build the projects of the tests before each run |

A failed build stops the run; its errors are in the log.

When TestUI uses the Microsoft.Testing.Platform relay through `dotnet test`, the configuration selected in the Test menu applies to the build but is not passed to the test run. To select the configuration for a relay run, pass `--configuration` when launching TestUI instead.

## Stop a run

Press **Stop**, or Ctrl+. (Ctrl and the period key).

- The test application is asked to stop. Tests in progress may still finish.
- The button becomes **Force stop**. Press it to end the processes at once.

Tests that did not finish are shown as *Aborted*. When the status bar says `dotnet test`, for example with VSTest, stopping always ends the processes at once.

## Show only some tests

Click the counters above the tree to show only passed, failed or skipped tests. Combine them, and add a [search](../reference/search.md).

When a filter is active, **Run all** becomes **Run matches**. **Run selected** and **Run until failure** also exclude tests hidden by the filter, even inside selected groups. Collapsing a group does not exclude its matching tests. Clear the filter to run everything.

**Group** changes the levels of the tree: namespace, class or category. **Sort** can put the slowest tests first.
