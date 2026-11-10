using System.Globalization;
using System.Text.Json;

namespace LXLGameToolbox.Core;

/// <summary>RaftModding 上的一个模组及其最新版本信息。</summary>
public sealed record RaftModdingMod(
    string Id,
    string Title,
    string Description,
    string Author,
    string Category,
    string IconUrl,
    string BannerUrl,
    string Version,
    string DownloadUrl,
    DateTime? Updated,
    long Downloads)
{
    public string PageUrl => "https://www.raftmodding.com/mods/" + Id;
}

/// <summary>
/// RaftModding（木筏求生官方模组站）的公开接口：一次返回全部模组，
/// 这里缓存后按下载量排序并分页。下载地址需要带 ignoreVirusScan 参数才能直接取到 .rmod。
/// </summary>
public static class RaftModdingClient
{
    private const string ApiUrl = "https://www.raftmodding.com/api/v1/mods";
    private const string SiteUrl = "https://www.raftmodding.com";
    private static readonly TimeSpan CacheLife = TimeSpan.FromMinutes(10);

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly object Sync = new();
    private static IReadOnlyList<RaftModdingMod>? _all;
    private static DateTime _fetchedAt;

    /// <summary>按关键词搜索并分页；query 为空时按下载量列出全部模组。</summary>
    public static async Task<(IReadOnlyList<RaftModdingMod> Items, int Total, bool HasMore)> SearchAsync(
        string query, int offset, int count, CancellationToken token = default)
    {
        if (count <= 0) return (Array.Empty<RaftModdingMod>(), 0, false);

        var all = await GetAllAsync(token).ConfigureAwait(false);
        var term = (query ?? "").Trim();

        IEnumerable<RaftModdingMod> filtered = all;
        if (term.Length > 0)
        {
            filtered = all.Where(mod =>
                mod.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                mod.Description.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                mod.Author.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                mod.Category.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        var ordered = filtered.OrderByDescending(mod => mod.Downloads)
            .ThenBy(mod => mod.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var items = ordered.Skip(offset).Take(count).ToList();
        var hasMore = offset + items.Count < ordered.Count;
        return (items, ordered.Count, hasMore);
    }

    private static async Task<IReadOnlyList<RaftModdingMod>> GetAllAsync(CancellationToken token)
    {
        lock (Sync)
        {
            if (_all != null && DateTime.UtcNow - _fetchedAt < CacheLife) return _all;
        }

        await Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            lock (Sync)
            {
                if (_all != null && DateTime.UtcNow - _fetchedAt < CacheLife) return _all;
            }

            var json = await NetClient.TryGetStringAsync(ApiUrl, token).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(json))
            {
                lock (Sync) return _all ?? Array.Empty<RaftModdingMod>();
            }

            var list = Parse(json);
            if (list.Count == 0)
            {
                lock (Sync) return _all ?? list;
            }

            lock (Sync)
            {
                _all = list;
                _fetchedAt = DateTime.UtcNow;
                return list;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info("读取 RaftModding 模组列表失败：" + ex.Message);
            lock (Sync) return _all ?? Array.Empty<RaftModdingMod>();
        }
        finally
        {
            Gate.Release();
        }
    }

    private static IReadOnlyList<RaftModdingMod> Parse(string json)
    {
        var list = new List<RaftModdingMod>();
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return list;

            foreach (var element in document.RootElement.EnumerateArray())
            {
                var id = GetString(element, "id");
                var title = GetString(element, "title");
                if (id.Length == 0 || title.Length == 0) continue;

                var description = GetString(element, "description");
                var author = GetString(element, "author");
                var category = GetString(element, "category");
                var icon = GetString(element, "iconImageUrl");
                if (icon.Length == 0) icon = GetString(element, "bannerImageUrl");

                if (!element.TryGetProperty("mod-versions", out var versions) ||
                    versions.ValueKind != JsonValueKind.Array) continue;

                var version = "";
                var downloadUrl = "";
                DateTime? updated = null;
                long downloads = 0;
                DateTime latest = DateTime.MinValue;

                foreach (var item in versions.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    downloads += GetLong(item, "downloadCount");

                    var created = GetDate(item, "createdAt");
                    if (created == null || created < latest) continue;

                    latest = created.Value;
                    version = GetString(item, "version");
                    updated = GetDate(item, "updatedAt") ?? created;

                    var rawUrl = GetString(item, "downloadUrl");
                    if (rawUrl.Length == 0) continue;
                    if (rawUrl.StartsWith('/')) rawUrl = SiteUrl + rawUrl;
                    rawUrl += rawUrl.Contains('?') ? "&ignoreVirusScan=true" : "?ignoreVirusScan=true";
                    downloadUrl = Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri)
                        ? uri.AbsoluteUri
                        : rawUrl;
                }

                if (downloadUrl.Length == 0) continue;

                list.Add(new RaftModdingMod(id, title, description, author, category,
                    icon, GetString(element, "bannerImageUrl"), version, downloadUrl, updated, downloads));
            }
        }
        catch (Exception ex)
        {
            Logger.Info("解析 RaftModding 模组列表失败：" + ex.Message);
        }

        return list;
    }

    private static string GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static long GetLong(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
            return 0;
        return value.TryGetInt64(out var number) ? number : 0;
    }

    private static DateTime? GetDate(JsonElement element, string name)
    {
        var text = GetString(element, name);
        if (text.Length == 0) return null;
        return DateTime.TryParse(text, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var value)
            ? value
            : null;
    }
}
