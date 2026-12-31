# Search

Press **Ctrl+F** and type. The tree shows the matching tests with their groups.

A term is a text, or a key with a value. **Every term must match.** Upper and lower case are the same.

| Term | Finds tests |
| --- | --- |
| `circle` | whose full name contains the text |
| `"Area (1, 2)"` | whose full name contains the text with its spaces |
| `is:failed` | with a status: `failed`, `passed`, `skipped`, `aborted`, `inconclusive`, `running`, `pending`, `notrun` |
| `cat:slow` | with a category. Also `category:` |
| `class:Cart` | in a class |
| `ns:Orders` | in a namespace. Also `namespace:` |
| `proj:Orders` | in a project. Also `project:` |

The full name consists of the namespace, class and name of the test. A value can be a part of the name: `cat:slow` also finds the category *VerySlow*. Only `is:` needs the whole word.

## Combine terms

| Example | Meaning |
| --- | --- |
| `cart total` | *cart* and *total* |
| `is:failed\|aborted` | failed or aborted |
| `-cat:slow` | not in the category |
| `is:passed proj:Orders -class:Receipt` | all of it together |

A search with `is:` follows the results during a run: tests appear and disappear as their status changes.

The counters below the search box filter by status too. A test must pass both.

A word with another key, such as `a:b`, is a normal text, because data rows can contain colons.
