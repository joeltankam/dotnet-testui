using Microsoft.Testing.Platform.ServerMode.Client;

using TestUI.Backends.Projects;
using TestUI.Contracts;

namespace TestUI.Backends.JsonRpc;

/// <summary>Turns the test nodes of the protocol into the common model.</summary>
internal sealed class TestNodeMapper(TestModule testModule)
{
    private readonly Lazy<SourceLocator> _locator = new(() => SourceLocator.Load(testModule.AssemblyPath));

    /// <returns>Null when the update is not about a test, or is replaced by a later attempt.</returns>
    public TestDetails? Map(MtpTestNodeUpdate update)
    {
        if (update.Uid is not { } uid || update.NodeType == "group" || update.Node.GetValueOrDefault("retry.is-superseded") is true)
        {
            return null;
        }

        if (GetStatus(update.ExecutionState) is not { } status)
        {
            return null;
        }

        return new TestDetails(Describe(update, uid), status)
        {
            Duration = update.DurationInMilliseconds is { } milliseconds ? TimeSpan.FromMilliseconds(milliseconds) : null,
            Message = update.ErrorMessage,
            StackTrace = update.ErrorStackTrace,
            Expected = NullIfEmpty(update.Node.GetValueOrDefault("assert.expected") as string),
            Actual = NullIfEmpty(update.Node.GetValueOrDefault("assert.actual") as string),
            StandardOutput = update.StandardOutput,
            StandardError = update.StandardError,
        };
    }

    private static TestStatus? GetStatus(string? state)
    {
        return state switch
        {
            "discovered" => TestStatus.NotRun,
            "in-progress" => TestStatus.Running,
            "passed" => TestStatus.Passed,
            "skipped" => TestStatus.Skipped,
            "failed" or "error" or "timed-out" => TestStatus.Failed,
            "canceled" => TestStatus.Aborted,
            _ => null,
        };
    }

    private static string? NullIfEmpty(string? value)
    {
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static List<string> GetCategories(object? traits)
    {
        var categories = new List<string>();

        foreach (var trait in (traits as IEnumerable<object?>) ?? [])
        {
            if (trait is not IDictionary<string, object?> pairs)
            {
                continue;
            }

            foreach (var (name, value) in pairs)
            {
                categories.Add(TestNames.GetCategory(name, value as string));
            }
        }

        return categories;
    }

    private TestDescriptor Describe(MtpTestNodeUpdate update, string uid)
    {
        var typeName = update.Node.GetValueOrDefault("location.type") as string ?? string.Empty;
        var method = TestNames.RemoveParameters(update.Node.GetValueOrDefault("location.method") as string ?? string.Empty);
        var (typeNamespace, className) = TestNames.SplitType(typeName);

        return new TestDescriptor(new TestKey(testModule.Key, uid), TestNames.GetShortName(update.DisplayName ?? uid, typeName))
        {
            Namespace = typeNamespace,
            ClassName = className,
            MethodName = method,
            Categories = GetCategories(update.Node.GetValueOrDefault("traits")),
            Location = update is { FilePath: { } file, LineStart: { } line }
                ? new SourceLocation(file, line)
                : _locator.Value.Find(typeName, method),
        };
    }
}
