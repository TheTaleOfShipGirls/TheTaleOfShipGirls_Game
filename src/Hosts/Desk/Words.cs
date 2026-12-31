using System.Text;

namespace Maritime.Desk;

/// <summary>How times, amounts, outcomes and codes read.</summary>
internal static class Words
{
    public const int Width = 79;
    private const int Label = 11;

    public static string At(SimTime time) => $"Day {time.Minutes / 1440 + 1} · {time.Minutes / 60 % 24:D2}:{time.Minutes % 60:D2}";
    public static string Count(long number, string thing) => Count(number, thing, thing + "s");
    public static string Count(long number, string one, string many) => $"{number} {(number == 1 ? one : many)}";

    /// <summary>The two largest units, for example "2 h 18 min".</summary>
    public static string Span(long minutes)
    {
        var (days, hours, rest) = (minutes / 1440, minutes / 60 % 24, minutes % 60);
        string[] parts = days > 0 ? [$"{days} d", hours > 0 ? $"{hours} h" : ""] : [hours > 0 ? $"{hours} h" : "", rest > 0 || hours == 0 ? $"{rest} min" : ""];
        return string.Join(' ', parts.Where(part => part != ""));
    }

    public static string Until(SimTime now, SimTime due) => due > now ? $"in {Span(due.Minutes - now.Minutes)}" : "due now";

    /// <summary>For example "4 h early".</summary>
    public static string Against(SimTime time, SimTime deadline) =>
        time == deadline ? "exactly on time" : time < deadline ? $"{Span(deadline.Minutes - time.Minutes)} early" : $"{Span(time.Minutes - deadline.Minutes)} late";

    public static string List(IEnumerable<string> names)
    {
        var all = names.ToList();
        return all.Count switch { 0 => "none", 1 => all[0], _ => string.Join(", ", all.SkipLast(1)) + " and " + all[^1] };
    }

    public static string Of(Outcome outcome) => outcome switch
    {
        Outcome.Open => "○ Open",
        Outcome.Kept => "✓ Kept",
        Outcome.PartlyKept => "◐ Partly kept",
        _ => "✕ Missed"
    };

    public static string Of(Standing standing) => standing switch
    {
        Standing.Cooler => "cooler than before",
        Standing.Warmer => "warmer than before",
        _ => "unchanged"
    };

    /// <summary>Why something came out as it did, from the reason the leader was given.</summary>
    public static string Cause(string reason) => reason switch
    {
        Reasons.ByLeader => "by your instruction",
        Reasons.LeaderSilent => "because you gave no instruction and the fleet's plan stood",
        Reasons.ByOffice => "by an order of the fleet command",
        Reasons.RouteInterrupted => "because the route was interrupted",
        Reasons.DelayedAtSea => "because of a delay at sea",
        Reasons.NotSailed => "because the convoy did not sail",
        Reasons.NotArrived => "because the convoy had not arrived",
        Reasons.InTime => "arrived in time",
        Reasons.SailedInConvoy => "sailed in the convoy",
        Reasons.NoOrder => "because nothing was ordered in time",
        Reasons.BothPresent => "both were present",
        _ => $"reason {reason}"
    };

    public static string Refusal(string code) => code switch
    {
        OrderCodes.NotAuthorized => "This office may not give that order.",
        OrderCodes.Committed => "The ship is already under orders and cannot take a second one.",
        OrderCodes.FuelReserve => "The station has too little fuel to spare.",
        OrderCodes.UnderWay => "The ship is already at sea.",
        OrderCodes.AlreadyThere => "The ship is already there.",
        OrderCodes.Elsewhere => "A ship of the convoy is not at the port of departure.",
        OrderCodes.ConvoySailed => "The convoy has already sailed.",
        OrderCodes.NoRoute => "No route leads there.",
        OrderCodes.ForeignDestination => "The station belongs to another government.",
        OrderCodes.AtWar => "Your nation is at war with that one.",
        OrderCodes.NoStation => "The port she lies in belongs to an enemy now, and no way leads from there to a port of yours.",
        OrderCodes.Vacant => "Nobody holds the office that has to decide.",
        OrderCodes.AlreadyAnswered => "You have already answered this letter.",
        OrderCodes.Amount => "Choose an amount that can be sent.",
        EconomyCodes.UnknownGood => "The game does not know this good.",
        EconomyCodes.NoShipping => "No merchant ships serve this port.",
        EconomyCodes.ShippingCapacity => "More than may still leave the port today. Send less, or send it tomorrow.",
        EconomyCodes.ShippingBusy => "A cargo has left for that port today. Send this tomorrow, or raise what goes every day.",
        EconomyCodes.CargoReserve => "The port keeps back what it has left of this. Send less.",
        OrderCodes.Expired => "The letter closed at its deadline. The default was taken.",
        _ => "The order could not be carried out."
    };

    public static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>A label and text wrapped beside it.</summary>
    public static string Block(string label, params string[] paragraphs)
    {
        var text = new StringBuilder();
        foreach (var paragraph in paragraphs)
        {
            foreach (var line in Wrap(paragraph, Width - Label))
            {
                text.Append((label.PadRight(Label) + line).TrimEnd()).Append('\n');
                label = "";
            }
        }
        return text.ToString();
    }

    public static IEnumerable<string> Wrap(string text, int width)
    {
        var line = "";
        foreach (var word in text.Split(' '))
        {
            if (line.Length > 0 && line.Length + 1 + word.Length > width)
            {
                yield return line;
                line = "";
            }
            line = line.Length == 0 ? word : line + " " + word;
        }
        yield return line;
    }
}
