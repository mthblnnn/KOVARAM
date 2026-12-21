using System.ComponentModel;
using System.Diagnostics;

namespace Kovaram.Update;

/// <summary>
/// Petite instance détachée de KOVARAM qui remplace les anciens exécutables pendant
/// que l’application principale est fermée. Le nouveau fichier n’est jamais verrouillé
/// puisqu’il s’exécute depuis le dossier de téléchargement.
/// </summary>
internal static class UpdateApplier
{
    public const string Switch = "-apply-update";
    public const string RestartAgentSwitch = "--agent";

    public static bool Matches(string[] args) =>
        args.Length >= 3 && args[0].Equals(Switch, StringComparison.OrdinalIgnoreCase) &&
        int.TryParse(args[1], out _);

    public static int Run(string[] args)
    {
        if (!int.TryParse(args[1], out int processId))
            return 2;
        string restart = args[2];
        bool restartAgent = args.Skip(3).Any(arg => arg.Equals(RestartAgentSwitch, StringComparison.OrdinalIgnoreCase));
        var targets = args.Skip(3).Where(path => !string.IsNullOrWhiteSpace(path) &&
                !path.Equals(RestartAgentSwitch, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string self = Environment.ProcessPath ?? "";

        Log($"Mise à jour {AppInfo.CurrentText} : attente du processus {processId}.");
        bool exited = false;
        try
        {
            using var process = Process.GetProcessById(processId);
            exited = process.WaitForExit(TimeSpan.FromMinutes(2));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            exited = true; // déjà fermé ou inaccessible : on continue vers la relance
        }
        if (!exited)
        {
            Log("Le processus principal ne s’est pas arrêté : installation annulée.");
            return 1;
        }

        int failures = 0;
        foreach (string target in targets)
        {
            if (target.Equals(self, StringComparison.OrdinalIgnoreCase) || !File.Exists(target))
                continue;
            string temporary = target + ".new";
            bool copied = false;
            for (int attempt = 0; attempt < 40 && !copied; attempt++)
            {
                try
                {
                    // Copie temporaire puis renommage : un exe tronqué ne peut pas remplacer l’ancien.
                    File.Copy(self, temporary, overwrite: true);
                    File.Move(temporary, target, overwrite: true);
                    copied = true;
                    Log($"Installé : {target} ({AppInfo.Text(AppInfo.FromFile(target))})");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    try { File.Delete(temporary); }
                    catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
                    if (attempt == 39)
                    {
                        failures++;
                        Log($"Échec pour {target} : {ex.Message}");
                    }
                    else Thread.Sleep(500);
                }
            }
        }

        if (restartAgent)
        {
            string plugin = targets.FirstOrDefault(target =>
                target.Equals(AppPaths.PluginExecutable, StringComparison.OrdinalIgnoreCase)) ?? AppPaths.PluginExecutable;
            try
            {
                if (File.Exists(plugin))
                {
                    Process.Start(new ProcessStartInfo(plugin, "-agent")
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                    })?.Dispose();
                    Log("Plugin relancé.");
                }
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                failures++;
                Log($"Relance du plugin impossible : {ex.Message}");
            }
        }

        if (File.Exists(restart))
        {
            try
            {
                Process.Start(new ProcessStartInfo(restart) { UseShellExecute = true })?.Dispose();
                Log($"Relancé : {restart}");
            }
            catch (Exception ex) when (ex is Win32Exception or IOException)
            {
                failures++;
                Log($"Relance impossible : {ex.Message}");
            }
        }

        return failures == 0 ? 0 : 1;
    }

    private static void Log(string message)
    {
        try
        {
            string folder = Path.GetDirectoryName(AppPaths.UpdateLog)!;
            Directory.CreateDirectory(folder);
            if (File.Exists(AppPaths.UpdateLog) && new FileInfo(AppPaths.UpdateLog).Length > 32768)
                File.WriteAllLines(AppPaths.UpdateLog, File.ReadLines(AppPaths.UpdateLog).TakeLast(80).ToArray());
            File.AppendAllText(AppPaths.UpdateLog,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} · {message}{Environment.NewLine}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // journal facultatif
        }
    }
}
