using System.Windows.Input;

namespace ImoutoRebirth.Navigator.UserControls;

public class MouseWheelGesture : MouseGesture
{
    private WheelDirection Direction { get; set; }

    public static MouseWheelGesture Up { get; } = new() { Direction = WheelDirection.Up };

    public static MouseWheelGesture Down { get; } = new() { Direction = WheelDirection.Down };

    public static MouseWheelGesture CtrlUp { get; } = new(ModifierKeys.Control) { Direction = WheelDirection.Up };

    public static MouseWheelGesture CtrlDown { get; } = new(ModifierKeys.Control) { Direction = WheelDirection.Down };

    public static MouseWheelGesture AltUp { get; } = new(ModifierKeys.Alt) { Direction = WheelDirection.Up };

    public static MouseWheelGesture AltDown { get; } = new(ModifierKeys.Alt) { Direction = WheelDirection.Down };

    public static MouseWheelGesture ShiftUp { get; } = new(ModifierKeys.Shift) { Direction = WheelDirection.Up };

    public static MouseWheelGesture ShiftDown{ get; } =new(ModifierKeys.Shift) { Direction = WheelDirection.Down };

    public MouseWheelGesture() : base(MouseAction.WheelClick)
    { }

    public MouseWheelGesture(ModifierKeys modifiers) : base(MouseAction.WheelClick, modifiers)
    { }

    public override bool Matches(object targetElement, InputEventArgs inputEventArgs)
    {
        if (!base.Matches(targetElement, inputEventArgs)
            || !(inputEventArgs is MouseWheelEventArgs)) 
            return false;

        var args = (MouseWheelEventArgs)inputEventArgs;

        switch (Direction)
        {
            case WheelDirection.None:
                return args.Delta == 0;
            case WheelDirection.Up:
                return args.Delta > 0;
            case WheelDirection.Down:
                return args.Delta < 0;
            default:
                return false;
        }
    }

    private enum WheelDirection
    {
        None,
        Up,
        Down,
    }
}
