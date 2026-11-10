using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace LXLGameToolbox.Core;

/// <summary>CurseForge 的一个文件（版本）。</summary>
public sealed record CurseForgeFile(int FileId, string FileName, string DisplayName, DateTime? Uploaded,
    string DownloadUrl);

/// <summary>CurseForge 列表里的一个模组。</summary>
public sealed record CurseForgeMod(int Id, string Name, string Summary, string IconUrl, long Downloads,
    DateTime? Updated, string PageUrl, string LatestVersion, string LatestFileName, string LatestDownloadUrl,
    int ClassId = 0, string CategoryName = "");

/// <summary>CurseForge 的一个分类：IsClass 为大类，否则是具体子分类。</summary>
public sealed record CurseForgeCategory(int Id, string Name, bool IsClass = false);

/// <summary>CurseForge 支持的一个游戏，用于自动补充 MOD 专区。</summary>
public sealed record CurseForgeGame(int Id, string Name, string Slug);

/// <summary>
/// CurseForge 官方 API 客户端：用个人 API Key 分页列出某个游戏的全部 MOD，
/// 并读取版本文件与下载地址。Key 在 console.curseforge.com 免费申请，不要求会员。
/// </summary>
public static class CurseForgeClient
{
    private const string BaseUrl = "https://api.curseforge.com/v1";

    /// <summary>游戏专区 Id → CurseForge 的游戏全名（用于查数字 gameId）。</summary>
    private static readonly Dictionary<string, string> GameNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["skyrim"] = "Skyrim Special Edition",
        ["stardew"] = "Stardew Valley",
        ["sims4"] = "The Sims 4",
        ["gta5"] = "Grand Theft Auto V",
        ["cyberpunk"] = "Cyberpunk 2077",
        ["terraria"] = "Terraria",
        ["cities"] = "Cities: Skylines",
        ["bg3"] = "Baldur's Gate 3",
        ["rust"] = "Rust",
        ["fallout4"] = "Fallout 4",
        ["newvegas"] = "Fallout: New Vegas",
        ["starfield"] = "Starfield",
        ["eldenring"] = "Elden Ring",
        ["witcher3"] = "The Witcher 3: Wild Hunt",
        ["rdr2"] = "Red Dead Redemption 2",
        ["hogwarts"] = "Hogwarts Legacy",
        ["bannerlord"] = "Mount & Blade II: Bannerlord",
        ["stellaris"] = "Stellaris",
        ["hoi4"] = "Hearts of Iron IV",
        ["palworld"] = "Palworld",
        ["valheim"] = "Valheim",
        ["lethalcompany"] = "Lethal Company",
        ["monsterhunter"] = "Monster Hunter: World"
    };

    private static readonly Dictionary<string, int> GameIds = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Sync = new();
    private static bool _gamesLoaded;

    // 按名称查出来的模组 Id（内置榜单只记录了名字）
    private static readonly Dictionary<string, int> ModIds = new(StringComparer.OrdinalIgnoreCase);

    // 功能分类按游戏缓存：分类基本不变，进入专区时不用每次再请求
    private static readonly Dictionary<int, IReadOnlyList<CurseForgeCategory>> CategoryCache = new();
    private static readonly object CategorySync = new();

    private static string GamesCachePath => Path.Combine(AppState.DataDir, "cfgames.json");

    public static bool IsConfigured => !string.IsNullOrWhiteSpace(ConfigStore.Current.CurseForgeApiKey);

    /// <summary>这个游戏专区在 CurseForge 是否有对应游戏（用于决定是否显示「全部」来源）。</summary>
    public static bool Knows(string gameId)
    {
        var zone = ModRegistry.FindGame(gameId);
        if (zone != null && (zone.CurseForgeGameId > 0 || zone.CurseForgeName.Length > 0)) return true;
        return GameNames.ContainsKey(gameId);
    }

    /// <summary>游戏专区里配置的 CurseForge 游戏全名（没有则回退到内置表）。</summary>
    private static string NameFor(string gameId)
    {
        var zone = ModRegistry.FindGame(gameId);
        if (zone != null && zone.CurseForgeName.Length > 0) return zone.CurseForgeName;
        return GameNames.TryGetValue(gameId, out var name) ? name : "";
    }

    private static bool TryPrepare(out string key)
    {
        key = (ConfigStore.Current.CurseForgeApiKey ?? "").Trim();
        return key.Length > 0;
    }

    /// <summary>把游戏专区的 Id 解析成 CurseForge 的数字 gameId，结果缓存在 Data\cfgames.json。</summary>
    public static async Task<int> ResolveGameIdAsync(string gameId, CancellationToken token = default)
    {
        var zone = ModRegistry.FindGame(gameId);
        if (zone != null && zone.CurseForgeGameId > 0) return zone.CurseForgeGameId;

        var name = NameFor(gameId);
        if (name.Length == 0) return 0;

        LoadGamesCache();

        lock (Sync)
        {
            if (GameIds.TryGetValue(Normalize(name), out var cached)) return cached;
        }

        if (!TryPrepare(out var key)) return 0;

        // CurseForge 没有按名称搜索游戏的接口，只能按热度翻页找；我们的游戏都较热门，通常前几页就能命中
        var found = 0;
        var index = 0;
        const int size = 50;
        for (var page = 0; page < 30; page++)
        {
            var json = await GetAsync($"{BaseUrl}/games?index={index}&pageSize={size}&sortField=Popularity&sortOrder=desc",
                key, token);
            if (json == null)
                json = await GetAsync($"{BaseUrl}/games?index={index}&pageSize={size}", key, token);
            if (json == null) break;

            var (items, total) = ParseGames(json);
            if (items.Count == 0) break;

            foreach (var (id, gameName, _) in items)
            {
                lock (Sync) GameIds[Normalize(gameName)] = id;
                if (found == 0 && Normalize(gameName) == Normalize(name)) found = id;
            }

            if (found > 0) break;
            index += size;
            if (total > 0 && index >= total) break;
        }

        if (found > 0) SaveGamesCache();
        else Logger.Info($"CurseForge 未找到游戏：{name}");
        return found;
    }

    /// <summary>按热度读取 CurseForge 支持的游戏列表，用于自动补充 MOD 专区；未配置 Key 时返回空列表。</summary>
    public static async Task<IReadOnlyList<CurseForgeGame>> GetGamesAsync(int max = 120,
        CancellationToken token = default)
    {
        if (!TryPrepare(out var key)) return Array.Empty<CurseForgeGame>();

        var list = new List<CurseForgeGame>();
        var index = 0;
        const int size = 50;

        for (var page = 0; page < 8 && list.Count < max; page++)
        {
            var json = await GetAsync($"{BaseUrl}/games?index={index}&pageSize={size}&sortField=Popularity&sortOrder=desc",
                key, token);
            if (json == null) break;

            var (items, total) = ParseGames(json);
            if (items.Count == 0) break;

            foreach (var (id, name, slug) in items)
            {
                list.Add(new CurseForgeGame(id, name, slug));
                if (list.Count >= max) break;
            }

            index += size;
            if (total > 0 && index >= total) break;
        }

        return list;
    }

    /// <summary>
    /// 按名称在 CurseForge 上搜出模组的数字 Id（内置榜单与站点条目只记录了名字）。
    /// 结果缓存在内存里；匹配不可靠时返回 0，避免把别的模组当成目标。
    /// </summary>
    public static async Task<int> ResolveModIdAsync(string zoneId, string name,
        CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(zoneId) || string.IsNullOrWhiteSpace(name)) return 0;
        if (!TryPrepare(out _)) return 0;

        var cacheKey = zoneId + "|" + name;
        lock (Sync)
        {
            if (ModIds.TryGetValue(cacheKey, out var cached)) return cached;
        }

        var gameId = await ResolveGameIdAsync(zoneId, token);
        if (gameId <= 0) return 0;

        var terms = new List<string> { name.Trim() };
        var alias = ModNameMatch.Alias(name);
        if (alias.Length > 0 && !string.Equals(alias, name, StringComparison.OrdinalIgnoreCase))
            terms.Add(alias);

        foreach (var term in terms)
        {
            var (items, _) = await SearchAsync(gameId, term, 0, 20, token);
            var bestId = 0;
            var bestScore = 0;
            foreach (var item in items)
            {
                var score = ModNameMatch.Score(item.Name, term, item.Downloads);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestId = item.Id;
                }
            }

            if (bestId > 0 && bestScore >= 320)
            {
                lock (Sync) ModIds[cacheKey] = bestId;
                return bestId;
            }
        }

        return 0;
    }

    /// <summary>分页搜索某个游戏的全部 MOD（留空关键词时按热度列出）。</summary>
    public static async Task<(IReadOnlyList<CurseForgeMod> Items, int Total)> SearchAsync(
        int gameId, string query, int index, int pageSize, CancellationToken token = default,
        int categoryId = 0, int classId = 0)
    {
        if (gameId <= 0 || !TryPrepare(out var key)) return (Array.Empty<CurseForgeMod>(), 0);

        var url = $"{BaseUrl}/mods/search?gameId={gameId}&index={index}&pageSize={pageSize}" +
                  "&sortField=2&sortOrder=desc";
        if (categoryId > 0) url += $"&categoryId={categoryId}";
        if (classId > 0) url += $"&classId={classId}";
        if (!string.IsNullOrWhiteSpace(query))
            url += "&searchFilter=" + Uri.EscapeDataString(query.Trim());

        var json = await GetAsync(url, key, token);
        if (json == null) return (Array.Empty<CurseForgeMod>(), 0);

        try
        {
            using var document = JsonDocument.Parse(json);
            var total = 0;
            if (document.RootElement.TryGetProperty("pagination", out var pagination) &&
                pagination.TryGetProperty("totalCount", out var totalValue))
                total = totalValue.GetInt32();

            var list = new List<CurseForgeMod>();
            if (document.RootElement.TryGetProperty("data", out var data) &&
                data.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in data.EnumerateArray())
                    list.Add(ParseMod(item));
            }
            return (list, total);
        }
        catch (Exception ex)
        {
            Logger.Info("解析 CurseForge 搜索结果失败：" + ex.Message);
            return (Array.Empty<CurseForgeMod>(), 0);
        }
    }

    /// <summary>读取某个游戏的全部分类（含大类与子分类），用于 MOD 专区的功能分类筛选；结果按游戏缓存。</summary>
    public static async Task<IReadOnlyList<CurseForgeCategory>> GetCategoriesAsync(int gameId,
        CancellationToken token = default)
    {
        if (gameId <= 0 || !TryPrepare(out var key)) return Array.Empty<CurseForgeCategory>();

        lock (CategorySync) { if (CategoryCache.TryGetValue(gameId, out var cached)) return cached; }

        var json = await GetAsync($"{BaseUrl}/categories?gameId={gameId}&classesOnly=false", key, token);
        if (json == null) return Array.Empty<CurseForgeCategory>();

        var list = new List<CurseForgeCategory>();
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.TryGetProperty("data", out var data) &&
                data.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in data.EnumerateArray())
                {
                    var id = item.TryGetProperty("id", out var idValue) ? idValue.GetInt32() : 0;
                    var name = item.TryGetProperty("name", out var nameValue) ? nameValue.GetString() ?? "" : "";
                    var isClass = item.TryGetProperty("isClass", out var classValue) && classValue.GetBoolean();
                    if (id > 0 && name.Length > 0) list.Add(new CurseForgeCategory(id, name, isClass));
                }
            }
        }
        catch (Exception ex)
        {
            Logger.Info("解析 CurseForge 分类失败：" + ex.Message);
            return Array.Empty<CurseForgeCategory>();
        }

        if (list.Count == 0) return Array.Empty<CurseForgeCategory>();
        lock (CategorySync) CategoryCache[gameId] = list;
        return list;
    }

    /// <summary>读取一个模组的完整介绍（HTML），用于「原文 / 中文」介绍切换。</summary>
    public static async Task<string> GetDescriptionAsync(int modId, CancellationToken token = default)
    {
        if (modId <= 0 || !TryPrepare(out var key)) return "";

        var json = await GetAsync($"{BaseUrl}/mods/{modId}/description", key, token);
        if (json == null) return "";

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.TryGetProperty("data", out var data) &&
                data.ValueKind == JsonValueKind.String)
                return data.GetString() ?? "";
        }
        catch (Exception ex)
        {
            Logger.Info($"解析 CurseForge 模组介绍失败 {modId}：{ex.Message}");
        }
        return "";
    }

    /// <summary>读取一个模组的历史版本文件。</summary>
    public static async Task<IReadOnlyList<CurseForgeFile>> GetFilesAsync(int modId,
        CancellationToken token = default)
    {
        if (modId <= 0 || !TryPrepare(out var key)) return Array.Empty<CurseForgeFile>();

        var json = await GetAsync($"{BaseUrl}/mods/{modId}/files?pageSize=50", key, token);
        if (json == null) return Array.Empty<CurseForgeFile>();

        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("data", out var data) ||
                data.ValueKind != JsonValueKind.Array) return Array.Empty<CurseForgeFile>();

            var list = new List<CurseForgeFile>();
            foreach (var item in data.EnumerateArray())
            {
                list.Add(new CurseForgeFile(
                    item.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
                    item.TryGetProperty("fileName", out var fileName) ? fileName.GetString() ?? "" : "",
                    item.TryGetProperty("displayName", out var display) ? display.GetString() ?? "" : "",
                    ParseDate(item.TryGetProperty("fileDate", out var date) ? date.GetString() : null),
                    item.TryGetProperty("downloadUrl", out var download) ? download.GetString() ?? "" : ""));
            }

            return list.OrderByDescending(file => file.Uploaded ?? DateTime.MinValue).ToList();
        }
        catch (Exception ex)
        {
            Logger.Info($"读取 CurseForge 文件失败 {modId}：{ex.Message}");
            return Array.Empty<CurseForgeFile>();
        }
    }

    /// <summary>某个文件被作者关闭了直接下载时，这个接口会返回 null。</summary>
    public static async Task<string?> GetDownloadUrlAsync(int modId, int fileId,
        CancellationToken token = default)
    {
        if (modId <= 0 || fileId <= 0 || !TryPrepare(out var key)) return null;

        var json = await GetAsync($"{BaseUrl}/mods/{modId}/files/{fileId}/download-url", key, token);
        if (json == null) return null;

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.TryGetProperty("data", out var data) &&
                data.ValueKind == JsonValueKind.String)
                return data.GetString();
        }
        catch (Exception ex)
        {
            Logger.Info("解析 CurseForge 下载地址失败：" + ex.Message);
        }
        return null;
    }

    /// <summary>联网校验一个 Key 是否可用（用传入的 Key，不读取也不修改已保存的配置）。</summary>
    public static async Task<(bool Ok, string Message)> TestKeyAsync(string key,
        CancellationToken token = default)
    {
        key = (key ?? "").Trim();
        if (key.Length == 0) return (false, "请先输入 CurseForge API Key。");

        var url = $"{BaseUrl}/games?index=0&pageSize=1";
        var networkFailed = false;
        foreach (var client in new[] { NetClient.Proxied, NetClient.Direct })
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.TryAddWithoutValidation("x-api-key", key);
                request.Headers.TryAddWithoutValidation("Accept", "application/json");

                using var response = await client.SendAsync(request, token);
                var status = (int)response.StatusCode;
                if (status == 401 || status == 403)
                    return (false, $"Key 无效（接口返回 {status}），请确认复制完整、没有多余空格。");
                if (!response.IsSuccessStatusCode)
                {
                    networkFailed = true;
                    Logger.Info($"CurseForge 测试 Key 返回 {status}");
                    continue;
                }

                var (_, total) = ParseGames(await response.Content.ReadAsStringAsync(token));
                return (true, $"Key 有效：已成功连接 CurseForge，可读取到 {total} 款游戏。");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                networkFailed = true;
                Logger.Info("CurseForge 测试 Key 请求失败：" + ex.Message);
            }
        }

        return (false, networkFailed
            ? "连接失败：访问不了 api.curseforge.com，请检查网络或系统代理后重试。"
            : "测试失败，请稍后重试。");
    }

    private static CurseForgeMod ParseMod(JsonElement item)
    {
        var id = item.TryGetProperty("id", out var idValue) ? idValue.GetInt32() : 0;
        var name = item.TryGetProperty("name", out var nameValue) ? nameValue.GetString() ?? "" : "";
        var summary = item.TryGetProperty("summary", out var summaryValue) ? summaryValue.GetString() ?? "" : "";

        var icon = "";
        if (item.TryGetProperty("logo", out var logo) &&
            logo.TryGetProperty("thumbnailUrl", out var thumb))
            icon = thumb.GetString() ?? "";

        var downloads = item.TryGetProperty("downloadCount", out var count) ? count.GetInt64() : 0;
        var updated = ParseDate(item.TryGetProperty("dateModified", out var modified)
            ? modified.GetString()
            : null);

        var page = "";
        if (item.TryGetProperty("links", out var links) &&
            links.TryGetProperty("websiteUrl", out var website))
            page = website.GetString() ?? "";

        var version = "";
        var fileName = "";
        var downloadUrl = "";
        if (item.TryGetProperty("latestFiles", out var files) && files.ValueKind == JsonValueKind.Array)
        {
            var latest = files.EnumerateArray().FirstOrDefault();
            if (latest.ValueKind == JsonValueKind.Object)
            {
                version = latest.TryGetProperty("displayName", out var display) ? display.GetString() ?? "" : "";
                fileName = latest.TryGetProperty("fileName", out var file) ? file.GetString() ?? "" : "";
                downloadUrl = latest.TryGetProperty("downloadUrl", out var url) ? url.GetString() ?? "" : "";
            }
        }

        var classId = item.TryGetProperty("classId", out var classValue) ? classValue.GetInt32() : 0;
        var categoryName = "";
        if (item.TryGetProperty("categories", out var categories) &&
            categories.ValueKind == JsonValueKind.Array)
        {
            foreach (var category in categories.EnumerateArray())
            {
                if (category.TryGetProperty("name", out var categoryNameValue))
                {
                    categoryName = categoryNameValue.GetString() ?? "";
                    if (categoryName.Length > 0) break;
                }
            }
        }

        return new CurseForgeMod(id, name, summary, icon, downloads, updated, page, version, fileName,
            downloadUrl, classId, categoryName);
    }

    private static (List<(int Id, string Name, string Slug)>, int Total) ParseGames(string json)
    {
        var list = new List<(int, string, string)>();
        var total = 0;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.TryGetProperty("pagination", out var pagination) &&
                pagination.TryGetProperty("totalCount", out var totalValue))
                total = totalValue.GetInt32();

            if (document.RootElement.TryGetProperty("data", out var data) &&
                data.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in data.EnumerateArray())
                {
                    var id = item.TryGetProperty("id", out var idValue) ? idValue.GetInt32() : 0;
                    var name = item.TryGetProperty("name", out var nameValue) ? nameValue.GetString() ?? "" : "";
                    var slug = item.TryGetProperty("slug", out var slugValue) ? slugValue.GetString() ?? "" : "";
                    if (id > 0 && name.Length > 0) list.Add((id, name, slug));
                }
            }
        }
        catch (Exception ex)
        {
            Logger.Info("解析 CurseForge 游戏列表失败：" + ex.Message);
        }
        return (list, total);
    }

    private static void LoadGamesCache()
    {
        lock (Sync)
        {
            if (_gamesLoaded) return;
            _gamesLoaded = true;
            try
            {
                if (!File.Exists(GamesCachePath)) return;
                var map = JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(GamesCachePath));
                if (map == null) return;
                foreach (var pair in map) GameIds[pair.Key] = pair.Value;
            }
            catch (Exception ex)
            {
                Logger.Info("读取 CurseForge 游戏缓存失败：" + ex.Message);
            }
        }
    }

    private static void SaveGamesCache()
    {
        try
        {
            Dictionary<string, int> snapshot;
            lock (Sync) snapshot = new Dictionary<string, int>(GameIds, StringComparer.OrdinalIgnoreCase);
            Directory.CreateDirectory(AppState.DataDir);
            File.WriteAllText(GamesCachePath, JsonSerializer.Serialize(snapshot));
        }
        catch (Exception ex)
        {
            Logger.Info("保存 CurseForge 游戏缓存失败：" + ex.Message);
        }
    }

    /// <summary>带 x-api-key 的请求：先走系统代理，失败再直连。</summary>
    private static async Task<string?> GetAsync(string url, string key, CancellationToken token)
    {
        foreach (var client in new[] { NetClient.Proxied, NetClient.Direct })
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.TryAddWithoutValidation("x-api-key", key);
                request.Headers.TryAddWithoutValidation("Accept", "application/json");

                using var response = await client.SendAsync(request, token);
                if (!response.IsSuccessStatusCode)
                {
                    Logger.Info($"CurseForge 请求返回 {(int)response.StatusCode}：{url}");
                    continue;
                }
                return await response.Content.ReadAsStringAsync(token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Info("CurseForge 请求失败：" + ex.Message);
            }
        }
        return null;
    }

    private static string Normalize(string text) =>
        new string(text.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private static DateTime? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return DateTime.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)
            ? parsed.ToLocalTime()
            : null;
    }
}
