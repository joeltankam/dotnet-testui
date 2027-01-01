using TestUI.Presentation.Tree;

namespace TestUI.Presentation;

/// <summary>Names of the levels of the test tree.</summary>
internal static class KindText
{
    public static string Get(TestNodeKind kind)
    {
        return kind switch
        {
            TestNodeKind.Module => Strings.KindModule,
            TestNodeKind.Namespace => Strings.KindNamespace,
            TestNodeKind.Category => Strings.KindCategory,
            TestNodeKind.Class => Strings.KindClass,
            TestNodeKind.Method => Strings.KindMethod,
            _ => Strings.KindTest,
        };
    }
}
