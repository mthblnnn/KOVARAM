using Kovaram.Interop;
using Kovaram.Memory;

namespace Kovaram.Ui;

/// <summary>Onglet Physical Ranges : régions physiques valides et leurs trous.</summary>
public sealed class PhysicalRangesView : UserControl
{
    private readonly GridView _view = new();

    public PhysicalRangesView()
    {
        Dock = DockStyle.Fill;
        Controls.Add(_view);
        BuildColumns();
    }

    private void BuildColumns()
    {
        _view.Grid.Columns.AddRange(
            UiTheme.TextColumn(L.T("Début PFN", "Start PFN"), "", 110, DataGridViewContentAlignment.MiddleRight, "N0"),
            UiTheme.TextColumn(L.T("Fin PFN", "End PFN"), "", 110, DataGridViewContentAlignment.MiddleRight, "N0"),
            UiTheme.TextColumn("Pages", "", 110, DataGridViewContentAlignment.MiddleRight, "N0"),
            UiTheme.TextColumn(L.T("Taille", "Size"), "", 120, DataGridViewContentAlignment.MiddleRight),
            UiTheme.TextColumn(L.T("Adresse physique", "Physical address"), "", 160, DataGridViewContentAlignment.MiddleRight));

        _view.Grid.Columns[^1].DefaultCellStyle.Font = new Font("Consolas", UiTheme.BaseFont.Size);
    }

    public void Show(Snapshot snapshot)
    {
        var grid = _view.Grid;
        grid.Rows.Clear();

        if (snapshot.Ranges.Count == 0)
        {
            _view.ShowMessage(
                L.T("La liste des régions physiques provient de Superfetch et nécessite\nun processus administrateur.\n\n",
                    "The physical range list comes from Superfetch and needs\nan administrator process.\n\n") +
                (snapshot.RangesError is null ? "" : L.T("Détail : ", "Details: ") + snapshot.RangesError));
            return;
        }

        _view.ShowGrid();
        _view.SetNote(snapshot.RangesError);

        int pageSize = snapshot.Basic.PageSize > 0 ? snapshot.Basic.PageSize : 4096;
        ulong totalPages = 0;
        ulong largestEnd = 0;

        foreach (var range in snapshot.Ranges)
        {
            ulong end = range.BasePfn + range.PageCount;
            totalPages += range.PageCount;
            largestEnd = Math.Max(largestEnd, end);
            grid.Rows.Add(
                range.BasePfn,
                end,
                range.PageCount,
                Nt.FormatBytes(range.PageCount * (ulong)pageSize),
                $"0x{range.BasePfn << 12:X12}");
        }

        int index = grid.Rows.Add(
            "Total",
            largestEnd,
            totalPages,
            Nt.FormatBytes(totalPages * (ulong)pageSize),
            "");
        var row = grid.Rows[index];
        row.DefaultCellStyle.Font = new Font(UiTheme.BaseFont, FontStyle.Bold);
        row.DefaultCellStyle.BackColor = UiTheme.TotalRow;

        _view.SetNote(
            L.T($"{snapshot.Ranges.Count:N0} région(s) valide(s), {totalPages:N0} pages, dernier PFN observé 0x{largestEnd:X}. Les trous correspondent aux zones réservées au matériel/firmware.",
                $"{snapshot.Ranges.Count:N0} valid range(s), {totalPages:N0} pages, last PFN seen 0x{largestEnd:X}. Gaps are hardware/firmware reserved areas."));
    }
}
