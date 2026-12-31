using Godot;
using Maritime.Desk;
using static Maritime.Desktop.Look;

namespace Maritime.Desktop;

/// <summary>The end of the reports of cargo: the days that are in the archive. See docs/plans/first-order.md.</summary>
public partial class Convoy
{
    private void AddOlder(VBoxContainer list, OlderRow older)
    {
        list.AddChild(Say(older.Title, "Heading").Keyed("older-title"));
        list.AddChild(Say(older.Text, "Quiet").Keyed("older-text"));
        list.AddChild(Press("older", "Show older", ShowOlder, isOff: !older.CanShow).Narrow());
    }

    private void ShowOlder()
    {
        var had = Watch!.CountOf(ListKind.Cargo);
        Watch.ShowOlder();
        Refresh();
        // Reading goes on at the first day that is new here, and not below all of them.
        if (Watch.List(ListKind.Cargo).Skip(had).FirstOrDefault() is { } first) Focus($"row-{first.Id}");
    }
}
