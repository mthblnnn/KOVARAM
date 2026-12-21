using Kovaram.Memory;

namespace Kovaram.Ui;

/// <summary>Onglet Use Counts : pages par type d'utilisation et par liste.</summary>
public sealed class UseCountsView : UserControl
{
    private static readonly PageList[] Columns =
    {
        PageList.Zero, PageList.Free, PageList.Standby, PageList.Modified,
        PageList.ModifiedNoWrite, PageList.Bad, PageList.Active, PageList.Transition,
    };

    private readonly GridView _view = new();

    public UseCountsView()
    {
        Dock = DockStyle.Fill;
        Controls.Add(_view);
        BuildColumns();
    }

    private void BuildColumns()
    {
        _view.Grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = L.T("Utilisation", "Usage"),
            FillWeight = 190,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleLeft },
        });

        foreach (var list in Columns)
        {
            var column = UiTheme.TextColumn(PageNames.ListName((int)list), "", 82,
                DataGridViewContentAlignment.MiddleRight, "N0");
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
            _view.Grid.Columns.Add(column);
        }

        var total = UiTheme.TextColumn("Total", "", 95, DataGridViewContentAlignment.MiddleRight, "N0");
        total.SortMode = DataGridViewColumnSortMode.NotSortable;
        total.DefaultCellStyle.Font = new Font(UiTheme.BaseFont, FontStyle.Bold);
        _view.Grid.Columns.Add(total);
    }

    public void Show(Snapshot snapshot)
    {
        var pfn = snapshot.Pfn;
        if (pfn is null)
        {
            _view.SetNote(null);
            _view.ShowMessage(
                L.T("Les compteurs d'utilisation par page nécessitent la lecture de la base PFN,\n" +
                "réservée aux processus élevés (NtQuerySystemInformation / Superfetch).\n\n" +
                "Relancez KOVARAM en administrateur ou consultez « Affichage > Données de démonstration ».",
                "Per-page usage counts need the PFN database,\nwhich is reserved to elevated processes (NtQuerySystemInformation / Superfetch).\n\n" +
                "Restart KOVARAM as administrator or open “View > Demo data”."));
            return;
        }

        _view.ShowGrid();
        _view.SetNote(snapshot.PfnError is null
            ? null
            : L.T("Lecture PFN partielle : ", "Partial PFN read: ") + snapshot.PfnError);

        var grid = _view.Grid;
        grid.Rows.Clear();

        int pageSize = snapshot.Basic.PageSize > 0 ? snapshot.Basic.PageSize : 4096;
        long grandTotal = 0;

        for (int use = 0; use <= (int)PageUse.Reserved1; use++)
        {
            long rowTotal = 0;
            var cells = new object[Columns.Length + 2];
            cells[0] = PageNames.UseName(use);
            for (int i = 0; i < Columns.Length; i++)
            {
                long count = pfn.PageUseCounts[use, (int)Columns[i]];
                cells[i + 1] = count;
                rowTotal += count;
            }
            cells[^1] = rowTotal;
            grandTotal += rowTotal;

            int index = grid.Rows.Add(cells);
            var row = grid.Rows[index];
            var color = PageNames.UseColors[use];
            row.Cells[0].Style.BackColor = color;
            row.Cells[0].Style.ForeColor = UiTheme.ContrastText(color);
            row.Cells[^1].Style.Font = new Font(UiTheme.BaseFont, FontStyle.Bold);
            row.Tag = use;
        }

        var totals = new object[Columns.Length + 2];
        totals[0] = "Total";
        for (int i = 0; i < Columns.Length; i++)
        {
            long sum = 0;
            for (int use = 0; use <= (int)PageUse.Reserved1; use++)
                sum += pfn.PageUseCounts[use, (int)Columns[i]];
            totals[i + 1] = sum;
        }
        totals[^1] = grandTotal;

        int totalIndex = grid.Rows.Add(totals);
        var totalRow = grid.Rows[totalIndex];
        totalRow.DefaultCellStyle.Font = new Font(UiTheme.BaseFont, FontStyle.Bold);
        totalRow.DefaultCellStyle.BackColor = UiTheme.TotalRow;
        totalRow.Cells[0].Style.BackColor = UiTheme.TotalRowHeader;

        grid.ClearSelection();
        grid.FirstDisplayedScrollingRowIndex = 0;

        _view.SetNote(snapshot.PfnError ?? (pfn.IsDemo
            ? L.T("Données de démonstration : les nombres ne reflètent pas la mémoire réelle.", "Demo data: the numbers do not reflect real memory.")
            : L.T($"Base PFN : {pfn.Count:N0} pages de {pageSize} octets lues à {snapshot.CapturedAt:HH:mm:ss}.", $"PFN database: {pfn.Count:N0} pages of {pageSize} bytes read at {snapshot.CapturedAt:HH:mm:ss}.")));
    }
}
