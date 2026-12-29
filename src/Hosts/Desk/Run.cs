namespace Maritime.Desk;

/// <summary>What the window draws for any run: the convoy sample's <see cref="Desk"/>, or a <see cref="Watch"/> of another scenario.</summary>
public interface IRun
{
    SimTime Now { get; }
    /// <summary>The clock does not go on.</summary>
    bool IsFinished { get; }
    TopBar Top { get; }
    MapScreen Map { get; }
    /// <summary>It has an economy, so merchant ships can sail and <see cref="ListKind.Cargo"/> is offered.</summary>
    bool HasCargo { get; }
    IReadOnlyList<ListRow> List(ListKind kind);

    /// <summary>How long that list is, without writing it.</summary>
    int CountOf(ListKind kind);

    /// <returns>Null if there is nothing to show for it.</returns>
    Panel? Panel(Place place, string id);

    /// <returns>What reached the leader on the way.</returns>
    IReadOnlyList<Notice> Advance(long minutes);
}
