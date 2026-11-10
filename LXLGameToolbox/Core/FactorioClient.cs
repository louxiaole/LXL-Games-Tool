using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace LXLGameToolbox.Core;

/// <summary>Factorio 官方模组门户的一个版本。</summary>
public sealed class FactorioReleaseInfo
{
    public required string Version { get; init; }
    public DateTime ReleasedAt { get; init; }
    public string GameVersion { get; init; } = "";
    public string FileName { get; init; } = "";
}

/// <summary>Factorio 官方模组门户的一个模组。</summary>
public sealed class FactorioModInfo
{
    public required string Name { get; init; }
    public required string Title { get; init; }
    public string Owner { get; init; } = "";
    public string Summary { get; init; } = "";
    /// <summary>完整介绍（门户里的 description，仅读取 full 接口时才有）。</summary>
    public string Description { get; init; } = "";
    public string ThumbnailUrl { get; init; } = "";
    public long Downloads { get; init; }
    public string Category { get; init; } = "";
    public DateTime UpdatedAt { get; init; }
    public IReadOnlyList<FactorioReleaseInfo> Releases { get; init; } = Array.Empty<FactorioReleaseInfo>();

    public FactorioReleaseInfo? Latest =>
        Releases.OrderByDescending(release => release.ReleasedAt).FirstOrDefault();

    public string PageUrl => "https://mods.factorio.com/mod/" + Name;
}

/// <summary>
/// Factorio 官方模组门户的公开接口：可读模组列表、版本与更新时间，
/// 文件下载需要登录 Factorio 账号，因此只提供页面入口。
/// </summary>
public static class FactorioClient
{
    private const string BaseUrl = "https://mods.factorio.com/api";

    private static readonly HttpClient Http = CreateClient();

    /// <summary>收录的热门模组（官方门户内仍在维护的大模组）。</summary>
    private static readonly string[] PopularNames =
    {
        "Krastorio2", "space-exploration", "Factorissimo2", "LogisticTrainNetwork",
        "FNEI", "helmod", "RateCalculator", "Bottleneck", "SeaBlock",
        "bobassembly", "angelsrefining", "alien-biomes", "Squeak Through",
        "flib", "even-distribution"
    };

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
            "LXLGameToolbox/" + AppState.VersionText + " (https://github.com/louxiaole/LXL-Games-Tool)");
        return client;
    }

    /// <summary>读取热门模组榜单（按下载量排序，只保留近两年内仍在更新的模组）。</summary>
    public static async Task<IReadOnlyList<FactorioModInfo>> GetPopularAsync(CancellationToken token = default)
    {
        var tasks = PopularNames.Select(name => GetFullAsync(name, token)).ToArray();
        var results = await Task.WhenAll(tasks);
        var cutoff = DateTime.Now.AddDays(-730);
        return results.Where(mod => mod != null).Select(mod => mod!)
            .Where(mod => mod.UpdatedAt >= cutoff)
            .OrderByDescending(mod => mod.Downloads)
            .ToList();
    }

    /// <summary>按关键词搜索官方门户。</summary>
    public static async Task<IReadOnlyList<FactorioModInfo>> SearchAsync(string query, CancellationToken token = default)
    {
        var url = $"{BaseUrl}/mods?page_size=30&q={Uri.EscapeDataString(query ?? "")}";
        var json = await Http.GetStringAsync(url, token);
        return ParseList(json);
    }

    /// <summary>分页读取官方门户的模组列表，返回本页条目与总数。</summary>
    public static async Task<(IReadOnlyList<FactorioModInfo> Items, int Total)> QueryAsync(
        string query, int page, int pageSize, CancellationToken token = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var url = $"{BaseUrl}/mods?page={page}&page_size={pageSize}&q={Uri.EscapeDataString(query ?? "")}";
        var json = await Http.GetStringAsync(url, token);

        var total = 0;
        using (var doc = JsonDocument.Parse(json))
        {
            if (doc.RootElement.TryGetProperty("pagination", out var pagination) &&
                pagination.TryGetProperty("count", out var count))
                total = count.GetInt32();
        }

        return (ParseList(json), total);
    }

    /// <summary>读取单个模组的完整信息（全部版本）。</summary>
    public static async Task<FactorioModInfo?> GetFullAsync(string name, CancellationToken token = default)
    {
        try
        {
            var json = await Http.GetStringAsync($"{BaseUrl}/mods/{Uri.EscapeDataString(name)}/full", token);
            using var doc = JsonDocument.Parse(json);
            return ParseMod(doc.RootElement, full: true);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>读取单个模组的完整介绍（门户里的 description）。</summary>
    public static async Task<string> GetDescriptionAsync(string name, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        try
        {
            var json = await Http.GetStringAsync($"{BaseUrl}/mods/{Uri.EscapeDataString(name)}/full", token);
            using var doc = JsonDocument.Parse(json);
            return GetString(doc.RootElement, "description");
        }
        catch (Exception ex)
        {
            Logger.Info($"读取 Factorio 模组介绍失败 {name}：{ex.Message}");
            return "";
        }
    }

    private static IReadOnlyList<FactorioModInfo> ParseList(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<FactorioModInfo>();
        if (!doc.RootElement.TryGetProperty("results", out var results)) return list;

        foreach (var item in results.EnumerateArray())
        {
            var mod = ParseMod(item, full: false);
            if (mod != null) list.Add(mod);
        }

        return list;
    }

    private static FactorioModInfo? ParseMod(JsonElement item, bool full)
    {
        var name = GetString(item, "name");
        if (name.Length == 0) return null;

        var releases = new List<FactorioReleaseInfo>();
        if (item.TryGetProperty("releases", out var array))
        {
            foreach (var release in array.EnumerateArray())
            {
                var gameVersion = "";
                if (release.TryGetProperty("info_json", out var info) &&
                    info.TryGetProperty("factorio_version", out var version))
                    gameVersion = version.GetString() ?? "";

                releases.Add(new FactorioReleaseInfo
                {
                    Version = GetString(release, "version"),
                    ReleasedAt = ParseDate(GetString(release, "released_at")),
                    GameVersion = gameVersion,
                    FileName = GetString(release, "file_name")
                });
            }
        }
        else if (item.TryGetProperty("latest_release", out var latest))
        {
            var gameVersion = "";
            if (latest.TryGetProperty("info_json", out var info) &&
                info.TryGetProperty("factorio_version", out var version))
                gameVersion = version.GetString() ?? "";

            releases.Add(new FactorioReleaseInfo
            {
                Version = GetString(latest, "version"),
                ReleasedAt = ParseDate(GetString(latest, "released_at")),
                GameVersion = gameVersion,
                FileName = GetString(latest, "file_name")
            });
        }

        var thumbnail = GetString(item, "thumbnail");
        if (thumbnail.StartsWith("/", StringComparison.Ordinal))
            thumbnail = "https://mods.factorio.com" + thumbnail;

        return new FactorioModInfo
        {
            Name = name,
            Title = GetString(item, "title") is { Length: > 0 } title ? title : name,
            Owner = GetString(item, "owner"),
            Summary = GetString(item, "summary"),
            Description = full ? GetString(item, "description") : "",
            ThumbnailUrl = thumbnail,
            Downloads = item.TryGetProperty("downloads_count", out var downloads) ? downloads.GetInt64() : 0,
            Category = GetString(item, "category"),
            UpdatedAt = ParseDate(GetString(item, "updated_at")),
            Releases = full ? releases.OrderByDescending(release => release.ReleasedAt).ToList() : releases
        };
    }

    private static string GetString(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static DateTime ParseDate(string value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)
            ? date.ToLocalTime()
            : DateTime.MinValue;
}
