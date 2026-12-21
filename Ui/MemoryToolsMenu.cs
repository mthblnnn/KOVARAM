using Kovaram.Memory;

namespace Kovaram.Ui;

internal static class MemoryToolsMenu
{
    public static ToolStripItem[] CreateItems(Func<EmptyKind, Task> run)
    {
        return Enum.GetValues<EmptyKind>().Select(kind =>
        {
            var item = new ToolStripMenuItem(MemoryActions.Name(kind))
            {
                ToolTipText = kind switch
                {
                    EmptyKind.WorkingSets => "Trim resident pages across applications and services.",
                    EmptyKind.SystemWorkingSet => "Trim the system file cache working set.",
                    EmptyKind.ModifiedPageList => "Write modified pages to their backing storage.",
                    EmptyKind.StandbyList => "Clear all standby cache priorities.",
                    EmptyKind.Priority0StandbyList => "Clear the lowest-priority standby cache.",
                    _ => "",
                },
            };
            item.Click += async (_, _) => await run(kind);
            return (ToolStripItem)item;
        }).ToArray();
    }
}
