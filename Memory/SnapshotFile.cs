using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using Kovaram.Interop;

namespace Kovaram.Memory;

/// <summary>
/// Format binaire propre à KOVARAM (.rmap) : métadonnées complètes + base PFN brute
/// compressée en gzip. Permet de recharger un instantané comme le fait RAMMap.
/// Ce format n'est pas celui des fichiers .RMP de RAMMap.
/// </summary>
public static class SnapshotFile
{
    private static readonly byte[] Magic = "RAMAPSNAP"u8.ToArray();
    private const int Version = 1;
    private const int FlagDemo = 1;
    private const int FlagElevated = 2;
    private const int CopyBlock = 1024 * 1024;

    public static void Save(Snapshot snapshot, string path)
    {
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);

        writer.Write(Magic);
        writer.Write(Version);
        int flags = (snapshot.Pfn?.IsDemo == true ? FlagDemo : 0) | (snapshot.Elevated ? FlagElevated : 0);
        writer.Write(flags);
        writer.Write(snapshot.CapturedAt.ToUniversalTime().Ticks);

        // MemoryStatus
        var mem = snapshot.MemoryStatus;
        writer.Write(mem.Valid);
        writer.Write(mem.TotalPhys);
        writer.Write(mem.AvailPhys);
        writer.Write(mem.TotalPageFile);
        writer.Write(mem.AvailPageFile);
        writer.Write(mem.MemoryLoad);

        // PerfInfo
        var perf = snapshot.Perf;
        writer.Write(perf.Valid);
        writer.Write(perf.CommitTotalBytes);
        writer.Write(perf.CommitLimitBytes);
        writer.Write(perf.PhysicalTotalBytes);
        writer.Write(perf.PhysicalAvailableBytes);
        writer.Write(perf.SystemCacheBytes);
        writer.Write(perf.KernelTotalBytes);
        writer.Write(perf.KernelPagedBytes);
        writer.Write(perf.KernelNonPagedBytes);
        writer.Write(perf.HandleCount);
        writer.Write(perf.ProcessCount);
        writer.Write(perf.ThreadCount);

        // BasicInfo
        var basic = snapshot.Basic;
        writer.Write(basic.Valid);
        writer.Write(basic.PageSize);
        writer.Write(basic.TotalPages);
        writer.Write(basic.LowestPfn);
        writer.Write(basic.HighestPfn);

        // MemoryLists
        var lists = snapshot.EffectiveLists;
        writer.Write(lists.Valid);
        writer.Write(lists.Zero);
        writer.Write(lists.Free);
        writer.Write(lists.Modified);
        writer.Write(lists.ModifiedNoWrite);
        writer.Write(lists.Bad);
        writer.Write(lists.ModifiedPageFile);
        for (int i = 0; i < 8; i++) writer.Write(lists.ByPriority[i]);
        for (int i = 0; i < 8; i++) writer.Write(lists.RepurposedByPriority[i]);

        // Physical ranges
        writer.Write(snapshot.Ranges.Count);
        foreach (var range in snapshot.Ranges)
        {
            writer.Write(range.BasePfn);
            writer.Write(range.PageCount);
        }

        // Noms de fichiers
        var fileNames = snapshot.Pfn?.FileNames ?? new Dictionary<ulong, string>();
        writer.Write(fileNames.Count);
        foreach (var (key, name) in fileNames)
        {
            writer.Write(key);
            writer.Write(name);
        }

        // Sources privées (processus Superfetch)
        var privs = snapshot.Pfn?.PrivateSources ?? Array.Empty<PrivProcess>();
        writer.Write(privs.Count);
        foreach (var p in privs)
        {
            writer.Write(p.Pid);
            writer.Write(p.EProcess);
            writer.Write(p.WorkingSetPrivateBytes);
            writer.Write(p.NumberOfPrivatePages);
            writer.Write(p.SessionId);
            writer.Write(p.Name);
            writer.Write(p.WsTotalPages);
            writer.Write(p.Flags);
        }

        // Base PFN brute, compressée.
        var pfn = snapshot.Pfn;
        writer.Write(pfn is not null);
        if (pfn is not null)
        {
            int rawLength = PfnSnapshot.HeaderSize + pfn.Count * PfnSnapshot.EntrySize;
            writer.Write(pfn.Count);
            writer.Write((long)rawLength);
            long compressedPosition = stream.Position;
            writer.Write(0L); // longueur compressée, corrigée après écriture

            using (var gzip = new GZipStream(stream, CompressionLevel.Fastest, leaveOpen: true))
            {
                var block = new byte[CopyBlock];
                int remaining = rawLength;
                IntPtr source = pfn.Buffer;
                while (remaining > 0)
                {
                    int chunk = Math.Min(remaining, block.Length);
                    Marshal.Copy(source, block, 0, chunk);
                    gzip.Write(block, 0, chunk);
                    source += chunk;
                    remaining -= chunk;
                }
            }

            long endPosition = stream.Position;
            stream.Position = compressedPosition;
            writer.Write(endPosition - compressedPosition - 8);
            stream.Position = endPosition;
        }

        // Processus
        writer.Write(snapshot.Processes.Count);
        foreach (var p in snapshot.Processes)
        {
            writer.Write(p.Pid);
            writer.Write(p.ParentPid);
            writer.Write(p.Name);
            writer.Write(p.Threads);
            writer.Write(p.Handles);
            writer.Write(p.SessionId);
            writer.Write(p.WorkingSetPrivateBytes);
            writer.Write(p.WorkingSetBytes);
            writer.Write(p.PrivateBytes);
            writer.Write(p.VirtualBytes);
            writer.Write(p.QuotaPagedBytes);
            writer.Write(p.QuotaNonPagedBytes);
        }

        // Messages d'erreur éventuels.
        writer.Write(snapshot.PfnError ?? "");
        writer.Write(snapshot.RangesError ?? "");
        writer.Write(snapshot.FileInfoError ?? "");
        writer.Flush();
    }

    public static Snapshot Load(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);

        var magic = reader.ReadBytes(Magic.Length);
        if (!magic.AsSpan().SequenceEqual(Magic))
            throw new InvalidDataException("Ce fichier n'est pas un instantané KOVARAM (.rmap).");

        int version = reader.ReadInt32();
        if (version != Version)
            throw new InvalidDataException($"Version d'instantané non prise en charge : {version}.");

        int flags = reader.ReadInt32();
        bool demo = (flags & FlagDemo) != 0;
        bool elevated = (flags & FlagElevated) != 0;
        var capturedAt = new DateTime(reader.ReadInt64(), DateTimeKind.Utc).ToLocalTime();

        var mem = new MemoryStatus
        {
            Valid = reader.ReadBoolean(),
            TotalPhys = reader.ReadUInt64(),
            AvailPhys = reader.ReadUInt64(),
            TotalPageFile = reader.ReadUInt64(),
            AvailPageFile = reader.ReadUInt64(),
            MemoryLoad = reader.ReadUInt32(),
        };

        var perf = new PerfInfo
        {
            Valid = reader.ReadBoolean(),
            CommitTotalBytes = reader.ReadUInt64(),
            CommitLimitBytes = reader.ReadUInt64(),
            PhysicalTotalBytes = reader.ReadUInt64(),
            PhysicalAvailableBytes = reader.ReadUInt64(),
            SystemCacheBytes = reader.ReadUInt64(),
            KernelTotalBytes = reader.ReadUInt64(),
            KernelPagedBytes = reader.ReadUInt64(),
            KernelNonPagedBytes = reader.ReadUInt64(),
            HandleCount = reader.ReadUInt32(),
            ProcessCount = reader.ReadUInt32(),
            ThreadCount = reader.ReadUInt32(),
        };

        var basic = new BasicInfo
        {
            Valid = reader.ReadBoolean(),
            PageSize = reader.ReadInt32(),
            TotalPages = reader.ReadUInt32(),
            LowestPfn = reader.ReadUInt32(),
            HighestPfn = reader.ReadUInt32(),
        };

        var lists = new MemoryLists
        {
            Valid = reader.ReadBoolean(),
            Zero = reader.ReadInt64(),
            Free = reader.ReadInt64(),
            Modified = reader.ReadInt64(),
            ModifiedNoWrite = reader.ReadInt64(),
            Bad = reader.ReadInt64(),
            ModifiedPageFile = reader.ReadInt64(),
        };
        for (int i = 0; i < 8; i++) lists.ByPriority[i] = reader.ReadInt64();
        for (int i = 0; i < 8; i++) lists.RepurposedByPriority[i] = reader.ReadInt64();

        int rangeCount = reader.ReadInt32();
        if (rangeCount is < 0 or > 1_000_000)
            throw new InvalidDataException("Nombre de régions physiques invalide.");
        var ranges = new PhysicalRange[rangeCount];
        for (int i = 0; i < rangeCount; i++)
            ranges[i] = new PhysicalRange(reader.ReadUInt64(), reader.ReadUInt64());

        int fileNameCount = reader.ReadInt32();
        if (fileNameCount is < 0 or > 20_000_000)
            throw new InvalidDataException("Nombre de noms de fichiers invalide.");
        var fileNames = new Dictionary<ulong, string>(fileNameCount);
        for (int i = 0; i < fileNameCount; i++)
        {
            ulong key = reader.ReadUInt64();
            fileNames[key] = reader.ReadString();
        }

        int privCount = reader.ReadInt32();
        if (privCount is < 0 or > 5_000_000)
            throw new InvalidDataException("Nombre de sources privées invalide.");
        var privs = new PrivProcess[privCount];
        for (int i = 0; i < privCount; i++)
        {
            privs[i] = new PrivProcess
            {
                Pid = reader.ReadUInt32(),
                EProcess = reader.ReadUInt64(),
                WorkingSetPrivateBytes = reader.ReadUInt64(),
                NumberOfPrivatePages = reader.ReadUInt64(),
                SessionId = reader.ReadUInt32(),
                Name = reader.ReadString(),
                WsTotalPages = reader.ReadUInt64(),
                Flags = reader.ReadUInt32(),
            };
        }

        PfnSnapshot? pfn = null;
        if (reader.ReadBoolean())
        {
            int count = reader.ReadInt32();
            long rawLength = reader.ReadInt64();
            long compressedLength = reader.ReadInt64();
            if (count <= 0 || rawLength != PfnSnapshot.HeaderSize + (long)count * PfnSnapshot.EntrySize)
                throw new InvalidDataException("Base PFN invalide dans l'instantané.");
            if (rawLength > int.MaxValue)
                throw new InvalidDataException("Base PFN trop grande pour être chargée.");
            if (compressedLength <= 0 || compressedLength > stream.Length - stream.Position)
                throw new InvalidDataException("Données PFN compressées invalides.");

            IntPtr buffer = Nt.Alloc((int)rawLength);
            try
            {
                long gzipStart = stream.Position;
                using (var gzip = new GZipStream(stream, CompressionMode.Decompress, leaveOpen: true))
                {
                    var block = new byte[CopyBlock];
                    long remaining = rawLength;
                    IntPtr destination = buffer;
                    while (remaining > 0)
                    {
                        int chunk = (int)Math.Min(remaining, block.Length);
                        int read = gzip.ReadAtLeast(block.AsSpan(0, chunk), chunk, throwOnEndOfStream: true);
                        Marshal.Copy(block, 0, destination, read);
                        destination += read;
                        remaining -= read;
                    }
                }
                // Le flux gzip peut avoir lu un peu au-delà : on replace le curseur.
                stream.Position = gzipStart + compressedLength;

                pfn = new PfnSnapshot(buffer, count, basic, lists, ranges, fileNames, privs,
                    fileInfoError: null, demo: demo);
                buffer = IntPtr.Zero; // propriété transférée
            }
            finally
            {
                if (buffer != IntPtr.Zero)
                    Nt.Free(buffer);
            }
        }

        try
        {
            int processCount = reader.ReadInt32();
            if (processCount is < 0 or > 1_000_000)
                throw new InvalidDataException("Nombre de processus invalide.");
            var processes = new ProcessInfo[processCount];
            for (int i = 0; i < processCount; i++)
            {
                processes[i] = new ProcessInfo
                {
                    Pid = reader.ReadUInt32(),
                    ParentPid = reader.ReadUInt32(),
                    Name = reader.ReadString(),
                    Threads = reader.ReadUInt32(),
                    Handles = reader.ReadUInt32(),
                    SessionId = reader.ReadUInt32(),
                    WorkingSetPrivateBytes = reader.ReadUInt64(),
                    WorkingSetBytes = reader.ReadUInt64(),
                    PrivateBytes = reader.ReadUInt64(),
                    VirtualBytes = reader.ReadUInt64(),
                    QuotaPagedBytes = reader.ReadUInt64(),
                    QuotaNonPagedBytes = reader.ReadUInt64(),
                };
            }

            string pfnError = reader.ReadString();
            string rangesError = reader.ReadString();
            string fileInfoError = reader.ReadString();

            return new Snapshot
            {
                Elevated = elevated,
                CapturedAt = capturedAt,
                Basic = basic,
                Lists = lists,
                Perf = perf,
                MemoryStatus = mem,
                Processes = processes,
                PrivateSources = privs,
                Ranges = ranges,
                Pfn = pfn,
                PfnError = pfnError.Length == 0 ? null : pfnError,
                RangesError = rangesError.Length == 0 ? null : rangesError,
                FileInfoError = fileInfoError.Length == 0 ? null : fileInfoError,
                LoadedFromFile = true,
            };
        }
        catch
        {
            pfn?.Dispose();
            throw;
        }
    }
}
