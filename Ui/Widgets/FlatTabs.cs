namespace Kovaram.Ui.Widgets;

/// <summary>
/// Onglets plats dessinés à la main : bande horizontale claire, indicateur d'accent
/// sous l'onglet actif. Remplace le TabControl natif (rendu 3D système).
/// </summary>
public sealed class FlatTabs : UserControl
{
    private readonly TableLayoutPanel _layout;
    private readonly FlowLayoutPanel _strip;
    private readonly Panel _content;
    private readonly List<TabEntry> _tabs = new();
    private int _selectedIndex = -1;

    private sealed class TabEntry
    {
        public required TabButton Button { get; init; }
        public required Control Page { get; init; }
    }

    public event EventHandler? SelectedIndexChanged;

    public FlatTabs()
    {
        Dock = DockStyle.Fill;
        BackColor = UiTheme.Surface;

        _layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = UiTheme.Surface,
        };
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _strip = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            BackColor = UiTheme.Surface,
            Padding = new Padding(6, 0, 6, 0),
            Margin = new Padding(0),
        };
        _strip.Paint += (_, e) =>
        {
            using var pen = new Pen(UiTheme.Border);
            e.Graphics.DrawLine(pen, 0, _strip.Height - 1, _strip.Width, _strip.Height - 1);
        };

        _content = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.WindowBack,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };

        _layout.Controls.Add(_strip, 0, 0);
        _layout.Controls.Add(_content, 0, 1);
        Controls.Add(_layout);
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (value < -1 || value >= _tabs.Count)
                return;
            if (_selectedIndex == value)
                return;
            _selectedIndex = value;
            for (int i = 0; i < _tabs.Count; i++)
            {
                _tabs[i].Button.Active = i == value;
                _tabs[i].Page.Visible = i == value;
            }
            if (value >= 0)
                _tabs[value].Page.BringToFront();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public Control? SelectedPage =>
        _selectedIndex >= 0 && _selectedIndex < _tabs.Count ? _tabs[_selectedIndex].Page : null;

    public int TabCount => _tabs.Count;

    public TabPageHandle AddPage(string title, Control page)
    {
        int index = _tabs.Count;
        var button = new TabButton(title) { Margin = new Padding(0) };
        button.Click += (_, _) => SelectedIndex = index;

        page.Dock = DockStyle.Fill;
        page.Visible = false;
        _content.Controls.Add(page);

        _tabs.Add(new TabEntry { Button = button, Page = page });
        _strip.Controls.Add(button);

        if (_selectedIndex < 0)
            SelectedIndex = 0;

        return new TabPageHandle(this, index);
    }

    public readonly struct TabPageHandle(FlatTabs owner, int index)
    {
        public int Index { get; } = index;
        public Control Page => owner._tabs[Index].Page;
        public string Title
        {
            get => owner._tabs[Index].Button.Text;
            set => owner._tabs[Index].Button.Text = value;
        }
    }

    /// <summary>Un onglet individuel : texte + indicateur d'accent.</summary>
    private sealed class TabButton : Control
    {
        private bool _active;
        private bool _hover;

        public TabButton(string text)
        {
            Text = text;
            Font = UiTheme.BaseFont;
            Height = 40;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            AdjustWidth();
        }

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Active
        {
            get => _active;
            set
            {
                if (_active == value) return;
                _active = value;
                Invalidate();
            }
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            AdjustWidth();
            Invalidate();
        }

        private void AdjustWidth()
        {
            var size = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, Height), TextFormatFlags.NoPadding);
            Width = size.Width + 26;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(UiTheme.Surface);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            var pill = new Rectangle(2, 7, Width - 4, Height - 14);
            if (_active)
            {
                using var path = UiTheme.RoundedRect(pill, 6);
                using var brush = new SolidBrush(UiTheme.AccentSoft);
                g.FillPath(brush, path);
            }
            else if (_hover)
            {
                using var path = UiTheme.RoundedRect(pill, 6);
                using var brush = new SolidBrush(UiTheme.SurfaceMuted);
                g.FillPath(brush, path);
            }

            TextRenderer.DrawText(g, Text, Font, ClientRectangle,
                _active ? UiTheme.Accent : _hover ? UiTheme.TextStrong : UiTheme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}
