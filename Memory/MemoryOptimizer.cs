using System.Diagnostics;
using System.Runtime.InteropServices;
using Kovaram.Interop;
using Microsoft.Win32.SafeHandles;

namespace Kovaram.Memory;

internal readonly record struct Pressure(int LoadPercent, int CommitPercent, long AvailMb, long StandbyMb,
    long TotalMb, bool WindowsLow)
{
    private static readonly SafeWaitHandle LowMemory = CreateMemoryResourceNotification(0);

    [DllImport("kernel32.dll")]
    private static extern SafeWaitHandle CreateMemoryResourceNotification(int type);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryMemoryResourceNotification(SafeWaitHandle handle,
        [MarshalAs(UnmanagedType.Bool)] out bool state);

    public bool IsHigh => TotalMb > 0 && (WindowsLow ||
        (AvailMb < Math.Clamp(TotalMb / 7, 512, 4096) && (LoadPercent >= 85 || CommitPercent >= 94)));

    public static Pressure Measure()
    {
        var mem = MemoryReader.QueryMemoryStatus();
        var perf = MemoryReader.QueryPerformance();
        var lists = MemoryReader.QueryMemoryLists();
        const long mb = 1024 * 1024;
        int commit = perf.Valid && perf.CommitLimitBytes > 0
            ? (int)(100.0 * perf.CommitTotalBytes / perf.CommitLimitBytes) : 0;
        bool low = !LowMemory.IsInvalid && QueryMemoryResourceNotification(LowMemory, out bool state) && state;
        return new((int)mem.MemoryLoad, commit, (long)(mem.AvailPhys / mb),
            lists.Valid ? lists.Standby * Environment.SystemPageSize / mb : 0,
            (long)(mem.TotalPhys / mb), low);
    }

    public string LevelName => TotalMb == 0 ? L.T("indisponible", "unavailable")
        : IsHigh ? L.T("√©lev√©e", "high") : L.T("normale", "normal");
}

internal static class MemoryOptimizer
{
    private const long Mb = 1024 * 1024;
    private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    private static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly string ProgramFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    private static readonly string ProgramFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

    // Unknown applications are excluded, including games running in a window or minimized.
    private static readonly HashSet<string> BackgroundImages = new(StringComparer.OrdinalIgnoreCase)
    {
        Path.Combine(Windows, "System32", "SearchIndexer.exe"),
        Path.Combine(Windows, "System32", "SearchProtocolHost.exe"),
        Path.Combine(Windows, "System32", "SearchFilterHost.exe"),
        Path.Combine(Windows, "SystemApps", "MicrosoftWindows.Client.CBS_cw5n1h2txyewy", "SearchHost.exe"),
        Path.Combine(Windows, "SystemApps", "Microsoft.Windows.Search_cw5n1h2txyewy", "SearchApp.exe"),
        Path.Combine(Local, "Microsoft", "OneDrive", "OneDrive.exe"),
        Path.Combine(ProgramFiles, "Microsoft OneDrive", "OneDrive.exe"),
        Path.Combine(ProgramFilesX86, "Microsoft OneDrive", "OneDrive.exe"),
        Path.Combine(ProgramFiles, "Dropbox", "Client", "Dropbox.exe"),
        Path.Combine(ProgramFilesX86, "Dropbox", "Client", "Dropbox.exe"),
        Path.Combine(Local, "Dropbox", "Client", "Dropbox.exe"),
    };

    private delegate bool WindowVisitor(nint window, nint parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(WindowVisitor visitor, nint parameter);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags,
        System.Text.StringBuilder path, ref int length);

    [DllImport("kernel32.dll")]
    private static extern uint ProcessIdToSessionId(uint processId, out uint sessionId);

    [DllImport("psapi.dll")]
    private static extern bool EmptyWorkingSet(SafeProcessHandle process);

    private static readonly Dictionary<string, long> NextAttempt = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Names = new(BackgroundImages.Select(Path.GetFileName)!, StringComparer.OrdinalIgnoreCase)
        { "Widgets.exe", "WidgetService.exe" };

    private static bool AllowedImage(string path)
    {
        if (BackgroundImages.Contains(path)) return true;
        string relative = Path.GetRelativePath(Path.Combine(ProgramFiles, "WindowsApps"), path);
        var parts = relative.Split(Path.DirectorySeparatorChar);
        if (!parts[0].EndsWith("__8wekyb3d8bbwe", StringComparison.OrdinalIgnoreCase)) return false;
        string inside = string.Join(Path.DirectorySeparatorChar, parts.Skip(1));
        return (parts[0].StartsWith("MicrosoftWindows.Client.WebExperience_", StringComparison.OrdinalIgnoreCase)
                && inside.Equals(@"Dashboard\Widgets.exe", StringComparison.OrdinalIgnoreCase))
            || (parts[0].StartsWith("Microsoft.WidgetsPlatformRuntime_", StringComparison.OrdinalIgnoreCase)
                && inside.Equals(@"WidgetService\WidgetService.exe", StringComparison.OrdinalIgnoreCase));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Io { public ulong Reads, Writes, Other, ReadBytes, WriteBytes, OtherBytes; }

    [DllImport("kernel32.dll")]
    private static extern bool GetProcessIoCounters(SafeProcessHandle process, out Io io);
    [DllImport("kernel32.dll")]
    private static extern bool GetProcessTimes(SafeProcessHandle process, out long created, out long exited, out long kernel, out long user);
    [DllImport("kernel32.dll")]
    private static extern uint GetPriorityClass(SafeProcessHandle process);
    [DllImport("kernel32.dll")]
    private static extern bool SetPriorityClass(SafeProcessHandle process, uint priority);
    [DllImport("gdi32.dll")]
    private static extern int D3DKMTGetProcessSchedulingPriorityClass(SafeProcessHandle process, out int priority);
    [DllImport("gdi32.dll")]
    private static extern int D3DKMTSetProcessSchedulingPriorityClass(SafeProcessHandle process, int priority);

    private static bool Sample(SafeProcessHandle process, out long cpu, out ulong traffic)
    {
        cpu = 0;
        traffic = 0;
        if (!GetProcessTimes(process, out _, out _, out long kernel, out long user) ||
            !GetProcessIoCounters(process, out var io)) return false;
        cpu = kernel + user;
        traffic = io.ReadBytes + io.WriteBytes;
        return true;
    }

    private static bool Hidden(uint pid)
    {
        if (GetWindowThreadProcessId(GetForegroundWindow(), out uint foreground) == 0 || foreground == pid)
            return false;
        return EnumWindows((window, _) => !IsWindowVisible(window) ||
            GetWindowThreadProcessId(window, out uint owner) != 0 && owner != pid, 0);
    }

    private static void Wait(int milliseconds, CancellationToken token)
    {
        if (token.WaitHandle.WaitOne(milliseconds)) token.ThrowIfCancellationRequested();
    }

    private static string YieldResources(SafeProcessHandle process, uint pid, bool yieldCpu, bool yieldGpu, CancellationToken token)
    {
        bool cpu = yieldCpu && ResourceOptions.On("CPU") && GetPriorityClass(process) == 0x20 && SetPriorityClass(process, 0x4000);
        bool gpu = false;
        try
        {
            gpu = yieldGpu && ResourceOptions.On("GPU") && D3DKMTGetProcessSchedulingPriorityClass(process, out int priority) == 0 && priority == 2 &&
                D3DKMTSetProcessSchedulingPriorityClass(process, 1) == 0;
            if (gpu || cpu)
                for (int i = 0; i < 10 && Hidden(pid) && ((cpu && ResourceOptions.On("CPU")) || (gpu && ResourceOptions.On("GPU"))); i++)
                    Wait(500, token);
        }
        finally
        {
            if (gpu && D3DKMTGetProcessSchedulingPriorityClass(process, out int current) == 0 && current == 1)
                D3DKMTSetProcessSchedulingPriorityClass(process, 2);
            if (cpu && GetPriorityClass(process) == 0x4000) SetPriorityClass(process, 0x20);
        }
        return cpu || gpu ? L.T("PrioritÈ temporairement rÈduite", "Priority temporarily reduced") +
            " ∑ " + (cpu && gpu ? "CPU + GPU" : cpu ? "CPU" : "GPU")
            : L.T("T‚che active prÈservÈe.", "Active task preserved.");
    }

    public static string Optimize(bool ramPressure, bool cpuPressure, IReadOnlyDictionary<uint, double>? gpuProcesses, CancellationToken token)
    {
        using var gate = new Mutex(false, @"Local\Kovaram.Optimize.v2");
        try
        {
            if (!gate.WaitOne(0))
                return L.T("Optimisation d√©j√† en cours.", "Optimization already in progress.");
        }
        catch (AbandonedMutexException) { }

        try
        {
            var before = MemoryReader.QueryMemoryStatus();
            ulong target = (ulong)Math.Clamp((long)(before.TotalPhys / 256), 32 * Mb, 128 * Mb);
            using var self = Process.GetCurrentProcess();
            var candidates = MemoryReader.QueryProcesses()
                .Where(p => (cpuPressure || gpuProcesses?.GetValueOrDefault(p.Pid) >= 5 ||
                    ramPressure && p.WorkingSetPrivateBytes >= target) && p.SessionId == (uint)self.SessionId && Names.Contains(p.Name))
                .OrderByDescending(p => p.WorkingSetPrivateBytes);

            int sampled = 0;
            foreach (var candidate in candidates)
            {
                token.ThrowIfCancellationRequested();
                if (!cpuPressure && gpuProcesses is null && !Pressure.Measure().IsHigh) break;
                if (!Hidden(candidate.Pid)) continue;
                using var process = OpenProcess(0x1100, false, candidate.Pid);
                if (process.IsInvalid || ProcessIdToSessionId(candidate.Pid, out uint session) == 0 ||
                    session != (uint)self.SessionId) continue;
                var image = new System.Text.StringBuilder(32768);
                int length = image.Capacity;
                if (!QueryFullProcessImageName(process, 0, image, ref length)) continue;
                string path = image.ToString();
                if (!AllowedImage(path) || NextAttempt.GetValueOrDefault(path) > Environment.TickCount64) continue;
                if (!Sample(process, out long cpu, out ulong io)) continue;
                if (++sampled > 6) break;
                Wait(1000, token);
                if (!Hidden(candidate.Pid) || !Sample(process, out long currentCpu, out ulong currentIo)) continue;
                long cpuTime = currentCpu - cpu;
                bool yieldCpu = cpuPressure && cpuTime > TimeSpan.TicksPerMillisecond * 100;
                bool yieldGpu = gpuProcesses?.GetValueOrDefault(candidate.Pid) >= 5;
                if (yieldCpu || yieldGpu)
                {
                    using var scheduling = OpenProcess(0x1200, false, candidate.Pid);
                    if (!scheduling.IsInvalid && Hidden(candidate.Pid))
                    {
                        NextAttempt[path] = Environment.TickCount64 + 180000;
                        return YieldResources(scheduling, candidate.Pid, yieldCpu, yieldGpu, token);
                    }
                }
                if (!ramPressure || !Pressure.Measure().IsHigh || candidate.WorkingSetPrivateBytes < target ||
                    cpuTime > TimeSpan.TicksPerMillisecond * 30 || currentIo - io > 256 * 1024) continue;

                try
                {
                    using var observed = Process.GetProcessById((int)candidate.Pid);
                    long initial = observed.WorkingSet64;
                    if (!EmptyWorkingSet(process)) continue;
                    NextAttempt[path] = Environment.TickCount64 + 1800000;
                    observed.Refresh();
                    long immediatelyAfter = observed.WorkingSet64;
                    Wait(5500, token);
                    observed.Refresh();
                    long remaining = Math.Max(0, initial - observed.WorkingSet64);
                    long released = Math.Max(0, initial - immediatelyAfter);
                    if (released < 4 * Mb || remaining < released / 2)
                        return L.T("MÈmoire vite reprise ou gain faible ∑ nouvelle tentative dans 30 min.",
                            "Memory quickly reused or small gain ∑ retry in 30 min.");
                    NextAttempt[path] = Environment.TickCount64 + 600000;
                    return $"{candidate.Name} ∑ " + L.T("MÈmoire rÈsidente rÈduite de ", "Resident memory reduced by ") +
                        Nt.FormatBytes((ulong)remaining);
                }
                catch (InvalidOperationException) { continue; }
                catch (ArgumentException) { continue; }
                catch (System.ComponentModel.Win32Exception) { continue; }
            }
            return L.T("Aucune t‚che de fond admissible ‡ allÈger.", "No eligible background task to trim.");
        }
        finally
        {
            gate.ReleaseMutex();
        }
    }
}

internal static class ResourceOptions
{
    private const string Key = @"Software\Kovaram\Resources";
    public static bool On(string name) =>
        Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\" + Key, name, 0) is int value && value == 1;
    public static void Toggle(string name)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Key);
        key.SetValue(name, On(name) ? 0 : 1);
    }
}
