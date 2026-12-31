namespace TestUI.Backends;

/// <summary>Normalizes the names that test frameworks report in different ways.</summary>
internal static class TestNames
{
    /// <summary>Splits <c>A.B.Outer+Inner</c> into <c>A.B</c> and <c>Outer+Inner</c>.</summary>
    public static (string Namespace, string ClassName) SplitType(string typeName)
    {
        // The arguments of a generic class or fixture can contain dots.
        var end = typeName.AsSpan().IndexOfAny('(', '<', '[');
        var separator = typeName.LastIndexOf('.', (end < 0 ? typeName.Length : end) - (typeName.Length == 0 ? 0 : 1));

        return separator < 0 ? (string.Empty, typeName) : (typeName[..separator], typeName[(separator + 1)..]);
    }

    /// <summary>Turns <c>Area(System.Int32)</c> into <c>Area</c>.</summary>
    public static string RemoveParameters(string method)
    {
        var parameters = method.IndexOf('(', StringComparison.Ordinal);

        return parameters < 0 ? method : method[..parameters];
    }

    /// <summary>Removes the class from a display name, which xUnit includes.</summary>
    public static string GetShortName(string displayName, string typeName)
    {
        return typeName.Length > 0 && displayName.Length > typeName.Length + 1 && displayName.StartsWith(typeName, StringComparison.Ordinal) && displayName[typeName.Length] == '.'
            ? displayName[(typeName.Length + 1)..]
            : displayName;
    }

    /// <summary>Gives <c>Fast</c> for both <c>Fast</c> and <c>Category=Fast</c>, and <c>Name=Value</c> for other traits.</summary>
    public static string GetCategory(string name, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return name;
        }

        return name is "Category" or "TestCategory" ? value : $"{name}={value}";
    }
}
