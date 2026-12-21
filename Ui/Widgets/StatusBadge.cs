namespace Kovaram.Ui.Widgets;

/// <summary>Étiquette de statut arrondie (badge), dimensionnée au texte.</summary>
public sealed class StatusBadge : Control
{
    private Color _badgeBack = UiTheme.SuccessSoft;
    private Color _badgeFore = UiTheme.Success;
    private Color _dotColor = UiTheme.Success;
    private bool _showDot = true;

    public StatusBadge()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Font = UiTheme.SmallFont;
        Height = 22;
        AutoSize = false;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color BadgeBack
    {
        get => _badgeBack;
        set { _badgeBack = value; Invalidate(); }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color BadgeFore
    {
        get => _badgeFore;
        set { _badgeFore = value; Invalidate(); }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color DotColor
    {
        get => _dotColor;
        set { _dotColor = value; Invalidate(); }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool ShowDot
    {
        get => _showDot;
        set { _showDot = value; Invalidate(); }
    }

    public void SetStyle(Color back, Color fore)
    {
        BadgeBack = back;
        BadgeFore = fore;
        DotColor = fore;
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        AdjustWidth();
        Invalidate();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        AdjustWidth();
    }

    private void AdjustWidth()
    {
        var size = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, Height), TextFormatFlags.NoPadding);
        int dot = ShowDot ? 16 : 0;
        Width = size.Width + dot + 16;
        Height = Math.Max(22, size.Height + 8);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? UiTheme.Surface);

        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        UiTheme.PaintRounded(g, bounds, _badgeBack, null, Height / 2);

        int x = 8;
        if (ShowDot)
        {
            using var dot = new SolidBrush(_dotColor);
            g.FillEllipse(dot, x, (Height - 6) / 2, 6, 6);
            x += 12;
        }

        TextRenderer.DrawText(g, Text, Font,
            new Rectangle(x, 0, Width - x - 8, Height), _badgeFore,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }
}
