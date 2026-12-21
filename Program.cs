using System.Runtime.InteropServices;
using Kovaram.Memory;
using Kovaram.Ui;
using Kovaram.Update;

namespace Kovaram;

internal static class Program
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    private const string MutexName = @"Local\KOVARAM.SingleInstance.v1";
    private static Mutex? _instanceMutex;

    /// <summary>Vrai si cette instance détient le verrou d'instance unique.</summary>
    private static bool AcquireSingleInstance(TimeSpan wait)
    {
        try
        {
            _instanceMutex ??= new Mutex(false, MutexName);
            try
            {
                return _instanceMutex.WaitOne(wait);
            }
            catch (AbandonedMutexException)
            {
                return true; // l'instance précédente s'est arrêtée brutalement
            }
        }
        catch
        {
            return true; // en cas de doute, on démarre
        }
    }

    public static void ReleaseSingleInstance()
    {
        try { _instanceMutex?.ReleaseMutex(); } catch { }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        // L’installeur détaché n’a besoin d’aucune interface : il remplace les fichiers
        // pendant que l’application est fermée, puis la relance.
        if (UpdateApplier.Matches(args))
            return UpdateApplier.Run(args);

        AppPaths.Ensure();
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ShowFatal(e.Exception);

        L.Apply("en");

        if (args.Contains("-version", StringComparer.OrdinalIgnoreCase) ||
            args.Contains("--version", StringComparer.OrdinalIgnoreCase))
        {
            WriteCli($"KOVARAM {AppInfo.CurrentText}");
            return 0;
        }

        if (args is [var operation, CleanupPipe.Switch, var pipe] && Guid.TryParseExact(pipe, "N", out var pipeId))
        {
            if (operation == MemoryActions.CleanupSwitch) return CleanupPipe.RunWorker(pipeId, null);
            if (MemoryActions.TryParseSwitch(operation, out var kind)) return CleanupPipe.RunWorker(pipeId, kind);
            return MemoryActions.Unavailable;
        }
        if (args is [MemoryActions.CleanupSwitch]) return MemoryActions.RunSequence();

        if (args.Contains("-migrate-plugin", StringComparer.OrdinalIgnoreCase))
        {
            try { return Agent.RemoveLegacyTask() ? 0 : 1; }
            catch { return 1; }
        }
        if (args.Contains("-agent", StringComparer.OrdinalIgnoreCase) ||
            args.Contains("-tray", StringComparer.OrdinalIgnoreCase))
            return Agent.Run();

        bool demo = args.Any(a => a.Equals("-demo", StringComparison.OrdinalIgnoreCase));
        if (args.Any(a => a is "-?" or "/?" or "-h" or "--help" or "/help"))
        {
            MessageBox.Show(L.T(
                "KOVARAM — analyse et nettoyage de la mémoire Windows\n\n" +
                "Utilisation : Kovaram.exe [option]\n\n" +
                "-demo   ouvre l'analyse détaillée avec des données de démonstration\n" +
                "-tray   lance le plugin dans la zone de notification\n" +
                "-tab <nom>   ouvre l'analyse détaillée sur un onglet (usecounts, processes, priority, physical, ranges, filesummary, filedetails)\n" +
                "-open <fichier.rmap>   ouvre un instantané enregistré\n" +
                "-save <fichier.rmap>   enregistre un instantané complet puis quitte\n" +
                "-export <fichier.xml>  exporte un résumé XML puis quitte\n" +
                "-Ew     vide les working sets (fonctionne aussi sans administrateur)\n" +
                "-Es     vide le working set du cache système (admin)\n" +
                "-Em     vide la liste des pages modifiées (admin)\n" +
                "-Et     vide la liste standby (admin)\n" +
                "-E0     vide la liste standby de priorité 0 (admin)",
                "KOVARAM — Windows memory analysis and cleanup\n\n" +
                "Usage: Kovaram.exe [option]\n\n" +
                "-demo   open the detailed analysis with demo data\n" +
                "-tray   start the plugin in the notification area\n" +
                "-tab <name>   open the detailed analysis on a tab (usecounts, processes, priority, physical, ranges, filesummary, filedetails)\n" +
                "-open <file.rmap>   open a saved snapshot\n" +
                "-save <file.rmap>   save a full snapshot then exit\n" +
                "-export <file.xml>  export an XML summary then exit\n" +
                "-Ew     empty working sets (also works without administrator)\n" +
                "-Es     empty the system cache working set (admin)\n" +
                "-Em     empty the modified page list (admin)\n" +
                "-Et     empty the standby list (admin)\n" +
                "-E0     empty the priority 0 standby list (admin)"),
                "KOVARAM", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }

        foreach (var arg in args)
        {
            if (arg.Equals("-accepteula", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!MemoryActions.TryParseSwitch(arg, out var kind))
                continue;

            var result = MemoryActions.Run(kind);
            WriteCli($"{MemoryActions.Name(kind)} : {result.Message}");
            return result.Ok ? 0 : 1;
        }

        string? ValueAfter(string option)
        {
            int index = Array.FindIndex(args, a => a.Equals(option, StringComparison.OrdinalIgnoreCase));
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }

        string? openPath = ValueAfter("-open");
        int initialTab = ParseTab(ValueAfter("-tab"));
        if (openPath is not null)
        {
            try
            {
                var loaded = SnapshotFile.Load(openPath);
                RunAnalysis(demo, loaded, initialTab);
                return 0;
            }
            catch (Exception ex)
            {
                WriteCli("Ouverture impossible : " + ex.Message);
                MessageBox.Show(L.T("Ouverture impossible :\n\n", "Cannot open:\n\n") + ex.Message, "KOVARAM",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 2;
            }
        }

        string? savePath = ValueAfter("-save");
        if (savePath is not null)
        {
            try
            {
                using var snapshot = demo ? Snapshot.CreateDemo() : Snapshot.Capture();
                SnapshotFile.Save(snapshot, savePath);
                WriteCli($"Instantané enregistré : {savePath}");
                return 0;
            }
            catch (Exception ex)
            {
                WriteCli("Enregistrement impossible : " + ex.Message);
                return 2;
            }
        }

        string? exportPath = ValueAfter("-export");
        if (exportPath is not null)
        {
            try
            {
                using var snapshot = demo ? Snapshot.CreateDemo() : Snapshot.Capture();
                SnapshotExporter.Save(snapshot, exportPath);
                WriteCli($"Instantané enregistré : {exportPath}");
                return 0;
            }
            catch (Exception ex)
            {
                WriteCli("Export impossible : " + ex.Message);
                return 2;
            }
        }

        // Instance unique : une seconde exécution réaffiche simplement la fenêtre existante.
        if (demo || initialTab > 0)
        {
            RunAnalysis(demo, null, initialTab);
            return 0;
        }
        int? cleanup = args is [MainForm.ShowCleanupSwitch, var number] && int.TryParse(number, out int code) &&
            (code == 0 || Enum.IsDefined((EmptyKind)(code - 1))) ? code : null;
        bool acquired = AcquireSingleInstance(TimeSpan.Zero);
        InstanceBroker.Trace($"mutex immédiat : {acquired}");
        if (!acquired)
        {
            // Une instance tourne déjà : elle peut être plus ancienne que cet exécutable.
            var decision = InstanceBroker.Ask(AppInfo.Current);
            InstanceBroker.Trace($"décision : {decision}");
            if (decision == InstanceDecision.ShowExisting)
            {
                PostMessage((IntPtr)0xFFFF, cleanup.HasValue ? MainForm.ShowCleanupMessageId : MainForm.ShowMessageId,
                    (IntPtr)cleanup.GetValueOrDefault(), IntPtr.Zero);
                return 0;
            }
            acquired = AcquireSingleInstance(TimeSpan.FromSeconds(6));
            InstanceBroker.Trace($"mutex après attente : {acquired}");
        }
        if (!acquired)
        {
            // Seconde chance : l’autre instance a pu finir de démarrer pendant l’attente.
            var again = InstanceBroker.Ask(AppInfo.Current);
            InstanceBroker.Trace($"seconde décision : {again}");
            if (again == InstanceDecision.ShowExisting)
            {
                PostMessage((IntPtr)0xFFFF, cleanup.HasValue ? MainForm.ShowCleanupMessageId : MainForm.ShowMessageId,
                    (IntPtr)cleanup.GetValueOrDefault(), IntPtr.Zero);
                return 0;
            }
            MessageBox.Show(L.T(
                    "Une ancienne instance de KOVARAM est encore ouverte. Fermez-la puis relancez cette version.",
                    "An older KOVARAM instance is still running. Close it and start this version again."),
                "KOVARAM", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }

        try
        {
            using var form = new MainForm(cleanup);
            Application.Run(form);
        }
        finally { ReleaseSingleInstance(); }
        return 0;
    }

    private static void RunAnalysis(bool demo, Snapshot? loaded, int initialTab)
    {
        using var form = new AnalysisForm(demo, loaded, Math.Max(0, initialTab - 1));
        Application.Run(form);
    }

    /// <summary>Index d'onglet à partir d'un numéro ou d'un nom court.</summary>
    private static int ParseTab(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return 0;
        if (int.TryParse(value, out int index))
            return Math.Max(0, index);
        return value.Trim().ToLowerInvariant() switch
        {
            "dashboard" or "home" => 0,
            "usecounts" or "use" => 1,
            "processes" or "process" => 2,
            "priority" => 3,
            "physical" or "pages" => 4,
            "ranges" => 5,
            "filesummary" or "summary" => 6,
            "filedetails" or "details" => 7,
            _ => 0,
        };
    }

    /// <summary>En mode ligne de commande, écrit dans la console du parent s'il y en a une.</summary>
    private static void WriteCli(string text)
    {
        if (!AttachConsole(-1))
            return;
        try
        {
            var stdout = Console.OpenStandardOutput();
            using var writer = new StreamWriter(stdout) { AutoFlush = true };
            writer.WriteLine(text);
        }
        catch
        {
            // pas de console : le code de sortie reste la seule information
        }
    }

    private static void ShowFatal(Exception exception)
    {
        MessageBox.Show(
            L.T("KOVARAM a rencontré une erreur inattendue.\n\n", "KOVARAM hit an unexpected error.\n\n") + exception,
            "KOVARAM", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
