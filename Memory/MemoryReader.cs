using System.Runtime.InteropServices;
using Kovaram.Interop;

namespace Kovaram.Memory;

/// <summary>Interrogation des API NT (processus, listes, superfetch, pilote FileInfo).</summary>
public static class MemoryReader
{
    private const int PfnHeaderSize = 192;      // PF_PFN_PRIO_REQUEST sans PageData
    private const int PfnEntrySize = 24;        // sizeof(MMPFN_IDENTITY) x64
    private const int PrivEntrySize = 96;       // sizeof(PF_PRIVSOURCE_INFO) x64

    public static BasicInfo QueryBasic()
    {
        IntPtr buffer = Nt.Alloc(64);
        try
        {
            int status = Nt.NtQuerySystemInformation(Nt.SystemBasicInformation, buffer, 64, out _);
            if (status < 0)
                return new BasicInfo { Valid = false, Error = Nt.StatusName(status) };

            int pageSize = Marshal.ReadInt32(buffer, 8);
            uint totalPages = (uint)Marshal.ReadInt32(buffer, 12);
            uint lowest = (uint)Marshal.ReadInt32(buffer, 16);
            uint highest = (uint)Marshal.ReadInt32(buffer, 20);
            return new BasicInfo
            {
                Valid = pageSize > 0 && totalPages > 0,
                PageSize = pageSize > 0 ? pageSize : 4096,
                TotalPages = totalPages,
                LowestPfn = lowest,
                HighestPfn = highest,
            };
        }
        finally
        {
            Nt.Free(buffer);
        }
    }

    public static MemoryLists QueryMemoryLists()
    {
        const int size = 176;
        IntPtr buffer = Nt.Alloc(size + 16);
        try
        {
            int status = Nt.NtQuerySystemInformation(Nt.SystemMemoryListInformation, buffer, size, out _);
            if (status < 0)
                return new MemoryLists { Valid = false, Error = Nt.StatusName(status) };

            var lists = new MemoryLists
            {
                Zero = Marshal.ReadInt64(buffer, 0),
                Free = Marshal.ReadInt64(buffer, 8),
                Modified = Marshal.ReadInt64(buffer, 16),
                ModifiedNoWrite = Marshal.ReadInt64(buffer, 24),
                Bad = Marshal.ReadInt64(buffer, 32),
                ModifiedPageFile = Marshal.ReadInt64(buffer, 21 * 8),
                Valid = true,
            };
            for (int i = 0; i < 8; i++)
            {
                lists.ByPriority[i] = Marshal.ReadInt64(buffer, 40 + i * 8);
                lists.RepurposedByPriority[i] = Marshal.ReadInt64(buffer, 40 + 8 * 8 + i * 8);
            }
            return lists;
        }
        finally
        {
            Nt.Free(buffer);
        }
    }

    public static PerfInfo QueryPerformance()
    {
        int size = Marshal.SizeOf<Nt.PerformanceInformation>();
        if (!Nt.GetPerformanceInfo(out var info, size))
            return new PerfInfo { Valid = false };

        ulong pageSize = info.PageSize == UIntPtr.Zero ? 4096UL : (ulong)info.PageSize;
        ulong Pages(UIntPtr p) => (ulong)p * pageSize;

        return new PerfInfo
        {
            Valid = true,
            CommitTotalBytes = Pages(info.CommitTotal),
            CommitLimitBytes = Pages(info.CommitLimit),
            PhysicalTotalBytes = Pages(info.PhysicalTotal),
            PhysicalAvailableBytes = Pages(info.PhysicalAvailable),
            SystemCacheBytes = Pages(info.SystemCache),
            KernelTotalBytes = Pages(info.KernelTotal),
            KernelPagedBytes = Pages(info.KernelPaged),
            KernelNonPagedBytes = Pages(info.KernelNonpaged),
            HandleCount = (uint)info.HandleCount,
            ProcessCount = (uint)info.ProcessCount,
            ThreadCount = (uint)info.ThreadCount,
        };
    }

    public static MemoryStatus QueryMemoryStatus()
    {
        var status = new Nt.MemoryStatusEx { dwLength = (uint)Marshal.SizeOf<Nt.MemoryStatusEx>() };
        if (!Nt.GlobalMemoryStatusEx(ref status))
            return new MemoryStatus { Valid = false };
        return new MemoryStatus
        {
            Valid = true,
            TotalPhys = status.ullTotalPhys,
            AvailPhys = status.ullAvailPhys,
            TotalPageFile = status.ullTotalPageFile,
            AvailPageFile = status.ullAvailPageFile,
            MemoryLoad = status.dwMemoryLoad,
        };
    }

    public static IReadOnlyList<PhysicalRange> QueryPhysicalRanges(out string? error)
    {
        error = null;
        int status = QueryMemoryRangesVersion(2, out var ranges, out error);
        if (status < 0)
        {
            status = QueryMemoryRangesVersion(1, out ranges, out error);
            if (status < 0)
            {
                error = $"{Nt.StatusName(status)}" + (error is null ? "" : $" ({error})");
                return Array.Empty<PhysicalRange>();
            }
        }

        return ranges.OrderBy(r => r.BasePfn).ToArray();
    }

    private static int QueryMemoryRangesVersion(int version, out List<PhysicalRange> ranges, out string? error)
    {
        ranges = new List<PhysicalRange>();
        error = null;
        int length = 64 * 1024;
        IntPtr buffer = IntPtr.Zero;
        try
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                buffer = Nt.Alloc(length);
                Marshal.WriteInt32(buffer, 0, version);
                int status = QuerySuperfetch(buffer, length, Nt.SuperfetchMemoryRangesQuery, out int needed);
                if (status == unchecked((int)Nt.StatusBufferTooSmall) ||
                    status == unchecked((int)Nt.StatusInfoLengthMismatch))
                {
                    Nt.Free(buffer);
                    buffer = IntPtr.Zero;
                    if (needed > length)
                    {
                        length = Math.Min(needed + 4096, 256 * 1024 * 1024);
                        continue;
                    }
                    length *= 2;
                    continue;
                }

                if (status < 0)
                {
                    error = Nt.StatusName(status);
                    return status;
                }

                int countOffset = version == 1 ? 4 : 8;
                int rangesOffset = version == 1 ? 8 : 16;
                int count = Marshal.ReadInt32(buffer, countOffset);
                int maxCount = Math.Max(0, (length - rangesOffset) / 16);
                if (count < 0 || count > maxCount)
                {
                    error = "nombre de régions invalide";
                    return unchecked((int)Nt.StatusInvalidParameter);
                }

                for (int i = 0; i < count; i++)
                {
                    ulong basePfn = (ulong)Marshal.ReadInt64(buffer, rangesOffset + i * 16);
                    ulong pageCount = (ulong)Marshal.ReadInt64(buffer, rangesOffset + i * 16 + 8);
                    if (pageCount > 0)
                        ranges.Add(new PhysicalRange(basePfn, pageCount));
                }

                return 0;
            }

            error = "impossible d'obtenir la taille de la liste des régions";
            return unchecked((int)Nt.StatusBufferTooSmall);
        }
        finally
        {
            Nt.Free(buffer);
        }
    }

    public static IReadOnlyList<PrivProcess> QueryPrivateSources(out string? error)
    {
        error = null;
        var result = new List<PrivProcess>();
        int length = 64 * 1024;
        IntPtr buffer = IntPtr.Zero;
        try
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                buffer = Nt.Alloc(length);
                // PF_PRIVSOURCE_QUERY_REQUEST : Version=8, Flags=0, InfoCount=0, puis le tableau.
                Marshal.WriteInt32(buffer, 0, 8);
                Marshal.WriteInt32(buffer, 4, 0);
                Marshal.WriteInt32(buffer, 8, 0);
                int status = QuerySuperfetch(buffer, length, Nt.SuperfetchPrivSourceQuery, out int needed);
                if (status == unchecked((int)Nt.StatusBufferTooSmall) ||
                    status == unchecked((int)Nt.StatusInfoLengthMismatch))
                {
                    Nt.Free(buffer);
                    buffer = IntPtr.Zero;
                    length = needed > length ? Math.Min(needed + 65536, 256 * 1024 * 1024) : length * 2;
                    continue;
                }

                if (status < 0)
                {
                    error = Nt.StatusName(status);
                    return result;
                }

                int count = Marshal.ReadInt32(buffer, 8);
                int max = Math.Max(0, (length - 16) / PrivEntrySize);
                if (count < 0 || count > max) count = max;
                for (int i = 0; i < count; i++)
                {
                    int p = 16 + i * PrivEntrySize;
                    int type = Marshal.ReadInt32(buffer, p);
                    if (type != 2) continue; // PfsPrivateSourceProcess
                    string name = Nt.ReadAnsi(buffer + p + 52, 16);
                    result.Add(new PrivProcess
                    {
                        Pid = (uint)Marshal.ReadInt32(buffer, p + 4),
                        EProcess = (ulong)Marshal.ReadInt64(buffer, p + 24),
                        WorkingSetPrivateBytes = (ulong)Marshal.ReadInt64(buffer, p + 32),
                        NumberOfPrivatePages = (ulong)Marshal.ReadInt64(buffer, p + 40),
                        SessionId = (uint)Marshal.ReadInt32(buffer, p + 48),
                        Name = name,
                        WsTotalPages = (ulong)Marshal.ReadInt64(buffer, p + 80),
                        Flags = (uint)Marshal.ReadInt32(buffer, p + 92),
                    });
                }

                return result;
            }

            error = "table des sources privées trop grande";
            return result;
        }
        finally
        {
            Nt.Free(buffer);
        }
    }

    public static IReadOnlyList<ProcessInfo> QueryProcesses()
    {
        int status = Nt.NtQuerySystemInformation(Nt.SystemProcessInformation, IntPtr.Zero, 0, out int needed);
        if (needed <= 0)
            return Array.Empty<ProcessInfo>();

        IntPtr buffer = Nt.Alloc(needed + 65536);
        try
        {
            status = Nt.NtQuerySystemInformation(Nt.SystemProcessInformation, buffer, needed + 65536, out _);
            if (status < 0)
                return Array.Empty<ProcessInfo>();

            var list = new List<ProcessInfo>(512);
            int offset = 0;
            int guard = 0;
            while (offset >= 0 && offset + 120 < needed + 65536 && guard++ < 100000)
            {
                IntPtr p = buffer + offset;
                int next = Marshal.ReadInt32(p, 0);
                ushort nameLength = (ushort)Marshal.ReadInt16(p, 56);
                IntPtr nameBuffer = Marshal.ReadIntPtr(p, 64);
                string name = nameLength > 0 && nameLength < 2048
                    ? Nt.ReadUnicodeString(nameBuffer, nameLength / 2)
                    : "";

                list.Add(new ProcessInfo
                {
                    Pid = (uint)Marshal.ReadIntPtr(p, 80).ToInt64(),
                    ParentPid = (uint)Marshal.ReadIntPtr(p, 88).ToInt64(),
                    Name = name,
                    Threads = (uint)Marshal.ReadInt32(p, 4),
                    Handles = (uint)Marshal.ReadInt32(p, 96),
                    SessionId = (uint)Marshal.ReadInt32(p, 100),
                    WorkingSetPrivateBytes = (ulong)Marshal.ReadInt64(p, 8),
                    VirtualBytes = (ulong)Marshal.ReadInt64(p, 120),
                    WorkingSetBytes = (ulong)Marshal.ReadInt64(p, 144),
                    QuotaPagedBytes = (ulong)Marshal.ReadInt64(p, 160),
                    QuotaNonPagedBytes = (ulong)Marshal.ReadInt64(p, 176),
                    PrivateBytes = (ulong)Marshal.ReadInt64(p, 200),
                });

                if (next == 0) break;
                offset += next;
            }

            return list.OrderBy(p => p.Pid).ToArray();
        }
        finally
        {
            Nt.Free(buffer);
        }
    }

    public static FileInfoMap QueryFileInfo(out string? error)
    {
        error = null;
        var map = new FileInfoMap();
        int status = Nt.OpenFileInfoDevice(out IntPtr device);
        if (status < 0)
        {
            error = $"\\Device\\FileInfo : {Nt.StatusName(status)}" +
                    (status == unchecked((int)Nt.StatusAccessDenied) ? L.T(" (administrateur requis)", " (administrator required)") : "");
            map.Error = error;
            return map;
        }

        IntPtr input = IntPtr.Zero;
        IntPtr output = IntPtr.Zero;
        try
        {
            input = Nt.Alloc(32);
            int length = 4 * 1024 * 1024;
            output = Nt.Alloc(length);
            const int MaxLength = 768 * 1024 * 1024;
            const uint VersionCheckFailure = 0xC0000355;

            // Le pilote FileInfo refuse toute version de requête qu'il ne connaît pas
            // (STATUS_DS_VERSION_CHECK_FAILURE) et cette version change selon les builds
            // de Windows. On essaie d'abord les versions connues (16 = Windows 10/11,
            // 12 = anciens builds), puis on balaie les voisines ; un refus coûte quelques µs.
            var versions = new List<int> { 16, 12 };
            for (int v = 17; v <= 40; v++) versions.Add(v);
            for (int v = 15; v >= 8; v--) if (v != 12) versions.Add(v);
            int[] inputLengths = { 12, 16, 24 };

            uint last = 0;
            foreach (int version in versions)
            {
                bool versionRejected = true;
                foreach (int inputLength in inputLengths)
                {
                    // Structure de requête : Version, Flags (LogForETW | LogForSuperfetch), ETWLoggerId.
                    for (int i = 0; i < 32; i += 4) Marshal.WriteInt32(input, i, 0);
                    Marshal.WriteInt32(input, 0, version);
                    Marshal.WriteInt32(input, 4, 3);
                    Marshal.WriteInt32(input, 8, 1);

                    for (int attempt = 0; attempt < 6; attempt++)
                    {
                        status = Nt.NtDeviceIoControlFile(device, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                            out var iosb, Nt.FileInfoIoctlEnumerate, input, inputLength, output, length);
                        uint u = unchecked((uint)status);
                        last = u;
                        if (u is Nt.StatusBufferOverflow or Nt.StatusBufferTooSmall or Nt.StatusInfoLengthMismatch)
                        {
                            if (length >= MaxLength) break;
                            int needed = (int)Math.Min(iosb.Information.ToInt64(), MaxLength);
                            Nt.Free(output);
                            output = IntPtr.Zero;
                            length = needed > length
                                ? Math.Min(needed + 16 * 1024 * 1024, MaxLength)
                                : Math.Min(length * 2, MaxLength);
                            output = Nt.Alloc(length);
                            continue;
                        }

                        if (status >= 0)
                        {
                            ParseFileInfoLog(output, length, map);
                            map.ByteLength = (int)iosb.Information.ToInt64();
                            map.RequestVersion = version;
                            return map;
                        }
                        break;
                    }

                    if (last != VersionCheckFailure && last != Nt.StatusInvalidParameter && last != 0xC0000010)
                    {
                        versionRejected = false;
                        break;
                    }
                }

                // Toute autre erreur qu'un refus de version est définitive.
                if (!versionRejected)
                    break;
            }

            error = last is Nt.StatusBufferOverflow or Nt.StatusBufferTooSmall or Nt.StatusInfoLengthMismatch
                ? L.T("journal FileInfo trop volumineux", "FileInfo log too large")
                : last == VersionCheckFailure
                    ? L.T("le pilote FileInfo de ce build de Windows n'accepte aucune version de requête connue : " +
                          "les noms de fichiers sont remplacés par leur clé (le reste de l'analyse est complet)",
                          "this Windows build's FileInfo driver accepts no known request version: " +
                          "file names are replaced by their key (the rest of the analysis is complete)")
                    : $"IOCTL FileInfo : {Nt.StatusName(unchecked((int)last))} (0x{last:X8})";
            map.Error = error;
            return map;
        }
        finally
        {
            Nt.Free(output);
            Nt.Free(input);
            Nt.NtClose(device);
        }
    }

    private static void ParseFileInfoLog(IntPtr buffer, int capacity, FileInfoMap map)
    {
        int fileInfoVersion = Marshal.ReadInt16(buffer, 2);
        map.FileInfoVersion = fileInfoVersion;
        int bufferSize = Marshal.ReadInt32(buffer, 8);
        int entryCount = Marshal.ReadInt32(buffer, 32);
        map.EntryCount = entryCount;

        int end = Math.Min(bufferSize > 0 ? bufferSize : capacity, capacity);
        int position = fileInfoVersion >= 13 ? 0x28 : 0x2C;
        int guard = 0;
        while (position + 12 <= end && guard++ < 5_000_000)
        {
            uint header = (uint)Marshal.ReadInt32(buffer, position);
            int type = (int)(header & 0x7);
            int size = (int)((header >> 3) & 0x0FFFFFFF);
            if (size < 12 || position + size > end)
                break;

            IntPtr data = buffer + position + 12;
            if (type == 0) // PfNLInfoTypeFile
            {
                ulong key = (ulong)Marshal.ReadInt64(data, 0);
                // PFNL_FILE_INFO x64 : Filename à l'offset 28 dans la charge utile.
                int maxChars = Math.Max(0, (size - 12 - 28) / 2);
                string name = maxChars > 0 ? ReadUnicodeZ(data + 28, maxChars) : "";
                if (key != 0 && name.Length > 0)
                    AddFileNames(map, key, name);
            }
            else if (type == 1) // PfNLInfoTypePfBacked
            {
                ulong key = (uint)Marshal.ReadInt32(data, 0);
                // PFNL_PFBACKED_INFO x64 : SectionName à l'offset 26.
                int maxChars = Math.Max(0, (size - 12 - 26) / 2);
                string name = maxChars > 0 ? ReadUnicodeZ(data + 26, maxChars) : "";
                if (key != 0 && name.Length > 0)
                    AddFileNames(map, key, name);
            }

            position += size;
        }
    }

    private static void AddFileNames(FileInfoMap map, ulong key, string name)
    {
        map.Names[key] = name;
        map.Names[key & ~1UL] = name;
        map.Names[key & ~3UL] = name;
    }

    private static string ReadUnicodeZ(IntPtr address, int maxChars)
    {
        var builder = new System.Text.StringBuilder(Math.Min(maxChars, 512));
        for (int i = 0; i < maxChars; i++)
        {
            char c = (char)Marshal.ReadInt16(address, i * 2);
            if (c == '\0')
                break;
            builder.Append(c);
        }
        return builder.ToString();
    }

    public static PfnSnapshot? QueryPfn(BasicInfo basic, IReadOnlyList<PhysicalRange> ranges,
        IReadOnlyList<PrivProcess> privateSources, Dictionary<ulong, string> fileNames,
        out string? error)
    {
        error = null;
        if (ranges.Count == 0)
        {
            error = "aucune région physique (administrateur requis)";
            return null;
        }

        ulong totalValid = 0;
        foreach (var r in ranges) totalValid += r.PageCount;
        if (totalValid == 0 || totalValid > int.MaxValue)
        {
            error = "nombre de pages physiques hors limites";
            return null;
        }

        long size64 = PfnHeaderSize + (long)totalValid * PfnEntrySize;
        if (size64 > int.MaxValue)
        {
            error = "espace physique trop grand pour une requête PFN unique (> 2 Gio de données PFN)";
            return null;
        }

        IntPtr buffer = IntPtr.Zero;
        IntPtr superfetch = IntPtr.Zero;
        try
        {
            buffer = Nt.Alloc((int)size64);
            Marshal.WriteInt32(buffer, 0, 1); // Version
            Marshal.WriteInt32(buffer, 4, 1); // RequestFlags
            Marshal.WriteInt64(buffer, 8, (long)totalValid);

            int index = 0;
            foreach (var range in ranges)
            {
                ulong end = range.BasePfn + range.PageCount;
                for (ulong pfn = range.BasePfn; pfn < end; pfn++)
                {
                    Marshal.WriteInt64(buffer, PfnHeaderSize + index * PfnEntrySize + 8, (long)pfn);
                    index++;
                }
            }

            int status = QuerySuperfetch(buffer, (int)size64, Nt.SuperfetchPfnQuery, out _);
            if (status < 0)
            {
                error = Nt.StatusName(status) +
                        (status == unchecked((int)Nt.StatusAccessDenied) ||
                         status == unchecked((int)Nt.StatusPrivilegeNotHeld)
                            ? " (lancez en administrateur)"
                            : "");
                Nt.Free(buffer);
                return null;
            }

            int count = (int)Math.Min(Marshal.ReadInt64(buffer, 8), int.MaxValue);
            if (count <= 0 || (ulong)count > totalValid) count = (int)totalValid;

            var lists = ReadMemoryListsFromPfnHeader(buffer);
            var snapshot = new PfnSnapshot(buffer, count, basic, lists, ranges, fileNames, privateSources);
            buffer = IntPtr.Zero; // propriété transférée au snapshot
            return snapshot;
        }
        finally
        {
            Nt.Free(superfetch);
            Nt.Free(buffer);
        }
    }

    private static MemoryLists ReadMemoryListsFromPfnHeader(IntPtr buffer)
    {
        var lists = new MemoryLists
        {
            Zero = Marshal.ReadInt64(buffer, 16),
            Free = Marshal.ReadInt64(buffer, 24),
            Modified = Marshal.ReadInt64(buffer, 32),
            ModifiedNoWrite = Marshal.ReadInt64(buffer, 40),
            Bad = Marshal.ReadInt64(buffer, 48),
            ModifiedPageFile = Marshal.ReadInt64(buffer, 16 + 8 * 21),
            Valid = true,
        };
        for (int i = 0; i < 8; i++)
        {
            lists.ByPriority[i] = Marshal.ReadInt64(buffer, 16 + 40 + i * 8);
            lists.RepurposedByPriority[i] = Marshal.ReadInt64(buffer, 16 + 40 + 8 * 8 + i * 8);
        }
        return lists;
    }

    private static int QuerySuperfetch(IntPtr data, int length, int infoClass, out int returnLength)
    {
        var info = new SuperfetchInformation
        {
            Version = Nt.SuperfetchVersion,
            Magic = Nt.SuperfetchMagic,
            InfoClass = infoClass,
            Data = data,
            Length = (uint)length,
        };

        int structSize = Marshal.SizeOf<SuperfetchInformation>();
        IntPtr infoBuffer = Marshal.AllocHGlobal(structSize);
        try
        {
            Marshal.StructureToPtr(info, infoBuffer, false);
            return Nt.NtQuerySystemInformation(Nt.SystemSuperfetchInformation, infoBuffer, structSize,
                out returnLength);
        }
        finally
        {
            Marshal.FreeHGlobal(infoBuffer);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SuperfetchInformation
    {
        public uint Version;
        public uint Magic;
        public int InfoClass;
        public IntPtr Data;
        public uint Length;
    }
}
