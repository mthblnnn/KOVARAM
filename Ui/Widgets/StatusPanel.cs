namespace Kovaram.Ui.Widgets;

/// <summary>Barre d'état fine : fond blanc, bordure haute, trois zones séparées par des filets.</summary>
public sealed class StatusPanel : Panel
{
    private readonly Label _state;
    private readonly Label _info;
    private readonly Label _time;

    public StatusPanel()
    {
        Dock = DockStyle.Bottom;
        Height = 27;
        BackColor = UiTheme.Surface;
        Padding = new Padding(10, 0, 10, 0);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

        _state = new Label
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = UiTheme.SmallFont,
            ForeColor = UiTheme.Muted,
            Padding = new Padding(0, 0, 12, 0),
            Margin = new Padding(0),
        };

        _time = new Label
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            Font = UiTheme.SmallFont,
            ForeColor = UiTheme.Muted,
            Margin = new Padding(0),
        };

        _info = new Label
        {
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = UiTheme.SmallFont,
            ForeColor = UiTheme.Muted,
            AutoEllipsis = true,
            Margin = new Padding(8, 0, 8, 0),
        };

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 5,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = UiTheme.Surface,
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 1));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 1));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        table.Controls.Add(_state, 0, 0);
        table.Controls.Add(CreateSeparator(), 1, 0);
        table.Controls.Add(_info, 2, 0);
        table.Controls.Add(CreateSeparator(), 3, 0);
        table.Controls.Add(_time, 4, 0);
        Controls.Add(table);
    }

    private static Panel CreateSeparator() => new()
    {
        Dock = DockStyle.Fill,
        BackColor = UiTheme.Border,
        Margin = new Padding(0, 7, 0, 7),
    };

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string StateText
    {
        get => _state.Text;
        set => _state.Text = value;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color StateColor
    {
        get => _state.ForeColor;
        set => _state.ForeColor = value;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string InfoText
    {
        get => _info.Text;
        set => _info.Text = value;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color InfoColor
    {
        get => _info.ForeColor;
        set => _info.ForeColor = value;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string TimeText
    {
        get => _time.Text;
        set => _time.Text = value;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(UiTheme.Border);
        e.Graphics.DrawLine(pen, 0, 0, Width, 0);
    }
}
