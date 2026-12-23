using Maritime.Simulation;

namespace Maritime.Desk;

/// <summary>
/// The only reader of the campaign for the screens. Everything here is something the leader knows: her own
/// reports, orders, promises and letters, and the stock, ships in port and officers of her own stations.
/// Nothing about other governments or a new arrival time may be added.
/// </summary>
internal sealed class LeaderFacts(Campaign campaign, Demonstration demonstration)
{
    private readonly ScenarioV2 world = demonstration.Scenario.Details ?? throw new ArgumentException("A v2 scenario is needed.", nameof(demonstration));

    public ScenarioV2 World => world;
    public string Government => demonstration.Government;
    public string Leader => world.Governments.Single(x => x.Id == Government).Leader!;
    public string LeadersOffice => "leader:" + Government;
    public Convoy Convoy => world.Fixture!.Convoys.First(x => world.Fleets.Single(fleet => fleet.Id == x.Fleet).Government == Government);
    public Post FleetPost => world.Posts.Single(x => x.Kind == Post.FleetKind && x.Of == Convoy.Fleet);

    public IReadOnlyList<Report> Reports => campaign.Reports(Leader);

    /// <summary>Orders she gave, or let stand, with their result. Oldest first. A waiting order has no entry.</summary>
    public IReadOnlyList<(Order Order, CampaignEntry? Entry)> Orders
    {
        get
        {
            var view = campaign.View();
            return [.. view.Log.Select(entry => (Order: entry switch
            {
                OrderCarriedOut x => x.Order,
                OrderRefused x => x.Order,
                OrderReplaced x => x.Order,
                _ => null
            }, Entry: (CampaignEntry?)entry)).Where(x => x.Order is not null && IsHers(x.Order)).Select(x => (x.Order!, x.Entry)),
                .. view.Pending.Where(IsHers).Select(order => (order, (CampaignEntry?)null))];
        }
    }

    /// <summary>No order of hers for the convoy waits or has acted.</summary>
    public bool IsUndecided => !Orders.Any(x => x.Order.Command is SailConvoy sail && sail.Convoy.Value == Convoy.Id && x.Entry is null or OrderCarriedOut);

    private bool IsHers(Order order) => order.DecidingOffice == LeadersOffice || order.Issuer == Leader;
}
