using Kovaram.Interop;
using Kovaram.Memory;

namespace Kovaram.Ui;

/// <summary>Onglet Processes : mémoire de travail et mémoire privée par processus.</summary>
public sealed class ProcessesView : UserControl
{
    private readonly GridView _view = new();

    public ProcessesView()
    {
        Dock = DockStyle.Fill;
        Controls.Add(_view);
        BuildColumns();
    }

    private void BuildColumns()
    {
        var grid = _view.Grid;
        grid.Columns.AddRange(
            UiTheme.TextColumn(L.T("Processus", "Process"), "", 180),
            UiTheme.TextColumn("PID", "", 60, DataGridViewContentAlignment.MiddleRight, "N0"),
            UiTheme.TextColumn("Session", "", 60, DataGridViewContentAlignment.MiddleRight, "N0"),
            UiTheme.TextColumn("Threads", "", 60, DataGridViewContentAlignment.MiddleRight, "N0"),
            UiTheme.TextColumn("Handles", "", 70, DataGridViewContentAlignment.MiddleRight, "N0"),
            UiTheme.TextColumn(L.T("Privé WS", "Private WS"), "", 110, DataGridViewContentAlignment.MiddleRight),
            UiTheme.TextColumn("Working set", "", 110, DataGridViewContentAlignment.MiddleRight),
            UiTheme.TextColumn(L.T("Octets privés", "Private bytes"), "", 110, DataGridViewContentAlignment.MiddleRight),
            UiTheme.TextColumn(L.T("Virtuel", "Virtual"), "", 110, DataGridViewContentAlignment.MiddleRight),
            UiTheme.TextColumn(L.T("Pages PFN privées", "Private PFN pages"), "", 110, DataGridViewContentAlignment.MiddleRight, "N0"));

        grid.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        grid.Columns[0].FillWeight = 180;
        foreach (DataGridViewColumn column in grid.Columns)
        {
            if (column.Index > 0)
                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        }
    }

    public void Show(Snapshot snapshot)
    {
        var grid = _view.Grid;
        grid.Rows.Clear();

        var pfn = snapshot.Pfn;
        var rows = snapshot.Processes
            .OrderByDescending(p => p.WorkingSetPrivateBytes)
            .ThenBy(p => p.Pid)
            .Take(2000)
            .ToArray();

        if (rows.Length == 0)
        {
            _view.ShowMessage(L.T("Aucun processus retourné par NtQuerySystemInformation.", "No process returned by NtQuerySystemInformation."));
            return;
        }

        _view.ShowGrid();
        _view.SetNote(pfn is null
            ? L.T("Colonne « Pages PFN privées » indisponible sans élévation ; les autres valeurs proviennent de SystemProcessInformation.", "“Private PFN pages” column unavailable without elevation; other values come from SystemProcessInformation.")
            : pfn.IsDemo
                ? L.T("Données de démonstration pour la colonne PFN.", "Demo data for the PFN column.")
                : null);

        grid.SuspendLayout();
        foreach (var process in rows)
        {
            long privatePages = pfn?.ProcessPageCounts.GetValueOrDefault(process.Pid) ?? 0;
            int index = grid.Rows.Add(
                process.Name,
                process.Pid,
                process.SessionId,
                process.Threads,
                process.Handles,
                Nt.FormatBytes(process.WorkingSetPrivateBytes),
                Nt.FormatBytes(process.WorkingSetBytes),
                Nt.FormatBytes(process.PrivateBytes),
                Nt.FormatBytes(process.VirtualBytes),
                privatePages == 0 ? "—" : privatePages);
            grid.Rows[index].Tag = process;
        }
        grid.ResumeLayout();

        grid.ClearSelection();
        if (grid.Rows.Count > 0)
            grid.FirstDisplayedScrollingRowIndex = 0;
    }
}
