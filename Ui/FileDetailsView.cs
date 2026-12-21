using Kovaram.Memory;
using Kovaram.Ui.Widgets;

namespace Kovaram.Ui;

/// <summary>Onglet File Details : une ligne par page adossée à un fichier.</summary>
public sealed class FileDetailsView : UserControl
{
    private readonly GridView _view = new(virtualMode: true);
    private readonly Panel _filterBar;
    private readonly Label _filterLabel;
    private readonly ModernButton _clearFilter;
    private PfnSnapshot? _pfn;
    private Snapshot? _snapshot;
    private int[] _indices = Array.Empty<int>();
    private ulong? _filterKey;
    private string? _filterName;

    public FileDetailsView()
    {
        Dock = DockStyle.Fill;
        BackColor = UiTheme.WindowBack;

        _filterLabel = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = UiTheme.SmallFont,
            ForeColor = UiTheme.Accent,
            AutoEllipsis = true,
        };
        _clearFilter = new ModernButton
        {
            Text = L.T("Tout afficher", "Show all"),
            Variant = ButtonVariant.Subtle,
            Height = 24,
            Dock = DockStyle.Right,
            Width = 110,
        };
        _clearFilter.Click += (_, _) =>
        {
            if (_snapshot is not null)
                Show(_snapshot);
        };

        _filterBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 30,
            BackColor = UiTheme.WindowBack,
            Padding = new Padding(15, 2, 13, 2),
            Visible = false,
        };
        _filterBar.Controls.Add(_filterLabel);
        _filterBar.Controls.Add(_clearFilter);

        Controls.Add(_view);
        Controls.Add(_filterBar);
        BuildColumns();

        _view.Grid.CellValueNeeded += OnCellValueNeeded;
    }

    private void BuildColumns()
    {
        var grid = _view.Grid;
        grid.Columns.AddRange(
            UiTheme.TextColumn("PFN", "", 90, DataGridViewContentAlignment.MiddleRight, "N0"),
            UiTheme.TextColumn(L.T("Adresse physique", "Physical address"), "", 155, DataGridViewContentAlignment.MiddleRight),
            UiTheme.TextColumn(L.T("Liste", "List"), "", 100),
            UiTheme.TextColumn(L.T("Priorité", "Priority"), "", 100),
            UiTheme.TextColumn(L.T("Fichier", "File"), "", 360),
            UiTheme.TextColumn(L.T("Décalage", "Offset"), "", 110, DataGridViewContentAlignment.MiddleRight),
            UiTheme.TextColumn("Image", "", 60, DataGridViewContentAlignment.MiddleCenter));

        grid.Columns[0].SortMode = DataGridViewColumnSortMode.NotSortable;
        grid.Columns[1].SortMode = DataGridViewColumnSortMode.NotSortable;
        grid.Columns[1].DefaultCellStyle.Font = new Font("Consolas", UiTheme.BaseFont.Size);
        grid.Columns[4].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        grid.Columns[4].FillWeight = 360;

        foreach (DataGridViewColumn column in grid.Columns)
        {
            if (column.Index is not (1 or 4))
            {
                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
                column.SortMode = DataGridViewColumnSortMode.NotSortable;
            }
            else if (column.Index == 1)
            {
                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            }
        }
    }

    /// <summary>Affiche toutes les pages de fichiers, ou seulement celles d'une clé donnée.</summary>
    public void Show(Snapshot snapshot, ulong? filterKey = null, string? filterName = null)
    {
        var pfn = snapshot.Pfn;
        if (pfn is null)
        {
            _view.ShowMessage(
                L.T("Le détail des pages de fichiers nécessite la base PFN et le pilote FileInfo (administrateur).", "File page details need the PFN database and the FileInfo driver (administrator)."));
            return;
        }

        _snapshot = snapshot;
        _pfn = pfn;
        _filterKey = filterKey;
        _filterName = filterName;

        _indices = pfn.GetMappedFileIndices();
        if (filterKey is not null)
        {
            ulong wanted = filterKey.Value & ~1UL;
            _indices = Array.FindAll(_indices, i => (pfn.GetEntry(i).Key & ~1UL) == wanted);
        }

        _filterBar.Visible = filterKey is not null;
        if (filterKey is not null)
            _filterLabel.Text = L.T($"Filtré sur : {filterName}", $"Filtered on: {filterName}");

        if (_indices.Length == 0)
        {
            _view.ShowMessage(filterKey is null
                ? L.T("Aucune page de fichier mappé dans la base PFN.", "No mapped file page in the PFN database.")
                : L.T("Aucune page trouvée pour ce fichier dans la base PFN.", "No page found for this file in the PFN database."));
            return;
        }

        _view.ShowGrid();
        var grid = _view.Grid;
        grid.RowCount = 0;
        grid.RowCount = _indices.Length;

        _view.SetNote(pfn.IsDemo
            ? L.T($"Démonstration : {_indices.Length:N0} lignes fictives.", $"Demo: {_indices.Length:N0} synthetic rows.")
            : L.T($"{_indices.Length:N0} page(s) de fichier mappé. Tri désactivé pour conserver les performances.", $"{_indices.Length:N0} mapped file page(s). Sorting disabled for performance."));
    }

    private void OnCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (_pfn is null || e.RowIndex < 0 || e.RowIndex >= _indices.Length)
            return;

        var entry = _pfn.GetEntry(_indices[e.RowIndex]);
        switch (e.ColumnIndex)
        {
            case 0:
                e.Value = entry.Pfn;
                break;
            case 1:
                e.Value = $"0x{entry.Pfn << 12:X12}";
                break;
            case 2:
                e.Value = PageNames.ListName(entry.List);
                break;
            case 3:
                e.Value = PageNames.PriorityName(entry.Priority);
                break;
            case 4:
                e.Value = _pfn.ResolveFile(entry.Key);
                break;
            case 5:
                e.Value = $"0x{entry.Offset:X}";
                break;
            case 6:
                e.Value = entry.Image ? L.T("Oui", "Yes") : "";
                break;
        }
    }
}
