using Maritime.Simulation.Kernel;
using Xunit;

namespace Maritime.Tests;

public class RandomStreamsTests
{
    [Fact]
    public void Mixing_matches_the_published_SplitMix64_sequence() =>
        Assert.Equal([6457827717110365317, 3203168211198807973, 9817491932198370423, 4593380528125082431, 16408922859458223821],
            Enumerable.Range(1, 5).Select(position => RandomStreams.Mix(1234567, (ulong)position)));

    [Fact]
    public void Extra_draws_in_one_stream_do_not_shift_another()
    {
        var plain = new RandomStreams(7);
        var busy = plain;
        for (var i = 0; i < 10; i++) busy = busy.Draw("weather", 6).Next;
        Assert.Equal(Take(plain, "detection"), Take(busy, "detection"));
    }

    [Fact]
    public void Seeds_and_names_give_different_streams()
    {
        Assert.NotEqual(Take(new(7), "a"), Take(new(8), "a"));
        Assert.NotEqual(Take(new(7), "a"), Take(new(7), "b"));
    }

    [Fact]
    public void Values_stay_in_range_and_are_roughly_even()
    {
        var counts = new int[6];
        var random = new RandomStreams(1);
        for (var i = 0; i < 60_000; i++)
        {
            (var value, random) = random.Draw("dice", 6);
            counts[value]++;
        }
        Assert.All(counts, count => Assert.InRange(count, 9_600, 10_400));
    }

    [Fact]
    public void Invalid_requests_are_refused()
    {
        Assert.ThrowsAny<ArgumentException>(() => new RandomStreams(1).Draw("dice", 0));
        Assert.ThrowsAny<ArgumentException>(() => new RandomStreams(1).Draw(" ", 6));
    }

    private static List<int> Take(RandomStreams random, string stream)
    {
        var values = new List<int>();
        for (var i = 0; i < 20; i++)
        {
            (var value, random) = random.Draw(stream, 1000);
            values.Add(value);
        }
        return values;
    }
}
