using Maritime.Desktop;
using Xunit;

namespace Maritime.Tests;

public class PacerTests
{
    [Fact]
    public void Paused_time_never_counts()
    {
        var pacer = new Pacer();
        for (var i = 0; i < 100; i++) Assert.Equal(0, pacer.Take(0.2));
        pacer.Rate = 1;
        Assert.Equal(0, pacer.Take(0.2));
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(144)]
    public void Frame_rate_does_not_change_the_speed(int framesPerSecond)
    {
        var pacer = new Pacer { Rate = 120 };
        long total = 0;
        for (var i = 0; i < framesPerSecond * 10; i++) total += pacer.Take(1.0 / framesPerSecond);
        Assert.InRange(total, 1199, 1200);
    }

    [Fact]
    public void A_stalled_frame_slows_the_campaign()
    {
        Assert.Equal(30, new Pacer { Rate = 120 }.Take(60));
        Assert.Equal(0, new Pacer { Rate = 120 }.Take(-1));
    }
}
