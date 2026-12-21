using System.Drawing.Drawing2D;

namespace Kovaram.Ui.Widgets;

public enum ButtonVariant
{
    Primary,
    Secondary,
    Subtle,
    Danger,
}

/// <summary>Bouton plat arrondi, survol animé, dégradé pour la variante principale.</summary>
public sealed class ModernButton : Button
{
    private readonly AnimatedValue _hover;
    private bool _pressed;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public ButtonVariant Variant { get; set; } = ButtonVariant.Secondary;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int CornerRadius { get; set; } = 8;

    public ModernButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        Font = UiTheme.BaseFont;
        AutoSize = false;
        Height = 30;
        Padding = new Padding(14, 0, 14, 0);
        TabStop = true;
        BackColor = Color.Transparent;
        _hover = new AnimatedValue(this, 0, 0.25);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var text = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, Height), TextFormatFlags.NoPadding);
        return new Size(text.Width + Padding.Horizontal + 4, Math.Max(Height, text.Height + 10));
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover.AnimateTo(1);
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover.AnimateTo(0);
        _pressed = false;
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _pressed = true;
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        Invalidate();
        base.OnTextChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? UiTheme.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        double h = _hover.Value;
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        if (_pressed)
            bounds.Inflate(-1, -1);
        using var path = UiTheme.RoundedRect(bounds, CornerRadius);
        Color fore;

        if (!Enabled)
        {
            using var b = new SolidBrush(UiTheme.SurfaceMuted);
            g.FillPath(b, path);
            fore = UiTheme.Disabled;
        }
        else if (Variant == ButtonVariant.Primary)
        {
            var c1 = UiTheme.Blend(UiTheme.Accent, UiTheme.AccentHover, h);
            var c2 = UiTheme.Blend(Color.FromArgb(0x63, 0x66, 0xF1), UiTheme.Accent2, h * 0.6);
            using var b = new LinearGradientBrush(bounds, c1, c2, LinearGradientMode.Horizontal);
            g.FillPath(b, path);
            fore = Color.White;
        }
        else if (Variant == ButtonVariant.Danger)
        {
            using var b = new SolidBrush(UiTheme.Blend(UiTheme.DangerSoft, Color.FromArgb(0x55, 0x1E, 0x24), h));
            g.FillPath(b, path);
            using var pen = new Pen(UiTheme.Blend(Color.FromArgb(0x5A, 0x24, 0x2A), UiTheme.Danger, h * 0.7));
            g.DrawPath(pen, path);
            fore = UiTheme.Danger;
        }
        else if (Variant == ButtonVariant.Subtle)
        {
            using var b = new SolidBrush(Color.FromArgb((int)(255 * h), UiTheme.SurfaceRaised));
            g.FillPath(b, path);
            fore = UiTheme.Blend(UiTheme.Muted, UiTheme.TextStrong, h);
        }
        else
        {
            using var b = new SolidBrush(UiTheme.Blend(UiTheme.SurfaceMuted, UiTheme.SurfaceRaised, h));
            g.FillPath(b, path);
            using var pen = new Pen(UiTheme.Blend(UiTheme.BorderStrong, UiTheme.Accent, h * 0.8));
            g.DrawPath(pen, path);
            fore = UiTheme.TextStrong;
        }

        TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height), fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        if (Focused && ShowFocusCues)
        {
            var inner = Rectangle.Inflate(bounds, -3, -3);
            using var focus = UiTheme.RoundedRect(inner, Math.Max(0, CornerRadius - 2));
            using var pen = new Pen(Color.FromArgb(140, fore), 1);
            g.DrawPath(pen, focus);
        }
    }
}
