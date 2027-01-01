using System.Globalization;
using System.Xml;
using System.Xml.Linq;

using TestUI.Contracts;

namespace TestUI.Engine.Sessions;

/// <summary>Reads the results of a Visual Studio test results file (<c>.trx</c>).</summary>
internal static class TrxReader
{
    private static readonly XNamespace _namespace = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";

    /// <summary>Reads a file. Each test assembly becomes a module whose key is unique to the file.</summary>
    /// <exception cref="InvalidDataException">The file is not a test results file.</exception>
    public static async Task<IReadOnlyList<ImportedModule>> ReadAsync(string path, CancellationToken cancellationToken)
    {
        XDocument document;

        try
        {
            await using var stream = File.OpenRead(path);
            document = await XDocument.LoadAsync(stream, LoadOptions.None, cancellationToken).ConfigureAwait(false);
        }
        catch (XmlException exception)
        {
            throw new InvalidDataException(exception.Message, exception);
        }

        if (document.Root?.Name != _namespace + "TestRun")
        {
            throw new InvalidDataException("This file is not a test results file.");
        }

        var definitions = document.Root.Elements(_namespace + "TestDefinitions").Elements(_namespace + "UnitTest")
            .Where(test => test.Attribute("id") is not null)
            .GroupBy(test => (string)test.Attribute("id")!)
            .ToDictionary(group => group.Key, group => group.First());

        // A data-driven result holds one inner result per row, which are the tests to show.
        var results = document.Root.Elements(_namespace + "Results").Descendants(_namespace + "UnitTestResult")
            .Where(result => !result.Elements(_namespace + "InnerResults").Any());

        return
        [
            .. results
                .Select(result => (Result: result, Definition: definitions.GetValueOrDefault((string?)result.Attribute("testId") ?? string.Empty)))
                .GroupBy(pair => (string?)pair.Definition?.Attribute("storage") ?? string.Empty, OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase)
                .Select(group => CreateModule(path, group.Key, [.. group])),
        ];
    }

    private static ImportedModule CreateModule(string path, string storage, IReadOnlyList<(XElement Result, XElement? Definition)> results)
    {
        // The report may come from another OS, so its paths can use either separator.
        var name = storage.Length > 0 ? Path.GetFileNameWithoutExtension(storage[(storage.LastIndexOfAny(['\\', '/']) + 1)..]) : Path.GetFileNameWithoutExtension(path);
        var module = new TestModule(new ModuleKey($"{path}|{storage}"), name, TestPlatform.VSTest, storage, ProjectPath: null, TargetFramework: null);
        var details = new Dictionary<TestKey, TestDetails>();

        foreach (var (result, definition) in results)
        {
            var test = Read(module.Key, result, definition);
            details[test.Test.Key] = test;
        }

        return new ImportedModule(module, [.. details.Values]);
    }

    private static TestDetails Read(ModuleKey module, XElement result, XElement? definition)
    {
        var isInner = result.Parent?.Name == _namespace + "InnerResults";
        var uid = isInner ? (string?)result.Attribute("executionId") : (string?)result.Attribute("testId");
        var method = definition?.Element(_namespace + "TestMethod");
        var className = (string?)method?.Attribute("className") ?? string.Empty;

        // Some adapters add the assembly name after a comma.
        className = className.Split(',')[0].Trim();
        var separator = className.LastIndexOf('.');
        var output = result.Element(_namespace + "Output");
        var error = output?.Element(_namespace + "ErrorInfo");

        var descriptor = new TestDescriptor(new TestKey(module, uid ?? (string?)result.Attribute("testName") ?? string.Empty), (string?)result.Attribute("testName") ?? string.Empty)
        {
            Namespace = separator < 0 ? string.Empty : className[..separator],
            ClassName = className[(separator + 1)..],
            MethodName = (string?)method?.Attribute("name") ?? string.Empty,
            Categories =
            [
                .. definition?.Elements(_namespace + "TestCategory").Elements(_namespace + "TestCategoryItem")
                    .Select(item => (string?)item.Attribute("TestCategory"))
                    .OfType<string>() ?? [],
            ],
        };

        return new TestDetails(descriptor, ReadStatus((string?)result.Attribute("outcome")))
        {
            Duration = TimeSpan.TryParse((string?)result.Attribute("duration"), CultureInfo.InvariantCulture, out var duration) ? duration : null,
            Message = Text(error?.Element(_namespace + "Message")),
            StackTrace = Text(error?.Element(_namespace + "StackTrace")),
            StandardOutput = Text(output?.Element(_namespace + "StdOut")),
            StandardError = Text(output?.Element(_namespace + "StdErr")),
        };
    }

    private static TestStatus ReadStatus(string? outcome)
    {
        return outcome switch
        {
            "Passed" or "PassedButRunAborted" or "Completed" or "Warning" => TestStatus.Passed,
            "Failed" or "Error" or "Timeout" => TestStatus.Failed,
            "NotExecuted" or "NotRunnable" => TestStatus.Skipped,
            "Aborted" or "Disconnected" => TestStatus.Aborted,
            _ => TestStatus.Inconclusive,
        };
    }

    private static string? Text(XElement? element)
    {
        return string.IsNullOrEmpty(element?.Value) ? null : element.Value;
    }
}

/// <summary>Results of one test assembly read from a file.</summary>
/// <param name="Module">A module that only exists in the file.</param>
/// <param name="Results">The last result of each test.</param>
internal sealed record ImportedModule(TestModule Module, IReadOnlyList<TestDetails> Results);
