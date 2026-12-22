namespace Maritime.Simulation;

/// <summary>Feeds scripted orders to a campaign. Every host uses it, so results can be compared.</summary>
public sealed class Replay
{
    private readonly ReplayScript script;
    private int next;

    /// <exception cref="InvalidDataException">The script's times are out of order, or an order could never take effect.</exception>
    public Replay(Campaign campaign, ReplayScript script)
    {
        var earliest = campaign.Now.Minutes;
        foreach (var order in script.Orders)
        {
            if (order is null || order.AtMinute < earliest) throw new InvalidDataException("REPLAY_TIME");
            earliest = order.AtMinute;
        }
        if (script.UntilMinute < earliest || (script.Orders.Length > 0 && script.UntilMinute == earliest) || script.UntilMinute > SimTime.Limit.Minutes)
            throw new InvalidDataException("REPLAY_TIME");
        (Campaign, this.script) = (campaign, script);
    }

    public Campaign Campaign { get; private set; }
    public bool IsFinished => next == script.Orders.Length && Campaign.Now.Minutes == script.UntilMinute;

    /// <summary>Carry on with a reloaded copy of the same campaign.</summary>
    public void ContinueWith(Campaign reloaded)
    {
        if (reloaded.Checksum() != Campaign.Checksum()) throw new InvalidOperationException("Not the same campaign.");
        Campaign = reloaded;
    }

    /// <summary>Advance to a minute or the end of the script, giving each order on time.</summary>
    public void StepTo(long minute)
    {
        minute = Math.Min(minute, script.UntilMinute);
        while (next < script.Orders.Length && script.Orders[next].AtMinute <= minute)
        {
            var order = script.Orders[next];
            Campaign.AdvanceTo(new(order.AtMinute));
            var given = Campaign.Submit(new(order.Issuer, Campaign.NextNumber(order.Issuer),
                new DispatchEscort(new(order.Escort), new(order.Destination))));
            if (!given.IsQueued) throw new InvalidDataException(given.Rejection);
            next++;
        }
        Campaign.AdvanceTo(new(minute));
    }
}
