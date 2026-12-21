namespace Kovaram.Ui.Widgets;

internal sealed class AnimatedValue
{
    private static readonly HashSet<AnimatedValue> Animations = [];
    private static readonly System.Windows.Forms.Timer Clock = new() { Interval = 16 };
    private readonly Control _owner;
    private readonly double _speed;
    private double _target;

    static AnimatedValue()
    {
        Clock.Tick += (_, _) =>
        {
            Animations.RemoveWhere(animation => animation.Step());
            if (Animations.Count == 0) Clock.Stop();
        };
    }

    public AnimatedValue(Control owner, double value, double speed)
    {
        _owner = owner;
        Value = _target = value;
        _speed = speed;
    }

    public double Value { get; private set; }

    public void AnimateTo(double target)
    {
        _target = target;
        Animations.Add(this);
        Clock.Start();
    }

    private bool Step()
    {
        if (_owner.IsDisposed) return true;
        Value += (_target - Value) * _speed;
        if (Math.Abs(_target - Value) < .01) Value = _target;
        _owner.Invalidate();
        return Value == _target;
    }
}
