namespace TestUI.Presentation.Tree;

/// <summary>Levels of the tree between a project and its tests.</summary>
public enum TestGrouping
{
    /// <summary>Namespace, then class.</summary>
    Namespace,

    /// <summary>Class only.</summary>
    Class,

    /// <summary>Categories, then class. A test with several categories is in one group named after all of them.</summary>
    Category,
}

/// <summary>Order of the rows below the same parent.</summary>
public enum TestSorting
{
    /// <summary>By name.</summary>
    Name,

    /// <summary>Slowest first.</summary>
    Duration,
}
