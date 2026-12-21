using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Kovaram.Interop;
using Microsoft.Win32;

namespace Kovaram.Memory;

internal readonly record struct PluginStatus(bool Installed, bool Active, bool Legacy, string LastActivity);

internal static class Agent
{
    // Keep the old mutex and stop event so an upgrade cannot run both agents at once.
    private const string MutexName = @"Local\Kovaram.Agent.v1";
    private const string StopName = @"Local\Kovaram.Agent.Stop.v1";
    private const string ReadyName = @"Local\Kovaram.Agent.Ready.v2";
    private const string OptimizeName = @"Local\Kovaram.Agent.Optimize.v2";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "KOVARAM Plugin";
    private const string LegacyName = "Kovaram Agent";
    private static readonly string InstallFolder = AppPaths.PluginFolder;
    private static readonly string InstalledExe = AppPaths.PluginExecutable;
    private static readonly string RunCommand = $"\"{InstalledExe}\" -agent";
    private static readonly string DataFolder = AppPaths.DataFolder;
    private static readonly string LogPath = AppPaths.PluginLog;
#pragma warning disable IL3000 // Assembly.Location est vide dans une application single-file : c'est exactement le cas testé.
    private static bool Bundled => string.IsNullOrEmpty(typeof(Agent).Assembly.Location);
#pragma warning restore IL3000
    private static readonly string[] Payload = Bundled ? ["Kovaram.exe"] : ["Kovaram.exe", "Kovaram.dll", "Kovaram.deps.json", "Kovaram.runtimeconfig.json"];

    public static bool IsActive => IsSignaled(ReadyName);
    public static bool OptimizeNow() => IsActive && Signal(OptimizeName);

    public static string PluginExecutable => InstalledExe;

    public static IReadOnlyList<string> ManagedExecutables => [AppPaths.DashboardExecutable, InstalledExe];

    /// <summary>
    /// Copie locale la plus récente parmi l’exécutable courant, les copies installées
    /// et les mises à jour téléchargées. Sert à ne jamais rétrograder le plugin.
    /// </summary>
    public static (string Path, Version Version)? NewestLocalExecutable()
    {
        var candidates = new List<string> { Application.ExecutablePath, AppPaths.DashboardExecutable, InstalledExe };
        try
        {
            if (Directory.Exists(AppPaths.UpdatesFolder))
                candidates.AddRange(Directory.EnumerateFiles(AppPaths.UpdatesFolder, "Kovaram-*.exe"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // dossier de mise à jour illisible : les copies installées suffisent
        }

        (string Path, Version Version)? newest = null;
        foreach (string path in candidates.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            Version version = AppInfo.FromFile(path);
            if (version == new Version(0, 0, 0, 0))
                continue;
            if (newest is null || version > newest.Value.Version)
                newest = (path, version);
        }
        return newest;
    }

    public static PluginStatus Inspect(bool legacy)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        bool installed = string.Equals(key?.GetValue(RunName) as string, RunCommand, StringComparison.OrdinalIgnoreCase)
            && Payload.All(file => File.Exists(Path.Combine(InstallFolder, file)));
        Version installedVersion = AppInfo.FromFile(InstalledExe);
        bool outdated = installed && installedVersion != new Version(0, 0, 0, 0) && installedVersion < AppInfo.Current;
        return new(installed, IsActive, outdated || legacy || key?.GetValue(LegacyName) is string, ReadLastActivity());
    }

    public static bool LegacyTaskExists() => FindLegacyTask(out _) != null;

    public static string Install()
    {
        var newest = NewestLocalExecutable() ?? (Application.ExecutablePath, AppInfo.Current);
        Version before = AppInfo.FromFile(InstalledExe);

        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        bool needsCopy = before == new Version(0, 0, 0, 0) || newest.Version > before;
        if (needsCopy && IsActive)
            Stop();

        Directory.CreateDirectory(InstallFolder);
        Directory.CreateDirectory(AppPaths.InstallFolder);
        if (needsCopy)
        {
            CopyExecutable(newest.Path, InstalledExe);
            foreach (string name in new[] { "Kovaram.dll", "Kovaram.deps.json", "Kovaram.runtimeconfig.json" })
            {
                string source = Path.Combine(Path.GetDirectoryName(newest.Path)!, name);
                if (!File.Exists(source))
                    continue;
                try { CopyFile(source, Path.Combine(InstallFolder, name)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // l’exe est déjà à jour ; une DLL verrouillée sera recopiée plus tard
                }
            }
        }
        // La copie du dossier parent reste alignée elle aussi, sans jamais la rétrograder.
        if (File.Exists(AppPaths.DashboardExecutable))
        {
            try { CopyExecutable(newest.Path, AppPaths.DashboardExecutable); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // le plugin est la copie qui compte ; le parent peut être verrouillé
            }
        }

        if (LegacyTaskExists() && !(Nt.IsElevated && RemoveLegacyTask()))
        {
            using var helper = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "-migrate-plugin")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            }) ?? throw new InvalidOperationException(L.T("Migration du plugin impossible.", "Could not migrate the plugin."));
            helper.WaitForExit();
            if (helper.ExitCode != 0 || LegacyTaskExists())
                throw new InvalidOperationException(L.T("L’ancienne tâche KOVARAM est toujours présente.", "The old KOVARAM task is still registered."));
        }

        if (key.GetValue(LegacyName) is string) Stop();

        object? previous = key.GetValue(RunName);
        key.SetValue(RunName, RunCommand);
        try
        {
            if (!IsActive) Start();
        }
        catch
        {
            if (previous is string command)
                key.SetValue(RunName, command);
            else
                key.DeleteValue(RunName, false);
            throw;
        }

        key.DeleteValue(LegacyName, false);
        key.DeleteValue("Kovaram", false); // ancienne ouverture du tableau de bord au démarrage
        Version after = AppInfo.FromFile(InstalledExe);
        return after > before
            ? L.T($"Plugin mis à jour vers la version {AppInfo.Text(after)}. Démarrage automatique à l’ouverture de session.",
                $"Plugin updated to version {AppInfo.Text(after)}. It starts automatically at sign-in.")
            : L.T($"Plugin déjà à jour (version {AppInfo.Text(after)}). Démarrage automatique à l’ouverture de session.",
                $"Plugin already up to date (version {AppInfo.Text(after)}). It starts automatically at sign-in.");
    }

    private static void CopyExecutable(string source, string destination)
    {
        if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
            return;
        Version from = AppInfo.FromFile(source);
        Version to = AppInfo.FromFile(destination);
        if (File.Exists(destination))
        {
            if (to != new Version(0, 0, 0, 0) && from < to)
                return; // une version plus récente ne recule jamais
            if (to == new Version(0, 0, 0, 0))
            {
                // Copie illisible : on la met de côté au lieu de l’écraser à l’aveugle.
                try { File.Move(destination, destination + ".bak", overwrite: true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
            }
        }
        CopyFile(source, destination);
    }

    private static void CopyFile(string source, string destination)
    {
        string temporary = destination + ".new";
        File.Copy(source, temporary, overwrite: true);
        File.Move(temporary, destination, overwrite: true);
    }

    public static bool RemoveLegacyTask()
    {
        dynamic? task = FindLegacyTask(out var folder);
        if (task is null) return true;
        using var user = WindowsIdentity.GetCurrent();
        string principal = task.Definition.Principal.UserId;
        var taskUser = principal.StartsWith("S-1-", StringComparison.OrdinalIgnoreCase)
            ? new SecurityIdentifier(principal)
            : (SecurityIdentifier)new NTAccount(principal).Translate(typeof(SecurityIdentifier));
        if (taskUser != user.User)
            return false;
        if (task.Definition.Actions.Count != 1)
            return false;
        var action = task.Definition.Actions.Item(1);
        string target = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(InstallFolder)!, "Kovaram.exe");
        if (action.Type != 0 ||
            !string.Equals(((string)action.Path).Trim('"'), target, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(((string)action.Arguments).Trim(), "-agent", StringComparison.OrdinalIgnoreCase))
            return false;
        Signal(StopName);
        if (!SpinWait.SpinUntil(IsStopped, TimeSpan.FromSeconds(4)))
            task.Stop(0);
        if (!SpinWait.SpinUntil(IsStopped, TimeSpan.FromSeconds(4))) return false;
        folder.DeleteTask(LegacyName, 0);
        return true;
    }

    private static bool IsStopped()
    {
        if (!Mutex.TryOpenExisting(MutexName, out var mutex)) return true;
        using (mutex)
        {
            try
            {
                if (!mutex.WaitOne(0)) return false;
            }
            catch (AbandonedMutexException) { }
            mutex.ReleaseMutex();
            return true;
        }
    }

    private static object? FindLegacyTask(out dynamic folder)
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true)!)!;
        service.Connect();
        folder = service.GetFolder("\\");
        try { return folder.GetTask(LegacyName); }
        catch (FileNotFoundException) { return null; }
        catch (COMException ex) when (ex.HResult == unchecked((int)0x80070002)) { return null; }
    }

    public static void Start()
    {
        if (IsActive) return;
        using var process = Process.Start(new ProcessStartInfo(InstalledExe, "-agent")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        }) ?? throw new InvalidOperationException(L.T("Démarrage du plugin impossible.", "Could not start the plugin."));
        if (!SpinWait.SpinUntil(() => IsActive || process.HasExited, TimeSpan.FromSeconds(8)) || !IsActive)
            throw new InvalidOperationException(L.T("Le plugin n’a pas confirmé son démarrage.", "The plugin did not confirm startup."));
    }

    public static void Stop()
    {
        if (!TryStop(TimeSpan.FromSeconds(6)))
            throw new InvalidOperationException(L.T("Le plugin ne confirme pas son arrêt.", "The plugin did not confirm shutdown."));
    }

    /// <summary>Arrête le plugin s’il tourne, sans jamais lever d’exception.</summary>
    public static bool TryStop(TimeSpan wait)
    {
        if (IsStopped())
        {
            // Un agent peut être en cours de démarrage sans avoir encore pris le mutex :
            // on lui laisse un instant pour devenir actif avant d’envoyer l’ordre d’arrêt.
            if (!SpinWait.SpinUntil(() => IsActive, TimeSpan.FromMilliseconds(800)))
                return true;
        }
        Signal(StopName);
        return SpinWait.SpinUntil(IsStopped, wait);
    }

    public static void StopQuietly()
    {
        try { TryStop(TimeSpan.FromSeconds(6)); }
        catch (Exception ex) when (ex is InvalidOperationException or System.Threading.AbandonedMutexException)
        {
            // une mise à jour ne doit pas échouer sur un arrêt déjà en cours
        }
    }

    public static int Run()
    {
        // Une copie plus récente connue localement prend le relais : le démarrage
        // automatique ne peut donc pas garder éternellement une ancienne version.
        var newest = NewestLocalExecutable();
        if (newest is { } candidate && candidate.Version > AppInfo.Current &&
            !string.Equals(candidate.Path, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) &&
            TryStop(TimeSpan.FromSeconds(6)))
        {
            try
            {
                Process.Start(new ProcessStartInfo(candidate.Path, "-agent")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                })?.Dispose();
                return 0;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                // on continue avec cette copie
            }
        }

        using var mutex = new Mutex(false, MutexName);
        try
        {
            if (!mutex.WaitOne(0)) return 0;
        }
        catch (AbandonedMutexException) { }

        try
        {
            using var stop = new EventWaitHandle(false, EventResetMode.ManualReset, StopName);
            using var optimize = new EventWaitHandle(false, EventResetMode.AutoReset, OptimizeName);
            using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, ReadyName);
            KeepManagedCopiesCurrent();
            using var tray = new Ui.PluginTray(stop, optimize, ready);
            Application.Run(tray);
            return 0;
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    /// <summary>Aligne les copies gérées sur l’exécutable courant sans jamais les rétrograder.</summary>
    private static void KeepManagedCopiesCurrent()
    {
        string self = Application.ExecutablePath;
        foreach (string target in ManagedExecutables)
        {
            try
            {
                if (target.Equals(self, StringComparison.OrdinalIgnoreCase) || !File.Exists(target))
                    continue;
                Version installed = AppInfo.FromFile(target);
                if (installed == new Version(0, 0, 0, 0) || installed >= AppInfo.Current)
                    continue;
                CopyExecutable(self, target);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // la copie sera retentée à la prochaine occasion
            }
        }
    }

    public static void Watch(EventWaitHandle stop, EventWaitHandle optimize, Action<string, bool> report, CancellationToken token)
    {
        WaitHandle[] handles = [stop, optimize];
        using var utilization = new UsageMonitor();
        long lastClean = 0;
        int highSamples = 0;
        int cpuSamples = 0;
        int gpuSamples = 0;
        int interval = 3;
        while (!token.IsCancellationRequested)
        {
            int request = WaitHandle.WaitAny(handles, TimeSpan.FromSeconds(interval));
            if (request == 0 || token.IsCancellationRequested) break;
            bool manual = request == 1;
            try
            {
                var pressure = Pressure.Measure();
                bool cpuEnabled = ResourceOptions.On("CPU");
                bool gpuEnabled = ResourceOptions.On("GPU");
                var usage = cpuEnabled || gpuEnabled ? utilization.Sample(includeGpuProcesses: gpuEnabled) : default;
                highSamples = pressure.IsHigh ? Math.Min(3, highSamples + 1) : 0;
                cpuSamples = cpuEnabled && usage.Cpu >= 85 ? Math.Min(2, cpuSamples + 1) : 0;
                gpuSamples = gpuEnabled && usage.Gpu >= 90 ? Math.Min(2, gpuSamples + 1) : 0;
                interval = pressure.IsHigh || cpuSamples > 0 || gpuSamples > 0 ? 4 : 10;
                bool ramPressure = highSamples >= 3;
                bool cpuPressure = cpuSamples >= 2;
                bool gpuPressure = gpuSamples >= 2;
                if (!manual && ((!ramPressure && !cpuPressure && !gpuPressure) || (lastClean != 0 &&
                    Stopwatch.GetElapsedTime(lastClean) < TimeSpan.FromMinutes(3))))
                    continue;

                lastClean = Stopwatch.GetTimestamp();
                highSamples = cpuSamples = gpuSamples = 0;
                report(manual ? MemoryActions.RunInteractive() :
                    MemoryOptimizer.Optimize(ramPressure, cpuPressure, gpuPressure ? usage.GpuProcesses : null, token), manual);
                // Requests arriving during this pass are covered by the same optimization.
                optimize.WaitOne(0);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
            catch (Exception ex) { report(ex.Message, manual); }
        }
    }

    private static bool IsSignaled(string name)
    {
        if (!EventWaitHandle.TryOpenExisting(name, out var signal)) return false;
        using (signal) return signal.WaitOne(0);
    }

    private static bool Signal(string name)
    {
        try
        {
            if (!EventWaitHandle.TryOpenExisting(name, out var signal)) return false;
            using (signal) return signal.Set();
        }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static string ReadLastActivity()
    {
        try
        {
            if (File.Exists(LogPath))
                return File.ReadLines(LogPath).LastOrDefault() ?? "";
        }
        catch (IOException) { }
        return "";
    }

    public static void Record(string message)
    {
        try
        {
            Directory.CreateDirectory(DataFolder);
            if (File.Exists(LogPath) && new FileInfo(LogPath).Length >= 32768)
                File.WriteAllLines(LogPath, File.ReadLines(LogPath).TakeLast(100).ToArray());
            File.AppendAllText(LogPath, $"{DateTime.Now:HH:mm:ss} · {message}{Environment.NewLine}");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
