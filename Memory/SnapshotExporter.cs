using System.Xml.Linq;

namespace Kovaram.Memory;

/// <summary>
/// Export XML lisible des données d'un instantané. Ce format est propre à KOVARAM
/// et n'est pas compatible avec les fichiers .RMP de RAMMap.
/// </summary>
public static class SnapshotExporter
{
    public static void Save(Snapshot snapshot, string path)
    {
        var root = new XElement("Kovaram",
            new XAttribute("version", "1"),
            new XAttribute("generated", snapshot.CapturedAt.ToString("O")),
            new XAttribute("elevated", snapshot.Elevated),
            new XAttribute("demo", snapshot.Pfn?.IsDemo ?? false));

        if (snapshot.MemoryStatus.Valid)
        {
            root.Add(new XElement("Memory",
                new XAttribute("totalBytes", snapshot.MemoryStatus.TotalPhys),
                new XAttribute("availableBytes", snapshot.MemoryStatus.AvailPhys),
                new XAttribute("loadPercent", snapshot.MemoryStatus.MemoryLoad)));
        }

        var lists = snapshot.EffectiveLists;
        root.Add(new XElement("MemoryLists",
            new XAttribute("zero", lists.Zero),
            new XAttribute("free", lists.Free),
            new XAttribute("standby", lists.Standby),
            new XAttribute("modified", lists.Modified),
            new XAttribute("modifiedNoWrite", lists.ModifiedNoWrite),
            new XAttribute("bad", lists.Bad)));

        var pfn = snapshot.Pfn;
        if (pfn is not null)
        {
            var uses = new XElement("UseCounts");
            for (int use = 0; use <= (int)PageUse.Reserved1; use++)
            {
                var node = new XElement("Use",
                    new XAttribute("name", PageNames.UseName(use)),
                    new XAttribute("total", pfn.UseCounts[use]));
                for (int list = 0; list < 8; list++)
                {
                    long count = pfn.PageUseCounts[use, list];
                    if (count != 0)
                    {
                        node.Add(new XElement("List",
                            new XAttribute("name", PageNames.ListName(list)),
                            new XAttribute("pages", count)));
                    }
                }
                uses.Add(node);
            }
            root.Add(uses);

            root.Add(new XElement("PhysicalRanges",
                snapshot.Ranges.Select(r => new XElement("Range",
                    new XAttribute("basePfn", r.BasePfn),
                    new XAttribute("pages", r.PageCount)))));

            root.Add(new XElement("FileSummary",
                pfn.FileStats.Values
                    .OrderByDescending(f => f.Total)
                    .Take(10000)
                    .Select(f => new XElement("File",
                        new XAttribute("name", f.Name),
                        new XAttribute("pages", f.Total)))));
        }

        root.Add(new XElement("Processes",
            snapshot.Processes
                .OrderByDescending(p => p.WorkingSetPrivateBytes)
                .Select(p => new XElement("Process",
                    new XAttribute("pid", p.Pid),
                    new XAttribute("name", p.Name),
                    new XAttribute("session", p.SessionId),
                    new XAttribute("threads", p.Threads),
                    new XAttribute("handles", p.Handles),
                    new XAttribute("workingSetPrivateBytes", p.WorkingSetPrivateBytes),
                    new XAttribute("workingSetBytes", p.WorkingSetBytes),
                    new XAttribute("privateBytes", p.PrivateBytes),
                    new XAttribute("virtualBytes", p.VirtualBytes)))));

        new XDocument(new XDeclaration("1.0", "utf-8", null), root).Save(path);
    }
}
