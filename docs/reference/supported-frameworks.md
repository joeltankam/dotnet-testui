# Supported frameworks

.NET has two test platforms: Microsoft.Testing.Platform (MTP), the newer one, and VSTest. TestUI recognizes which one a project uses.

| Framework | MTP | VSTest | A project uses MTP when |
| --- | --- | --- | --- |
| NUnit | Tested | Tested | `EnableNUnitRunner` is true |
| MSTest | Tested | Not tested | `EnableMSTestRunner` is true, or it uses `MSTest.Sdk` |
| xUnit v3 | Tested | Not tested | it references an MTP package such as `xunit.v3.mtp-v2` |
| TUnit | Tested | Not available | always |

*Tested* means that automated tests run a [sample](../../samples) with it. *Not tested* combinations use the same mechanism and are expected to work. Please [report](https://github.com/joeltankam/dotnet-testui/issues) what does not.

## Differences

| | MTP | VSTest |
| --- | --- | --- |
| Open a built assembly without its project | Yes | Yes |
| Stop | Tests in progress can finish. A second press ends the process | Ends the process at once |
| Output of a test | When the test ends | When the test ends |
| Many selected tests | No limit | Limited by the length of a command line |

With options that only the SDK understands, TestUI runs MTP projects through `dotnet test` too. Stop and the number of selected tests then work as for VSTest. The status bar shows which way is used, and [Command line](command-line.md#options-for-the-run) explains when.

## Versions

- TestUI needs the .NET 10 SDK to run.
- The samples target .NET 10. Other target frameworks, and .NET Framework, are not tested.
