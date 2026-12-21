namespace Kovaram.Ui.Widgets;

/// <summary>Rendu plat et clair des menus (MenuStrip et listes déroulantes).</summary>
public sealed class ModernMenuRenderer : ToolStripProfessionalRenderer
{
    public ModernMenuRenderer() : base(new ModernColorTable())
    {
        RoundedEdges = false;
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        e.Graphics.Clear(UiTheme.Surface);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        if (e.ToolStrip is ToolStripDropDown)
        {
            using var pen = new Pen(UiTheme.Border);
            var r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            e.Graphics.DrawRectangle(pen, r);
        }
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        var item = e.Item;
        if (!item.Selected && !item.Pressed)
            return;

        bool topLevel = !item.IsOnDropDown;
        var bounds = topLevel
            ? new Rectangle(3, 3, item.Width - 6, item.Height - 6)
            : new Rectangle(4, 1, item.Width - 8, item.Height - 2);

        using var path = UiTheme.RoundedRect(bounds, 5);
        using var brush = new SolidBrush(topLevel && !item.Pressed ? UiTheme.AccentSoft : UiTheme.SurfaceMuted);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        e.Graphics.FillPath(brush, path);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.ToolStrip is MenuStrip
            ? (e.Item.Selected ? UiTheme.Accent : UiTheme.TextStrong)
            : e.Item.Enabled ? UiTheme.Text : UiTheme.Muted;
        base.OnRenderItemText(e);
    }

    private sealed class ModernColorTable : ProfessionalColorTable
    {
        public override Color MenuStripGradientBegin => UiTheme.Surface;
        public override Color MenuStripGradientEnd => UiTheme.Surface;
        public override Color MenuItemSelected => UiTheme.AccentSoft;
        public override Color MenuItemSelectedGradientBegin => UiTheme.AccentSoft;
        public override Color MenuItemSelectedGradientEnd => UiTheme.AccentSoft;
        public override Color MenuItemPressedGradientBegin => UiTheme.SurfaceMuted;
        public override Color MenuItemPressedGradientEnd => UiTheme.SurfaceMuted;
        public override Color MenuItemBorder => UiTheme.AccentSoft;
        public override Color ToolStripDropDownBackground => UiTheme.Surface;
        public override Color ImageMarginGradientBegin => UiTheme.Surface;
        public override Color ImageMarginGradientMiddle => UiTheme.Surface;
        public override Color ImageMarginGradientEnd => UiTheme.Surface;
        public override Color MenuBorder => UiTheme.Border;
        public override Color SeparatorDark => UiTheme.Border;
        public override Color SeparatorLight => UiTheme.Border;
    }
}
