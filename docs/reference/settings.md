# Settings

Open them with **Ctrl+,** or **File > Settings**. Application-wide settings are not part of the session toolbar.

![The settings page](../images/settings-light.png)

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
