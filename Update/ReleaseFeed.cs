using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Kovaram.Update;

public sealed record ReleaseAsset(string Name, long Size, string Url, string? Digest);

public sealed record ReleaseInfo(
    string Tag,
    string Name,
    DateTimeOffset Published,
    string Notes,
    IReadOnlyList<ReleaseAsset> Assets)
{
    public Version Version => AppInfo.ParseTag(Tag) ?? new Version(0, 0, 0, 0);

    public string VersionText => AppInfo.Text(Version);

    public ReleaseAsset? Executable =>
        Assets.FirstOrDefault(asset => asset.Name.Equals("Kovaram.exe", StringComparison.OrdinalIgnoreCase)) ??
        Assets.FirstOrDefault(asset => asset.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));

    public string Summary
    {
        get
        {
            string first = Notes.Split(["\r\n\r\n", "\n\n"], StringSplitOptions.None)[0].Trim();
            return first.Length == 0 ? "" : first;
        }
    }

    /// <summary>Empreinte SHA-256 : celle de lâ€™asset GitHub, sinon celle annoncÃ©e dans les notes.</summary>
    public string? Sha256
    {
        get
        {
            string? digest = Executable?.Digest;
            if (!string.IsNullOrWhiteSpace(digest) && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                return digest["sha256:".Length..].Trim().ToLowerInvariant();
            var match = Regex.Match(Notes, @"(?i)sha-?256\s*[:=]?\s*`?([a-f0-9]{64})`?");
            return match.Success ? match.Groups[1].Value.ToLowerInvariant() : null;
        }
    }
}

/// <summary>
/// Lit les publications GitHub de KOVARAM. Le cache local Ã©vite de dÃ©pendre du rÃ©seau
/// et permet dâ€™afficher la derniÃ¨re version connue hors connexion. Aucune publication
/// plus ancienne que lâ€™application nâ€™est jamais prÃ©sentÃ©e comme une mise Ã  jour.
/// </summary>
public static class ReleaseFeed
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(12) };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Lock Gate = new();
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(10);

    private static ReleaseInfo? _latest;
    private static DateTimeOffset _checkedAt;
    private static bool _loaded;

    public static ReleaseInfo? Cached
    {
        get { EnsureLoaded(); lock (Gate) return _latest; }
    }

    public static DateTimeOffset? CheckedAt
    {
        get { EnsureLoaded(); lock (Gate) return _checkedAt == default ? null : _checkedAt; }
    }

    public static string? LastError { get; private set; }

    /// <summary>DerniÃ¨re publication stable, en prÃ©fÃ©rant le rÃ©seau puis le cache.</summary>
    public static async Task<ReleaseInfo?> LatestAsync(bool force, CancellationToken token)
    {
        EnsureLoaded();
        lock (Gate)
        {
            if (!force && _latest is not null && DateTimeOffset.UtcNow - _checkedAt < CacheLifetime)
                return _latest;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, AppInfo.LatestApi);
            request.Headers.UserAgent.ParseAdd(AppInfo.UserAgent);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await Client.SendAsync(request, token);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"GitHub a rÃ©pondu {(int)response.StatusCode}.");
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            var release = Read(document.RootElement);
            if (release is null)
                throw new JsonException("Publication GitHub incomplÃ¨te.");

            lock (Gate)
            {
                _latest = release;
                _checkedAt = DateTimeOffset.UtcNow;
            }
            LastError = null;
            SaveCache();
            return release;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException
                                       or IOException or UnauthorizedAccessException)
        {
            LastError = ex is TaskCanceledException ? "GitHub ne rÃ©pond pas." : ex.Message;
            lock (Gate)
                return _latest;
        }
    }

    /// <summary>Historique des publications stables, pour la page des notes de version.</summary>
    public static async Task<IReadOnlyList<ReleaseInfo>> HistoryAsync(CancellationToken token)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, AppInfo.ReleasesApi + "?per_page=20");
            request.Headers.UserAgent.ParseAdd(AppInfo.UserAgent);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await Client.SendAsync(request, token);
            if (!response.IsSuccessStatusCode)
                return [];
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            var releases = new List<ReleaseInfo>();
            foreach (var element in document.RootElement.EnumerateArray())
            {
                if (element.TryGetProperty("draft", out var draft) && draft.GetBoolean())
                    continue;
                if (element.TryGetProperty("prerelease", out var pre) && pre.GetBoolean())
                    continue;
                if (Read(element) is { } release)
                    releases.Add(release);
            }
            return releases;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            return [];
        }
    }

    private static ReleaseInfo? Read(JsonElement root)
    {
        try
        {
            string tag = root.GetProperty("tag_name").GetString() ?? "";
            if (AppInfo.ParseTag(tag) is null)
                return null;
            string name = root.TryGetProperty("name", out var nameElement) ? nameElement.GetString() ?? tag : tag;
            DateTimeOffset published = root.TryGetProperty("published_at", out var dateElement) &&
                dateElement.ValueKind == JsonValueKind.String && dateElement.TryGetDateTimeOffset(out var parsed)
                ? parsed
                : DateTimeOffset.MinValue;
            string notes = root.TryGetProperty("body", out var bodyElement) ? bodyElement.GetString() ?? "" : "";
            var assets = new List<ReleaseAsset>();
            if (root.TryGetProperty("assets", out var assetsElement) && assetsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsElement.EnumerateArray())
                {
                    string assetName = asset.TryGetProperty("name", out var assetNameElement)
                        ? assetNameElement.GetString() ?? "" : "";
                    string url = asset.TryGetProperty("browser_download_url", out var urlElement)
                        ? urlElement.GetString() ?? "" : "";
                    if (assetName.Length == 0 || url.Length == 0)
                        continue;
                    long size = asset.TryGetProperty("size", out var sizeElement) ? sizeElement.GetInt64() : 0;
                    string? digest = asset.TryGetProperty("digest", out var digestElement) &&
                                     digestElement.ValueKind == JsonValueKind.String
                        ? digestElement.GetString()
                        : null;
                    assets.Add(new ReleaseAsset(assetName, size, url, digest));
                }
            }
            return new ReleaseInfo(tag, name, published, notes, assets);
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private static void EnsureLoaded()
    {
        lock (Gate)
        {
            if (_loaded)
                return;
            _loaded = true;
            try
            {
                if (!File.Exists(AppPaths.ReleaseCache))
                    return;
                var cache = JsonSerializer.Deserialize<CacheFile>(File.ReadAllText(AppPaths.ReleaseCache), Json);
                if (cache?.Latest is not null)
                {
                    _latest = cache.Latest.ToRelease();
                    _checkedAt = cache.CheckedAt;
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                // cache illisible : on repartira du rÃ©seau
            }
        }
    }

    private static void SaveCache()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.LocalFolder);
            CacheFile cache;
            lock (Gate)
                cache = new CacheFile { CheckedAt = _checkedAt, Latest = _latest is null ? null : ReleaseDto.From(_latest) };
            File.WriteAllText(AppPaths.ReleaseCache, JsonSerializer.Serialize(cache, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // le cache est une commoditÃ©, pas une exigence
        }
    }

    private sealed class CacheFile
    {
        public DateTimeOffset CheckedAt { get; set; }
        public ReleaseDto? Latest { get; set; }
    }

    private sealed class ReleaseDto
    {
        public string Tag { get; set; } = "";
        public string Name { get; set; } = "";
        public DateTimeOffset Published { get; set; }
        public string Notes { get; set; } = "";
        public List<AssetDto> Assets { get; set; } = [];

        public static ReleaseDto From(ReleaseInfo release) => new()
        {
            Tag = release.Tag,
            Name = release.Name,
            Published = release.Published,
            Notes = release.Notes,
            Assets = release.Assets.Select(AssetDto.From).ToList(),
        };

        public ReleaseInfo ToRelease() => new(Tag, Name, Published, Notes,
            Assets.Select(asset => asset.ToAsset()).ToList());
    }

    private sealed class AssetDto
    {
        public string Name { get; set; } = "";
        public long Size { get; set; }
        public string Url { get; set; } = "";
        public string? Digest { get; set; }

        public static AssetDto From(ReleaseAsset asset) => new()
        {
            Name = asset.Name, Size = asset.Size, Url = asset.Url, Digest = asset.Digest,
        };

        public ReleaseAsset ToAsset() => new(Name, Size, Url, Digest);
    }
}

