using System.Drawing.Drawing2D;

namespace Kovaram.Ui.Widgets;

/// <summary>Marque de l'application : pastille d'accent avec une puce mémoire stylisée.</summary>
public sealed class AppMark : Control
{
    public AppMark()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(28, 28);
        Margin = new Padding(0, 0, 10, 0);
        BackColor = Color.Transparent;
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? UiTheme.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (var path = UiTheme.RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), 7))
        using (var brush = new SolidBrush(UiTheme.Accent))
            g.FillPath(brush, path);

        int cx = Width / 2;
        int cy = Height / 2;
        var body = new Rectangle(cx - 5, cy - 5, 10, 10);
        using (var pen = new Pen(Color.White, 1.5f))
        using (var bodyPath = UiTheme.RoundedRect(body, 2))
            g.DrawPath(pen, bodyPath);

        using (var pen = new Pen(Color.White, 1.25f))
        {
            for (int i = -1; i <= 1; i++)
            {
                int x = cx + i * 3;
                g.DrawLine(pen, x, cy - 8, x, cy - 5);
                g.DrawLine(pen, x, cy + 5, x, cy + 8);
                int y = cy + i * 3;
                g.DrawLine(pen, cx - 8, y, cx - 5, y);
                g.DrawLine(pen, cx + 5, y, cx + 8, y);
            }
        }
    }
}
