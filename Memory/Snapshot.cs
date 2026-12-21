using Kovaram.Interop;

namespace Kovaram.Memory;

/// <summary>Instantané cohérent de toutes les données affichées.</summary>
public sealed class Snapshot : IDisposable
{
    public bool Elevated { get; init; }
    public DateTime CapturedAt { get; init; } = DateTime.Now;
    public BasicInfo Basic { get; init; } = new();
    public MemoryLists Lists { get; init; } = new();
    public PerfInfo Perf { get; init; } = new();
    public MemoryStatus MemoryStatus { get; init; } = new();
    public IReadOnlyList<ProcessInfo> Processes { get; init; } = Array.Empty<ProcessInfo>();
    public IReadOnlyList<PrivProcess> PrivateSources { get; init; } = Array.Empty<PrivProcess>();
    public IReadOnlyList<PhysicalRange> Ranges { get; init; } = Array.Empty<PhysicalRange>();
    public PfnSnapshot? Pfn { get; init; }
    public string? PfnError { get; init; }
    public string? RangesError { get; init; }
    public string? PrivilegeError { get; init; }
    public string? FileInfoError { get; init; }
    public bool LoadedFromFile { get; init; }

    public MemoryLists EffectiveLists => Pfn?.Lists ?? Lists;
    public bool HasPfn => Pfn is not null;

    public static Snapshot Capture(IProgress<string>? progress = null)
    {
        bool elevated = Nt.IsElevated;
        progress?.Report("Informations système…");
        var basic = MemoryReader.QueryBasic();
        var lists = MemoryReader.QueryMemoryLists();
        var perf = MemoryReader.QueryPerformance();
        var mem = MemoryReader.QueryMemoryStatus();

        progress?.Report("Processus…");
        var processes = MemoryReader.QueryProcesses();

        string? privilegeError = null;
        if (elevated)
        {
            var (_, details) = Nt.EnableRequiredPrivileges();
            if (!string.IsNullOrEmpty(details)) privilegeError = details;
        }

        IReadOnlyList<PhysicalRange> ranges = Array.Empty<PhysicalRange>();
        string? rangesError = null;
        IReadOnlyList<PrivProcess> privateSources = Array.Empty<PrivProcess>();
        FileInfoMap files = new();
        string? fileInfoError = null;
        PfnSnapshot? pfn = null;
        string? pfnError = null;

        if (!elevated)
        {
            rangesError = "administrateur requis";
            pfnError = "administrateur requis";
            fileInfoError = "administrateur requis";
        }
        else
        {
            progress?.Report("Régions physiques…");
            ranges = MemoryReader.QueryPhysicalRanges(out rangesError);

            progress?.Report("Sources privées (Superfetch)…");
            privateSources = MemoryReader.QueryPrivateSources(out _);

            progress?.Report("Journal du pilote FileInfo…");
            files = MemoryReader.QueryFileInfo(out fileInfoError);

            progress?.Report($"Lecture de la base PFN ({FormatPageCount(ranges)} pages)…");
            pfn = MemoryReader.QueryPfn(basic, ranges, privateSources, files.Names, out pfnError);
            if (pfn is not null) fileInfoError = pfn.FileInfoError ?? fileInfoError;
        }

        return new Snapshot
        {
            Elevated = elevated,
            Basic = basic,
            Lists = lists,
            Perf = perf,
            MemoryStatus = mem,
            Processes = processes,
            PrivateSources = privateSources,
            Ranges = ranges,
            Pfn = pfn,
            PfnError = pfnError,
            RangesError = rangesError,
            PrivilegeError = privilegeError,
            FileInfoError = fileInfoError,
        };
    }

    public static Snapshot CreateDemo()
    {
        var pfn = PfnSnapshot.CreateDemo();
        var lists = pfn.Lists;
        var processes = pfn.FileStats.Count == 0
            ? new List<ProcessInfo>()
            : new List<ProcessInfo>
            {
                new() { Pid = 100, Name = "explorer.exe", Threads = 84, Handles = 2100, SessionId = 0, WorkingSetBytes = 180UL << 20, WorkingSetPrivateBytes = 90UL << 20, PrivateBytes = 220UL << 20 },
                new() { Pid = 101, Name = "chrome.exe", Threads = 210, Handles = 5200, SessionId = 0, WorkingSetBytes = 900UL << 20, WorkingSetPrivateBytes = 640UL << 20, PrivateBytes = 1100UL << 20 },
                new() { Pid = 102, Name = "demo.exe", Threads = 12, Handles = 300, SessionId = 1, WorkingSetBytes = 120UL << 20, WorkingSetPrivateBytes = 80UL << 20, PrivateBytes = 150UL << 20 },
                new() { Pid = 103, Name = "svchost.exe", Threads = 40, Handles = 900, SessionId = 0, WorkingSetBytes = 60UL << 20, WorkingSetPrivateBytes = 30UL << 20, PrivateBytes = 90UL << 20 },
                new() { Pid = 4, Name = "System", Threads = 190, Handles = 0, SessionId = 0, WorkingSetBytes = 300UL << 20, WorkingSetPrivateBytes = 40UL << 20, PrivateBytes = 500UL << 20 },
            };

        return new Snapshot
        {
            Elevated = false,
            Basic = pfn.Basic,
            Lists = lists,
            Perf = new PerfInfo
            {
                Valid = true,
                PhysicalTotalBytes = (ulong)pfn.Count * 4096,
                PhysicalAvailableBytes = (ulong)(pfn.ListCounts[(int)PageList.Standby] + pfn.ListCounts[(int)PageList.Free] + pfn.ListCounts[(int)PageList.Zero]) * 4096,
                SystemCacheBytes = 512UL << 20,
                CommitTotalBytes = 2UL << 30,
                CommitLimitBytes = 34UL << 30,
                ProcessCount = (uint)processes.Count,
                ThreadCount = 800,
                HandleCount = 40000,
            },
            MemoryStatus = new MemoryStatus
            {
                Valid = true,
                TotalPhys = (ulong)pfn.Count * 4096,
                AvailPhys = (ulong)pfn.Count * 4096 * 38 / 100,
                MemoryLoad = 62,
            },
            Processes = processes,
            PrivateSources = Array.Empty<PrivProcess>(),
            Ranges = pfn.Ranges,
            Pfn = pfn,
            PfnError = null,
            FileInfoError = pfn.FileInfoError,
        };
    }

    private static string FormatPageCount(IReadOnlyList<PhysicalRange> ranges)
    {
        ulong n = 0;
        foreach (var r in ranges) n += r.PageCount;
        return n.ToString("N0");
    }

    public void Dispose() => Pfn?.Dispose();
}
