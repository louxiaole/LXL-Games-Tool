using System.Text.Json;

namespace LXLGameToolbox.Core;

/// <summary>
/// 从自建更新服务器（app-update-server）读取最新版本：
/// 站点返回版本号、更新说明、发布时间、安装包大小与下载地址，
/// 站点不可用或没有新版本时，由调用方回退到 GitHub Releases。
/// </summary>
public static class SiteUpdateClient
{
    public const string BaseUrl = "https://app-update-server-44j.pages.dev";

    /// <summary>工具箱在更新站上登记的应用标识。</summary>
    public const string AppName = "LXL-Games-Tool";

    private static readonly Dictionary<string, (DateTime Time, ReleaseInfo? Info)> Cache =
        new(StringComparer.OrdinalIgnoreCase);

    private static readonly TimeSpan CacheLife = TimeSpan.FromMinutes(5);

    public static async Task<ReleaseInfo?> GetLatestAsync(string appName, string currentVersion,
        bool forceRefresh = false, CancellationToken token = default)
    {
        var key = $"{appName}|{currentVersion}";
        lock (Cache)
        {
            if (!forceRefresh && Cache.TryGetValue(key, out var cached) &&
                DateTime.Now - cached.Time < CacheLife)
            {
                return cached.Info;
            }
        }

        ReleaseInfo? info = null;
        var url = $"{BaseUrl}/api/check-update?app={Uri.EscapeDataString(appName)}" +
                  $"&current={Uri.EscapeDataString(currentVersion)}&platform=windows";

        try
        {
            var (status, body) = await NetClient.TryGetStringStatusAsync(url, token).ConfigureAwait(false);
            if (status == 200 && body != null) info = Parse(body);
            else Logger.Info($"更新站检查返回 {status}：{url}");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info($"更新站检查失败：{ex.Message}");
        }

        lock (Cache)
        {
            Cache[key] = (DateTime.Now, info);
        }

        return info;
    }

    private static ReleaseInfo? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (!root.TryGetProperty("hasUpdate", out var hasUpdate) ||
                hasUpdate.ValueKind != JsonValueKind.True)
            {
                // 没有新版本：交给 GitHub 兜底，避免站点滞后时漏掉更新
                return null;
            }

            if (!root.TryGetProperty("update", out var update) ||
                update.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var version = Str(update, "version");
            if (version.Length == 0) return null;

            // 下载地址优先用站点的下载接口，取不到时退回原始地址
            var downloadUrl = Str(update, "downloadUrl");
            if (downloadUrl.Length == 0) downloadUrl = Str(update, "sourceUrl");
            if (downloadUrl.Length > 0 && downloadUrl.StartsWith('/')) downloadUrl = BaseUrl + downloadUrl;

            long size = 0;
            if (update.TryGetProperty("size", out var sizeNode) && sizeNode.TryGetInt64(out var parsed))
                size = parsed;

            Logger.Info($"更新站版本：{version}");
            return new ReleaseInfo
            {
                Tag = "v" + version.TrimStart('v', 'V'),
                ReleaseName = "",
                Body = Str(update, "changelog"),
                PublishedAt = Str(update, "updatedAt"),
                AssetName = "",
                AssetUrl = downloadUrl,
                AssetSize = size,
                PageUrl = BaseUrl
            };
        }
        catch (Exception ex)
        {
            Logger.Info($"解析更新站版本信息失败：{ex.Message}");
            return null;
        }
    }

    private static string Str(JsonElement node, string key) =>
        node.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
}