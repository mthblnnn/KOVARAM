namespace Kovaram.Ui.Widgets;

/// <summary>Panneau arrondi avec bordure fine, utilisé comme carte de contenu.</summary>
public sealed class CardPanel : Panel
{
    public CardPanel()
    {
        BackColor = UiTheme.Surface;
        Padding = new Padding(1);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var path = UiTheme.RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), 8);
        using var pen = new Pen(UiTheme.Border);
        e.Graphics.DrawPath(pen, path);
    }
}
