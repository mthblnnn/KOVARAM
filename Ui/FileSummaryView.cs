using Kovaram.Memory;

namespace Kovaram.Ui;

/// <summary>Onglet File Summary : pages en cache par fichier (pilote FileInfo).</summary>
public sealed class FileSummaryView : UserControl
{
    private static readonly PageList[] Columns =
    {
        PageList.Zero, PageList.Free, PageList.Standby, PageList.Modified,
        PageList.ModifiedNoWrite, PageList.Bad, PageList.Active, PageList.Transition,
    };

    private readonly GridView _view = new();

    /// <summary>Émis au double-clic sur un fichier (clé, nom affiché).</summary>
    public event Action<ulong, string>? FileActivated;

    public FileSummaryView()
    {
        Dock = DockStyle.Fill;
        Controls.Add(_view);
        BuildColumns();
        _view.Grid.CellDoubleClick += OnCellDoubleClick;
    }

    private void BuildColumns()
    {
        var grid = _view.Grid;
        grid.Columns.Add(UiTheme.TextColumn(L.T("Fichier", "File"), "", 380));
        grid.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        grid.Columns[0].FillWeight = 380;

        var total = UiTheme.TextColumn("Pages", "", 80, DataGridViewContentAlignment.MiddleRight, "N0");
        total.DefaultCellStyle.Font = new Font(UiTheme.BaseFont, FontStyle.Bold);
        grid.Columns.Add(total);

        foreach (var list in Columns)
        {
            var column = UiTheme.TextColumn(PageNames.ListName((int)list), "", 80,
                DataGridViewContentAlignment.MiddleRight, "N0");
            grid.Columns.Add(column);
        }

        foreach (DataGridViewColumn column in grid.Columns)
        {
            if (column.Index > 0)
                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        }
    }

    private void OnCellDoubleClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _view.Grid.Rows.Count)
            return;
        if (_view.Grid.Rows[e.RowIndex].Tag is FileStat stat)
            FileActivated?.Invoke(stat.Key, stat.Name);
    }

    public void Show(Snapshot snapshot)
    {
        var pfn = snapshot.Pfn;
        if (pfn is null)
        {
            _view.ShowMessage(
                L.T("Les pages de fichiers (métadonnées NTFS, cache de fichiers) nécessitent\n" +
                "la base PFN et le pilote FileInfo, accessibles uniquement en administrateur.",
                "File pages (NTFS metadata, file cache) need the PFN database\nand the FileInfo driver, available to administrators only."));
            return;
        }

        _view.ShowGrid();
        var stats = pfn.FileStats.Values
            .OrderByDescending(f => f.Total)
            .Take(5000)
            .ToArray();

        if (stats.Length == 0)
        {
            _view.ShowMessage(L.T("Aucune page de fichier mappé n'a été trouvée dans la base PFN.", "No mapped file page was found in the PFN database."));
            return;
        }

        string? note = snapshot.FileInfoError;
        if (note is null && pfn.IsDemo)
            note = L.T("Données de démonstration : chemins fictifs.", "Demo data: fictitious paths.");
        if (note is null)
            note = L.T($"{pfn.FileStats.Count:N0} fichier(s) distinct(s) ; affichage des 5 000 premiers. " +
                   "Double-cliquez sur un fichier pour voir ses pages. Noms résolus via le pilote FileInfo de Windows.",
                   $"{pfn.FileStats.Count:N0} distinct file(s); showing the first 5,000. " +
                   "Double-click a file to see its pages. Names resolved through the Windows FileInfo driver.");
        _view.SetNote(note);

        var grid = _view.Grid;
        grid.SuspendLayout();
        foreach (var stat in stats)
        {
            var cells = new object[Columns.Length + 2];
            cells[0] = stat.Name;
            cells[1] = stat.Total;
            for (int i = 0; i < Columns.Length; i++)
                cells[i + 2] = stat.ByList[(int)Columns[i]];
            int index = grid.Rows.Add(cells);
            grid.Rows[index].Tag = stat;
        }
        grid.ResumeLayout();
    }
}
