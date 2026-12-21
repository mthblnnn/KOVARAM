using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using Kovaram.Memory;

namespace Kovaram.Update;

public enum UpdateStage
{
    Idle,
    Checking,
    UpToDate,
    Available,
    Downloading,
    Ready,
    Applying,
    Failed,
}

public sealed record UpdateCheck(ReleaseInfo? Release, bool Online, string Message)
{
    public bool IsNew => Release is not null && Release.Version > AppInfo.Current;
}

/// <summary>
/// Vérifie, télécharge et installe les publications GitHub de KOVARAM.
/// Règle stricte : une version plus ancienne ou identique n’est jamais installée,
/// et un exécutable dont la version ne correspond pas au tag est refusé.
/// </summary>
public static class UpdateService
{
    private static readonly HttpClient Downloader = new() { Timeout = Timeout.InfiniteTimeSpan };
    private static readonly Lock Gate = new();

    public static string UpdatesFolder => AppPaths.UpdatesFolder;

    public static UpdateStage Stage { get; private set; } = UpdateStage.Idle;

    public static string Status { get; private set; } = "";

    public static double Progress { get; private set; }

    public static ReleaseInfo? Latest { get; private set; }

    private static void Set(UpdateStage stage, string status, double progress = 0)
    {
        lock (Gate)
        {
            Stage = stage;
            Status = status;
            Progress = progress;
        }
    }

    public static string StagedPath(Version version) =>
        Path.Combine(UpdatesFolder, $"Kovaram-{AppInfo.Text(version)}.exe");

    /// <summary>Dernière mise à jour téléchargée, si elle est plus récente que l’application.</summary>
    public static string? ReadyUpdate()
    {
        try
        {
            if (!Directory.Exists(UpdatesFolder))
                return null;
            return Directory.EnumerateFiles(UpdatesFolder, "Kovaram-*.exe")
                .Select(path => (Path: path, Version: AppInfo.FromFile(path)))
                .Where(item => item.Version > AppInfo.Current)
                .OrderByDescending(item => item.Version)
                .Select(item => item.Path)
                .FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static async Task<UpdateCheck> CheckAsync(bool force, CancellationToken token)
    {
        Set(UpdateStage.Checking, L.T("Vérification de la version…", "Checking for updates…"));
        var release = await ReleaseFeed.LatestAsync(force, token);
        if (release is null)
        {
            string message = string.IsNullOrEmpty(ReleaseFeed.LastError)
                ? L.T("Aucune version en ligne connue.", "No online release known.")
                : ReleaseFeed.LastError;
            Set(UpdateStage.Failed, message);
            return new UpdateCheck(null, false, message);
        }

        Latest = release;
        if (release.Version > AppInfo.Current)
        {
            string message = L.T($"La version {release.VersionText} est disponible.",
                $"Version {release.VersionText} is available.");
            Set(UpdateStage.Available, message);
            return new UpdateCheck(release, true, message);
        }

        string upToDate = release.Version == AppInfo.Current
            ? L.T("KOVARAM est à jour.", "KOVARAM is up to date.")
            : L.T($"Version locale {AppInfo.CurrentText}, plus récente que la dernière publication ({release.VersionText}).",
                $"Local version {AppInfo.CurrentText}, newer than the latest release ({release.VersionText}).");
        Set(UpdateStage.UpToDate, upToDate);
        return new UpdateCheck(release, true, upToDate);
    }

    /// <summary>Télécharge l’exécutable de la publication et vérifie sa taille, son empreinte et sa version.</summary>
    public static async Task<string> DownloadAsync(ReleaseInfo release, IProgress<double>? progress,
        CancellationToken token)
    {
        var asset = release.Executable ?? throw new InvalidOperationException(
            L.T("Cette publication ne contient aucun exécutable.", "This release has no executable."));
        if (release.Version <= AppInfo.Current)
            throw new InvalidOperationException(L.T("Cette version n’est pas plus récente.",
                "This version is not newer."));

        Directory.CreateDirectory(UpdatesFolder);
        string target = StagedPath(release.Version);
        if (File.Exists(target) && AppInfo.FromFile(target) >= release.Version)
            return target;

        string partial = target + ".part";
        try { File.Delete(partial); } catch (FileNotFoundException) { }
        Set(UpdateStage.Downloading, L.T($"Téléchargement de la version {release.VersionText}…",
            $"Downloading version {release.VersionText}…"));
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromMinutes(5));
        var cancel = limit.Token;

        using (var request = new HttpRequestMessage(HttpMethod.Get, asset.Url))
        using (var response = await Downloader.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel))
        {
            response.EnsureSuccessStatusCode();
            long? total = response.Content.Headers.ContentLength is long length && length > 0
                ? length
                : asset.Size > 0 ? asset.Size : null;
            await using var source = await response.Content.ReadAsStreamAsync(cancel);
            await using var destination = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None,
                81920, useAsync: true);
            var buffer = new byte[81920];
            long received = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancel)) > 0)
            {
                await destination.WriteAsync(buffer.AsMemory(0, read), cancel);
                received += read;
                double value = total is > 0 ? Math.Clamp((double)received / total.Value, 0, 1) : -1;
                Progress = Math.Max(0, value);
                progress?.Report(value);
            }
            if (total is > 0 && received != total.Value)
                throw new IOException(L.T("Téléchargement incomplet.", "The download is incomplete."));
        }

        if (!string.IsNullOrEmpty(release.Sha256))
        {
            string hash;
            await using (var stream = File.OpenRead(partial))
                hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancel)).ToLowerInvariant();
            if (!hash.Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(partial);
                throw new InvalidDataException(L.T("L’empreinte du fichier téléchargé ne correspond pas à la publication.",
                    "The downloaded file does not match the published checksum."));
            }
        }

        Version fileVersion = AppInfo.FromFile(partial);
        bool unreadable = fileVersion == new Version(0, 0, 0, 0);
        // Sans empreinte publiée, la taille et la version exacte sont les seuls contrôles :
        // on n'accepte alors que si la version du fichier correspond exactement au tag.
        bool unverifiedMismatch = string.IsNullOrEmpty(release.Sha256) && fileVersion != release.Version;
        if (unreadable || fileVersion < release.Version || unverifiedMismatch)
        {
            File.Delete(partial);
            throw new InvalidDataException(L.T(
                $"Le fichier publié est en version {(unreadable ? "illisible" : AppInfo.Text(fileVersion))} alors que GitHub annonce {release.VersionText}. Mise à jour refusée.",
                $"The published file is version {(unreadable ? "unreadable" : AppInfo.Text(fileVersion))} while GitHub announces {release.VersionText}. Update refused."));
        }

        File.Move(partial, target, overwrite: true);
        CleanupOld(target);
        Set(UpdateStage.Ready, L.T("Mise à jour prête. Redémarrez KOVARAM pour l’installer.",
            "Update ready. Restart KOVARAM to install it."), 1);
        return target;
    }

    /// <summary>Chemins réellement plus anciens que la nouvelle version, sans jamais rétrograder un fichier.</summary>
    public static IReadOnlyList<string> UpgradeTargets(Version next)
    {
        string running = Application.ExecutablePath;
        var candidates = new List<string> { running };
        candidates.AddRange(Agent.ManagedExecutables);
        var targets = new List<string>();
        foreach (string path in candidates.Where(path => !string.IsNullOrWhiteSpace(path))
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (!File.Exists(path))
                    continue;
                // L’exécutable en cours est forcément plus ancien que la mise à jour ;
                // pour les autres copies, une version inconnue n’autorise jamais l’écrasement.
                Version version = AppInfo.FromFile(path);
                if (path.Equals(running, StringComparison.OrdinalIgnoreCase) ||
                    (version != new Version(0, 0, 0, 0) && version < next))
                    targets.Add(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // un chemin illisible n’empêche pas d’en mettre à jour un autre
            }
        }
        return targets;
    }

    /// <summary>Lance l’exécutable téléchargé comme installeur détaché puis ferme l’application.</summary>
    public static bool ApplyAndRestart(string staged)
    {
        if (!File.Exists(staged))
            return false;
        Version next = AppInfo.FromFile(staged);
        if (next <= AppInfo.Current)
            return false;

        var targets = UpgradeTargets(next);
        if (targets.Count == 0)
            targets = [Application.ExecutablePath];

        Set(UpdateStage.Applying, L.T("Installation de la mise à jour…", "Installing the update…"));
        try
        {
            bool restartAgent = false;
            if (targets.Any(path => path.Equals(Agent.PluginExecutable, StringComparison.OrdinalIgnoreCase)))
            {
                restartAgent = Agent.IsActive;
                Agent.StopQuietly();
            }

            var start = new ProcessStartInfo(staged)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(staged)!,
            };
            start.ArgumentList.Add(UpdateApplier.Switch);
            start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            start.ArgumentList.Add(Application.ExecutablePath);
            if (restartAgent)
                start.ArgumentList.Add(UpdateApplier.RestartAgentSwitch);
            foreach (string target in targets)
                start.ArgumentList.Add(target);
            Process.Start(start)?.Dispose();
            Application.Exit();
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            Set(UpdateStage.Failed, ex.Message);
            return false;
        }
    }

    /// <summary>Supprime les téléchargements périmés en gardant la version prête la plus récente.</summary>
    public static void CleanupOld(string? keep = null)
    {
        try
        {
            if (!Directory.Exists(UpdatesFolder))
                return;
            keep ??= Directory.EnumerateFiles(UpdatesFolder, "Kovaram-*.exe")
                .Select(path => (Path: path, Version: AppInfo.FromFile(path)))
                .OrderByDescending(item => item.Version)
                .Select(item => item.Path)
                .FirstOrDefault();
            foreach (string file in Directory.EnumerateFiles(UpdatesFolder))
            {
                if (file.Equals(keep, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (file.EndsWith(".part", StringComparison.OrdinalIgnoreCase) ||
                    file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    File.Delete(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // nettoyage facultatif
        }
    }
}
