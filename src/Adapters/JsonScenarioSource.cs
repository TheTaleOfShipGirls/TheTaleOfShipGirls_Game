using System.Text.Json;
using System.Text.Json.Serialization;

namespace Maritime;

public sealed class JsonScenarioSource : IScenarioSource
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public Scenario Load(Stream input)
    {
        try
        {
            return JsonSerializer.Deserialize<Scenario>(input, Options)
                ?? throw new InvalidDataException("INVALID_JSON");
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("INVALID_JSON", error);
        }
    }
}
