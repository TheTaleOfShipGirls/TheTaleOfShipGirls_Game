using Godot;
using Maritime.Desk;
using static Maritime.Desktop.Look;

namespace Maritime.Desktop;

/// <summary>Cargo in a scenario of the player's own: the sheet for one order in the place of the page, and the window of what was ordered. See docs/plans/first-order.md.</summary>
public partial class Convoy
{
    private const string PickFrom = "from", PickTo = "to", PickGood = "good";
    private const int Step10 = 10;

    /// <summary>What is chosen on the sheet, and which sheet that is. It is filled in anew each time the sheet opens, because the need changes.</summary>
    private (Link Of, CargoDraft? Chosen)? cargo;
    /// <summary>The field whose choices are listed.</summary>
    private string? picking;
    /// <summary>The speed at which the clock goes on when the sheet closes. Null if none is open.</summary>
    private int? goesOnAt;

    private bool IsOrdering => screen == Screen.Run && view.Panel?.Place is Place.BringCargo or Place.SendCargo or Place.CargoOrder;

    /// <summary>Of a shipment that stands. For another way or good she gives another order.</summary>
    private bool IsChange => view.Panel?.Place == Place.CargoOrder;

    /// <summary>Esc would go back from the sheet, and not first from a list that was opened over it.</summary>
    private bool IsSheetOnTop => !earlier.TryPeek(out var before) || before.View.Panel != view.Panel;

    /// <summary>To what was there before the sheet, also if a list was opened meanwhile.</summary>
    private void LeaveCargo()
    {
        do Back();
        while (IsOrdering);
    }

    private CargoDraft? Draft
    {
        get
        {
            if (cargo is not { } open || open.Of != view.Panel) (cargo, picking) = ((view.Panel!, Fill(view.Panel!)), null);
            return cargo!.Value.Chosen;

            CargoDraft? Fill(Link link) => link.Place switch
            {
                Place.BringCargo => Watch!.CargoTo(link.Id),
                Place.SendCargo => Watch!.CargoFrom(link.Id),
                _ => Watch!.CargoOrders.Daily.FirstOrDefault(x => x.Key == link.Id)?.Change
            };
        }
    }

    /// <summary>The clock stands while an order is being made, and goes on as before when the sheet closes.</summary>
    private void HoldClock()
    {
        if (screen != Screen.Run) goesOnAt = null;
        else if (IsOrdering && goesOnAt is null) (goesOnAt, speed, Pacer.Rate) = (speed, 0, 0);
        else if (!IsOrdering && goesOnAt is { } before) (goesOnAt, speed, Pacer.Rate, cargo) = (null, before, Speeds[before].Rate, null);
    }

    /// <summary>B and S on the page of a port.</summary>
    private void OrderCargo(Place place)
    {
        if (view is { Panel: { Place: Place.Station } link, Window: null } && Run!.Panel(link.Place, link.Id) is { } page && page.Orders.FirstOrDefault(x => x.Place == place) is { } order) Follow(order);
    }

    /// <summary>A port that is pressed on the map. While an order is made it is the other end of the way.</summary>
    private void OpenPort(Link link)
    {
        if (!IsOrdering || link.Place != Place.Station || Draft is not { } draft)
        {
            Follow(link);
            return;
        }
        if (IsChange)
        {
            Answer("Only the amount changes here.");
            Refresh();
            return;
        }
        var sheet = Watch!.SheetOf(draft);
        var isSender = view.Panel!.Place != Place.SendCargo;
        if ((isSender ? sheet.From : sheet.To).FirstOrDefault(x => x.Id == link.Id) is { } option) Choose(option.Draft);
        else if (link.Id != (isSender ? draft.To : draft.From))
        {
            Answer(isSender ? $"{Run!.Map.Stations.First(x => x.Id == link.Id).Name} cannot send cargo there." : $"No way leads to {Run!.Map.Stations.First(x => x.Id == link.Id).Name}.");
            Refresh();
        }
    }

    private void Choose(CargoDraft draft)
    {
        var from = picking;
        (cargo, picking) = ((view.Panel!, draft), null);
        Refresh();
        if (from is not null) Focus($"cargo-{from}");
    }

    private void Change(long by)
    {
        if (Draft is not { } draft) return;
        // From 7 to 10, and from there in tens.
        var next = Math.Abs(by) == 1 ? draft.Amount + by : by > 0 ? (draft.Amount / Step10 + 1) * Step10 : (draft.Amount - 1) / Step10 * Step10;
        if (next >= 1) Choose(draft with { Amount = next });
    }

    private Control CargoView(float height)
    {
        if (Draft is not { } draft) return Beside(Sheet("panel", "Cargo", height, PanelWidth, Say("No port of yours can send cargo this way.")));
        var sheet = Watch!.SheetOf(draft);
        var form = new VBoxContainer().Wide();
        Field(PickFrom, "From", sheet.From);
        Field(PickTo, "To", sheet.To);
        Field(PickGood, "Goods", sheet.Goods);
        form.With(Say("Amount", "Quiet"),
            Row(Press("cargo-less", "−10", () => Change(-Step10), isOff: draft.Amount <= Step10), Press("cargo-less-one", "−1", () => Change(-1), isOff: draft.Amount <= 1),
                Middle(Say(sheet.Amount, "Heading", wraps: false).Keyed("cargo-amount")), Press("cargo-more-one", "+1", () => Change(1)), Press("cargo-more", "+10", () => Change(Step10))),
            IsChange ? null : Row(Kind("cargo-daily", "Every day", true), Kind("cargo-once", "Once", false)),
            sheet.Standing is null ? null : Say(sheet.Standing, "Quiet"),
            Say("What it would do", "Heading"),
            new VBoxContainer().Keyed("cargo-results").Wide().With(sheet.Refusal is { } no ? [Say(no, "Warning")] : sheet.Results.Select(x => Say(x))));
        // Below the part that scrolls, so that it is always in sight.
        var view = Sheet("panel", "Cargo", height - Target - Gap, PanelWidth, form);
        view.GetChild(0).AddChild(Press("cargo-give", draft.IsDaily ? "Send this every day" : "Send this once", () => GiveCargo(draft), isOff: sheet.Refusal is not null));
        return Beside(view);

        void Field(string key, string label, IReadOnlyList<CargoOption> options)
        {
            var isOpen = picking == key;
            var chosen = options.FirstOrDefault(x => x.IsChosen);
            form.AddChild(Say(label, "Quiet"));
            if (IsChange)
            {
                form.With(Say(chosen?.Name ?? ""), Say(chosen?.Text ?? "", "Quiet"));
                return;
            }
            form.AddChild(Item($"cargo-{key}", () =>
            {
                picking = isOpen ? null : key;
                Refresh();
            }, $"{(isOpen ? "▾" : "▸")} {chosen?.Name ?? "Choose"}", chosen?.Text));
            if (!isOpen) return;
            form.AddChild(new VBoxContainer().Keyed($"cargo-{key}-choices").Wide().With(options.Select(x =>
                Item($"cargo-{key}-{x.Id}", () => Choose(x.Draft), $"{(x.IsChosen ? "●" : "○")} {x.Name}", x.Text))));
        }

        Act Kind(string key, string text, bool isDaily) => Press(key, $"{(draft.IsDaily == isDaily ? "●" : "○")} {text}", () => Choose(draft with { IsDaily = isDaily }), draft.IsDaily == isDaily ? "Chosen" : "Button");

        static Label Middle(Label label)
        {
            label.HorizontalAlignment = HorizontalAlignment.Center;
            return label.Wide();
        }
    }

    private static Control Beside(Control sheet) => sheet.At(1, 0, 1, 0, -PanelWidth - Gap, ColumnTop, -Gap, ColumnTop);

    private void GiveCargo(CargoDraft draft)
    {
        var result = Watch!.Give(draft);
        if (!result.IsQueued)
        {
            // The sheet says why.
            Refresh();
            return;
        }
        LeaveCargo();
        // Names can be long, and the window of the orders has them.
        Answer($"Ordered. {(speed == 0 ? "It is carried out as soon as the clock runs." : "It is carried out in the next minute.")}");
        Refresh();
    }

    /// <summary>What was ordered, and what sails every day until it is ended.</summary>
    private List<Control> CargoOrdersView()
    {
        var orders = Watch!.CargoOrders;
        List<Control> content = [Say("Given", "Heading")];
        if (orders.Given.Count == 0) content.Add(Say("You have given no order yet. The page of a station has buttons for cargo.", "Quiet"));
        foreach (var x in orders.Given)
        {
            content.Add(Say($"{x.State}   {x.What}").Keyed($"given-{x.Key}"));
            content.Add(x.Why is null ? Say(x.Given, "Quiet") : Say($"{x.Given}. {x.Why}", "Warning"));
        }
        content.Add(Say("Every day", "Heading"));
        if (orders.Daily.Count == 0) content.Add(Say("Nothing is sent every day.", "Quiet"));
        foreach (var from in orders.Daily.GroupBy(x => x.From))
        {
            content.Add(Say($"From {from.Key}", "Quiet"));
            foreach (var x in from)
            {
                content.Add(Row(Say(x.What).Wide(), Press($"daily-change-{x.Key}", "Change", () => Follow(new(Place.CargoOrder, x.Key, ""))), Press($"daily-end-{x.Key}", "End", () => EndCargo(x), isOff: x.Waits is not null)));
                if (x.Waits is not null) content.Add(Say(x.Waits, "Quiet"));
            }
        }
        return content;
    }

    private void EndCargo(DailyCargo daily)
    {
        var result = Watch!.End(daily.Change);
        if (result.IsQueued) Answer($"Ends in the next minute: {daily.What}. What is at sea still lands.");
        else Answer($"It was not ended. Nothing changed. ({result.Rejection})", isFailure: true);
        Refresh();
    }
}
