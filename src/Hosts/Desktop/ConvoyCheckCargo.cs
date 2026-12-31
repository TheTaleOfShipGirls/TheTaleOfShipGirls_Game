using Godot;
using Maritime.Desk;

namespace Maritime.Desktop;

/// <summary>Sends cargo in the invented scenario, saves the run, leaves it and goes on with it.</summary>
internal sealed partial class ConvoyCheck
{
    private async Task Cargo()
    {
        await Use("scenario-open");
        scene.Follow(new(Place.Station, "st-3", ""));
        await Frames(2);
        // The clock runs when the sheet opens, and goes on when it closes.
        await Press(Key.Key1);
        await (byKeyboard ? Press(Key.B) : Use("order-BringCargo"));
        Expect(TextsOf("cargo-to").Contains(LongName, StringComparison.Ordinal) && !IsOff("cargo-give") && scene.Pacer.Rate == 0, "the sheet for cargo opens in the place of the page, and the clock stands");
        Expect(!Says("Uses 7 a day"), "the page of the port is not under it");
        await Look("cargo-1-sheet");
        await Press(Key.Escape);
        Expect(Has("panel-scroll") && Says("Uses 7 a day") && scene.Pacer.Rate == 5 && ChosenSpeed() == "speed-1", $"Esc goes back to the page, and the clock goes on, not at {scene.Pacer.Rate}");
        await Press(Key.B);
        await Press(Key.P);
        Expect(scene.Pacer.Rate == 0, "P does not start the clock under the sheet");
        await Press(Key.Escape);
        Expect(scene.Pacer.Rate == 0, "but it is paused afterwards");

        // Once, from another port, in steps.
        await Press(Key.B);
        await Use("cargo-once");
        await Use("cargo-good");
        await Look("cargo-2-goods");
        await Use("cargo-good-supplies");
        Expect(!Has("cargo-good-choices") && scene.FocusKey() == "cargo-good", "a choice closes its list and leaves the focus on the field");
        await Use("cargo-from");
        await Look("cargo-2-senders");
        await Use("cargo-from-st-13");
        await Press(Key.Plus);
        await Press(Key.Minus);
        await Press(Key.Minus);
        while (AmountOf() < 10) await Press(Key.Plus);
        Expect(IsOff("cargo-give") && Says("More than may still leave the port today."), "ten are too many for one day, and the button is off");
        await Look("cargo-3-refused");
        // A list over the sheet, and back.
        await Press(Key.N);
        Expect(TextOf("close-panel") == "Back" && Has("list") && Has("cargo-give"), "Esc closes the list first, and the sheet does not promise it");
        await Press(Key.Escape);
        await Use("cargo-less-one");
        Expect(AmountOf() == 9 && !IsOff("cargo-give") && Says("It lands on Day ") && Says(" then has supplies for "), "nine can be sent, and the sheet says what it would do");
        await Look("cargo-3-once");
        await Press(Key.N);
        await Use("cargo-give");
        Expect(!Has("list") && !Has("cargo-give") && Says("Uses 7 a day") && NewsText().StartsWith("Ordered. ", StringComparison.Ordinal), $"the order is given and the page is back, not {NewsText()}");
        scene.Step(1);
        await Frames(2);
        Expect(Says("One cargo from Harbour 13: Supplies 9 t."), "a minute later it is on its way");
        await Press(Key.B);
        Expect(AmountOf() == 10 && Has("cargo-daily") && TextOf("cargo-daily")[0] == '●', "the sheet is filled in anew the next time");
        await Press(Key.Escape);

        // Every day.
        await (byKeyboard ? Press(Key.S) : Use("order-SendCargo"));
        Expect(Has("cargo-give") && TextsOf("cargo-from").Contains(LongName, StringComparison.Ordinal), "S sends from here");
        // Its neighbour on the way there.
        await Use("cargo-to");
        await Use("cargo-to-st-4");
        Expect(Says("What Harbour 4 has is not known."), "a port abroad says nothing of its stores");
        await Use("cargo-daily");
        while (AmountOf() > 1) await Use("cargo-less-one");
        await Use("cargo-give");
        scene.Step(1);
        await (byKeyboard ? Press(Key.O) : Use("orders-button"));
        Expect(Has("window") && All().Any(x => Patch.KeyOf(x)?.StartsWith("daily-change-", StringComparison.Ordinal) == true) && Says("Done   Supplies 9 t from Harbour 13"), "O lists what goes every day and what was given");
        await Look("cargo-4-orders");
        await Use(DailyKey("change"));
        Expect(!Has("cargo-from") && !Has("cargo-once"), "only the amount of a shipment changes, or there would be a second one");
        await Press(Key.Plus);
        Expect(Says(" go there every day now. This takes their place."), "a change says what it takes the place of");
        while (AmountOf() > 2) await Use("cargo-less-one");
        await Use("cargo-give");
        Expect(Has("window") && Says("Changes to ") && IsOff(DailyKey("end")), "after a change the list is back and says what waits");
        scene.Step(1);
        await Frames(2);
        await Use(DailyKey("end"));
        Expect(Says("Ends in the next minute. What is at sea still lands."), "an end is told");
        scene.Step(1);
        await Frames(2);
        Expect(Says("Nothing is sent every day."), "and then nothing is sent");
        await CloseTop();

        // A press on the map chooses the other end. Signs of a large world overlap.
        if (!byKeyboard)
        {
            await Press(Key.Escape);
            scene.Follow(new(Place.Station, "st-3", ""));
            await Press(Key.B);
            // One of hers that no sheet covers and that stands farthest from its neighbours.
            var free = scene.Run!.Map.Stations.Where(x => x.IsYours && x.Id is not ("st-3" or "st-13") && Map.View.Free.Grow(-20).HasPoint(PixelOf(x.Id)))
                .MaxBy(x => Map.Ports.Ports.Keys.Where(y => y != x.Id).Min(y => PixelOf(y).DistanceTo(PixelOf(x.Id))))!;
            await Tap(Map.GetGlobalRect().Position + PixelOf(free.Id));
            Expect(Has("cargo-give") && TextsOf("cargo-from").Contains(free.Name, StringComparison.Ordinal), $"a press on {free.Name} makes it the sender, not {TextsOf("cargo-from")}");
            await Press(Key.Escape);
        }
        await SaveAndResume();
    }

    private async Task SaveAndResume()
    {
        var store = (CheckStore)scene.Store;
        await Use("menu");
        Expect(Says("Leave this run?") && Says("This run was never saved.") && Has("save-leave"), "leaving asks, because time has passed");
        await Look("cargo-5-leave");
        await Press(Key.Escape);
        store.IsBroken = true;
        await Use("save");
        Expect(NewsText().StartsWith("Not saved.", StringComparison.Ordinal), "a failure is told");
        await Use("menu");
        await Use("save-leave");
        Expect(scene.Run is not null && NewsText().StartsWith("Not saved.", StringComparison.Ordinal), "and nobody leaves on a save that failed");
        store.IsBroken = false;
        await Press(Key.S, command: true);
        Expect(scene.Watch!.HasUnsaved == false, "the keys of saving save");
        // As a label shows it, whose line never breaks inside a time.
        string Clock() => Convoy.Find<Label>(scene, "clock")!.Text;
        var (first, sum) = (Clock(), scene.Watch.CargoOrders.Given.Count);
        await Use("menu");
        Expect(Has("scenario-resume") && Says($"Saved at {first}."), "then nothing is asked, and the first page has the saved minute");
        await Look("cargo-6-resume");
        await Use("scenario-resume");
        Expect(Clock() == first && scene.Watch!.CargoOrders.Given.Count == sum && scene.Pacer.Rate == 0, "it goes on where it was, paused");
        scene.Step(SimTime.MinutesPerDay);
        await Use("menu");
        await Use("save-leave");
        Expect(Has("scenario-resume") && !Says($"Saved at {first}."), "Save and leave does both");
        // The last one is damaged. The one before it is offered.
        var slot = Path.GetFileName(Directory.GetFiles(folder, "own-*").Where(x => !x.Contains("previous", StringComparison.Ordinal)).OrderByDescending(File.GetLastWriteTimeUtc).First());
        File.WriteAllBytes(Path.Combine(folder, slot), [1, 2, 3]);
        scene.GoToStart();
        await Frames(2);
        Expect(TextOf("scenario-resume") == "Resume the save before it" && Says($"The save before it is from {first}."), "a damaged save gives way to the one before it");
        await Look("cargo-6-damaged");
        await Use("scenario-resume");
        Expect(Clock() == first, "which opens");
        scene.Step(1);
        await Press(Key.S, command: true);
        Expect(!Has("dialog") && !scene.Watch!.HasUnsaved, "the same run goes on without a question");
        await NewRunAsks(Clock());

        // At the fastest speed last, for what follows.
        await Press(Key.Key4);
        await Use("speed-0");
        await Use("menu");
        if (Has("leave")) await Use("leave");
        foreach (var file in Directory.GetFiles(folder, "own-*")) File.Delete(file);
    }

    /// <summary>A new run asks once before it takes the place of the save of another.</summary>
    private async Task NewRunAsks(string saved)
    {
        var store = (CheckStore)scene.Store;
        async Task Anew()
        {
            await Use("menu");
            if (Has("leave")) await Use("leave");
            Expect(TextOf("scenario-open") == "Start your scenario anew" && Says($"Saved at {saved}."), "the save is still there, and the button says that it does not go on");
            await Use("scenario-open");
            scene.Step(1);
        }
        await Anew();
        await Press(Key.S, command: true);
        Expect(Says("Replace your save?") && Says(saved) && scene.FocusKey() == "save-keep", "the keys of saving ask, and Enter alone keeps the old save");
        await Look("cargo-7-replace");
        await Press(Key.Escape);
        Expect(!Has("dialog") && scene.Watch!.HasUnsaved, "Esc saves nothing");
        await Use("menu");
        Expect(Says("Your save of another run is kept."), "leaving tells the two runs apart");
        await Use("save-leave");
        Expect(Says("Replace your save?") && scene.Run is not null, "so does Save and leave");
        await Use("save-keep");
        Expect(scene.Run is not null && scene.Watch!.HasUnsaved, "which then does not leave");
        await Anew();
        await Use("save");
        store.IsBroken = true;
        await Use("save-replace");
        Expect(NewsText().StartsWith("Not saved.", StringComparison.Ordinal), "a failure is told after the question too");
        store.IsBroken = false;
        await Use("save");
        Expect(!Has("dialog") && !scene.Watch!.HasUnsaved, "it asks once and not again");
        await AndLeave();

        async Task AndLeave()
        {
            saved = Convoy.Find<Label>(scene, "clock")!.Text;
            await Anew();
            await Use("menu");
            await Use("save-leave");
            await Use("save-replace");
            Expect(scene.Run is null && Has("scenario-resume") && Says($"Saved at {saved}."), "after the yes, Save and leave does both");
            // Nothing there can be opened. That is no reason to replace it without a word.
            foreach (var file in Directory.GetFiles(folder, "own-*")) File.WriteAllBytes(file, [1, 2, 3]);
            scene.GoToStart();
            await Frames(2);
            Expect(IsOff("scenario-resume") && TextOf("scenario-open") == "Your scenario", "two damaged saves cannot be resumed");
            await Use("scenario-open");
            scene.Step(1);
            await Press(Key.S, command: true);
            Expect(Says("There is a save of another run. It cannot be opened now"), "a save that cannot be opened is not replaced without a question");
            await Use("save-replace");
            Expect(!Has("dialog") && !scene.Watch!.HasUnsaved, "after the yes it is saved");
        }
    }

    private long AmountOf() => long.Parse(Convoy.Find<Label>(scene, "cargo-amount")!.Text.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture);
    private string DailyKey(string what) => All().Select(Patch.KeyOf).First(x => x?.StartsWith($"daily-{what}-", StringComparison.Ordinal) == true)!;
    private string TextsOf(string key) => string.Join(' ', Convoy.All(Convoy.Find<Control>(scene, key)!).OfType<Label>().Select(x => x.Text));
    private Vector2 PixelOf(string port) => On(Map, Map.Ports.Ports[port]);
}
