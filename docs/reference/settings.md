# Settings

Open them with **Ctrl+,** or the gear button at the right of the menu row.

![The settings page](../images/settings-dark.png)

| Setting | Values | Default |
| --- | --- | --- |
| App theme | System, light or dark | System |
| Code editor | The editors found on your computer, or the default app of the system | The editor whose terminal started TestUI, else the first one found |

TestUI finds Visual Studio, Visual Studio Code (also Insiders), Cursor and JetBrains Rider. The default app opens the file, but not at the line.

These choices are remembered too, without a place on the page:

- how the tree is grouped and sorted;
- the last ten files you opened;
- the size of the window.

## Where they are saved

| System | File |
| --- | --- |
| Windows | `%APPDATA%\TestUI\settings.json` |
| macOS | `~/Library/Application Support/TestUI/settings.json` |
| Linux | `~/.config/TestUI/settings.json` |

Delete the file to start with the defaults again. TestUI saves nothing of its own in your repositories and sends no data.
