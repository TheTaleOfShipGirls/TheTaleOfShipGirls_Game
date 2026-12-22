using System.Text.Json;
using System.Text.Json.Serialization;

namespace Maritime;

public sealed class JsonScenarioSource : IScenarioSource
{
    private static readonly JsonSerializerOptions Options = new()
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
            // Check the version first. A newer file may contain fields this reader does not know.
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("schemaVersion", out var version)
                && version.ValueKind == JsonValueKind.Number
                && version.TryGetInt64(out var number) && number != Scenario.SupportedVersion)
                throw new InvalidDataException("VERSION");
            return document.Deserialize<Scenario>(Options)
                ?? throw new InvalidDataException("INVALID_JSON");
        }
        // The parser reports malformed text in a property name as an invalid operation.
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            throw new InvalidDataException("INVALID_JSON", error);
        }
    }
}
