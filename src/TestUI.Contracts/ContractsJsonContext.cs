using System.Text.Json.Serialization;

namespace TestUI.Contracts;

/// <summary>Reflection-free JSON serialization of commands and events.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(EngineCommand))]
[JsonSerializable(typeof(EngineEvent))]
public sealed partial class ContractsJsonContext : JsonSerializerContext;
