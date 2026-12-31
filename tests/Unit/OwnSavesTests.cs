using System.Text;
using Maritime.Desk;
using Maritime.Simulation;
using Xunit;

namespace Maritime.Tests;

/// <summary>A run of the player's own is saved, closed and gone on with.</summary>
public class OwnSavesTests
{
    private readonly DeskStore store = new();
    private readonly MemoryArchive archive = new();

    private OwnSaves Saves(string file = "one") => new(store, archive, Encoding.UTF8.GetBytes(file));

    private static Watch Played(OwnSaves saves, string government = "gov-a", int days = 5)
    {
        var run = Watch.Open(CargoSheetTests.Scenario(), government, saves);
        var station = run.Map.Stations.First(x => x.IsYours).Id;
        Assert.True(run.Give(run.CargoFrom(station)!).IsQueued);
        run.Advance(days * SimTime.MinutesPerDay + 77);
        return run;
    }

    [Fact]
    public void F8_a_run_goes_on_where_it_was_saved()
    {
        var run = Played(Saves());
        Assert.True(run.HasUnsaved);
        // An order that waits is part of it.
        Assert.True(run.End(run.CargoOrders.Daily.Single().Change).IsQueued);
        run.Save();
        Assert.False(run.HasUnsaved);
        var again = Watch.Resume(CargoSheetTests.Scenario(), "gov-a", Saves());
        Assert.False(again.HasUnsaved);
        Assert.Equal((run.Now, run.Campaign.Checksum()), (again.Now, again.Campaign.Checksum()));
        Assert.StartsWith("Ends in the next minute.", again.CargoOrders.Daily.Single().Waits, StringComparison.Ordinal);
        foreach (var one in new[] { run, again }) one.Advance(3 * SimTime.MinutesPerDay);
        Assert.Equal(run.Campaign.Checksum(), again.Campaign.Checksum());
        Assert.Empty(again.CargoOrders.Daily);
    }

    /// <summary>An order that waits is lost with the run, and one that is refused after a load is told.</summary>
    [Fact]
    public void An_order_counts_as_unsaved_and_its_refusal_is_told_after_a_load()
    {
        var run = Watch.Open(CargoSheetTests.Scenario(), "gov-a", Saves());
        Assert.False(run.HasUnsaved);
        Assert.True(run.Give(new("st-a1", "st-a2", "supplies", 5, false)).IsQueued);
        Assert.True(run.HasUnsaved);
        var order = run.Campaign.View().Pending.Single();
        Assert.True(run.Campaign.Submit(order with { Number = order.Number + 1, Command = new SetFuelReserve(new("st-a1"), 420) }).IsQueued);
        run.Save();
        Assert.Contains(Watch.Resume(CargoSheetTests.Scenario(), "gov-a", Saves()).Advance(1), x => x.IsUrgent && x.Text.StartsWith("Order refused: ", StringComparison.Ordinal));
    }

    [Fact]
    public void F9_another_file_or_nation_has_a_save_of_its_own()
    {
        var first = Played(Saves("one"), "gov-a", 2);
        first.Save();
        Played(Saves("two"), "gov-a", 3).Save();
        Played(Saves("one"), "gov-b", 4).Save();
        long Day(string file, string government) => Watch.Resume(CargoSheetTests.Scenario(), government, Saves(file)).Now.Minutes / SimTime.MinutesPerDay;
        Assert.Equal((2, 3, 4), (Day("one", "gov-a"), Day("two", "gov-a"), Day("one", "gov-b")));
        var none = Assert.Throws<InvalidDataException>(() => Watch.Resume(CargoSheetTests.Scenario(), "gov-a", Saves("changed")));
        Assert.Equal(SaveCodes.Missing, none.Message);
    }

    [Fact]
    public void F10_a_damaged_save_is_refused_and_the_one_before_it_can_be_used()
    {
        var run = Played(Saves(), days: 2);
        run.Save();
        run.Advance(SimTime.MinutesPerDay);
        run.Save();
        var slot = store.Slots.Keys.Single(x => !x.EndsWith(".previous", StringComparison.Ordinal));
        var whole = store.Read(slot);
        // Any one byte.
        foreach (var at in new[] { 5, whole.Length / 2, whole.Length - 5 })
        {
            var broken = whole.ToArray();
            broken[at] ^= 1;
            store.Slots[slot] = broken;
            Assert.Equal(RunCodes.Unreadable, Assert.Throws<InvalidDataException>(() => Watch.Resume(CargoSheetTests.Scenario(), "gov-a", Saves())).Message);
        }
        Assert.Equal(run.Now.Minutes - SimTime.MinutesPerDay, Watch.Resume(CargoSheetTests.Scenario(), "gov-a", Saves(), previous: true).Now.Minutes);
    }

    [Fact]
    public void Days_that_are_cut_are_in_the_archive_before_the_save_is_written()
    {
        var scenario = CargoSheetTests.Scenario(x => x["historyDays"] = 2);
        var run = Watch.Open(scenario, "gov-a", Saves());
        run.Give(run.CargoFrom("st-a1")!);
        run.Advance(9 * SimTime.MinutesPerDay);
        run.Save();
        var before = archive.Parts.Count;
        Assert.True(before > 0);
        // After a load it goes on keeping them.
        var again = Watch.Resume(scenario, "gov-a", Saves());
        again.Advance(4 * SimTime.MinutesPerDay);
        Assert.Equal(before, archive.Parts.Count);
        // Without the archive there is no save, and the last one stays.
        archive.Room = 0;
        Assert.ThrowsAny<IOException>(again.Save);
        Assert.True(again.HasUnsaved);
        Assert.Equal(run.Now, Watch.Resume(scenario, "gov-a", Saves()).Now);
        archive.Room = int.MaxValue;
        again.Save();
        Assert.True(archive.Parts.Count > before);
    }

    [Fact]
    public void Without_a_place_for_saves_nothing_waits_for_one()
    {
        var run = Watch.Open(CargoSheetTests.Scenario(x => x["historyDays"] = 2), "gov-a");
        run.Give(run.CargoFrom("st-a1")!);
        run.Advance(9 * SimTime.MinutesPerDay);
        Assert.False(run.CanSave);
        Assert.Empty(run.Campaign.Closed);
    }
}
