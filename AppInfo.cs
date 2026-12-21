using System.Diagnostics;
using System.Reflection;

namespace Kovaram;

/// <summary>Version de l'application et adresse du dépôt de publication.</summary>
public static class AppInfo
{
    public const string Product = "KOVARAM";
    public const string Owner = "mthblnnn";
    public const string Repository = "KOVARAM";
    public const string ReleasesUrl = $"https://github.com/{Owner}/{Repository}/releases/latest";
    public const string LatestApi = $"https://api.github.com/repos/{Owner}/{Repository}/releases/latest";
    public const string ReleasesApi = $"https://api.github.com/repos/{Owner}/{Repository}/releases";
    public const string UserAgent = "KOVARAM-Updater";

    /// <summary>Version de l'assembly en cours d'exécution, normalisée sur quatre champs.</summary>
    public static Version Current { get; } = Normalize(Assembly.GetExecutingAssembly().GetName().Version);

    public static string CurrentText => Text(Current);

    public static Version Normalize(Version? version) => version is null
        ? new Version(0, 0, 0, 0)
        : new Version(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));

    /// <summary>Lit un tag GitHub (« v1.4.1 », « 1.4.1 ») sans jamais accepter une pré-version.</summary>
    public static Version? ParseTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return null;
        string value = tag.Trim();
        if (value.StartsWith('v') || value.StartsWith('V'))
            value = value[1..];
        int plus = value.IndexOf('+');
        if (plus >= 0)
            value = value[..plus];
        if (value.Contains('-'))
            return null; // 1.5.0-rc1 n’est pas une publication stable
        return Version.TryParse(value, out var parsed) ? Normalize(parsed) : null;
    }

    /// <summary>Version d'un exécutable ou d'une DLL, ou 0.0.0.0 si elle est illisible.</summary>
    public static Version FromFile(string path)
    {
        try
        {
            if (!File.Exists(path))
                return new Version(0, 0, 0, 0);
            string? text = FileVersionInfo.GetVersionInfo(path).FileVersion;
            if (Version.TryParse(text, out var version))
                return Normalize(version);
            return Normalize(AssemblyName.GetAssemblyName(path).Version);
        }
        catch
        {
            return new Version(0, 0, 0, 0);
        }
    }

    public static string Text(Version version) => version.Revision > 0
        ? version.ToString(4)
        : version.ToString(3);
}
