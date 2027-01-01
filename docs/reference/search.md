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

### CamelHumps

A text with capitals also matches the beginnings of the words of a name, like the search of ReSharper. `CTI` finds `Cart.Total_ShouldIncludeTaxes`, and `ShIT` finds `ShouldIncludeTaxes`. The capitals must come in the order of the words. A text in lowercase only looks for itself.

## Combine terms

| Example | Meaning |
| --- | --- |
| `cart total` | *cart* and *total* |
| `is:failed\|aborted` | failed or aborted |
| `-cat:slow` | not in the category |
| `is:passed proj:Orders -class:Receipt` | all of it together |

A search with `is:` follows the results during a run: tests appear and disappear as their status changes.

The counters below the search box filter by status too. A test must pass both.

## Suggestions

The search box completes the last word while you type, so you don't have to remember the keys.

| You type | The list shows |
| --- | --- |
| nothing, or the start of a word | the keys, such as `is:` and `cat:`. A partial key narrows them: `ca` lists `cat:` |
| a key and a colon, such as `is:` | the values of the tests, such as the statuses, or the categories and classes that exist |
| a part of a value | the values that start with it, then those that contain it |

Press **↓** and **↑** to move in the list, then **Enter** to take the highlighted one, or **Tab** to take the highlighted one, or the first. **Esc** closes the list, and a click chooses too. A key is followed by its values, and a value that has spaces is quoted. `-` in front of a word stays, and with `|`, the values already used are not offered again.

A word with another key, such as `a:b`, is a normal text, because data rows can contain colons.
