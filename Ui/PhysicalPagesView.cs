using Kovaram.Memory;
using Kovaram.Ui.Widgets;

namespace Kovaram.Ui;

/// <summary>Onglet Physical Pages : carte colorée, zoom et infobulle.</summary>
public sealed class PhysicalPagesView : UserControl
{
    private readonly TableLayoutPanel _layout;
    private readonly CardPanel _legendCard;
    private readonly LegendStrip _legend;
    private readonly Label _scheme;
    private readonly ComboBox _zoom;
    private readonly Label _zoomLabel;
    private readonly CardPanel _mapCard;
    private readonly Panel _mapHost;
    private readonly PageMapControl _map;
    private readonly Label _empty;
    private readonly Label _hover;
    private readonly Label _summary;

    public PhysicalPagesView()
    {
        Dock = DockStyle.Fill;
        BackColor = UiTheme.WindowBack;
        Padding = new Padding(14, 10, 14, 12);

        _layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = UiTheme.WindowBack,
        };
        _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _legend = new LegendStrip(Enumerable.Range(0, 15)
            .Select(i => (PageNames.UseName(i), PageNames.UseColors[i])))
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 6, 180, 6),
        };

        _legendCard = new CardPanel
        {
            Dock = DockStyle.Fill,
            Height = 40,
            Margin = new Padding(0, 0, 0, 6),
        };
        _legendCard.Controls.Add(_legend);

        _zoomLabel = new Label
        {
            Text = "Zoom",
            AutoSize = true,
            Font = UiTheme.SmallFont,
            ForeColor = UiTheme.Muted,
            Margin = new Padding(8, 6, 6, 0),
        };
        _zoom = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 116,
            Font = UiTheme.BaseFont,
            FlatStyle = FlatStyle.Flat,
            BackColor = UiTheme.SurfaceMuted,
            ForeColor = UiTheme.TextStrong,
            Margin = new Padding(0, 4, 10, 0),
        };
        _zoom.Items.AddRange(new object[]
        {
            "Auto", "1 page/px", "2 pages/px", "4 pages/px", "8 pages/px",
            "16 pages/px", "32 pages/px", "64 pages/px", "256 pages/px",
        });
        _zoom.SelectedIndex = 0;
        _zoom.SelectedIndexChanged += (_, _) => ApplyZoom();

        var zoomPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = 175,
            AutoSize = false,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = UiTheme.Surface,
            Padding = new Padding(0),
        };
        zoomPanel.Controls.Add(_zoomLabel);
        zoomPanel.Controls.Add(_zoom);
        _legendCard.Controls.Add(zoomPanel);
        zoomPanel.BringToFront();

        _scheme = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Height = 22,
            Text = L.T("Couleur = type d'utilisation. Pages libres ou zéro : gris bleuté ; standby : teinte éclaircie ; bad : noir.", "Color = usage type. Free or zero pages: bluish grey; standby: lighter tint; bad: black."),
            ForeColor = UiTheme.Muted,
            Font = UiTheme.SmallFont,
            Padding = new Padding(2, 0, 6, 4),
            BackColor = UiTheme.WindowBack,
        };

        _mapHost = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface };
        _map = new PageMapControl { Dock = DockStyle.Fill };
        _mapHost.Controls.Add(_map);

        _empty = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = UiTheme.Surface,
            ForeColor = UiTheme.Muted,
            Font = new Font(UiTheme.BaseFont.FontFamily, 10F),
            Padding = new Padding(40),
            Text = L.T("La carte des pages physiques nécessite la base PFN (administrateur).", "The physical page map needs the PFN database (administrator)."),
        };
        _mapHost.Controls.Add(_empty);
        _empty.BringToFront();

        _hover = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 32,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(10, 0, 10, 0),
            BackColor = UiTheme.SurfaceMuted,
            ForeColor = UiTheme.Text,
            Font = new Font("Consolas", UiTheme.BaseFont.Size - 0.5F),
            Text = L.T("Survolez la carte pour identifier une page.", "Hover the map to identify a page."),
        };
        _map.HoverInfo += text => _hover.Text = string.IsNullOrEmpty(text)
            ? L.T("Survolez la carte pour identifier une page.", "Hover the map to identify a page.")
            : text;

        _summary = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 22,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(10, 0, 10, 2),
            BackColor = UiTheme.SurfaceMuted,
            ForeColor = UiTheme.Muted,
            Font = UiTheme.SmallFont,
        };

        var bottom = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 56,
            BackColor = UiTheme.SurfaceMuted,
        };
        bottom.Controls.Add(_summary);
        bottom.Controls.Add(_hover);

        _mapCard = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0) };
        _mapCard.Controls.Add(_mapHost);
        _mapCard.Controls.Add(bottom);

        _layout.Controls.Add(_legendCard, 0, 0);
        _layout.Controls.Add(_scheme, 0, 1);
        _layout.Controls.Add(_mapCard, 0, 2);
        Controls.Add(_layout);
    }

    private void ApplyZoom()
    {
        if (_zoom.SelectedIndex <= 0)
            _map.PagesPerPixel = 0;
        else
            _map.PagesPerPixel = _zoom.SelectedIndex switch
            {
                1 => 1,
                2 => 2,
                3 => 4,
                4 => 8,
                5 => 16,
                6 => 32,
                7 => 64,
                _ => 256,
            };
        _summary.Text = _map.Summary;
    }

    public void Show(Snapshot snapshot)
    {
        if (snapshot.Pfn is null)
        {
            _map.ClearData();
            _empty.Text =
                L.T("La carte des pages physiques nécessite la base PFN (administrateur).\n\n" +
                "Utilisez « Affichage > Données de démonstration » pour prévisualiser la carte.",
                "The physical page map needs the PFN database (administrator).\n\nUse “View > Demo data” to preview the map.");
            _empty.Visible = true;
            _empty.BringToFront();
            _map.Visible = false;
            _legend.Visible = false;
            _scheme.Visible = false;
            _zoom.Enabled = false;
            _hover.Text = "";
            _summary.Text = snapshot.PfnError is null ? "" : L.T("Détail : ", "Details: ") + snapshot.PfnError;
            return;
        }

        _map.Visible = true;
        _legend.Visible = true;
        _scheme.Visible = true;
        _zoom.Enabled = true;
        _empty.Visible = false;

        Cursor = Cursors.WaitCursor;
        try
        {
            _map.SetData(snapshot.Pfn, snapshot.Ranges);
            ApplyZoom();
            _summary.Text = _map.Summary + (snapshot.Pfn.IsDemo ? L.T(" · démonstration", " · demo") : "");
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }
}
