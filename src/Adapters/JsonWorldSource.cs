using System.Text.Json;
using System.Text.Json.Serialization;

namespace Maritime;

/// <summary>Reads the form of a world file. What it says is checked by the World module.</summary>
public static class JsonWorldSource
{
    private static readonly JsonSerializerOptions Options = new(JsonScenarioSource.Options) { Converters = { new PointConverter(), new RunConverter() } };

    public static WorldData Load(Stream input)
    {
        try
        {
            using var document = JsonDocument.Parse(input, new() { AllowDuplicateProperties = false });
            // Check the version first. It decides which fields are known.
            if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("schemaVersion", out var version)
                && version.ValueKind == JsonValueKind.Number && !(version.TryGetInt32(out var number) && number == WorldData.Version))
                throw new InvalidDataException($"WORLD_VERSION The file has version {(version.GetRawText() is { Length: <= 10 } text ? text : "(a long number)")}. This game reads version {WorldData.Version}.");
            return document.Deserialize<WorldData>(Options) ?? throw new JsonException("The file is empty.");
        }
        // The parser reports malformed text in a property name as an invalid operation.
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            var place = error is JsonException { Path: { } path } ? $" at {path}" : "";
            throw new InvalidDataException($"WORLD_JSON The file is damaged or has a field that is missing or unknown{place}.", error);
        }
    }

    /// <summary>[west, east, station] with whole degrees.</summary>
    private sealed class RunConverter : JsonConverter<HoldingRun>
    {
        public override HoldingRun Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException();
            var (west, east) = (Next(ref reader), Next(ref reader));
            if (!reader.Read() || reader.TokenType != JsonTokenType.String) throw new JsonException();
            var station = reader.GetString()!;
            return reader.Read() && reader.TokenType == JsonTokenType.EndArray ? new(west, east, station) : throw new JsonException();
        }

        public override void Write(Utf8JsonWriter writer, HoldingRun value, JsonSerializerOptions options) => throw new NotSupportedException();

        private static int Next(ref Utf8JsonReader reader) =>
            reader.Read() && reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var degrees) ? degrees : throw new JsonException();
    }

    /// <summary>[latitude, longitude] in degrees with at most three decimals.</summary>
    private sealed class PointConverter : JsonConverter<GeoPoint>
    {
        public override GeoPoint Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException();
            var point = new GeoPoint(Next(ref reader, 90), Next(ref reader, 540));
            return reader.Read() && reader.TokenType == JsonTokenType.EndArray ? point : throw new JsonException();
        }

        public override void Write(Utf8JsonWriter writer, GeoPoint value, JsonSerializerOptions options) => throw new NotSupportedException();

        private static int Next(ref Utf8JsonReader reader, int most)
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.Number || !reader.TryGetDecimal(out var degrees)
                || Math.Abs(degrees) > most || degrees * 1000 % 1 != 0) throw new JsonException();
            return (int)(degrees * 1000);
        }
    }
}
