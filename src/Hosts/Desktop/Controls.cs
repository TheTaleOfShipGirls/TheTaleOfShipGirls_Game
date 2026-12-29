using Godot;

namespace Maritime.Desktop;

/// <summary>A button whose action can be exchanged while it stays on the screen.</summary>
public partial class Act : Button
{
    public Action? Do { get; set; }
    public override void _Pressed() => Do?.Invoke();
}

/// <summary>A button with several texts below each other. It is as high as they need.</summary>
public partial class RowAct : Act
{
    private const int Margin = 8, Edge = 3;
    private VBoxContainer texts = null!;

    public override void _Ready()
    {
        texts = GetChild<VBoxContainer>(0);
        texts.MinimumSizeChanged += Fit;
        Fit();
    }

    public static RowAct Of(params IEnumerable<Label> labels)
    {
        var texts = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore }.At(0, 0, 1, 1, Margin, Edge, -Margin, -Edge).With(labels);
        texts.AddThemeConstantOverride("separation", 0);
        foreach (var label in labels) label.MouseFilter = MouseFilterEnum.Ignore;
        return new RowAct().With(texts);
    }

    private void Fit() => CustomMinimumSize = new(0, Math.Max(Look.Target, texts.GetCombinedMinimumSize().Y + 2 * Edge));
}

/// <summary>A text that knows whether the engine has drawn it, whole and inside the window.</summary>
public partial class ProvenLabel : Label
{
    private string? drawn;

    public bool WasDrawn => Text != "" && drawn == Text;

    public override void _Draw()
    {
        var area = GetGlobalRect();
        if (area.HasArea() && area.Size.Y >= GetMinimumSize().Y && GetViewportRect().Encloses(area)) drawn = Text;
    }
}

/// <summary>As high as its content, up to a limit. Longer content scrolls with the wheel or the arrow keys.</summary>
public partial class Scroll : ScrollContainer
{
    private const int Step = 40;
    public float Highest { get; set; }

    public Scroll()
    {
        HorizontalScrollMode = ScrollMode.Disabled;
        // If the bar took its room only when needed, text would wrap anew and the height would never settle.
        VerticalScrollMode = ScrollMode.Reserve;
        FollowFocus = true;
        // The engine would also draw it around a button inside that has the focus. It has to say that the arrow keys scroll.
        FocusEntered += () => DrawFocusBorder = true;
        FocusExited += () => DrawFocusBorder = false;
    }

    public override void _Notification(int what)
    {
        if (what != NotificationSortChildren || GetChildCount() == 0) return;
        var needed = GetChild<Control>(0).GetCombinedMinimumSize().Y;
        CustomMinimumSize = new(CustomMinimumSize.X, Math.Min(needed, Highest));
        var had = HasFocus();
        FocusMode = needed > Highest ? FocusModeEnum.All : FocusModeEnum.None;
        if (!had || FocusMode == FocusModeEnum.All) return;
        // All of it is in sight now, so it cannot keep the focus.
        for (var parent = GetParent(); parent is not null; parent = parent.GetParent()) (parent as Convoy)?.FocusFirst();
    }

    public override void _GuiInput(InputEvent input)
    {
        if (!HasFocus()) return;
        var step = input.IsActionPressed("ui_down", true) ? Step : input.IsActionPressed("ui_up", true) ? -Step
            : input.IsActionPressed("ui_page_down", true) ? (int)Size.Y : input.IsActionPressed("ui_page_up", true) ? -(int)Size.Y : 0;
        if (step == 0) return;
        ScrollVertical += step;
        AcceptEvent();
    }
}

/// <summary>
/// Brings the controls on the screen in line with the ones wanted. Equal controls stay, so that focus, scrolling
/// and a click that has begun survive a running clock. See ADR-0008.
/// </summary>
internal static class Patch
{
    private const string KeyName = "key";

    public static T Keyed<T>(this T control, string key) where T : Control
    {
        control.SetMeta(KeyName, key);
        return control;
    }

    /// <summary>A text that can have the focus and does nothing with it.</summary>
    public static Label Focusable(this Label label, string key)
    {
        label.FocusMode = Control.FocusModeEnum.All;
        return label.Keyed(key);
    }

    public static string? KeyOf(Node control) => control.HasMeta(KeyName) ? control.GetMeta(KeyName).AsString() : null;

    public static void Children(Node shown, IReadOnlyList<Control> wanted)
    {
        for (var index = 0; index < wanted.Count; index++)
        {
            var next = wanted[index];
            var same = shown.GetChildren().Skip(index).OfType<Control>().FirstOrDefault(x => x.GetType() == next.GetType() && KeyOf(x) == KeyOf(next));
            if (same is null)
            {
                next.GetParent()?.RemoveChild(next);
                shown.AddChild(next);
                shown.MoveChild(next, index);
                continue;
            }
            if (same.GetIndex() != index) shown.MoveChild(same, index);
            if (next is Sea { IsAsShown: true })
            {
                next.Free();
                continue;
            }
            Copy(same, next);
            Children(same, [.. next.GetChildren().OfType<Control>()]);
            // What was taken over has left it already.
            next.Free();
        }
        foreach (var extra in shown.GetChildren().Skip(wanted.Count))
        {
            shown.RemoveChild(extra);
            extra.QueueFree();
        }
    }

    private static void Copy(Control shown, Control wanted)
    {
        if (shown.ThemeTypeVariation != wanted.ThemeTypeVariation) shown.ThemeTypeVariation = wanted.ThemeTypeVariation;
        shown.FocusBehaviorRecursive = wanted.FocusBehaviorRecursive;
        (shown.SizeFlagsHorizontal, shown.SizeFlagsVertical) = (wanted.SizeFlagsHorizontal, wanted.SizeFlagsVertical);
        // These two work out their own height. Overridden theme values are not compared, so they must never change.
        if (shown is Scroll) shown.CustomMinimumSize = new(wanted.CustomMinimumSize.X, shown.CustomMinimumSize.Y);
        else if (shown is not RowAct) shown.CustomMinimumSize = wanted.CustomMinimumSize;
        if (shown.GetParent() is not Container)
        {
            (shown.GrowHorizontal, shown.GrowVertical) = (wanted.GrowHorizontal, wanted.GrowVertical);
            foreach (var side in new[] { Side.Left, Side.Top, Side.Right, Side.Bottom })
            {
                shown.SetAnchor(side, wanted.GetAnchor(side), keepOffset: true);
                shown.SetOffset(side, wanted.GetOffset(side));
            }
        }
        switch (shown, wanted)
        {
            case (Scroll old, Scroll scroll):
                old.FollowFocus = scroll.FollowFocus;
                if (old.Highest != scroll.Highest)
                {
                    old.Highest = scroll.Highest;
                    old.QueueSort();
                }
                break;
            case (Act old, Act act):
                (old.Text, old.Disabled, old.Do, old.AccessibilityName, old.Flat, old.MouseFilter) = (act.Text, act.Disabled, act.Do, act.AccessibilityName, act.Flat, act.MouseFilter);
                (old.ClipText, old.TextOverrunBehavior, old.TooltipText) = (act.ClipText, act.TextOverrunBehavior, act.TooltipText);
                break;
            case (Label old, Label label):
                (old.Text, old.AutowrapMode, old.VerticalAlignment) = (label.Text, label.AutowrapMode, label.VerticalAlignment);
                break;
            case (WorldMap old, WorldMap map):
                old.Take(map);
                break;
            case (PictureFrame old, PictureFrame frame):
                old.Take(frame);
                break;
            case (NationSign old, NationSign sign):
                old.Nation = sign.Nation;
                break;
            case (Sea old, Sea sea):
                old.Show(sea.Map, sea.Ports, sea.Names, sea.Turn, sea.Open);
                break;
        }
    }
}
