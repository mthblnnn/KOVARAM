using System.Drawing.Drawing2D;

namespace Kovaram.Ui;

public sealed partial class MainForm
{
    private enum Glyph
    {
        None, Play, Pause, Stop, Previous, Next, History, Download, Cache, Cpu, Gpu, Discord, Instagram,
    }

    private static void DrawGlyph(Graphics g, Glyph glyph, RectangleF bounds, Color color)
    {
        var state = g.Save();
        g.TranslateTransform(bounds.X, bounds.Y);
        g.ScaleTransform(bounds.Width / 24, bounds.Height / 24);
        using var pen = new Pen(color, 1.65f)
            { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(color);

        switch (glyph)
        {
            case Glyph.Play:
                g.FillPolygon(fill, [new PointF(8, 5), new PointF(19, 12), new PointF(8, 19)]);
                break;
            case Glyph.Pause:
                g.DrawLine(pen, 9, 6, 9, 18);
                g.DrawLine(pen, 15, 6, 15, 18);
                break;
            case Glyph.Stop:
                using (var square = UiTheme.RoundedRect(new Rectangle(6, 6, 12, 12), 2))
                    g.DrawPath(pen, square);
                break;
            case Glyph.Previous:
                g.DrawLines(pen, [new PointF(15, 6), new PointF(9, 12), new PointF(15, 18)]);
                break;
            case Glyph.Next:
                g.DrawLines(pen, [new PointF(9, 6), new PointF(15, 12), new PointF(9, 18)]);
                break;
            case Glyph.History:
                using (var page = UiTheme.RoundedRect(new Rectangle(5, 3, 14, 18), 2))
                    g.DrawPath(pen, page);
                g.DrawLine(pen, 9, 9, 15, 9);
                g.DrawLine(pen, 9, 13, 15, 13);
                g.DrawLine(pen, 9, 17, 12, 17);
                break;
            case Glyph.Download:
                g.DrawLine(pen, 12, 3, 12, 15);
                g.DrawLines(pen, [new PointF(7, 10), new PointF(12, 15), new PointF(17, 10)]);
                g.DrawLines(pen, [new PointF(5, 17), new PointF(5, 21), new PointF(19, 21), new PointF(19, 17)]);
                break;
            case Glyph.Cache:
                g.DrawLine(pen, 19, 4, 12, 11);
                g.DrawPolygon(pen, [new PointF(12, 10), new PointF(15, 13), new PointF(10, 20), new PointF(4, 14)]);
                g.DrawLine(pen, 7, 17, 10, 14);
                break;
            case Glyph.Cpu:
                using (var chip = UiTheme.RoundedRect(new Rectangle(6, 6, 12, 12), 2))
                    g.DrawPath(pen, chip);
                g.DrawRectangle(pen, 10, 10, 4, 4);
                foreach (int pin in new[] { 9, 15 })
                {
                    g.DrawLine(pen, pin, 3, pin, 6);
                    g.DrawLine(pen, pin, 18, pin, 21);
                    g.DrawLine(pen, 3, pin, 6, pin);
                    g.DrawLine(pen, 18, pin, 21, pin);
                }
                break;
            case Glyph.Gpu:
                using (var board = UiTheme.RoundedRect(new Rectangle(3, 6, 18, 12), 2))
                    g.DrawPath(pen, board);
                g.DrawEllipse(pen, 6, 9, 6, 6);
                g.DrawLine(pen, 14, 10, 18, 10);
                g.DrawLine(pen, 14, 14, 18, 14);
                break;
            case Glyph.Discord:
                using (var controller = new GraphicsPath())
                {
                    controller.AddBezier(8, 6, 3, 7, 3, 10, 2.5f, 16);
                    controller.AddBezier(2.5f, 16, 5, 18, 6, 18, 8, 18);
                    controller.AddBezier(8, 18, 9, 15.5f, 15, 15.5f, 16, 18);
                    controller.AddBezier(16, 18, 18, 18, 19, 18, 21.5f, 16);
                    controller.AddBezier(21.5f, 16, 21, 10, 21, 7, 16, 6);
                    controller.AddBezier(16, 6, 14, 7.5f, 10, 7.5f, 8, 6);
                    controller.CloseFigure();
                    g.FillPath(fill, controller);
                    using var eyes = new SolidBrush(Color.FromArgb(29, 27, 55));
                    g.FillEllipse(eyes, 7, 10, 3, 4);
                    g.FillEllipse(eyes, 14, 10, 3, 4);
                }
                break;
            case Glyph.Instagram:
                using (var camera = UiTheme.RoundedRect(new Rectangle(3, 3, 18, 18), 5))
                    g.DrawPath(pen, camera);
                g.DrawEllipse(pen, 8, 8, 8, 8);
                g.FillEllipse(fill, 16, 6, 2.5f, 2.5f);
                break;
        }
        g.Restore(state);
    }

    private static void PaintContact(Graphics g, int x, Glyph glyph, string label, Color accent)
    {
        using var iconBack = UiTheme.RoundedRect(new Rectangle(x, 797, 35, 35), 10);
        using var fill = new SolidBrush(Color.FromArgb(28, accent));
        using var edge = new Pen(Color.FromArgb(53, accent));
        g.FillPath(fill, iconBack);
        g.DrawPath(edge, iconBack);
        DrawGlyph(g, glyph, new RectangleF(x + 8, 805, 19, 19), accent);
        Write(g, label, 11, FontStyle.Bold, Muted, x + 47, 797);
        Write(g, "mth.blnn", 16, FontStyle.Bold, Ink, x + 46, 810);
    }
}
