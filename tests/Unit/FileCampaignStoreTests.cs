using Xunit;

namespace Maritime.Tests;

public sealed class FileCampaignStoreTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("maritime-").FullName;
    private FileCampaignStore Store => new(folder);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public void A_slot_returns_what_was_written_and_keeps_the_previous_save()
    {
        Store.Write("quick", [1, 2]);
        Store.Write("quick", [3]);
        Assert.Equal([3], Store.Read("quick"));
        Assert.Equal([1, 2], Store.Read("quick", previous: true));
        Assert.Equal(["quick.json", "quick.previous.json"], Directory.GetFiles(folder).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void An_empty_slot_is_reported()
    {
        Assert.Equal(SaveCodes.Missing, Assert.Throws<InvalidDataException>(() => Store.Read("quick")).Message);
        Store.Write("quick", [1]);
        Assert.Equal(SaveCodes.Missing, Assert.Throws<InvalidDataException>(() => Store.Read("quick", previous: true)).Message);
    }

    [Fact]
    public void Leftovers_from_an_interrupted_write_do_no_harm()
    {
        Store.Write("quick", [1]);
        File.WriteAllBytes(Path.Combine(folder, "quick.tmp"), [9, 9, 9, 9]);
        Assert.Equal([1], Store.Read("quick"));
        Store.Write("quick", [2]);
        Assert.Equal([2], Store.Read("quick"));
    }

    [Theory]
    [InlineData("quick.tmp")]
    [InlineData("quick.previous.tmp")]
    public void A_failed_write_leaves_the_slot_untouched(string blocked)
    {
        Store.Write("quick", [1]);
        Store.Write("quick", [2]);
        Directory.CreateDirectory(Path.Combine(folder, blocked));
        Assert.ThrowsAny<Exception>(() => Store.Write("quick", [3]));
        Assert.Equal([2], Store.Read("quick"));
        Assert.Equal([1], Store.Read("quick", previous: true));
    }

    [Fact]
    public void The_new_save_is_in_place_before_the_previous_one_is_replaced()
    {
        Store.Write("quick", [1]);
        Directory.CreateDirectory(Path.Combine(folder, "quick.previous.json"));
        Assert.ThrowsAny<Exception>(() => Store.Write("quick", [2]));
        Assert.Equal([2], Store.Read("quick"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("../escape")]
    [InlineData("Quick")]
    [InlineData("quick\n")]
    [InlineData("a.previous")]
    public void Slot_names_cannot_leave_the_folder(string slot)
    {
        Assert.Throws<ArgumentException>(() => Store.Write(slot, [1]));
        Assert.Empty(Directory.GetFileSystemEntries(folder));
    }
}
