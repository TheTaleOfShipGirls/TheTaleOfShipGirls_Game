using Godot;
using Maritime.Desk;
using static Maritime.Desktop.Look;

namespace Maritime.Desktop;

/// <summary>
/// The frame of a run: the map under everything, a bar, a rail, and a column at each side that lies on the map. The map is
/// never resized for them. See docs/plans/window-frame.md.
/// </summary>
public partial class Convoy
{
    internal const float BarHeight = 44, RailWidth = 56, Gap = 8, YoursWidth = 240, ListWidth = 352, PanelWidth = 340;
    /// <summary>For what comes next, before the names in the bar get any.</summary>
    private const float LeastNext = 220;
    /// <summary>Where the columns begin.</summary>
    internal const float ColumnLeft = RailWidth + Gap, ColumnTop = BarHeight + Gap;
    /// <summary>What lies on the map while a run goes on, by its key.</summary>
    private static readonly string[] OnMap = ["yours", "list", "inbox", "panel", "world-info", "news", "map-note"];

    /// <summary>Whether the leader's own stations, fleets and ships are listed while nothing else takes their place.</summary>
    private bool showsYours = true;
    /// <summary>Where the sheets on the map were when names were last placed around them. The same object until one changes.</summary>
    private Box[] covers = [];
    /// <summary>What the list was made from. It is not written again before one of these changes.</summary>
    private (MapScreen Map, string? Row, float Height)? yours;

    private bool HasYours => showsYours && !view.HasSide && view.Window is null;
    private float LeftEnd => view.HasSide ? ColumnLeft + ListWidth : HasYours ? ColumnLeft + YoursWidth : RailWidth;
    private float RightEnd => Size.X - (view.Panel is null ? 0 : PanelWidth + Gap);

    /// <summary>The part of the map that no column covers, however long it is.</summary>
    private Rect2 FreePart => new(LeftEnd + Gap, ColumnTop, Math.Max(1, RightEnd - LeftEnd - 2 * Gap), Math.Max(1, Size.Y - ColumnTop - Gap));

    /// <summary>For a drawing that has no world to fill the window with.</summary>
    private Rect2 Region => new(LeftEnd, BarHeight, Math.Max(1, RightEnd - LeftEnd), Math.Max(1, Size.Y - BarHeight));

    private Control RunPage()
    {
        var hasNews = urgent.Count > 0 || news is not null;
        var height = Size.Y - ColumnTop - Gap;
        var page = new Control().Keyed("page").At(0, 0, 1, 1).With(showsWorld ? WorldView() : MapView(), showsColours ? ColoursBox() : null, Rail(),
            view.HasInbox ? InboxView(height) : view.List is { } kind ? ListView(kind, height) : HasYours ? YoursView(height) : null, PanelView(height),
            view.Window is { } window ? WindowView(window, ColumnTop + (hasNews ? NewsHeight + Gap : 0)) : null, hasNews ? NewsLine() : null, Bar());
        if (dialog != Dialog.None) page.FocusBehaviorRecursive = FocusBehaviorRecursiveEnum.Disabled;
        return page;
    }

    /// <summary>A sheet is as tall as what it holds, which is known only once it was laid out.</summary>
    private bool HasNewCovers()
    {
        if (!LiesOnWorld || Find<Sea>(this, "sea") is not { } sea) return false;
        var now = OnMap.Select(x => sea.GetParent().GetChildren().Concat(sea.GetChildren()).OfType<Control>().FirstOrDefault(y => Patch.KeyOf(y) == x)).OfType<Control>()
            .Select(x => x.GetGlobalRect()).Select(x => new Box(x.Position.X, x.Position.Y, x.Size.X, x.Size.Y)).ToArray();
        if (now.SequenceEqual(covers)) return false;
        covers = now;
        return true;
    }

    // The bar

    private Control Bar()
    {
        var bar = Run!.Top;
        List<Control?> right =
        [
            Fixed(Say(bar.Clock, "Clock", wraps: false).Keyed("clock"), 124), SpeedStrip(),
            !CanSave ? null : Hint(Press("save", "Save", () => SaveThen(), "Dark"), $"Save ({(OS.GetName() == "macOS" ? "Cmd" : "Ctrl")}+S)"),
            Press("menu", "Menu", LeaveRun, "Dark")
        ];
        List<Act?> figures =
        [
            bar.Figures.Stores is { } stores ? Press("supplied", stores.OfStations, () => OpenYours(ListKind.Stations), "Dark") : null,
            bar.Figures.Stores is { } sends ? Press("sailed", sends.OfShipments, () => ToggleList(ListKind.Cargo), "Dark") : null,
            Press("ships", bar.Figures.OfShips, () => OpenYours(ListKind.Ships), "Dark"),
            Desk is { IsFinished: true } ? Press("compare-now", "The run is finished. Compare runs", ShowComparison, "Dark")
                : bar.Next is null ? null : Press(NextKey(bar.NextLink!), bar.Next, () => Follow(bar.NextLink!), "Dark")
        ];
        // A player's own names can be longer than the bar has room for, and so can what comes next. Each keeps its beginning.
        var next = bar.Next is null || Desk is { IsFinished: true } ? null : figures[^1];
        var others = figures.Concat(right).OfType<Control>().ToList();
        var left = Size.X - 2 * Gap - others.Where(x => x != next).Sum(Width) - (others.Count + 2) * Gap;
        var least = next is null ? 0 : Math.Min(Width(next), LeastNext);
        left -= least;
        var (you, here) = (Press("you", bar.Nation, () => ToggleList(ListKind.Nation), "Dark"), Press("here", bar.Port, () => Follow(bar.HereLink!), "Dark", isOff: bar.HereLink is null));
        var (first, second) = (Width(you), Width(here));
        var half = Math.Max(Target, left / 2);
        if (first + second > left) (first, second) = first <= half ? (first, left - first) : second <= half ? (left - second, second) : (half, half);
        if (next is not null) Short(next, next.Text, Math.Min(Width(next), least + Math.Max(0, left - first - second)));
        Short(you, bar.You, first);
        Short(here, bar.Here, second);
        return new PanelContainer { ThemeTypeVariation = "Bar" }.Keyed("bar").At(0, 0, 1, 0, toY: BarHeight).With(Row([you, here, .. figures, new Control().Wide(), .. right]));

        float Width(Control control) => control is Act act ? Math.Max((float)Needs(act.Text, Body).Width, act.CustomMinimumSize.X)
            : control is HBoxContainer ? control.GetChildren().OfType<Control>().Sum(Width) : control.CustomMinimumSize.X;
    }

    /// <summary>The pointer and a screen reader get all of it.</summary>
    private static void Short(Act button, string whole, float width)
    {
        (button.ClipText, button.TextOverrunBehavior) = (true, TextServer.OverrunBehavior.TrimEllipsis);
        button.CustomMinimumSize = new(width, button.CustomMinimumSize.Y);
        Hint(button, whole).AccessibilityName = whole;
    }

    private static Act Hint(Act button, string text)
    {
        button.TooltipText = text;
        return button;
    }

    private HBoxContainer SpeedStrip()
    {
        var strip = Row(Enumerable.Range(0, SpeedCount).Select(index => Hint(Press($"speed-{index}", index == 0 && speed == 0 ? "Paused" : Speeds[index].Name,
            () => SetSpeed(index), index == speed ? "DarkChosen" : "Dark", isOff: index > 0 && Run!.IsFinished), $"{Speeds[index].Name} ({(index == 0 ? "P" : $"{index}")})")));
        strip.AddThemeConstantOverride("separation", 0);
        // So that nothing moves when the clock is stopped.
        strip.GetChild<Act>(0).CustomMinimumSize = new((float)Needs("Paused", Body).Width, Target);
        return strip;
    }

    // The rail

    private PanelContainer Rail()
    {
        var top = Run!.Top;
        var rail = new VBoxContainer().With(
            Sign("yours-button", "Yours", "Q", RailSign.Yours, ToggleYours, HasYours),
            Run.HasCargo ? Sign("list-Cargo", "Reports", "C", RailSign.Reports, () => ToggleList(ListKind.Cargo), view.List == ListKind.Cargo) : null,
            Desk is null ? null : Sign("inbox-button", top.NewItems > 0 ? $"Inbox {top.NewItems}" : "Inbox", "I", RailSign.Inbox, ToggleInbox, view.HasInbox),
            Desk is null && !Run.HasCargo ? null : Sign("orders-button", "Orders", "O", RailSign.Orders, () => Toggle(Window.Orders), view.Window == Window.Orders),
            Desk is null ? null : Sign("promises-button", "Promises", "R", RailSign.Promises, () => Toggle(Window.Promises), view.Window == Window.Promises),
            Desk is null ? null : Sign("journal-button", "Journal", "J", RailSign.Journal, () => Toggle(Window.Journal), view.Window == Window.Journal),
            Sign("list-Nation", "Nations", "N", RailSign.Nations, () => ToggleList(ListKind.Nation), view.List == ListKind.Nation));
        rail.AddThemeConstantOverride("separation", 2);
        return new PanelContainer { ThemeTypeVariation = "Rail" }.Keyed("rail").At(0, 0, 0, 1, 0, BarHeight, RailWidth, 0).With(rail);

        static Act Sign(string key, string word, string by, string sign, Action act, bool isChosen)
        {
            var button = Hint(Press(key, word, act, isChosen ? "RailChosen" : "RailButton"), $"{word} ({by})");
            (button.Icon, button.IconAlignment, button.VerticalIconAlignment) = (RailSign.Of(sign, isChosen), HorizontalAlignment.Center, VerticalAlignment.Top);
            button.CustomMinimumSize = new(52, 52);
            return button;
        }
    }

    // Yours

    private void ToggleYours()
    {
        if (view.HasSide || view.Window is not null) OpenYours(ListKind.Stations);
        else
        {
            showsYours = !showsYours;
            Refresh();
            Focus(showsYours ? FirstOf(ListKind.Stations) : "yours-button");
        }
    }

    /// <summary>The list of what is hers, at one of its parts.</summary>
    private void OpenYours(ListKind part)
    {
        showsYours = true;
        // A window can hold a choice, and Esc goes back to it. A list only makes room.
        if (view.Window is not null) Go(view with { HasInbox = false, List = null, Window = null, Id = "" });
        else if (view.HasSide) CloseSheet(view.HasInbox ? "inbox" : "list");
        else Refresh();
        Focus(FirstOf(part));
    }

    private string? FirstOf(ListKind part) => RowsOfHers(part) is [var first, ..] ? $"row-{first.Id}" : "yours-button";

    private IReadOnlyList<ListRow> RowsOfHers(ListKind part)
    {
        if (part != ListKind.Stations) return Run!.List(part);
        var own = Run!.Map.Stations.Where(x => x.IsYours).Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        return [.. Run.List(part).Where(x => own.Contains(x.Id))];
    }

    private Control YoursView(float height)
    {
        // In a scenario the map is the same object until something changes, and writing the list anew would take most of a picture.
        if (yours == (Run!.Map, openRow, height) && Find<Control>(this, "yours") is not null) return new Kept().Keyed("yours");
        yours = (Run.Map, openRow, height);
        var list = new VBoxContainer().Wide();
        foreach (var (part, key) in new[] { (ListKind.Stations, "T"), (ListKind.Fleets, "F"), (ListKind.Ships, "H") })
        {
            var rows = RowsOfHers(part);
            list.AddChild(Say($"{part} ({key}) · {rows.Count}", "Heading").Keyed($"part-{part}"));
            if (rows.Count == 0) list.AddChild(Say("None.", "Quiet"));
            AddRows(list, rows);
        }
        return Sheet("yours", "Yours", height, YoursWidth, list).At(0, 0, 0, 0, ColumnLeft, ColumnTop, ColumnLeft + YoursWidth, ColumnTop);
    }

    /// <summary>One line each. A press opens what can be done with it, in its place.</summary>
    private void AddRows(VBoxContainer list, IReadOnlyList<ListRow> rows)
    {
        foreach (var row in rows)
        {
            var isOpen = openRow == row.Id;
            list.AddChild(Item($"row-{row.Id}", () =>
            {
                openRow = isOpen ? null : row.Id;
                Refresh();
            }, $"{(isOpen ? "▾" : "▸")} {row.Title}", row.Text));
            if (!isOpen) continue;
            list.AddChild(new VBoxContainer().Keyed($"acts-{row.Id}").Wide().With(row.Actions.Select((x, index) =>
                Press($"act-{row.Id}-{index}", x.Label, () => Follow(x.Link!), isOff: x.Link is null, wraps: true))));
            foreach (var action in row.Actions.Where(x => x.Why is not null)) list.AddChild(Say(action.Why!, "Quiet"));
        }
    }
}

/// <summary>Stands for a part of the screen that is shown already and stays as it is.</summary>
public partial class Kept : Control;

/// <summary>The pictures on the rail: simple lines, drawn for this program.</summary>
internal static class RailSign
{
    public const string Yours = """<path d="M5 21V3M5 4h13l-3.5 4L18 12H5"/>""",
        Reports = """<path d="M5 3h10l4 4v14H5zM8 10h8M8 14h8M8 18h5"/>""",
        Inbox = """<path d="M3 6h18v13H3zM3 7l9 7 9-7"/>""",
        Orders = """<path d="M4 12h15M13 6l6 6-6 6"/>""",
        Promises = """<path d="M12 3l8 3v6c0 5-4 8-8 9-4-1-8-4-8-9V6zM8 12l3 3 5-6"/>""",
        Journal = """<path d="M12 6c-3-2-6-2-9-1v14c3-1 6-1 9 1 3-2 6-2 9-1V5c-3-1-6-1-9 1zM12 6v14"/>""",
        Nations = """<path d="M12 3a9 9 0 100 18 9 9 0 000-18zM3 12h18M12 3c-5 5-5 13 0 18M12 3c5 5 5 13 0 18"/>""";
    private static readonly Dictionary<(string, bool), Texture2D> Made = [];

    public static Texture2D Of(string lines, bool isChosen)
    {
        if (Made.TryGetValue((lines, isChosen), out var known)) return known;
        var image = new Image();
        // Larger than shown, so that it is sharp on a dense display.
        var color = (isChosen ? Look.Bar : Look.Light).ToHtml(false);
        var problem = image.LoadSvgFromString($"""<svg xmlns="http://www.w3.org/2000/svg" width="24" height="24" fill="none" stroke="#{color}" stroke-width="1.8" stroke-linejoin="round" stroke-linecap="round">{lines}</svg>""", 3);
        if (problem != Error.Ok) throw new InvalidOperationException($"A sign of the rail cannot be drawn: {problem}.");
        return Made[(lines, isChosen)] = ImageTexture.CreateFromImage(image);
    }
}
