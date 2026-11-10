using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LXLGameToolbox.Core;

/// <summary>uMod 上的一个插件：名称、作者、版本与简介。</summary>
public sealed record UmodPlugin(string Slug, string Name, string Author, string Version, string Description);

/// <summary>uMod 列表里的一个插件（列表接口直接带回版本、下载量与图标）。</summary>
public sealed record UmodListing(string Slug, string Name, string Author, string Version,
    string Description, string IconUrl, long Downloads, DateTime? Updated, string GameSlug, string DownloadUrl)
{
    public string PageUrl => "https://umod.org/plugins/" + Slug;

    /// <summary>直链优先用列表返回的 download_url（文件名是类名），没有再按 slug 拼。</summary>
    public string FileUrl => DownloadUrl.Length > 0 ? DownloadUrl : UmodClient.FileUrl(Slug);
}

/// <summary>uMod 搜索的一页结果；Total 是按该游戏占比估算的数量。</summary>
public sealed record UmodSearchResult(IReadOnlyList<UmodListing> Items, int Total, bool HasMore);

/// <summary>
/// uMod（Rust 服务端 Oxide 插件站）客户端：直接下载 .cs 源文件，无需登录；
/// 版本号从文件头部的 [Info("名称", "作者", "版本")] 读取。
/// </summary>
public static class UmodClient
{
    private const string BaseUrl = "https://umod.org/plugins/";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static readonly Dictionary<string, UmodPlugin?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim Gate = new(2);

    /// <summary>列表接口的原始页缓存：翻页时只抓新增页，避免重复请求。</summary>
    private static readonly Dictionary<string, (DateTime At, (List<UmodListing> Items, int Total, int LastPage) Value)>
        ListCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>按游戏累积过滤后的插件列表：翻到第 N 页时只补抓新的原始页。</summary>
    private static readonly Dictionary<string, GameList> GameLists = new(StringComparer.OrdinalIgnoreCase);

    private static readonly TimeSpan CacheLife = TimeSpan.FromMinutes(8);

    /// <summary>列表请求串行化：uMod 对密集请求会返回 429，同一时刻只发一个请求。</summary>
    private static readonly SemaphoreSlim ListGate = new(1, 1);
    private const int PaceMilliseconds = 1000;
    private static DateTime LastListRequestAt = DateTime.MinValue;
    private static DateTime BlockedUntil = DateTime.MinValue;

    /// <summary>某个游戏（含搜索词）已经累积到的插件，以及下一个待抓取的原始页。</summary>
    private sealed class GameList
    {
        public readonly List<UmodListing> Items = new();
        public readonly HashSet<string> Slugs = new(StringComparer.OrdinalIgnoreCase);
        public int NextRawPage = 1;
        public int LastRawPage;
        public int RawTotal;
        public int RawScanned;
        public DateTime At = DateTime.Now;
    }

    private static readonly Regex InfoPattern = new(
        @"\[Info\(\s*""(?<name>[^""]*)"",\s*""(?<author>[^""]*)"",\s*""(?<version>[^""]*)""\s*\)",
        RegexOptions.Compiled);

    private static readonly Regex DescriptionPattern = new(
        @"\[Description\(\s*""(?<text>[^""]*)"",?\s*\)\]",
        RegexOptions.Compiled);

    /// <summary>插件的 .cs 直链，例如 https://umod.org/plugins/economics.cs。</summary>
    public static string FileUrl(string slug) => BaseUrl + slug.Trim('/') + ".cs";

    public static async Task<UmodPlugin?> GetPluginAsync(string slug, CancellationToken token = default)
    {
        slug = slug.Trim('/');
        if (slug.Length == 0) return null;

        lock (Cache)
        {
            if (Cache.TryGetValue(slug, out var hit)) return hit;
        }

        UmodPlugin? plugin = null;
        await Gate.WaitAsync(token);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, FileUrl(slug));
            request.Headers.TryAddWithoutValidation("User-Agent", "LXLGameToolbox/" + AppState.VersionText);
            using var response = await Http.SendAsync(request, token);
            if (response.IsSuccessStatusCode)
            {
                plugin = Parse(slug, await response.Content.ReadAsStringAsync(token));
            }
            else
            {
                Logger.Info($"uMod 插件 {slug} 返回 {(int)response.StatusCode}");
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info($"读取 uMod 插件 {slug} 失败：{ex.Message}");
        }
        finally
        {
            Gate.Release();
        }

        // 只缓存成功结果：被限流或临时失败时下次还能重试
        if (plugin != null)
        {
            lock (Cache) Cache[slug] = plugin;
        }
        return plugin;
    }

    /// <summary>
    /// 分页列出某游戏的插件（按下载量或搜索相关性）。
    /// uMod 列表接口每页固定 10 条且不能按游戏过滤，这里持续抓取原始页并按 games_detail 过滤，
    /// 把过滤结果按游戏累积在内存里：翻到第 N 页只补抓新的原始页，不会每次从头扫描。
    /// </summary>
    public static async Task<UmodSearchResult?> SearchAsync(string gameSlug, string query, int page,
        int pageSize, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(gameSlug)) return null;

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var needed = page * pageSize;
        var term = (query ?? "").Trim();
        var key = gameSlug + "|" + term;

        GameList list;
        lock (GameLists)
        {
            if (!GameLists.TryGetValue(key, out var cached) || DateTime.Now - cached.At > CacheLife)
            {
                cached = new GameList();
                GameLists[key] = cached;
            }
            list = cached;
        }

        // 每轮抓 2 个原始页（20 条）：Rust 在 uMod 里占比约九成，一到两轮就够一页
        const int batchSize = 2;
        while (list.Items.Count < needed)
        {
            if (list.LastRawPage > 0 && list.NextRawPage > list.LastRawPage) break;

            var batch = Enumerable.Range(list.NextRawPage, batchSize).ToList();
            var pages = await Task.WhenAll(batch.Select(p =>
                FetchRawPageAsync(gameSlug, term, p, token))).ConfigureAwait(false);

            var success = pages.Where(result => result != null).Select(result => result!.Value).ToList();
            if (success.Count == 0) break;

            foreach (var (pageItems, total, pageLast) in success)
            {
                list.RawTotal = Math.Max(list.RawTotal, total);
                if (pageLast > 0) list.LastRawPage = pageLast;
                list.RawScanned += pageItems.Count;
                foreach (var item in pageItems)
                {
                    if (list.Slugs.Add(item.Slug)) list.Items.Add(item);
                }
            }

            list.NextRawPage += batch.Count;
            // 有原始页请求失败或已到末页，就不再继续翻
            if (success.Count < batch.Count) break;
        }

        if (list.Items.Count == 0)
            return new UmodSearchResult(Array.Empty<UmodListing>(), 0, false);

        var moreRaw = list.LastRawPage == 0 || list.NextRawPage <= list.LastRawPage;
        var hasMore = list.Items.Count > needed || moreRaw;

        // 估算该游戏的总数：原始总数 × 已扫描页里属于该游戏的占比
        var totalForGame = list.RawTotal;
        if (list.RawScanned > 0)
            totalForGame = (int)Math.Round(list.RawTotal * (double)list.Items.Count / list.RawScanned);

        var slice = list.Items.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return new UmodSearchResult(slice, Math.Max(totalForGame, slice.Count), hasMore);
    }

    private static async Task<(List<UmodListing> Items, int Total, int LastPage)?> FetchRawPageAsync(
        string gameSlug, string term, int page, CancellationToken token)
    {
        var key = gameSlug + "|" + term + "|" + page;
        lock (ListCache)
        {
            if (ListCache.TryGetValue(key, out var entry) && DateTime.Now - entry.At < CacheLife)
                return entry.Value;
        }

        var url = "https://umod.org/plugins/search.json?query=" + Uri.EscapeDataString(term) + "&page=" + page;
        if (term.Length == 0) url += "&sort=downloads";

        // uMod 对密集请求很敏感（并发抓几页就会返回 429），这里串行发请求并固定间隔；
        // 偶尔被限流时短暂退避后重试，仍不行就暂停半分钟，避免把 429 拖成长时间封禁
        if (DateTime.Now < BlockedUntil)
        {
            Logger.Info("uMod 正在限流，暂停读取列表");
            return null;
        }

        string? json = null;
        for (var attempt = 0; attempt < 3 && json == null; attempt++)
        {
            var limited = false;
            await ListGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var gap = PaceMilliseconds - (DateTime.Now - LastListRequestAt).TotalMilliseconds;
                if (gap > 0) await Task.Delay((int)gap, token).ConfigureAwait(false);
                LastListRequestAt = DateTime.Now;

                var (status, body) = await NetClient.TryGetStringStatusAsync(url, token).ConfigureAwait(false);
                if (status == 429)
                {
                    limited = true;
                }
                else if (body != null)
                {
                    json = body;
                }
                else
                {
                    if (status != 0) Logger.Info($"uMod 列表第 {page} 页返回 {status}");
                }
            }
            finally
            {
                ListGate.Release();
            }

            if (!limited) break;
            if (attempt < 2)
            {
                await Task.Delay(1500 * (attempt + 1), token).ConfigureAwait(false);
                continue;
            }

            BlockedUntil = DateTime.Now.AddSeconds(30);
            Logger.Info("uMod 返回 429 限流，暂停 30 秒后重试");
        }

        if (json == null) return null;

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var total = root.TryGetProperty("total", out var t) && t.TryGetInt32(out var totalValue) ? totalValue : 0;
            var lastPage = root.TryGetProperty("last_page", out var l) && l.TryGetInt32(out var lastValue) ? lastValue : 0;

            var items = new List<UmodListing>();
            if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in data.EnumerateArray())
                {
                    var slug = Str(item, "slug");
                    // title 是可读名称（Gather Manager），name 是类名（GatherManager），优先用 title
                    var name = Str(item, "title");
                    if (name.Length == 0) name = Str(item, "name");
                    if (slug.Length == 0 || name.Length == 0) continue;

                    // games_detail 是数组（一个插件可以支持多个游戏），category_tags 里也带游戏 slug
                    var games = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (item.TryGetProperty("games_detail", out var detail))
                    {
                        if (detail.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var entry in detail.EnumerateArray())
                            {
                                if (entry.ValueKind == JsonValueKind.Object) games.Add(Str(entry, "slug"));
                            }
                        }
                        else if (detail.ValueKind == JsonValueKind.Object)
                        {
                            games.Add(Str(detail, "slug"));
                        }
                    }
                    foreach (var tag in Str(item, "category_tags").Split(',', StringSplitOptions.RemoveEmptyEntries))
                        games.Add(tag.Trim());

                    // universal 表示全游戏通用的插件，对任何游戏都算可用
                    if (!games.Contains(gameSlug) && !games.Contains("universal")) continue;

                    var downloads = item.TryGetProperty("downloads", out var d) && d.TryGetInt64(out var dl) ? dl : 0;
                    DateTime? updated = null;
                    var updatedText = Str(item, "updated_at_atom");
                    if (updatedText.Length > 0 && DateTime.TryParse(updatedText, out var parsed))
                        updated = parsed.ToLocalTime();

                    items.Add(new UmodListing(
                        slug,
                        name,
                        Str(item, "author"),
                        Str(item, "latest_release_version_formatted"),
                        Clean(Str(item, "description")),
                        Str(item, "icon_url"),
                        downloads,
                        updated,
                        string.Join(",", games),
                        Str(item, "download_url")));
                }
            }

            var result = (items, total, lastPage);
            lock (ListCache) ListCache[key] = (DateTime.Now, result);
            return result;
        }
        catch (Exception ex)
        {
            Logger.Info($"解析 uMod 列表第 {page} 页失败：{ex.Message}");
            return null;
        }
    }

    private static string Str(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return "";
        return value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
    }

    private static string Clean(string text)
    {
        var value = Regex.Replace(text ?? "", "<[^>]+>", " ");
        value = Regex.Replace(value, @"\s+", " ").Trim();
        return value.Length > 240 ? value[..240] + "…" : value;
    }

    private static UmodPlugin? Parse(string slug, string text)
    {
        var info = InfoPattern.Match(text);
        if (!info.Success) return null;

        var description = DescriptionPattern.Match(text);
        return new UmodPlugin(
            slug,
            info.Groups["name"].Value.Trim(),
            info.Groups["author"].Value.Trim(),
            info.Groups["version"].Value.Trim(),
            description.Success ? description.Groups["text"].Value.Trim() : "");
    }
}
