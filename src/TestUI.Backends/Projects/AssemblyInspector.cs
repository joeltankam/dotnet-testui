using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

using TestUI.Contracts;
using TestUI.Engine;

namespace TestUI.Backends.Projects;

/// <summary>Recognizes a test assembly without its project.</summary>
internal static class AssemblyInspector
{
    /// <exception cref="ProjectToolsException">The file is not a test assembly.</exception>
    public static TestModule Read(string path)
    {
        // On Windows and in published apps, the .exe only starts the .dll of the same name.
        var library = Path.ChangeExtension(path, ".dll");
        var assembly = File.Exists(library) ? library : path;

        return new TestModule(
            new ModuleKey(assembly),
            Path.GetFileNameWithoutExtension(assembly),
            GetPlatform(assembly),
            assembly,
            ProjectPath: null,
            TargetFramework: null);
    }

    private static TestPlatform GetPlatform(string assembly)
    {
        try
        {
            using var stream = File.OpenRead(assembly);
            using var executable = new PEReader(stream);

            if (executable.HasMetadata)
            {
                var metadata = executable.GetMetadataReader();

                // Looking for the file is not enough: NUnit's adapter also brings it to VSTest projects.
                if (metadata.AssemblyReferences.Any(handle => metadata.StringComparer.Equals(metadata.GetAssemblyReference(handle).Name, "Microsoft.Testing.Platform")))
                {
                    return TestPlatform.TestingPlatform;
                }

                if (File.Exists(Path.Combine(Path.GetDirectoryName(assembly)!, "testhost.dll")))
                {
                    return TestPlatform.VSTest;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            throw new ProjectToolsException($"{assembly} could not be read: {exception.Message}", exception);
        }

        throw new ProjectToolsException($"{assembly} is not a test assembly.");
    }
}
