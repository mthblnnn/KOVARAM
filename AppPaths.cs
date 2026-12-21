namespace Kovaram;

/// <summary>Emplacements stables utilisés par l’application, le plugin et les mises à jour.</summary>
public static class AppPaths
{
    public static string LocalAppData { get; } =
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    public static string RoamingAppData { get; } =
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    /// <summary>%LOCALAPPDATA%\Kovaram : cache, mises à jour, réglages locaux.</summary>
    public static string LocalFolder { get; } = Path.Combine(LocalAppData, "Kovaram");

    /// <summary>%APPDATA%\Kovaram : journal du plugin et réglages utilisateur.</summary>
    public static string DataFolder { get; } = Path.Combine(RoamingAppData, "Kovaram");

    public static string UpdatesFolder { get; } = Path.Combine(LocalFolder, "Updates");

    public static string InstallFolder { get; } = Path.Combine(LocalAppData, "Programs", "Kovaram");

    public static string PluginFolder { get; } = Path.Combine(InstallFolder, "Plugin");

    public static string DashboardExecutable { get; } = Path.Combine(InstallFolder, "Kovaram.exe");

    public static string PluginExecutable { get; } = Path.Combine(PluginFolder, "Kovaram.exe");

    public static string PluginLog { get; } = Path.Combine(DataFolder, "plugin.log");

    public static string ReleaseCache { get; } = Path.Combine(LocalFolder, "release-cache.json");

    public static string UpdateLog { get; } = Path.Combine(LocalFolder, "update.log");

    /// <summary>Crée les dossiers nécessaires, sans échouer si les droits manquent.</summary>
    public static void Ensure()
    {
        foreach (string folder in new[] { LocalFolder, DataFolder, UpdatesFolder })
        {
            try { Directory.CreateDirectory(folder); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
