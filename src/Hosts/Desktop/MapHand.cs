using Godot;

namespace Maritime.Desktop;

/// <summary>A map that the wheel, a drag, a pinch, the arrow keys, + and - move. A click or Enter asks what is there.</summary>
public abstract partial class MapHand : Control
{
    private const float StillClick = 5, Step = 60, Notch = 1.25f;
    private Vector2? pressed;
    private bool isDragging;

    /// <summary>A map that is always shown whole leaves the input to others.</summary>
    protected virtual bool IsStill => false;

    /// <summary>Nearer, or farther with a factor below 1. The place under the pointer stays under it.</summary>
    protected abstract void Zoom(float factor, Vector2 pointer);

    /// <summary>The map goes with the hand.</summary>
    protected abstract void Pan(Vector2 pixels);

    /// <summary>A click that was no drag.</summary>
    protected virtual void Pick(Vector2 at) { }

    /// <summary>Enter asks what lies in the middle, where the cross is, because without a mouse nothing can be pointed at.</summary>
    protected virtual void Ask() => Pick(Middle);

    /// <summary>Where the cross stands, and what + and - bring nearer.</summary>
    protected virtual Vector2 Middle => Size / 2;

    protected void DrawCross(Control on)
    {
        foreach (var arm in new[] { new Vector2(9, 0), new Vector2(0, 9) })
        {
            on.DrawLine(Middle - arm, Middle + arm, Look.Shore, 5);
            on.DrawLine(Middle - arm, Middle + arm, Look.Amber, 2);
        }
    }

    public override void _GuiInput(InputEvent input)
    {
        if (IsStill) return;
        switch (input)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                (pressed, isDragging) = (press.Position, false);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } release:
                if (pressed is not null && !isDragging) Pick(release.Position);
                pressed = null;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true } wheel:
                Zoom(Notch, wheel.Position);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true } wheel:
                Zoom(1 / Notch, wheel.Position);
                break;
            case InputEventMagnifyGesture pinch when pinch.Factor > 0:
                Zoom(pinch.Factor, pinch.Position);
                break;
            case InputEventPanGesture swipe:
                Pan(-swipe.Delta * 10);
                break;
            case InputEventMouseMotion move when pressed is { } from && move.ButtonMask.HasFlag(MouseButtonMask.Left):
                if (!isDragging && move.Position.DistanceTo(from) < StillClick) return;
                // The first step makes up for what was held back.
                Pan(isDragging ? move.Relative : move.Position - from);
                isDragging = true;
                break;
            case InputEventKey { Pressed: true } key when !key.IsCommandOrControlPressed() && !key.AltPressed && Move(key):
                break;
            default:
                return;
        }
        AcceptEvent();
        QueueRedraw();
    }

    private bool Move(InputEventKey key)
    {
        switch (key.Keycode)
        {
            case Key.Left: Pan(new(Step, 0)); return true;
            case Key.Right: Pan(new(-Step, 0)); return true;
            case Key.Up: Pan(new(0, Step)); return true;
            case Key.Down: Pan(new(0, -Step)); return true;
            case Key.Enter or Key.KpEnter when !key.Echo: Ask(); return true;
        }
        // By the sign, because its key lies elsewhere on other keyboards.
        if (key.Unicode is '+' or '=') Zoom(Notch, Middle);
        else if (key.Unicode is '-') Zoom(1 / Notch, Middle);
        else return false;
        return true;
    }
}
