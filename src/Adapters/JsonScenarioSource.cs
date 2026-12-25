using System.Text.Json;
using System.Text.Json.Serialization;

namespace Maritime;

/// <param name="allowFixture">Accept scripted test data. Published files never contain it.</param>
public sealed class JsonScenarioSource(bool allowFixture = false) : IScenarioSource
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        AllowDuplicateProperties = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public Scenario Load(Stream input)
    {
        try
        {
            using var document = JsonDocument.Parse(input, new() { AllowDuplicateProperties = false });
            // Check the version first. It decides which fields are known.
            var isV2 = false;
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("schemaVersion", out var version)
                && version.ValueKind == JsonValueKind.Number
                && version.TryGetInt64(out var number))
                isV2 = number switch
                {
                    Scenario.SupportedVersion => false,
                    ScenarioV2.Version or ScenarioV2.WithAbilities => true,
                    _ => throw new InvalidDataException("VERSION")
                };
            if (!isV2)
            {
                var first = document.Deserialize<FileV1>(Options) ?? throw new InvalidDataException("INVALID_JSON");
                return new(first.SchemaVersion, first.Stations, first.Routes, first.Escorts);
            }
            var second = document.Deserialize<ScenarioV2>(Options) ?? throw new InvalidDataException("INVALID_JSON");
            // Refuse the section itself, even an empty one.
            if (!allowFixture && document.RootElement.TryGetProperty("fixture", out _))
                throw new InvalidDataException("FIXTURE");
            return Scenario.From(second);
        }
        // The parser reports malformed text in a property name as an invalid operation.
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            throw new InvalidDataException("INVALID_JSON", error);
        }
    }

    private sealed record FileV1(int SchemaVersion, string[] Stations, Route[] Routes, Escort[] Escorts);
}
