using Kovaram.Memory;

namespace Kovaram.Ui;

/// <summary>Onglet Priority Summary : pages par priorité et par liste.</summary>
public sealed class PrioritySummaryView : UserControl
{
    private static readonly PageList[] Columns =
    {
        PageList.Zero, PageList.Free, PageList.Standby, PageList.Modified,
        PageList.ModifiedNoWrite, PageList.Bad, PageList.Active, PageList.Transition,
    };

    private readonly GridView _view = new();

    public PrioritySummaryView()
    {
        Dock = DockStyle.Fill;
        Controls.Add(_view);
        BuildColumns();
    }

    private void BuildColumns()
    {
        var grid = _view.Grid;
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = L.T("Priorité", "Priority"),
            FillWeight = 140,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleLeft },
        });

        foreach (var list in Columns)
        {
            var column = UiTheme.TextColumn(PageNames.ListName((int)list), "", 82,
                DataGridViewContentAlignment.MiddleRight, "N0");
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.Columns.Add(column);
        }

        var standby = UiTheme.TextColumn(L.T("Standby (API listes)", "Standby (list API)"), "", 110,
            DataGridViewContentAlignment.MiddleRight, "N0");
        standby.SortMode = DataGridViewColumnSortMode.NotSortable;
        grid.Columns.Add(standby);

        var total = UiTheme.TextColumn("Total PFN", "", 95, DataGridViewContentAlignment.MiddleRight, "N0");
        total.SortMode = DataGridViewColumnSortMode.NotSortable;
        total.DefaultCellStyle.Font = new Font(UiTheme.BaseFont, FontStyle.Bold);
        grid.Columns.Add(total);
    }

    public void Show(Snapshot snapshot)
    {
        var grid = _view.Grid;
        grid.Rows.Clear();

        var pfn = snapshot.Pfn;
        var lists = snapshot.EffectiveLists;

        _view.ShowGrid();
        _view.SetNote(pfn is null
            ? L.T("Ventilation par liste indisponible sans administrateur ; seule la colonne « Standby (API listes) » provient de SystemMemoryListInformation.", "Per-list breakdown unavailable without administrator; only the “Standby (list API)” column comes from SystemMemoryListInformation.")
            : pfn.IsDemo
                ? L.T("Données de démonstration.", "Demo data.")
                : null);

        for (int priority = 0; priority < 8; priority++)
        {
            long rowTotal = 0;
            var cells = new object[Columns.Length + 3];
            cells[0] = PageNames.PriorityName(priority);
            for (int i = 0; i < Columns.Length; i++)
            {
                long count = pfn?.PriorityListCounts[priority, (int)Columns[i]] ?? 0;
                cells[i + 1] = count;
                rowTotal += count;
            }
            cells[^2] = lists.Valid ? lists.ByPriority[priority] : 0;
            cells[^1] = pfn is null ? 0 : rowTotal;

            int index = grid.Rows.Add(cells);
            var row = grid.Rows[index];
            if (priority >= 3 && priority <= 6)
                row.DefaultCellStyle.BackColor = UiTheme.GridAlternate;
            row.Cells[^1].Style.Font = new Font(UiTheme.BaseFont, FontStyle.Bold);
        }

        if (pfn is not null)
        {
            var totals = new object[Columns.Length + 3];
            totals[0] = "Total";
            for (int i = 0; i < Columns.Length; i++)
            {
                long sum = 0;
                for (int p = 0; p < 8; p++)
                    sum += pfn.PriorityListCounts[p, (int)Columns[i]];
                totals[i + 1] = sum;
            }
            long standbySum = 0;
            for (int p = 0; p < 8; p++) standbySum += lists.ByPriority[p];
            long pfnSum = 0;
            for (int p = 0; p < 8; p++)
                for (int i = 0; i < Columns.Length; i++)
                    pfnSum += pfn.PriorityListCounts[p, (int)Columns[i]];
            totals[^2] = standbySum;
            totals[^1] = pfnSum;

            int index = grid.Rows.Add(totals);
            var row = grid.Rows[index];
            row.DefaultCellStyle.Font = new Font(UiTheme.BaseFont, FontStyle.Bold);
            row.DefaultCellStyle.BackColor = UiTheme.TotalRow;
        }
    }
}
