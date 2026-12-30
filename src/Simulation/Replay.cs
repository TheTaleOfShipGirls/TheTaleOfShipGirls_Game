namespace Maritime.Simulation;

/// <summary>Feeds scripted orders to a campaign. Every host uses it, so results can be compared.</summary>
public sealed class Replay
{
    private readonly ReplayScript script;
    private int next;

    /// <exception cref="InvalidDataException">The script's times are out of order, or an order could never take effect.</exception>
    public Replay(Campaign campaign, ReplayScript script) : this(campaign, script, campaign.Now.Minutes) { }

    private Replay(Campaign campaign, ReplayScript script, long earliest)
    {
        foreach (var order in script.Orders)
        {
            if (order is null || order.AtMinute < earliest) throw new InvalidDataException("REPLAY_TIME");
            if (order.Disruption is null) Read(order, 1);
            else if (order != new ReplayOrder(order.AtMinute, Disruption: order.Disruption)) throw Malformed();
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

    /// <summary>Save, and carry on with what the store returns.</summary>
    /// <param name="archive">For the days that were cut. Null if nobody will ask for them.</param>
    /// <returns>The bytes that were read back.</returns>
    public byte[] Reload(Scenario scenario, ICampaignStore store, string slot, IHistoryArchive? archive = null)
    {
        var keeps = Campaign.KeepsHistory;
        store.Write(slot, archive is null ? Campaign.Save() : Campaign.Save(archive));
        var stored = store.Read(slot);
        ContinueWith(Campaign.Load(scenario, stored));
        Campaign.KeepsHistory = keeps;
        return stored;
    }

    /// <summary>
    /// Go on with a script from a save that was made while it was played. A save at a minute already holds the orders
    /// of that minute, so only later ones are given. The whole script is checked all the same.
    /// </summary>
    /// <exception cref="InvalidDataException">As for a script that is played from the start.</exception>
    public static Replay Resume(Campaign campaign, ReplayScript script) => new(campaign, script, 0)
    {
        next = script.Orders.Count(order => order.AtMinute <= campaign.Now.Minutes)
    };

    /// <summary>Advance to a minute or the end of the script, giving each order on time.</summary>
    public void StepTo(long minute)
    {
        minute = Math.Min(minute, script.UntilMinute);
        while (next < script.Orders.Length && script.Orders[next].AtMinute <= minute)
        {
            var order = script.Orders[next];
            Campaign.AdvanceTo(new(order.AtMinute));
            var given = order.Disruption is { } disruption ? Campaign.Disrupt(disruption)
                : Campaign.Submit(Read(order, Campaign.NextNumber(order.Issuer!)));
            if (!given.IsQueued) throw new InvalidDataException(given.Rejection);
            next++;
        }
        Campaign.AdvanceTo(new(minute));
    }

    /// <summary>Exactly the fields of one command are present.</summary>
    private static Order Read(ReplayOrder order, long number)
    {
        if (order.Issuer is null || new object?[] { order.Escort ?? (order.Station is null ? order.Destination : null), order.Convoy ?? (object?)order.Escorts,
            order.Station ?? order.Good ?? order.Hull ?? order.FuelReserve ?? order.Amount ?? (object?)order.Cargo, order.Project, (order.Hull is null && order.Destination is null && order.Waters is null ? order.Fleet : null) ?? order.Priority ?? (object?)order.Delegation, order.Officer ?? order.Post, order.Letter ?? order.Answer, order.Guest ?? order.Access, order.Station is null ? order.Waters : null }
            .Count(field => field is not null) != 1) throw Malformed();
        return new(order.Issuer, number, order switch
        {
            { Station: { } id, Waters: { } waters, Days: { } days, Fleet: { } fleet, Destination: null, FuelReserve: null, Cargo: null, Good: null, Amount: null, Hull: null } => new StayAt(new(fleet), new(id), new(waters), days),
            { Station: null, Waters: { } waters, Days: null, Fleet: { } fleet, Priority: null, Delegation: null } => new RecallFleet(new(fleet), new(waters)),
            not { Waters: null, Days: null } => throw Malformed(),
            { Escort: { } ship, Destination: { } destination } => new DispatchEscort(new(ship), new(destination)),
            { Convoy: { } id, Escorts: { } ships } => new SailConvoy(new(id), ships.Select(ship => new EscortId(ship))),
            { Station: { } id, Destination: { } to, Cargo: { } goods, FuelReserve: null, Good: null, Amount: null, Hull: null, Fleet: null } => new SendCargo(new(id), new(to), new(goods)),
            { Station: { } id, Destination: { } to, Good: { } good, Amount: { } amount, FuelReserve: null, Cargo: null, Hull: null, Fleet: null } => new SetShipment(new(id), new(to), good, amount),
            { Station: { } id, Destination: { } to, Fleet: { } fleet, FuelReserve: null, Cargo: null, Good: null, Amount: null, Hull: null } => new MoveFleet(new(fleet), new(id), new(to)),
            { Station: { } id, Destination: null, FuelReserve: { } tonnes, Cargo: null, Good: null, Amount: null, Hull: null } => new SetFuelReserve(new(id), tonnes),
            { Station: { } id, Destination: null, Good: { } good, Amount: { } amount, FuelReserve: null, Cargo: null, Hull: null } => new SetReserve(new(id), good, amount),
            { Station: { } id, Destination: null, Hull: { } hull, Fleet: { } fleet, FuelReserve: null, Cargo: null, Good: null, Amount: null } => new LayDownHull(new(id), hull, new(fleet)),
            { Project: { } id } => new BeginProject(new(id)),
            { Fleet: { } id, Priority: { } priority, Delegation: null } => new SetFleetPriority(new(id), priority),
            { Fleet: { } id, Priority: null, Delegation: "delegated" or "limited" } => new SetFleetDelegation(new(id), order.Delegation == "delegated"),
            { Guest: { } guest, Access: "allowed" or "ended" } => new SetAccess(guest, order.Access == "allowed"),
            { Officer: { } officer, Post: { } post } => new AppointOfficer(officer, post),
            { Letter: { } letter, Answer: "explain" } => new AnswerLetter(letter, LetterAnswer.Explain),
            { Letter: { } letter, Answer: "promise" } => new AnswerLetter(letter, LetterAnswer.Promise),
            _ => throw Malformed()
        })
        {
            InstructedBy = order.InstructedBy,
            AskedLeader = order.AskedLeader,
            DecidedBy = order.DecidedBy switch { null => Decider.Unstated, "player" => Decider.Player, "ai" => Decider.Ai, _ => throw Malformed() }
        };
    }

    private static InvalidDataException Malformed() => new("INVALID_REPLAY");
}
