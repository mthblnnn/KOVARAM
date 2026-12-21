using Kovaram.Memory;

namespace Kovaram.Ui;

/// <summary>Légende compacte qui s'enroule selon la largeur disponible.</summary>
public sealed class LegendStrip : Control
{
    private readonly (string Text, Color Color)[] _items;
    private const int RowHeight = 20;
    private const int Square = 11;

    public LegendStrip(IEnumerable<(string Text, Color Color)> items)
    {
        _items = items.ToArray();
        AutoSize = false;
        Dock = DockStyle.Fill;
        Margin = new Padding(0);
        Padding = new Padding(4, 2, 4, 2);
        Font = UiTheme.BaseFont;
        MinimumSize = new Size(0, RowHeight + 4);
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        int width = proposedSize.Width > 0 ? proposedSize.Width : 900;
        int rows = MeasureRows(width, out _);
        return new Size(width, rows * RowHeight + Padding.Vertical);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? UiTheme.Surface);
        int width = ClientSize.Width - Padding.Horizontal;
        int rows = MeasureRows(width, out var positions);
        int y = Padding.Top;

        for (int row = 0; row < rows; row++)
        {
            int x = Padding.Left;
            foreach (var (itemIndex, _) in positions[row])
            {
                var item = _items[itemIndex];
                using (var brush = new SolidBrush(item.Color))
                {
                    e.Graphics.FillRectangle(brush, x, y + (RowHeight - Square) / 2 - 2, Square, Square);
                }
                e.Graphics.DrawRectangle(Pens.Gray, x, y + (RowHeight - Square) / 2 - 2, Square, Square);
                var textSize = TextRenderer.MeasureText(item.Text, Font);
                TextRenderer.DrawText(e.Graphics, item.Text, Font,
                    new Point(x + Square + 4, y + (RowHeight - textSize.Height) / 2 - 1),
                    ForeColor, TextFormatFlags.NoPadding);
                x += Square + 8 + textSize.Width;
            }
            y += RowHeight;
        }
    }

    private int MeasureRows(int width, out List<List<(int Index, int X)>> positions)
    {
        positions = new List<List<(int, int)>> { new() };
        if (width <= 0) return 1;

        int x = 0;
        for (int i = 0; i < _items.Length; i++)
        {
            int itemWidth = Square + 8 + TextRenderer.MeasureText(_items[i].Text, Font).Width;
            if (x > 0 && x + itemWidth > width)
            {
                positions.Add(new List<(int, int)>());
                x = 0;
            }
            positions[^1].Add((i, x));
            x += itemWidth;
        }
        return Math.Max(1, positions.Count);
    }
}
