using System.Runtime.InteropServices;
using Kovaram.Interop;

namespace Kovaram.Memory;

public sealed class FileStat
{
    public ulong Key { get; init; }
    public string Name { get; set; } = "";
    public long Total { get; set; }
    public long[] ByList { get; } = new long[8];
}

public readonly record struct PfnEntry(
    ulong Pfn,
    int List,
    int Use,
    int Priority,
    bool Pinned,
    bool Image,
    ulong VirtualAddress,
    ulong Key,
    ulong Offset,
    ulong PageDirectoryBase)
{
    public ulong PhysicalAddress => Pfn << 12;
}

/// <summary>
/// Base PFN brute renvoyée par SuperfetchPfnQuery. Le tampon natif est conservé
/// pour éviter de dupliquer plusieurs centaines de Mo en objets managés.
/// </summary>
public sealed unsafe class PfnSnapshot : IDisposable
{
    internal const int HeaderSize = 192;
    internal const int EntrySize = 24;
    private const ulong Mask48 = 0xFFFF_FFFF_FFFFUL;

    private readonly IntPtr _buffer;
    private readonly int _count;
    private readonly Dictionary<ulong, PrivProcess> _processByKey = new();
    private readonly Dictionary<uint, PrivProcess> _byPid = new();
    private readonly Dictionary<ulong, string> _fileNames;
    private readonly IReadOnlyList<PrivProcess> _privateSources;

    public BasicInfo Basic { get; }
    public MemoryLists Lists { get; }
    public IReadOnlyList<PhysicalRange> Ranges { get; }
    public long[] ListCounts { get; } = new long[8];
    public long[] UseCounts { get; } = new long[16];
    public long[,] PageUseCounts { get; } = new long[16, 8];
    public long[,] PriorityListCounts { get; } = new long[8, 8];
    public Dictionary<uint, long> ProcessPageCounts { get; } = new();
    public Dictionary<ulong, FileStat> FileStats { get; } = new();
    public string? FileInfoError { get; }
    public bool IsDemo { get; }
    public DateTime CapturedAt { get; } = DateTime.Now;
    public int Count => _count;
    public IntPtr Buffer => _buffer;
    public IReadOnlyDictionary<ulong, string> FileNames => _fileNames;
    public IReadOnlyList<PrivProcess> PrivateSources => _privateSources;

    public PfnSnapshot(IntPtr buffer, int count, BasicInfo basic, MemoryLists lists,
        IReadOnlyList<PhysicalRange> ranges, Dictionary<ulong, string> fileNames,
        IReadOnlyList<PrivProcess> privateSources, string? fileInfoError = null, bool demo = false)
    {
        _buffer = buffer;
        _count = count;
        Basic = basic;
        Lists = lists;
        Ranges = ranges;
        _fileNames = fileNames;
        _privateSources = privateSources;
        FileInfoError = fileInfoError;
        IsDemo = demo;

        foreach (var p in privateSources)
        {
            _byPid[p.Pid] = p;
            if (p.Pid != 0)
                _processByKey[(ulong)p.Pid] = p;

            ulong ep = p.EProcess;
            if (ep != 0)
            {
                _processByKey[ep] = p;
                ulong key48 = ep & Mask48;
                if (key48 != 0)
                {
                    _processByKey[key48] = p;
                    _processByKey[key48 | 0xFFFF_0000_0000_0000UL] = p;
                }
            }
        }

        BuildDerivedData();
    }

    public PfnEntry GetEntry(int index)
    {
        if ((uint)index >= (uint)_count)
            throw new ArgumentOutOfRangeException(nameof(index));

        byte* p = (byte*)_buffer + HeaderSize + index * EntrySize;
        ulong u1 = *(ulong*)p;
        ulong pfn = *(ulong*)(p + 8);
        ulong u2 = *(ulong*)(p + 16);

        int use = (int)(u1 & 0xF);
        int list = (int)((u1 >> 4) & 0x7);
        int priority = (int)((u1 >> 57) & 0x7);
        bool pinned = ((u1 >> 8) & 1) != 0;
        bool image = (u2 & 1) != 0;
        ulong payload = (u1 >> 9) & Mask48;

        return use switch
        {
            (int)PageUse.MappedFile => new PfnEntry(pfn, list, use, priority, pinned, image, 0, u2 & ~3UL, payload, 0),
            (int)PageUse.ProcessPrivate => new PfnEntry(pfn, list, use, priority, pinned, image, u2, payload, 0, 0),
            (int)PageUse.PageTable => new PfnEntry(pfn, list, use, priority, pinned, image, u2, 0, 0, payload),
            _ => new PfnEntry(pfn, list, use, priority, pinned, image, u2, 0, 0, 0),
        };
    }

    public bool TryGetEntryByPfn(ulong pfn, out PfnEntry entry)
    {
        int lo = 0, hi = _count - 1;
        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            ulong midPfn = (ulong)Marshal.ReadInt64(_buffer, HeaderSize + mid * EntrySize + 8);
            if (midPfn == pfn)
            {
                entry = GetEntry(mid);
                return true;
            }
            if (midPfn < pfn) lo = mid + 1;
            else hi = mid - 1;
        }
        entry = default;
        return false;
    }

    public int[] GetPageIndices(Func<PfnEntry, bool> predicate)
    {
        var result = new List<int>(Math.Min(_count, 65536));
        for (int i = 0; i < _count; i++)
        {
            if (predicate(GetEntry(i)))
                result.Add(i);
        }
        return result.ToArray();
    }

    /// <summary>Indices des pages adossées à un fichier (usage Mapped File).</summary>
    public int[] GetMappedFileIndices()
    {
        var result = new List<int>(Math.Min(_count, 65536));
        for (int i = 0; i < _count; i++)
        {
            if (GetEntry(i).Use == (int)PageUse.MappedFile)
                result.Add(i);
        }
        return result.ToArray();
    }

    /// <summary>Convertit un rang de page valide en PFN, en utilisant les trous physiques.</summary>
    public ulong IndexToPfn(int index, IReadOnlyList<PhysicalRange> ranges)
    {
        long remaining = index;
        foreach (var range in ranges)
        {
            if (remaining < (long)range.PageCount)
                return range.BasePfn + (ulong)remaining;
            remaining -= (long)range.PageCount;
        }
        return ulong.MaxValue;
    }

    public string ResolveFile(ulong key)
    {
        if (key == 0) return "N/A";
        ulong k = key & ~1UL;
        if (_fileNames.TryGetValue(k, out var name)) return name;
        if (_fileNames.TryGetValue(key, out name)) return name;
        return $"0x{k:X}";
    }

    public string ResolveProcess(ulong key, out uint? pid)
    {
        pid = null;
        if (key == 0) return "N/A";
        if (_processByKey.TryGetValue(key, out var p))
        {
            pid = p.Pid;
            return string.IsNullOrWhiteSpace(p.Name) ? $"PID {p.Pid}" : p.Name;
        }

        ulong key48 = key & Mask48;
        if (_processByKey.TryGetValue(key48, out p) ||
            _processByKey.TryGetValue(key48 | 0xFFFF_0000_0000_0000UL, out p))
        {
            pid = p.Pid;
            return string.IsNullOrWhiteSpace(p.Name) ? $"PID {p.Pid}" : p.Name;
        }

        if (key <= uint.MaxValue && _byPid.TryGetValue((uint)key, out p))
        {
            pid = p.Pid;
            return string.IsNullOrWhiteSpace(p.Name) ? $"PID {p.Pid}" : p.Name;
        }

        return $"0x{key:X}";
    }

    private void BuildDerivedData()
    {
        for (int i = 0; i < _count; i++)
        {
            var e = GetEntry(i);
            if ((uint)e.List < 8) ListCounts[e.List]++;
            if ((uint)e.Use < 16) UseCounts[e.Use]++;
            if ((uint)e.Use < 16 && (uint)e.List < 8) PageUseCounts[e.Use, e.List]++;
            if ((uint)e.Priority < 8 && (uint)e.List < 8) PriorityListCounts[e.Priority, e.List]++;

            if (e.Use == (int)PageUse.MappedFile && e.Key != 0)
            {
                if (!FileStats.TryGetValue(e.Key, out var stat))
                {
                    stat = new FileStat { Key = e.Key };
                    FileStats[e.Key] = stat;
                }
                stat.Total++;
                if ((uint)e.List < 8) stat.ByList[e.List]++;
            }

            if (e.Use == (int)PageUse.ProcessPrivate && e.Key != 0)
            {
                if (_processByKey.TryGetValue(e.Key, out var proc) ||
                    (e.Key <= uint.MaxValue && _byPid.TryGetValue((uint)e.Key, out proc)))
                {
                    ProcessPageCounts[proc.Pid] = ProcessPageCounts.GetValueOrDefault(proc.Pid) + 1;
                }
            }
        }

        foreach (var stat in FileStats.Values)
        {
            stat.Name = _fileNames.TryGetValue(stat.Key, out var name)
                ? name
                : $"0x{stat.Key:X}";
        }
    }

    /// <summary>Construit un jeu de données synthétique pour tester l'interface sans admin.</summary>
    public static PfnSnapshot CreateDemo(int pageCount = 262_144, int pageSize = 4096)
    {
        IntPtr buffer = Nt.Alloc(HeaderSize + pageCount * EntrySize);
        Marshal.WriteInt32(buffer, 0, 1);
        Marshal.WriteInt32(buffer, 4, 1);
        Marshal.WriteInt64(buffer, 8, pageCount);

        var fileNames = new Dictionary<ulong, string>();
        for (int f = 0; f < 9; f++)
            fileNames[0xFFFF800000001000UL + (ulong)f * 0x1000] = $@"C:\Demo\fichier-{f}.dat";

        var privs = new List<PrivProcess>();
        for (int p = 0; p < 6; p++)
        {
            ulong key = 0xFFFF900000001000UL + (ulong)p * 0x100000;
            privs.Add(new PrivProcess
            {
                Pid = (uint)(100 + p),
                EProcess = key,
                Name = p switch
                {
                    0 => "explorer.exe",
                    1 => "chrome.exe",
                    2 => "demo.exe",
                    3 => "svchost.exe",
                    4 => "System",
                    _ => "jeu.exe",
                },
                NumberOfPrivatePages = (ulong)(pageCount / 12),
                WorkingSetPrivateBytes = (ulong)(pageCount / 12) * (ulong)pageSize,
                SessionId = (uint)(p % 3),
            });
        }

        uint seed = 0x12345678;
        int runEnd = 0;
        int use = 0;
        int list = 0;
        int priority = 0;
        int runProcess = 0;
        int runFile = 0;

        for (int i = 0; i < pageCount; i++)
        {
            if (i >= runEnd)
            {
                seed = seed * 1664525u + 1013904223u;
                int pick = (int)(seed % 95);
                use = pick switch
                {
                    < 30 => (int)PageUse.ProcessPrivate,
                    < 50 => (int)PageUse.MappedFile,
                    < 52 => (int)PageUse.Shareable,
                    < 58 => (int)PageUse.PageTable,
                    < 64 => (int)PageUse.PagedPool,
                    < 69 => (int)PageUse.NonPagedPool,
                    < 71 => (int)PageUse.SystemPte,
                    < 73 => (int)PageUse.SessionPrivate,
                    < 81 => (int)PageUse.Metafile,
                    < 82 => (int)PageUse.DriverLocked,
                    < 83 => (int)PageUse.KernelStack,
                    < 93 => (int)PageUse.Unused,
                    _ => (int)PageUse.LargePage,
                };

                uint listPick = (seed >> 8) % 100;
                if (use == (int)PageUse.Unused)
                {
                    list = listPick switch
                    {
                        < 55 => (int)PageList.Standby,
                        < 80 => (int)PageList.Free,
                        < 95 => (int)PageList.Zero,
                        _ => (int)PageList.Bad,
                    };
                }
                else
                {
                    list = listPick switch
                    {
                        < 58 => (int)PageList.Active,
                        < 82 => (int)PageList.Standby,
                        < 90 => (int)PageList.Modified,
                        < 94 => (int)PageList.ModifiedNoWrite,
                        < 98 => (int)PageList.Transition,
                        _ => (int)PageList.Free,
                    };
                }

                runProcess = (int)((seed >> 16) % (uint)privs.Count);
                runFile = (int)((seed >> 20) % 9);
                priority = (int)((seed >> 24) % 8);
                runEnd = i + Math.Max(32, (int)((seed >> 4) % 2400));
            }

            ulong payload = 0;
            ulong u2 = 0;
            if (use == (int)PageUse.ProcessPrivate)
            {
                var proc = privs[runProcess];
                payload = proc.EProcess & Mask48;
                u2 = 0xFFFF000000000000UL + (ulong)i * 0x1000;
            }
            else if (use == (int)PageUse.MappedFile)
            {
                ulong key = 0xFFFF800000001000UL + (ulong)runFile * 0x1000;
                u2 = key | (((i / 97) % 3 == 0) ? 1UL : 0UL);
                payload = (ulong)(i % 4096) * 0x1000;
            }
            else if (use == (int)PageUse.PageTable)
            {
                payload = 0x1AD000 + (ulong)(i % 1024) * 0x1000;
                u2 = 0xFFFF000000000000UL + (ulong)i * 0x1000;
            }
            else
            {
                u2 = 0xFFFF000000000000UL + (ulong)i * 0x1000;
            }

            ulong u1 = (uint)use | ((uint)list << 4) | ((ulong)(i % 2) << 8) |
                       ((payload & Mask48) << 9) | ((ulong)priority << 57);

            byte* p = (byte*)buffer + HeaderSize + i * EntrySize;
            *(ulong*)p = u1;
            *(ulong*)(p + 8) = (ulong)i;
            *(ulong*)(p + 16) = u2;
        }

        var lists = new MemoryLists
        {
            Valid = true,
            Zero = pageCount / 20,
            Free = pageCount / 10,
            Modified = pageCount / 50,
            ModifiedNoWrite = pageCount / 200,
            Bad = 12,
        };
        for (int i = 0; i < 8; i++)
        {
            lists.ByPriority[i] = pageCount / 40 + i * 17;
            lists.RepurposedByPriority[i] = pageCount / 200 + i * 3;
        }

        var ranges = new[] { new PhysicalRange(0, (ulong)pageCount) };
        var basic = new BasicInfo
        {
            Valid = true,
            PageSize = pageSize,
            TotalPages = (uint)pageCount,
            LowestPfn = 0,
            HighestPfn = (uint)(pageCount - 1),
        };
        return new PfnSnapshot(buffer, pageCount, basic, lists, ranges, fileNames, privs,
            "mode démonstration : données synthétiques", demo: true);
    }

    public void Dispose()
    {
        if (_buffer != IntPtr.Zero)
            Nt.Free(_buffer);
    }
}
