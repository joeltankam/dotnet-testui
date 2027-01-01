# Investigate failures

![Details of a failed test](../images/window-dark.png)

## Go from failure to failure

Press **F8** for the next failed test and **Shift+F8** for the previous one. Their groups expand by themselves.

Select a project, namespace or class to see its first failures and its slowest tests. The path above the title of a test is clickable: choose a class or a project to jump to it.

## Read the details

| Section | Content |
| --- | --- |
| Message | What the framework reported |
| Difference | Expected and actual values, line by line. The part that differs is bold. JSON values are written on several lines first |
| Source | The code around the failing line or, when there is no stack trace, the test declaration. If a helper failed, you see where the test called it |
| Stack trace | Frames whose file exists on your computer have a link. The frames without a file, such as those of the test framework, are hidden: **Show … hidden frames** brings them back |
| Output | What the test wrote to the standard and error outputs |
| Attachments | Files that the last run of the test attached, such as screenshots or logs. Click one to open it with its default application. On a project row, the files of the run that belong to no test, such as a TRX report |

The difference shows the values that the framework reports. Some frameworks shorten long texts with `...`.

## Open the code

- **F12**, or a double click on a test, opens the line that failed, or the test when it did not fail.
- A link in the stack trace opens that frame.

TestUI uses the editor whose terminal started it, or the first one it finds. Choose another one in the [settings](../reference/settings.md).

## Share a failure

**Copy details** (Ctrl+Shift+C) copies the name, result, message, stack trace and output as text. **Copy name** copies the full name of the test, for example for a filter. When several rows are selected, it copies one name per line.
