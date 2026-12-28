using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;

namespace Cxbooks.UI;

/// <summary>A canvas that also knows dragging, the wheel and the double click.</summary>
internal sealed class MouseCanvas : CanvasControl, IMouseAwareControl
{
    private (int X, int Y)? _held;
    private bool _doubled;

    /// <summary>The mouse moved with the button down; by how many cells since the last time.</summary>
    public event Action<int, int, int, int>? Dragged;

    /// <summary>The wheel turned over a cell; true is up.</summary>
    public event Action<int, int, bool>? Wheeled;

    public event Action<int, int>? DoubleClicked;

    public new bool ProcessMouseEvent(MouseEventArgs args)
    {
        int x = args.Position.X, y = args.Position.Y;
        bool up = args.HasFlag(MouseFlags.WheeledUp);
        if (up || args.HasFlag(MouseFlags.WheeledDown))
        {
            Wheeled?.Invoke(x, y, up);
        }
        else if (args.HasFlag(MouseFlags.Button1Dragged))
        {
            if (_held is { } from && (x, y) != from) Dragged?.Invoke(x, y, x - from.X, y - from.Y);
            if (_held is not null) _held = (x, y);
        }
        else if (args.HasFlag(MouseFlags.Button1DoubleClicked))
        {
            (_held, _doubled) = ((x, y), true);
            DoubleClicked?.Invoke(x, y);
        }
        else if (args.HasFlag(MouseFlags.Button1Pressed))
        {
            // A held button is reported again and again, and is still the same press.
            _held ??= (x, y);
        }
        else
        {
            bool second = _doubled;
            if (args.HasFlag(MouseFlags.Button1Released)) (_held, _doubled) = (null, false);
            // The end of a double click is not one more click.
            if (!second || !args.HasFlag(MouseFlags.Button1Clicked)) return base.ProcessMouseEvent(args);
        }
        args.Handled = true;
        return true;
    }
}
