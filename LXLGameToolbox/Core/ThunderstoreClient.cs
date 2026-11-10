using System.Text.Json;

namespace LXLGameToolbox.Core;

/// <summary>Thunderstore 社区列表里的一项模组。</summary>
public sealed record ThunderstoreListing(string Namespace, string Name, string Description,
    string IconUrl, long Downloads, DateTime? Updated, IReadOnlyList<string> Categories)
{
    public string Package => Namespace + "/" + Name;
    public string PageUrl => ThunderstoreClient.PackageUrl(Namespace, Name);
}

/// <summary>Thunderstore 的一页社区列表。</summary>
public sealed record ThunderstorePage(int Total, IReadOnlyList<ThunderstoreListing> Items);

/// <summary>Thunderstore 的某个历史版本。</summary>
public sealed record ThunderstoreVersion(string Version, string DownloadUrl, DateTime? Created, long Downloads);

/// <summary>
/// Thunderstore 公开接口客户端：无需 API Key 即可分页列出社区模组，
/// 并读取全部历史版本与直链，用于 Valheim、Lethal Company 等没有公开 Nexus/CurseForge 收录的游戏。
/// </summary>
public static class ThunderstoreClient
{
    private const string BaseUrl = "https://thunderstore.io/api/cyberstorm/";

    /// <summary>游戏专区 Id → Thunderstore 社区标识（社区标识已逐个实测存在）。</summary>
    private static readonly Dictionary<string, string> Communities = new(StringComparer.OrdinalIgnoreCase)
    {
        ["valheim"] = "valheim",
        ["lethalcompany"] = "lethal-company",
        ["ror2"] = "riskofrain2",
        ["dyson"] = "dyson-sphere-program",
        ["outward"] = "outward",
        ["vrising"] = "v-rising",
        ["subnautica"] = "subnautica",
        ["forest2"] = "sons-of-the-forest",
        ["againstthestorm"] = "against-the-storm",
        ["corekeeper"] = "core-keeper",
        ["planetcrafter"] = "the-planet-crafter",
        ["raft"] = "raft",
        ["palworld"] = "palworld",
        ["sunhaven"] = "sun-haven",
        ["astroneer"] = "astroneer",
        ["bg3"] = "baldurs-gate-3",
        ["riskofrainreturns"] = "risk-of-rain-returns",
        ["nuclearoption"] = "nuclear-option",
        ["contentwarning"] = "content-warning",
        ["schedulei"] = "schedule-i",
        ["peak"] = "peak",
        ["repoz"] = "repo",
        ["ultrakill"] = "ultrakill",
        ["amongus"] = "among-us",
        ["scrapmechanic"] = "scrap-mechanic"
    };

    private static readonly Dictionary<string, (DateTime At, ThunderstorePage? Page)> ListingCache =
        new(StringComparer.OrdinalIgnoreCase);

    private static readonly TimeSpan CacheLife = TimeSpan.FromMinutes(8);

    public static string CommunityFor(string gameId) =>
        Communities.TryGetValue(gameId, out var community) ? community : "";

    public static string PackageUrl(string ns, string name) =>
        "https://thunderstore.io/package/" + ns + "/" + name + "/";

    /// <summary>按热度分页读取社区模组；query 不为空时使用站内搜索。</summary>
    public static async Task<ThunderstorePage?> GetListingAsync(string community, int page, string query,
        CancellationToken token = default)
    {
        if (community.Length == 0) return null;
        page = Math.Max(1, page);
        var term = (query ?? "").Trim();
        var key = community + "|" + page + "|" + term;

        lock (ListingCache)
        {
            if (ListingCache.TryGetValue(key, out var cached) && DateTime.Now - cached.At < CacheLife)
                return cached.Page;
        }

        var url = BaseUrl + "listing/" + community + "/?page=" + page + "&ordering=most-downloaded";
        if (term.Length > 0) url += "&q=" + Uri.EscapeDataString(term);

        var json = await NetClient.TryGetStringAsync(url, token);
        if (json == null) return null;

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var total = root.TryGetProperty("count", out var count) && count.TryGetInt32(out var value) ? value : 0;

            var items = new List<ThunderstoreListing>();
            if (root.TryGetProperty("results", out var results) && results.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in results.EnumerateArray())
                {
                    if (item.TryGetProperty("is_deprecated", out var deprecated) && deprecated.GetBoolean()) continue;
                    if (item.TryGetProperty("is_nsfw", out var nsfw) && nsfw.GetBoolean()) continue;

                    var ns = item.TryGetProperty("namespace", out var n) ? n.GetString() ?? "" : "";
                    var name = item.TryGetProperty("name", out var m) ? m.GetString() ?? "" : "";
                    if (ns.Length == 0 || name.Length == 0) continue;

                    var description = item.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "";
                    var icon = item.TryGetProperty("icon_url", out var i) ? i.GetString() ?? "" : "";
                    var downloads = item.TryGetProperty("download_count", out var dl) && dl.TryGetInt64(out var num)
                        ? num : 0;
                    var updated = item.TryGetProperty("last_updated", out var u) ? ParseDate(u.GetString()) : null;

                    var categories = new List<string>();
                    if (item.TryGetProperty("categories", out var cats) && cats.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var cat in cats.EnumerateArray())
                        {
                            var catName = cat.TryGetProperty("name", out var cn) ? cn.GetString() ?? "" : "";
                            if (catName.Length > 0) categories.Add(catName);
                        }
                    }

                    items.Add(new ThunderstoreListing(ns, name, description, icon, downloads, updated, categories));
                }
            }

            var pageResult = new ThunderstorePage(total, items);
            lock (ListingCache) ListingCache[key] = (DateTime.Now, pageResult);
            return pageResult;
        }
        catch (Exception ex)
        {
            Logger.Info($"解析 Thunderstore 列表 {community} 失败：{ex.Message}");
            return null;
        }
    }

    /// <summary>读取某个包的全部历史版本（新的在前），下载链接可直接使用。</summary>
    public static async Task<IReadOnlyList<ThunderstoreVersion>> GetVersionsAsync(string package, int count,
        CancellationToken token = default)
    {
        var slash = (package ?? "").IndexOf('/');
        if (slash <= 0 || slash >= package!.Length - 1) return Array.Empty<ThunderstoreVersion>();

        var ns = package[..slash].Trim();
        var name = package[(slash + 1)..].Trim();
        var url = BaseUrl + "package/" + ns + "/" + name + "/versions/";

        var json = await NetClient.TryGetStringAsync(url, token);
        if (json == null) return Array.Empty<ThunderstoreVersion>();

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return Array.Empty<ThunderstoreVersion>();

            var list = new List<ThunderstoreVersion>();
            foreach (var item in document.RootElement.EnumerateArray())
            {
                var version = item.TryGetProperty("version_number", out var v) ? v.GetString() ?? "" : "";
                var download = item.TryGetProperty("download_url", out var d) ? d.GetString() ?? "" : "";
                if (version.Length == 0 || download.Length == 0) continue;

                var created = item.TryGetProperty("datetime_created", out var c) ? ParseDate(c.GetString()) : null;
                var downloads = item.TryGetProperty("download_count", out var dc) && dc.TryGetInt64(out var num)
                    ? num : 0;
                list.Add(new ThunderstoreVersion(version, download, created, downloads));
            }

            return list
                .OrderByDescending(entry => entry.Created ?? DateTime.MinValue)
                .Take(Math.Max(1, count))
                .ToList();
        }
        catch (Exception ex)
        {
            Logger.Info($"解析 Thunderstore 版本 {package} 失败：{ex.Message}");
            return Array.Empty<ThunderstoreVersion>();
        }
    }

    private static DateTime? ParseDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        return DateTime.TryParse(text, out var value) ? value.ToLocalTime() : null;
    }
}
