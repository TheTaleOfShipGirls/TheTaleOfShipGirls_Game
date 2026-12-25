namespace Maritime.Simulation.People;

/// <summary>How well an officer's abilities suit a post. It is shown when someone chooses, and no rule reads it.</summary>
internal static class Duty
{
    /// <summary>In tenths of a point, from 10 to 200.</summary>
    public static int Fit(Fitness weights, string kind, Abilities officer) => kind == Post.FleetKind
        ? weights.Fleet.Tactics * officer.Tactics + weights.Fleet.Logistics * officer.Logistics
        : weights.Station.Logistics * officer.Logistics + weights.Station.Administration * officer.Administration;
}
