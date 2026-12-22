using System.Text.Json;
using System.Text.Json.Serialization;

namespace Maritime;

public static class JsonReplaySource
{
    private static readonly JsonSerializerOptions Options = new()
    {
        AllowDuplicateProperties = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    /// <exception cref="InvalidDataException">The file is not a replay script.</exception>
    public static ReplayScript Load(Stream input)
    {
        try
        {
            return JsonSerializer.Deserialize<ReplayScript>(input, Options) ?? throw new InvalidDataException("INVALID_REPLAY");
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("INVALID_REPLAY", error);
        }
    }
}
