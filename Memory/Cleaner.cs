using System.Diagnostics;
using System.Runtime.InteropServices;
using Kovaram.Interop;

namespace Kovaram.Memory;

/// <summary>Résultat d'un nettoyage, avec les mesures avant/après.</summary>
public sealed record CleanReport(
    bool Ok,
    string Message,
    long FreedBytes,
    uint LoadBefore,
    uint LoadAfter,
    bool Partial = false,
    DateTime When = default);

/// <summary>
/// Nettoyage mémoire. En administrateur : commandes système de RAMMap
/// (NtSetSystemInformation). Sans élévation : réduction des working sets de tous
/// les processus accessibles (SetProcessWorkingSetSizeEx), ce que Windows autorise
/// pour les processus de l'utilisateur.
/// </summary>
public static class Cleaner
{
    private static readonly object Gate = new();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessWorkingSetSizeEx(IntPtr process, IntPtr min, IntPtr max, uint flags);

    private const uint ProcessSetQuota = 0x0100;
    private const uint ProcessQueryLimited = 0x1000;

    /// <summary>Processus jamais réduits automatiquement (fluidité de l'affichage et du son).</summary>
    private static readonly HashSet<string> Protected = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Registry", "Idle", "MemCompression", "Secure System", "csrss.exe", "smss.exe",
        "wininit.exe", "dwm.exe", "audiodg.exe", "lsass.exe", "services.exe",
    };

    public static bool CanPurgeLists => Nt.IsElevated;

    public static string Name(EmptyKind kind) => kind switch
    {
        EmptyKind.WorkingSets => L.T("Vider les working sets", "Empty working sets"),
        EmptyKind.SystemWorkingSet => L.T("Vider le cache système", "Empty system working set"),
        EmptyKind.ModifiedPageList => L.T("Vider la liste modifiée", "Empty modified page list"),
        EmptyKind.StandbyList => L.T("Vider la liste standby", "Empty standby list"),
        EmptyKind.Priority0StandbyList => L.T("Vider la standby priorité 0", "Empty priority 0 standby list"),
        _ => kind.ToString(),
    };

    /// <summary>Une action du menu « Vider » (identique à RAMMap), avec repli non-admin.</summary>
    public static CleanReport Run(EmptyKind kind)
    {
        lock (Gate)
        {
            var before = Measure();
            CleanReport report = kind == EmptyKind.WorkingSets
                ? RunWorkingSets(excludePid: 0, paced: false)
                : RunSystemCommand(kind);
            return Finish(report, before, preferFree: kind is EmptyKind.StandbyList or EmptyKind.Priority0StandbyList);
        }
    }

    /// <summary>
    /// « Tout optimiser » : working sets, puis liste modifiée et standby si administrateur.
    /// </summary>
    public static CleanReport OptimizeAll(int excludePid = 0, bool paced = false)
    {
        lock (Gate)
        {
            var before = Measure();
            var parts = new List<string>();
            bool ok = true;
            bool partial = false;

            var ws = RunWorkingSets(excludePid, paced);
            ok &= ws.Ok;
            partial |= ws.Partial;
            parts.Add(ws.Message);

            if (Nt.IsElevated)
            {
                foreach (var kind in new[] { EmptyKind.ModifiedPageList, EmptyKind.StandbyList })
                {
                    var r = RunSystemCommand(kind);
                    ok &= r.Ok;
                    if (!r.Ok) parts.Add(r.Message);
                }
            }
            else
            {
                partial = true;
            }

            string message = ok
                ? (Nt.IsElevated
                    ? L.T("Optimisation complète : working sets · modifiée · standby",
                          "Full optimization: working sets · modified · standby")
                    : L.T("Working sets réduits · administrateur requis pour modifiée et standby",
                          "Working sets trimmed · administrator required for modified and standby"))
                : string.Join(" · ", parts);
            return Finish(new CleanReport(ok, message, 0, 0, 0, partial), before, preferFree: Nt.IsElevated);
        }
    }

    /// <summary>
    /// Nettoyage automatique pendant le jeu : réduit les working sets en arrière-plan
    /// (jamais celui du jeu), au rythme d'un processus à la fois pour éviter les saccades.
    /// </summary>
    public static CleanReport TrimBackground(int foregroundPid)
    {
        lock (Gate)
        {
            var before = Measure();
            var r = RunWorkingSets(foregroundPid, paced: true);
            if (Nt.IsElevated)
                RunSystemCommand(EmptyKind.ModifiedPageList);
            return Finish(r, before, preferFree: false);
        }
    }

    /// <summary>Purge de la standby (style ISLC) : libère de la mémoire réellement « Free ».</summary>
    public static CleanReport PurgeStandby(bool lowPriorityOnly)
    {
        lock (Gate)
        {
            var before = Measure();
            var r = RunSystemCommand(lowPriorityOnly ? EmptyKind.Priority0StandbyList : EmptyKind.StandbyList);
            return Finish(r, before, preferFree: true);
        }
    }

    // --------------------------------------------------------------------------------

    private readonly record struct Sample(ulong Avail, long FreePages, uint Load, ulong WsTotal);

    private static Sample Measure()
    {
        var mem = MemoryReader.QueryMemoryStatus();
        var lists = MemoryReader.QueryMemoryLists();
        return new Sample(mem.AvailPhys, lists.Valid ? lists.Zero + lists.Free : 0, mem.MemoryLoad, 0);
    }

    private static CleanReport Finish(CleanReport report, Sample before, bool preferFree)
    {
        // Laisse le gestionnaire de mémoire mettre à jour ses compteurs.
        Thread.Sleep(120);
        var after = Measure();
        long freedFree = (after.FreePages - before.FreePages) * 4096L;
        long freedAvail = (long)after.Avail - (long)before.Avail;
        long freed = report.FreedBytes > 0 ? report.FreedBytes : preferFree ? freedFree : Math.Max(freedAvail, freedFree);
        return report with
        {
            FreedBytes = Math.Max(0, freed),
            LoadBefore = before.Load,
            LoadAfter = after.Load,
            When = DateTime.Now,
        };
    }

    private static CleanReport RunSystemCommand(EmptyKind kind)
    {
        if (!Nt.IsElevated)
        {
            return new CleanReport(false,
                L.T($"{Name(kind)} : nécessite l'administrateur (Windows réserve cette liste au système).",
                    $"{Name(kind)}: requires administrator (Windows reserves this list to the system)."),
                0, 0, 0, Partial: true);
        }

        Nt.EnableRequiredPrivileges();

        if (kind == EmptyKind.SystemWorkingSet)
        {
            bool ok = Nt.SetSystemFileCacheSize(UIntPtr.MaxValue, UIntPtr.MaxValue, 0);
            if (!ok)
            {
                int err = Marshal.GetLastWin32Error();
                return new CleanReport(false,
                    $"{Name(kind)} : {new System.ComponentModel.Win32Exception(err).Message}", 0, 0, 0);
            }
            return new CleanReport(true, Name(kind) + " ✓", 0, 0, 0);
        }

        int command = kind switch
        {
            EmptyKind.WorkingSets => Nt.MemoryEmptyWorkingSets,
            EmptyKind.ModifiedPageList => Nt.MemoryFlushModifiedList,
            EmptyKind.StandbyList => Nt.MemoryPurgeStandbyList,
            EmptyKind.Priority0StandbyList => Nt.MemoryPurgeLowPriorityStandbyList,
            _ => -1,
        };
        if (command < 0)
            return new CleanReport(false, "?", 0, 0, 0);

        IntPtr buffer = Marshal.AllocHGlobal(4);
        try
        {
            Marshal.WriteInt32(buffer, command);
            int status = Nt.NtSetSystemInformation(Nt.SystemMemoryListInformation, buffer, 4);
            return status >= 0
                ? new CleanReport(true, Name(kind) + " ✓", 0, 0, 0)
                : new CleanReport(false, $"{Name(kind)} : {Nt.StatusName(status)}", 0, 0, 0);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>
    /// Working sets. Administrateur sans exclusion : commande système (comme RAMMap).
    /// Sinon : processus par processus, en ignorant ceux qu'on ne peut pas ouvrir.
    /// </summary>
    private static CleanReport RunWorkingSets(int excludePid, bool paced)
    {
        var processes = MemoryReader.QueryProcesses();
        ulong wsBefore = 0;
        foreach (var p in processes) wsBefore += p.WorkingSetPrivateBytes;

        if (Nt.IsElevated && excludePid == 0 && !paced)
        {
            var system = RunSystemCommand(EmptyKind.WorkingSets);
            if (system.Ok)
                return system with { FreedBytes = WorkingSetDrop(wsBefore) };
        }
        else if (Nt.IsElevated)
        {
            // SeDebugPrivilege permet d'ouvrir aussi les processus des autres comptes.
            Nt.EnablePrivilege(Nt.SeDebugPrivilege);
        }

        int self = Environment.ProcessId;
        int trimmed = 0;
        int denied = 0;
        int index = 0;

        // Les plus gros d'abord : l'essentiel du gain arrive tout de suite.
        foreach (var p in processes.OrderByDescending(p => p.WorkingSetBytes))
        {
            if (p.Pid is 0 or 4 || p.Pid == (uint)excludePid || Protected.Contains(p.Name))
                continue;
            if (p.WorkingSetBytes < 4 * 1024 * 1024 && p.Pid != (uint)self)
                continue; // gain négligeable, inutile de réveiller le processus

            IntPtr handle = OpenProcess(ProcessSetQuota | ProcessQueryLimited, false, p.Pid);
            if (handle == IntPtr.Zero)
            {
                denied++;
                continue;
            }
            try
            {
                if (SetProcessWorkingSetSizeEx(handle, new IntPtr(-1), new IntPtr(-1), 0))
                    trimmed++;
                else
                    denied++;
            }
            finally
            {
                CloseHandle(handle);
            }

            // En jeu : une courte pause tous les quelques processus lisse la charge disque/CPU.
            if (paced && ++index % 4 == 0)
                Thread.Sleep(3);
        }

        long freed = WorkingSetDrop(wsBefore);
        bool partial = denied > 0 && !Nt.IsElevated;
        string message = L.T(
            $"Working sets réduits : {trimmed} processus" + (partial ? $" ({denied} protégés, admin requis)" : ""),
            $"Working sets trimmed: {trimmed} processes" + (partial ? $" ({denied} protected, admin required)" : ""));
        return new CleanReport(trimmed > 0, message, freed, 0, 0, partial);
    }

    private static long WorkingSetDrop(ulong before)
    {
        ulong after = 0;
        foreach (var p in MemoryReader.QueryProcesses()) after += p.WorkingSetPrivateBytes;
        return before > after ? (long)(before - after) : 0;
    }

    /// <summary>Réduit le working set de KOVARAM lui-même (appelé quand la fenêtre est cachée).</summary>
    public static void TrimSelf()
    {
        try
        {
            GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
            using var self = Process.GetCurrentProcess();
            SetProcessWorkingSetSizeEx(self.Handle, new IntPtr(-1), new IntPtr(-1), 0);
        }
        catch
        {
            // sans importance
        }
    }
}
