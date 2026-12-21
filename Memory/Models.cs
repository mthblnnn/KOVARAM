namespace Kovaram.Memory;

/// <summary>Résultat de NtQuerySystemInformation(SystemBasicInformation).</summary>
public sealed class BasicInfo
{
    public int PageSize { get; init; } = 4096;
    public uint TotalPages { get; init; }
    public uint LowestPfn { get; init; }
    public uint HighestPfn { get; init; }
    public bool Valid { get; init; }
    public string? Error { get; init; }
}

/// <summary>Listes de pages renvoyées par SystemMemoryListInformation (classe 80).</summary>
public sealed class MemoryLists
{
    public long Zero { get; set; }
    public long Free { get; set; }
    public long Modified { get; set; }
    public long ModifiedNoWrite { get; set; }
    public long Bad { get; set; }
    public long[] ByPriority { get; } = new long[8];
    public long[] RepurposedByPriority { get; } = new long[8];
    public long ModifiedPageFile { get; set; }
    public bool Valid { get; set; }
    public string? Error { get; set; }

    public long Standby
    {
        get
        {
            long sum = 0;
            foreach (var v in ByPriority) sum += v;
            return sum;
        }
    }

    public long Total => Zero + Free + Standby + Modified + ModifiedNoWrite + Bad;
}

/// <summary>Compteurs globaux (GetPerformanceInfo / GlobalMemoryStatusEx).</summary>
public sealed class PerfInfo
{
    public ulong CommitTotalBytes { get; init; }
    public ulong CommitLimitBytes { get; init; }
    public ulong PhysicalTotalBytes { get; init; }
    public ulong PhysicalAvailableBytes { get; init; }
    public ulong SystemCacheBytes { get; init; }
    public ulong KernelTotalBytes { get; init; }
    public ulong KernelPagedBytes { get; init; }
    public ulong KernelNonPagedBytes { get; init; }
    public uint HandleCount { get; init; }
    public uint ProcessCount { get; init; }
    public uint ThreadCount { get; init; }
    public bool Valid { get; init; }
}

public sealed class MemoryStatus
{
    public ulong TotalPhys { get; init; }
    public ulong AvailPhys { get; init; }
    public ulong TotalPageFile { get; init; }
    public ulong AvailPageFile { get; init; }
    public uint MemoryLoad { get; init; }
    public bool Valid { get; init; }
}

public readonly record struct PhysicalRange(ulong BasePfn, ulong PageCount)
{
    public ulong EndPfn => BasePfn + PageCount;
}

/// <summary>Entrée de SuperfetchPrivSourceQuery (classe 8).</summary>
public sealed class PrivProcess
{
    public uint Pid { get; init; }
    public ulong EProcess { get; init; }
    public ulong WorkingSetPrivateBytes { get; init; }
    public ulong NumberOfPrivatePages { get; init; }
    public uint SessionId { get; init; }
    public string Name { get; init; } = "";
    public ulong WsTotalPages { get; init; }
    public uint Flags { get; init; }
}

/// <summary>Processus issu de SystemProcessInformation (classe 5).</summary>
public sealed class ProcessInfo
{
    public uint Pid { get; init; }
    public uint ParentPid { get; init; }
    public string Name { get; init; } = "";
    public uint Threads { get; init; }
    public uint Handles { get; init; }
    public uint SessionId { get; init; }
    public ulong WorkingSetPrivateBytes { get; init; }
    public ulong WorkingSetBytes { get; init; }
    public ulong PrivateBytes { get; init; }
    public ulong VirtualBytes { get; init; }
    public ulong QuotaPagedBytes { get; init; }
    public ulong QuotaNonPagedBytes { get; init; }
}

/// <summary>Carte clé de fichier -> chemin, lue via le pilote \Device\FileInfo.</summary>
public sealed class FileInfoMap
{
    public Dictionary<ulong, string> Names { get; } = new();
    public string? Error { get; set; }
    public int FileInfoVersion { get; set; }
    public int RequestVersion { get; set; }
    public int EntryCount { get; set; }
    public int ByteLength { get; set; }
}

public enum PageList
{
    Zero = 0,
    Free = 1,
    Standby = 2,
    Modified = 3,
    ModifiedNoWrite = 4,
    Bad = 5,
    Active = 6,
    Transition = 7,
}

public enum PageUse
{
    ProcessPrivate = 0,
    MappedFile = 1,
    Shareable = 2,
    PageTable = 3,
    PagedPool = 4,
    NonPagedPool = 5,
    SystemPte = 6,
    SessionPrivate = 7,
    Metafile = 8,
    Awe = 9,
    DriverLocked = 10,
    KernelStack = 11,
    Unused = 12,
    LargePage = 13,
    Reserved1 = 14,
    Reserved2 = 15,
}
