using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;

namespace Maritime.Simulation.Kernel;

/// <summary>
/// Independent numbered streams derived from one seed. Each value depends only on the seed, the stream
/// name and the position, so extra draws in one stream never shift another. SplitMix64 mixes each value.
/// </summary>
public sealed record RandomStreams
{
    private const ulong Step = 0x9E3779B97F4A7C15;

    public RandomStreams(ulong seed) => Seed = seed;

    public ulong Seed { get; }
    public ImmutableSortedDictionary<string, ulong> Positions { get; private init; } =
        ImmutableSortedDictionary.Create<string, ulong>(StringComparer.Ordinal);

    public static RandomStreams Restore(ulong seed, IEnumerable<KeyValuePair<string, ulong>> positions) =>
        new(seed) { Positions = positions.ToImmutableSortedDictionary(StringComparer.Ordinal) };

    /// <summary>A uniform value from 0 up to, but excluding, the bound.</summary>
    public (int Value, RandomStreams Next) Draw(string stream, int bound)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stream);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bound);
        var range = (ulong)bound;
        var origin = Origin(stream);
        var position = Positions.GetValueOrDefault(stream);
        // Discard the few lowest values that would favour some results.
        var rejected = unchecked(0UL - range) % range;
        ulong value;
        do value = Mix(origin, ++position); while (value < rejected);
        return ((int)(value % range), this with { Positions = Positions.SetItem(stream, position) });
    }

    /// <summary>For a stream whose name is never used again.</summary>
    public RandomStreams Forget(string stream) => this with { Positions = Positions.Remove(stream) };

    /// <summary>The value at a 1-based position after an origin.</summary>
    public static ulong Mix(ulong origin, ulong position)
    {
        unchecked
        {
            var z = origin + position * Step;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
            return z ^ (z >> 31);
        }
    }

    private ulong Origin(string stream)
    {
        var input = new byte[8 + Encoding.UTF8.GetByteCount(stream)];
        BinaryPrimitives.WriteUInt64LittleEndian(input, Seed);
        Encoding.UTF8.GetBytes(stream, input.AsSpan(8));
        return BinaryPrimitives.ReadUInt64LittleEndian(SHA256.HashData(input));
    }
}
