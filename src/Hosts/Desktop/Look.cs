using System.Text.RegularExpressions;
using Godot;

namespace Maritime.Desktop;

/// <summary>Colours, sizes and the small builders every screen uses.</summary>
internal static partial class Look
{
    public const int Body = 14, Small = 12, OnRail = 11, HeadSize = 16, TitleSize = 20, Target = 32;
    public static readonly Color Water = new("d5e2e6"), Coast = new("3d525c"), Degrees = new("3d525c21"), Bar = new("12303f"), Paper = new("fbf8ef"), Ink = new("14262f"), Faded = new("4a5c65"),
        Blue = new("0b5680"), Light = new("f1efe6"), Haze = new("56717d"), Amber = new("ffd166"), Warn = new("8a2f12"), Alarm = new("fbe3c8");
    /// <summary>The player's own, and what she has chosen. No nation has this colour.</summary>
    public static readonly Color Mine = new("a3195b");
    /// <summary>Around the letters of a name on the map, so that it can be read on any land.</summary>
    public static readonly Color Halo = new("eeeee2");
    /// <summary>How far two colours stand apart: 1 for the same, 21 for black and white.</summary>
    public static double Ratio(Color one, Color other)
    {
        var (a, b) = (one.SrgbToLinear().Luminance, other.SrgbToLinear().Luminance);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>The edge of every panel and field.</summary>
    private static readonly Color Edge = new("7d8b92"), Rule = new("d8d2c0");

    public static Theme Theme()
    {
        var theme = new Theme { DefaultFontSize = Body };
        theme.SetColor("font_color", "Label", Ink);
        theme.SetConstant("line_spacing", "Label", 1);
        Text(theme, "Title", TitleSize, Ink);
        Text(theme, "Heading", HeadSize, Ink);
        Text(theme, "Quiet", Small, Faded);
        Text(theme, "Warning", Body, Warn);
        Text(theme, "Clock", HeadSize, Light);
        Text(theme, "Initials", 40, Faded);
        Text(theme, "OnDark", Body, Light);
        Text(theme, "Mono", Body, Ink);
        theme.SetFont("font", "Mono", new SystemFont { FontNames = ["Menlo", "Consolas", "DejaVu Sans Mono", "Liberation Mono", "monospace"] });

        Button(theme, "Button", new("ffffff"), Blue, Blue, 1);
        Button(theme, "Chosen", new("d5e8f3"), Blue, Blue, 3);
        Button(theme, "Row", new("fffdf8"), Ink, Rule, 1);
        Button(theme, "Dark", new("1c3f50"), Light, Haze, 1, Amber);
        Button(theme, "DarkChosen", Light, Bar, Light, 1, Amber);
        Button(theme, "RailButton", Bar, Light, Bar, 0, Amber);
        Button(theme, "RailChosen", Light, Bar, Light, 0, Amber);
        // The same two where they lie on the pale map.
        Button(theme, "Tool", Bar, Light, Bar, 1, Mine);
        Button(theme, "ToolChosen", Light, Bar, Bar, 2, Mine);
        foreach (var style in new[] { "Tool", "ToolChosen" }) ((StyleBoxFlat)theme.GetStylebox("focus", style)).SetExpandMarginAll(3);
        foreach (var style in new[] { "RailButton", "RailChosen" })
        {
            theme.SetFontSize("font_size", style, OnRail);
            theme.SetConstant("icon_max_width", style, 22);
            theme.SetConstant("h_separation", style, 0);
            foreach (var state in new[] { "normal", "hover", "pressed", "disabled" })
            {
                var box = theme.GetStylebox(state, style);
                (box.ContentMarginLeft, box.ContentMarginRight, box.ContentMarginTop, box.ContentMarginBottom) = (0, 0, 5, 3);
            }
        }
        Button(theme, "OnMap", Water, Ink, Water, 1, Mine);

        Box(theme, "Bar", Bar, Bar, 0, 8, 6, isRound: false);
        Box(theme, "Rail", Bar, Bar, 0, 2, 4, isRound: false);
        Box(theme, "Note", Bar, Bar, 0, 8, 6);
        Box(theme, "Sheet", Paper, Edge, 1, 14, 10, hasShadow: true);
        Box(theme, "Frame", new("efe9d9"), Edge, 1, 4, 4, isRound: false);
        Box(theme, "News", Alarm, Warn, 1, 10, 2, hasShadow: true);
        Box(theme, "Page", Paper, Paper, 0, 24, 16, isRound: false);
        var outline = Flat(Colors.Transparent, new Color("c2410c"), 3, 0, 0);
        outline.SetExpandMarginAll(6);
        theme.SetStylebox("focus", "Label", outline);
        theme.SetStylebox("focus", "ScrollContainer", Flat(Colors.Transparent, Blue, 3, 0, 0));
        theme.SetStylebox("read_only", "TextEdit", Flat(new("fffdf8"), new Color("74828a"), 1, 10, 8));
        theme.SetStylebox("focus", "TextEdit", Flat(Colors.Transparent, Blue, 3, 0, 0));
        theme.SetColor("font_readonly_color", "TextEdit", Ink);
        theme.SetConstant("separation", "VBoxContainer", 6);
        theme.SetConstant("separation", "HBoxContainer", 8);
        theme.SetConstant("h_separation", "HFlowContainer", 8);
        theme.SetConstant("v_separation", "HFlowContainer", 6);
        theme.SetConstant("h_separation", "GridContainer", 10);
        theme.SetConstant("v_separation", "GridContainer", 3);
        return theme;
    }

    public static Label Say(string text, string style = "Label", bool wraps = true)
    {
        var label = new Label { Text = Keep(text), ThemeTypeVariation = style, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        if (wraps) label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return label;
    }

    /// <summary>A line may not break inside a time.</summary>
    private static string Keep(string text) => Time().Replace(text, "Day\u00a0$1\u00a0·\u00a0$2");

    [GeneratedRegex(@"Day (\d+) · (\d\d:\d\d)")]
    private static partial Regex Time();

    /// <summary>A line of a list that can be opened. Its first text says what it is.</summary>
    public static RowAct Item(string key, Action act, string title, params IEnumerable<string?> more)
    {
        var row = RowAct.Of([Say(title), .. more.OfType<string>().Select(x => Say(x, "Quiet"))]).Keyed(key).Wide();
        (row.Do, row.ThemeTypeVariation) = (act, "Row");
        return row;
    }

    public static Act Press(string key, string text, Action act, string style = "Button", bool isOff = false, bool wraps = false)
    {
        var button = new Act { Text = text, Do = act, Disabled = isOff, ThemeTypeVariation = style, CustomMinimumSize = new(Target, Target) }.Keyed(key);
        if (!wraps) return button;
        button.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        button.Alignment = HorizontalAlignment.Left;
        button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return button;
    }

    /// <summary>Labels on the left, their texts beside them.</summary>
    public static GridContainer Fields(IEnumerable<Desk.Line> lines, int width = 84)
    {
        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        foreach (var line in lines)
        {
            var label = Say(line.Label, "Quiet", wraps: false);
            label.CustomMinimumSize = new(width, 24);
            label.VerticalAlignment = VerticalAlignment.Center;
            label.SizeFlagsHorizontal = Control.SizeFlags.Fill;
            label.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
            grid.AddChild(label);
            grid.AddChild(Say(line.Text));
        }
        return grid;
    }

    public static T With<T>(this T parent, params IEnumerable<Control?> children) where T : Control
    {
        foreach (var child in children) if (child is not null) parent.AddChild(child);
        return parent;
    }

    public static T Sized<T>(this T control, int size) where T : Control
    {
        control.AddThemeFontSizeOverride("font_size", size);
        return control;
    }

    public static T Wide<T>(this T control) where T : Control
    {
        control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return control;
    }

    /// <summary>Fix a control inside a parent that does not arrange its children.</summary>
    public static T At<T>(this T control, float left, float top, float right, float bottom, float x = 0, float y = 0, float toX = 0, float toY = 0) where T : Control
    {
        (control.AnchorLeft, control.AnchorTop, control.AnchorRight, control.AnchorBottom) = (left, top, right, bottom);
        (control.OffsetLeft, control.OffsetTop, control.OffsetRight, control.OffsetBottom) = (x, y, toX, toY);
        return control;
    }

    private static void Text(Theme theme, string style, int size, Color color)
    {
        theme.SetTypeVariation(style, "Label");
        theme.SetFontSize("font_size", style, size);
        theme.SetColor("font_color", style, color);
    }

    private static void Box(Theme theme, string style, Color fill, Color edge, int border, int x, int y, bool isRound = true, bool hasShadow = false)
    {
        theme.SetTypeVariation(style, "PanelContainer");
        var box = Flat(fill, edge, border, x, y);
        if (!isRound) box.SetCornerRadiusAll(0);
        if (hasShadow) (box.ShadowColor, box.ShadowSize, box.ShadowOffset) = (new(Ink, 0.28f), 6, new(0, 2));
        theme.SetStylebox("panel", style, box);
    }

    private static void Button(Theme theme, string style, Color fill, Color text, Color edge, int border, Color? focus = null)
    {
        if (style != "Button") theme.SetTypeVariation(style, "Button");
        theme.SetStylebox("normal", style, Flat(fill, edge, border, 8, 3));
        theme.SetStylebox("hover", style, Flat(fill.Lerp(edge, 0.12f), edge, Math.Max(border, 2), 8, 3));
        theme.SetStylebox("pressed", style, Flat(fill.Lerp(edge, 0.25f), edge, Math.Max(border, 2), 8, 3));
        theme.SetStylebox("disabled", style, Flat(fill, edge.Lerp(fill, 0.6f), 1, 8, 3));
        var outline = Flat(Colors.Transparent, focus ?? new Color("c2410c"), 3, 0, 0);
        outline.DrawCenter = false;
        theme.SetStylebox("focus", style, outline);
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color" }) theme.SetColor(state, style, text);
        theme.SetColor("font_disabled_color", style, text.Lerp(fill, 0.25f));
    }

    private static StyleBoxFlat Flat(Color fill, Color edge, int border, int x, int y)
    {
        var box = new StyleBoxFlat { BgColor = fill, BorderColor = edge, ContentMarginLeft = x, ContentMarginRight = x, ContentMarginTop = y, ContentMarginBottom = y };
        box.SetBorderWidthAll(border);
        box.SetCornerRadiusAll(3);
        return box;
    }
}
