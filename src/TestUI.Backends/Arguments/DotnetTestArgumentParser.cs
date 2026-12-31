using System.Runtime.InteropServices;

using TestUI.Engine;

namespace TestUI.Backends.Arguments;

/// <summary>Sorts the arguments of <c>dotnet test</c> by who understands them.</summary>
public sealed class DotnetTestArgumentParser : IArgumentParser
{
    private static readonly string[] _sourceExtensions = [".sln", ".slnx", ".slnf", ".csproj", ".fsproj", ".vbproj", ".proj", ".dll", ".exe"];

    private static readonly Dictionary<string, Option> _knownOptions = new(StringComparer.Ordinal)
    {
        ["--project"] = Option.Source,
        ["--solution"] = Option.Source,
        ["--test-modules"] = Option.Source,
        ["-c"] = Option.Configuration,
        ["--configuration"] = Option.Configuration,
        ["-f"] = Option.Framework,
        ["--framework"] = Option.Framework,
        ["-r"] = Option.Runtime,
        ["--runtime"] = Option.Runtime,
        ["-a"] = Option.Architecture,
        ["--arch"] = Option.Architecture,
        ["--os"] = Option.OperatingSystem,
        ["--artifacts-path"] = Option.ArtifactsPath,
        ["-v"] = Option.BuildValue,
        ["--verbosity"] = Option.BuildValue,
        ["-p"] = Option.Property,
        ["--property"] = Option.Property,
        ["/p"] = Option.Property,
        ["/property"] = Option.Property,
        ["--no-build"] = Option.NoBuild,
        ["--no-restore"] = Option.BuildFlag,
        ["--no-dependencies"] = Option.BuildFlag,
        ["-t"] = Option.ListTests,
        ["--list-tests"] = Option.ListTests,
        ["-e"] = Option.Environment,
        ["--environment"] = Option.Environment,
        ["--max-parallel-test-modules"] = Option.MaxParallelModules,
        ["--treenode-filter"] = Option.TreeFilter,
        ["--output"] = Option.TerminalValue,
        ["--show-test-results"] = Option.TerminalValue,
        ["--no-ansi"] = Option.TerminalFlag,
        ["--no-progress"] = Option.TerminalFlag,
        ["--nologo"] = Option.TerminalFlag,
        ["-nologo"] = Option.TerminalFlag,
        ["/nologo"] = Option.TerminalFlag,
        ["--no-logo"] = Option.TerminalFlag,
        ["--no-banner"] = Option.TerminalFlag,
        ["--no-launch-profile"] = Option.TerminalFlag,
        ["--no-launch-profile-arguments"] = Option.TerminalFlag,
        ["--root-directory"] = Option.Sdk,
        ["--device"] = Option.Sdk,
        ["--results-directory-layout"] = Option.Sdk,
        ["--no-artifact-post-processing"] = Option.Sdk,
        ["--collect-test-map"] = Option.Sdk,
        ["--affected-tests"] = Option.Sdk,
    };

    private enum Option
    {
        Application,
        Filter,
        Source,
        Configuration,
        Framework,
        Runtime,
        Architecture,
        OperatingSystem,
        ArtifactsPath,
        Property,
        BuildValue,
        BuildFlag,
        NoBuild,
        ListTests,
        Environment,
        MaxParallelModules,
        TreeFilter,
        TerminalValue,
        TerminalFlag,
        Sdk,
    }

    /// <inheritdoc />
    public LaunchPlan Parse(string workingDirectory, IReadOnlyList<string> arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workingDirectory);
        ArgumentNullException.ThrowIfNull(arguments);

        return new Parsing(workingDirectory, arguments).Run();
    }

    private sealed class Parsing(string workingDirectory, IReadOnlyList<string> arguments)
    {
        private readonly List<string> _sources = [];
        private readonly List<string> _build = [];
        private readonly Dictionary<string, string> _properties = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _application = [];
        private readonly List<string> _filters = [];
        private readonly List<string> _sdk = [];
        private readonly List<string> _original = [];
        private readonly Dictionary<string, string> _environment = [];
        private string? _architecture;
        private string? _operatingSystem;
        private TestOptions _options = new();
        private int _index;

        public LaunchPlan Run()
        {
            while (_index < arguments.Count)
            {
                var start = _index;
                var sourceCount = _sources.Count;
                var argument = arguments[_index++];

                if (argument == "--")
                {
                    ReadApplicationArguments();
                }
                else if (argument.StartsWith('-') || IsSlashOption(argument))
                {
                    ReadOption(argument);
                }
                else
                {
                    AddSource(argument);
                }

                if (_sources.Count == sourceCount)
                {
                    _original.AddRange(arguments.Skip(start).Take(_index - start));
                }
            }

            if (_sources.Count == 0)
            {
                AddSource(".");
            }

            AddRuntimeIdentifier();

            var options = _options with
            {
                WorkingDirectory = workingDirectory,
                BuildArguments = _build,
                ProjectProperties = _properties,
                ApplicationArguments = _application,
                FilterArguments = _filters,
                SdkArguments = _sdk,
                OriginalArguments = _original,
                Environment = _environment,
            };

            return new LaunchPlan(_sources, options);
        }

        private static bool IsSlashOption(string argument)
        {
            return argument is "/nologo" || argument.StartsWith("/p:", StringComparison.Ordinal) || argument.StartsWith("/property:", StringComparison.Ordinal);
        }

        private static (string Name, string? Value) Split(string argument)
        {
            var separator = argument.AsSpan(1).IndexOfAny('=', ':') + 1;

            return separator > 0 ? (argument[..separator], argument[(separator + 1)..]) : (argument, null);
        }

        private static Option Find(string name)
        {
            if (_knownOptions.TryGetValue(name, out var option))
            {
                return option;
            }

            return name == "--filter" || name.StartsWith("--filter-", StringComparison.Ordinal) ? Option.Filter : Option.Application;
        }

        private void ReadOption(string argument)
        {
            var (name, value) = Split(argument);

            switch (Find(name))
            {
                case Option.Source:
                    AddSource(value ?? ReadValue(name));
                    break;
                case Option.Configuration:
                    AddBuildValue(name, value ?? ReadValue(name), "Configuration");
                    break;
                case Option.Runtime:
                    AddBuildValue(name, value ?? ReadValue(name), "RuntimeIdentifier");
                    break;
                case Option.ArtifactsPath:
                    AddBuildValue(name, Path.GetFullPath(value ?? ReadValue(name), workingDirectory), "ArtifactsPath");
                    break;
                case Option.Architecture:
                    _architecture = value ?? ReadValue(name);
                    _build.AddRange([name, _architecture]);
                    break;
                case Option.OperatingSystem:
                    _operatingSystem = value ?? ReadValue(name);
                    _build.AddRange([name, _operatingSystem]);
                    break;
                case Option.BuildValue:
                    _build.AddRange([name, value ?? ReadValue(name)]);
                    break;
                case Option.BuildFlag:
                    _build.Add(argument);
                    break;
                case Option.Property:
                    AddProperty(value ?? ReadValue(name));
                    break;
                case Option.Framework:
                    _options = _options with { TargetFramework = value ?? ReadValue(name) };
                    break;
                case Option.NoBuild:
                    _options = _options with { Build = false };
                    break;
                case Option.ListTests:
                    _options = _options with { DiscoverOnly = true };

                    if (_index < arguments.Count && arguments[_index] is "text" or "json")
                    {
                        _index++;
                    }

                    break;
                case Option.Environment:
                    var (variable, content) = SplitPair(argument.Contains('=', StringComparison.Ordinal) && value is not null ? value : ReadValue(name), name);
                    _environment[variable] = content;
                    break;
                case Option.MaxParallelModules:
                    _options = _options with { MaxParallelModules = ReadPositiveNumber(name, value ?? ReadValue(name)) };
                    break;
                case Option.TreeFilter:
                    _options = _options with { TreeFilter = value ?? ReadValue(name) };
                    break;
                case Option.TerminalValue:
                    _ = value ?? ReadValue(name);
                    break;
                case Option.TerminalFlag:
                    break;
                case Option.Sdk:
                    _sdk.Add(argument);
                    _sdk.AddRange(ReadOperands());
                    break;
                case Option.Filter when name == "--filter":
                    // It has exactly one value. What follows can be a directory to open.
                    _filters.AddRange([name, value ?? ReadValue(name)]);
                    break;
                case Option.Filter:
                    _filters.Add(argument);
                    _filters.AddRange(ReadOperands());
                    break;
                default:
                    _application.Add(argument);
                    _application.AddRange(ReadOperands());
                    break;
            }
        }

        private void ReadApplicationArguments()
        {
            while (_index < arguments.Count)
            {
                var argument = arguments[_index++];
                var (name, value) = Split(argument);

                if (Find(name) is Option.TreeFilter)
                {
                    _options = _options with { TreeFilter = value ?? ReadValue(name) };
                    continue;
                }

                var target = Find(name) is Option.Filter ? _filters : _application;
                target.Add(argument);

                while (_index < arguments.Count && !arguments[_index].StartsWith('-'))
                {
                    target.Add(arguments[_index++]);
                }
            }
        }

        /// <summary>Reads the values of an option whose number of values is unknown, up to the next option or source.</summary>
        private List<string> ReadOperands()
        {
            var operands = new List<string>();

            while (_index < arguments.Count && !arguments[_index].StartsWith('-') && !IsSourceFile(arguments[_index]))
            {
                operands.Add(arguments[_index++]);
            }

            return operands;
        }

        private string ReadValue(string name)
        {
            return _index < arguments.Count ? arguments[_index++] : throw new ArgumentException($"The option {name} needs a value.");
        }

        private static int ReadPositiveNumber(string name, string value)
        {
            return int.TryParse(value, out var number) && number > 0 ? number : throw new ArgumentException($"The option {name} needs a positive number.");
        }

        private static (string Name, string Value) SplitPair(string pair, string option)
        {
            var separator = pair.IndexOf('=', StringComparison.Ordinal);

            return separator > 0
                ? (pair[..separator], pair[(separator + 1)..])
                : throw new ArgumentException($"The option {option} needs a value such as NAME=VALUE.");
        }

        private void AddBuildValue(string name, string value, string property)
        {
            _build.AddRange([name, value]);
            _properties[property] = value;
        }

        private void AddProperty(string pair)
        {
            var (name, value) = SplitPair(pair, "--property");
            _build.Add($"-p:{pair}");
            _properties[name] = value;
        }

        private void AddRuntimeIdentifier()
        {
            if (_architecture is null && _operatingSystem is null)
            {
                return;
            }

            var current = RuntimeInformation.RuntimeIdentifier.Split('-');
            _properties["RuntimeIdentifier"] = $"{_operatingSystem ?? current[0]}-{_architecture ?? current[^1]}";
        }

        private bool IsSourceFile(string argument)
        {
            return _sourceExtensions.Contains(Path.GetExtension(argument), StringComparer.OrdinalIgnoreCase)
                && File.Exists(Path.GetFullPath(argument, workingDirectory));
        }

        private void AddSource(string argument)
        {
            var path = Path.GetFullPath(argument, workingDirectory);

            if (Directory.Exists(path))
            {
                _sources.Add(FindSource(path));
            }
            else if (File.Exists(path))
            {
                _sources.Add(path);
            }
            else if (argument.AsSpan().ContainsAny('*', '?', ';'))
            {
                throw new ArgumentException($"Patterns are not supported yet: {argument}. Give the path of an assembly.");
            }
            else
            {
                throw new ArgumentException($"{path} does not exist.");
            }
        }

        private static string FindSource(string directory)
        {
            foreach (var extensions in new[] { _sourceExtensions[..2], _sourceExtensions[3..7] })
            {
                var files = Directory.EnumerateFiles(directory)
                    .Where(file => extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                    .Take(2)
                    .ToList();

                switch (files.Count)
                {
                    case 1:
                        return files[0];
                    case > 1:
                        throw new ArgumentException($"{directory} contains several solutions or projects. Specify which one to open.");
                }
            }

            throw new ArgumentException($"{directory} contains no solution or project.");
        }
    }
}
