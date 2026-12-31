using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

using TestUI.Contracts;

namespace TestUI.Backends.Projects;

/// <summary>Finds where test methods are defined, from the debug symbols of their assembly.</summary>
internal sealed class SourceLocator
{
    private readonly Dictionary<string, SourceLocation> _locations = new(StringComparer.Ordinal);

    private SourceLocator()
    {
    }

    /// <summary>Reads the symbols of an assembly. Without symbols, no location is found.</summary>
    public static SourceLocator Load(string assembly)
    {
        var locator = new SourceLocator();

        try
        {
            using var stream = File.OpenRead(assembly);
            using var executable = new PEReader(stream);

            if (executable.TryOpenAssociatedPortablePdb(assembly, OpenIfExists, out var provider, out _) && provider is not null)
            {
                using (provider)
                {
                    locator.Read(executable.GetMetadataReader(), provider.GetMetadataReader());
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            // Locations are optional.
        }

        return locator;
    }

    /// <param name="typeName">Full name of the class, with <c>+</c> between nested classes.</param>
    /// <param name="methodName">Name of the method.</param>
    public SourceLocation? Find(string typeName, string methodName)
    {
        return _locations.GetValueOrDefault($"{typeName}.{methodName}");
    }

    private static FileStream? OpenIfExists(string path)
    {
        return File.Exists(path) ? File.OpenRead(path) : null;
    }

    private static string GetTypeName(MetadataReader metadata, TypeDefinitionHandle handle)
    {
        var type = metadata.GetTypeDefinition(handle);
        var name = metadata.GetString(type.Name);

        if (!type.GetDeclaringType().IsNil)
        {
            return $"{GetTypeName(metadata, type.GetDeclaringType())}+{name}";
        }

        return type.Namespace.IsNil ? name : $"{metadata.GetString(type.Namespace)}.{name}";
    }

    private void Read(MetadataReader metadata, MetadataReader symbols)
    {
        foreach (var handle in symbols.MethodDebugInformation)
        {
            var information = symbols.GetMethodDebugInformation(handle);
            var first = information.GetSequencePoints().FirstOrDefault(point => !point.IsHidden);

            if (first.Document.IsNil)
            {
                continue;
            }

            // The body of an async method is in a generated method that refers back to the original.
            var kickoff = information.GetStateMachineKickoffMethod();
            var definition = kickoff.IsNil ? MetadataTokens.MethodDefinitionHandle(MetadataTokens.GetRowNumber(handle)) : kickoff;
            var method = metadata.GetMethodDefinition(definition);
            var key = $"{GetTypeName(metadata, method.GetDeclaringType())}.{metadata.GetString(method.Name)}";
            var file = symbols.GetString(symbols.GetDocument(first.Document).Name);
            _locations.TryAdd(key, new SourceLocation(file, first.StartLine));
        }
    }
}
