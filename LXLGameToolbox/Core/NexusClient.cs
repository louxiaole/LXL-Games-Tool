using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace LXLGameToolbox.Core;

/// <summary>Nexus Mods 官方的版本/下载文件。</summary>
public sealed record NexusFile(int FileId, string Name, string Version, DateTime? Uploaded);

/// <summary>
/// Nexus Mods API 客户端：读取模组的文件列表与下载直链。
/// 官方接口要求提供个人 API Key；直连下载地址只对 Premium 会员开放，免费账号会被拒绝。
/// </summary>
public static class NexusClient
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static readonly Dictionary<string, int> IdCache = new(StringComparer.OrdinalIgnoreCase);

    public static bool IsConfigured => !string.IsNullOrWhiteSpace(ConfigStore.Current.NexusApiKey);

    private static bool TryPrepare(out string key)
    {
        key = (ConfigStore.Current.NexusApiKey ?? "").Trim();
        return key.Length > 0;
    }

    /// <summary>填了 Key 就带上，没填也能匿名读取公开的模组列表。</summary>
    private static void AddKeyIfPresent(HttpRequestMessage request)
    {
        var key = (ConfigStore.Current.NexusApiKey ?? "").Trim();
        if (key.Length > 0) request.Headers.TryAddWithoutValidation("apikey", key);
    }

    /// <summary>
    /// 用 GraphQL 接口按名称搜出模组的数字 Id（内置榜单只记录了名字）。
    /// 搜到后缓存在内存里，避免重复请求。
    /// </summary>
    public static async Task<int> ResolveModIdAsync(string domain, string name, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(domain) || string.IsNullOrWhiteSpace(name)) return 0;

        var cacheKey = domain + "|" + name;
        lock (IdCache)
        {
            if (IdCache.TryGetValue(cacheKey, out var hit)) return hit;
        }

        try
        {
            var bestId = 0;
            var bestScore = 0;
            foreach (var term in ModNameMatch.SearchTerms(name))
            {
                // 完整短语用 name 过滤最准；短名（SkyUI / LooksMenu）只有 nameStemmed 才能搜到本体
                foreach (var field in new[] { "name", "nameStemmed" })
                {
                    var (id, score) = await SearchAsync(domain, term, field, token);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestId = id;
                    }
                    if (bestScore >= 1000) break;
                }
                if (bestScore >= 1000) break;
            }

            if (bestId > 0 && bestScore >= 600)
            {
                lock (IdCache) IdCache[cacheKey] = bestId;
                return bestId;
            }
            return 0;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info($"Nexus 搜索失败 {domain}/{name}：{ex.Message}");
            return 0;
        }
    }

    /// <summary>用 GraphQL 名称过滤搜索一次，返回匹配分最高的模组 Id 与分数。</summary>
    private static async Task<(int Id, int Score)> SearchAsync(string domain, string term, string field,
        CancellationToken token)
    {
        var query =
            "query($domain:String!, $name:String!, $count:Int!){" +
            " mods(filter:{gameDomainName:{value:$domain, op:WILDCARD}, " + field + ":{value:$name, op:WILDCARD}}," +
            " sort:{downloads:{direction:DESC}}, count:$count){" +
            " nodes { modId name downloads } } }";
        var payload = JsonSerializer.Serialize(new
        {
            query,
            variables = new { domain, name = term, count = 100 }
        });
        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.nexusmods.com/v2/graphql")
        {
            Content = content
        };
        AddKeyIfPresent(request);
        request.Headers.TryAddWithoutValidation("Accept", "application/json");
        request.Headers.TryAddWithoutValidation("User-Agent", "LXLGameToolbox/" + AppState.VersionText);

        using var response = await Http.SendAsync(request, token);
        if (!response.IsSuccessStatusCode)
        {
            Logger.Info($"Nexus 搜索 {domain}/{term} 返回 {(int)response.StatusCode}");
            return (0, 0);
        }

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        if (!document.RootElement.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("mods", out var mods) ||
            !mods.TryGetProperty("nodes", out var nodes) ||
            nodes.ValueKind != JsonValueKind.Array) return (0, 0);

        var bestId = 0;
        var bestScore = 0;
        foreach (var node in nodes.EnumerateArray())
        {
            var id = node.TryGetProperty("modId", out var idValue) ? idValue.GetInt32() : 0;
            if (id <= 0) continue;

            var title = node.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            // 搜「SkyUI」时结果里常混进「SkyUI - CHS」这类汉化版，直接跳过，避免读到翻译页的版本
            if (ModNameMatch.IsLocalization(title) && !ModNameMatch.IsLocalization(term)) continue;

            var downloads = node.TryGetProperty("downloads", out var d) && d.TryGetInt64(out var count)
                ? count : 0;
            var score = ModNameMatch.Score(title, term, downloads);
            if (score > bestScore)
            {
                bestScore = score;
                bestId = id;
            }
        }
        return (bestId, bestScore);
    }

    /// <summary>Nexus 列表里的一条模组摘要。</summary>
    public sealed record NexusModSummary(int ModId, string Name, string Summary, string PictureUrl,
        long Downloads);

    /// <summary>
    /// 分页列出某个游戏的全部模组（GraphQL 接口，未填 Key 也能匿名读取公开列表）。
    /// 返回本页条目、总条数与是否还有下一页。
    /// </summary>
    public static async Task<(IReadOnlyList<NexusModSummary> Items, int Total, bool HasMore)> QueryModsAsync(
        string domain, string query, int offset, int count, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(domain) || count <= 0)
            return (Array.Empty<NexusModSummary>(), 0, false);

        try
        {
            var hasQuery = !string.IsNullOrWhiteSpace(query);
            var filter = "gameDomainName:{value:$domain, op:WILDCARD}";
            if (hasQuery) filter += ", nameStemmed:{value:$q, op:WILDCARD}";

            var graph =
                "query($domain:String!, $count:Int!, $offset:Int!" + (hasQuery ? ", $q:String!" : "") + "){" +
                " mods(filter:{" + filter + "}, sort:{downloads:{direction:DESC}}, count:$count, offset:$offset){" +
                " totalCount nodes { modId name summary pictureUrl downloads } } }";
            object variables = hasQuery
                ? new { domain, q = query.Trim(), count, offset }
                : new { domain, count, offset };

            var payload = JsonSerializer.Serialize(new { query = graph, variables });
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.nexusmods.com/v2/graphql")
            {
                Content = content
            };
            AddKeyIfPresent(request);
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
            request.Headers.TryAddWithoutValidation("User-Agent", "LXLGameToolbox/" + AppState.VersionText);

            using var response = await Http.SendAsync(request, token);
            if (!response.IsSuccessStatusCode)
            {
                Logger.Info($"Nexus 列表 {domain} 返回 {(int)response.StatusCode}");
                return (Array.Empty<NexusModSummary>(), 0, false);
            }

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            if (!document.RootElement.TryGetProperty("data", out var data) ||
                !data.TryGetProperty("mods", out var mods) ||
                !mods.TryGetProperty("nodes", out var nodes) ||
                nodes.ValueKind != JsonValueKind.Array)
                return (Array.Empty<NexusModSummary>(), 0, false);

            var total = mods.TryGetProperty("totalCount", out var totalValue) &&
                        totalValue.TryGetInt32(out var totalNumber)
                ? totalNumber : 0;

            var list = new List<NexusModSummary>();
            foreach (var node in nodes.EnumerateArray())
            {
                var modId = node.TryGetProperty("modId", out var id) ? id.GetInt32() : 0;
                if (modId <= 0) continue;

                list.Add(new NexusModSummary(
                    modId,
                    node.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "",
                    node.TryGetProperty("summary", out var summary) ? summary.GetString() ?? "" : "",
                    node.TryGetProperty("pictureUrl", out var picture) ? picture.GetString() ?? "" : "",
                    node.TryGetProperty("downloads", out var downloads) ? downloads.GetInt64() : 0));
            }

            return (list, total, total > 0 ? offset + list.Count < total : list.Count >= count);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info($"Nexus 列表失败 {domain}：{ex.Message}");
            return (Array.Empty<NexusModSummary>(), 0, false);
        }
    }

    /// <summary>读取某个模组的完整介绍（GraphQL 里的 description 字段）。</summary>
    public static async Task<string> GetDescriptionAsync(string domain, int modId, string name,
        CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(domain) || string.IsNullOrWhiteSpace(name)) return "";

        try
        {
            const string graph =
                "query($domain:String!, $name:String!, $count:Int!){" +
                " mods(filter:{gameDomainName:{value:$domain, op:WILDCARD}, name:{value:$name, op:WILDCARD}}, count:$count){" +
                " nodes { modId name description } } }";
            var payload = JsonSerializer.Serialize(new
            {
                query = graph,
                variables = new { domain, name = name.Trim(), count = 10 }
            });

            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.nexusmods.com/v2/graphql")
            {
                Content = content
            };
            AddKeyIfPresent(request);
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
            request.Headers.TryAddWithoutValidation("User-Agent", "LXLGameToolbox/" + AppState.VersionText);

            using var response = await Http.SendAsync(request, token);
            if (!response.IsSuccessStatusCode)
            {
                Logger.Info($"Nexus 介绍 {domain}/{modId} 返回 {(int)response.StatusCode}");
                return "";
            }
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            if (!document.RootElement.TryGetProperty("data", out var data) ||
                !data.TryGetProperty("mods", out var mods) ||
                !mods.TryGetProperty("nodes", out var nodes) ||
                nodes.ValueKind != JsonValueKind.Array) return "";

            var fallback = "";
            var wanted = Normalize(name);
            foreach (var node in nodes.EnumerateArray())
            {
                var description = node.TryGetProperty("description", out var text) ? text.GetString() ?? "" : "";
                if (description.Length == 0) continue;

                var nodeId = node.TryGetProperty("modId", out var id) ? id.GetInt32() : 0;
                if (nodeId == modId) return description;
                if (fallback.Length == 0) fallback = description;

                var title = node.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                if (Normalize(title) == wanted) fallback = description;
            }

            return fallback;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info($"Nexus 读取介绍失败 {domain}/{modId}：{ex.Message}");
            return "";
        }
    }

    /// <summary>联网校验一个 Key 是否可用（用传入的 Key，不读取也不修改已保存的配置）。</summary>
    public static async Task<(bool Ok, string Message)> TestKeyAsync(string key,
        CancellationToken token = default)
    {
        key = (key ?? "").Trim();
        if (key.Length == 0) return (false, "请先输入 Nexus API Key。");

        const string graph =
            "query{ mods(filter:{gameDomainName:{value:\"skyrimspecialedition\", op:WILDCARD}}, count:1){ nodes { modId } } }";
        try
        {
            var payload = JsonSerializer.Serialize(new { query = graph });
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.nexusmods.com/v2/graphql")
            {
                Content = content
            };
            request.Headers.TryAddWithoutValidation("apikey", key);
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
            request.Headers.TryAddWithoutValidation("User-Agent", "LXLGameToolbox/" + AppState.VersionText);

            using var response = await Http.SendAsync(request, token);
            var status = (int)response.StatusCode;
            if (status == 401 || status == 403)
                return (false, $"Key 无效（接口返回 {status}），请确认复制完整、没有多余空格。");
            if (!response.IsSuccessStatusCode)
            {
                Logger.Info($"Nexus 测试 Key 返回 {status}");
                return (false, $"连接失败（接口返回 {status}），请检查网络或系统代理后重试。");
            }

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            if (document.RootElement.TryGetProperty("errors", out var errors) &&
                errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0)
            {
                var message = errors[0].TryGetProperty("message", out var m) ? m.GetString() ?? "" : "";
                Logger.Info("Nexus 测试 Key 接口报错：" + message);
                return (false, $"Key 已提交成功，但 Nexus 接口返回错误：{message}");
            }

            return (true, "Key 有效：已成功连接 Nexus Mods。");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info("Nexus 测试 Key 请求失败：" + ex.Message);
            return (false, "连接失败：访问不了 api.nexusmods.com，请检查网络或系统代理后重试。");
        }
    }

    private static string Normalize(string text) =>
        new string(text.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    /// <summary>读取某个模组的文件列表（用于显示不同版本）。</summary>
    public static async Task<IReadOnlyList<NexusFile>> GetFilesAsync(
        string domain, int modId, CancellationToken token = default)
    {
        if (modId <= 0 || !TryPrepare(out var key)) return Array.Empty<NexusFile>();

        try
        {
            var url = $"https://api.nexusmods.com/v1/games/{domain}/mods/{modId}/files";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("apikey", key);
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
            request.Headers.TryAddWithoutValidation("User-Agent", "LXLGameToolbox/" + AppState.VersionText);

            using var response = await Http.SendAsync(request, token);
            if (!response.IsSuccessStatusCode)
            {
                Logger.Info($"Nexus 文件列表 {domain}/{modId} 返回 {(int)response.StatusCode}");
                return Array.Empty<NexusFile>();
            }

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            if (!document.RootElement.TryGetProperty("files", out var files) ||
                files.ValueKind != JsonValueKind.Array) return Array.Empty<NexusFile>();

            var list = new List<NexusFile>();
            foreach (var file in files.EnumerateArray())
            {
                var fileId = file.TryGetProperty("file_id", out var id) ? id.GetInt32() : 0;
                if (fileId <= 0) continue;

                var name = file.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                var version = file.TryGetProperty("version", out var v) ? v.GetString() ?? "" : "";
                var uploaded = file.TryGetProperty("uploaded_timestamp", out var t) && t.TryGetInt64(out var stamp)
                    ? DateTimeOffset.FromUnixTimeSeconds(stamp).LocalDateTime
                    : (DateTime?)null;

                list.Add(new NexusFile(fileId, name, version, uploaded));
            }

            return list.OrderByDescending(file => file.Uploaded).ToList();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info($"读取 Nexus 文件列表失败 {domain}/{modId}：{ex.Message}");
            return Array.Empty<NexusFile>();
        }
    }

    /// <summary>取某个文件的下载直链；免费账号通常会返回 403。</summary>
    public static async Task<string?> GetDownloadUrlAsync(
        string domain, int modId, int fileId, CancellationToken token = default)
    {
        if (modId <= 0 || fileId <= 0 || !TryPrepare(out var key)) return null;

        try
        {
            var url = $"https://api.nexusmods.com/v1/games/{domain}/mods/{modId}/files/{fileId}/download_link.json";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("apikey", key);
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
            request.Headers.TryAddWithoutValidation("User-Agent", "LXLGameToolbox/" + AppState.VersionText);

            using var response = await Http.SendAsync(request, token);
            if (!response.IsSuccessStatusCode)
            {
                Logger.Info($"Nexus 下载链接 {domain}/{modId}/{fileId} 返回 {(int)response.StatusCode}");
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(token);
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return null;

            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (item.TryGetProperty("URI", out var uri) && !string.IsNullOrWhiteSpace(uri.GetString()))
                    return uri.GetString();
            }

            return null;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info($"解析 Nexus 下载链接失败 {domain}/{modId}/{fileId}：{ex.Message}");
            return null;
        }
    }
}
