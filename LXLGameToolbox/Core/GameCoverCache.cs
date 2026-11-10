using System.IO;

namespace LXLGameToolbox.Core;

/// <summary>游戏封面缓存：Steam 的游戏图先下载到本地，卡片再从本地读取，避免一次发出上百个远程图片请求导致失败。</summary>
public static class GameCoverCache
{
    public static string Dir => Path.Combine(AppState.DataDir, "covers");

    /// <summary>Steam 的多个 CDN 域名：有的网络只能连通其中一个。</summary>
    private static readonly string[] SteamCdnHosts =
    {
        "cdn.steamstatic.com",
        "steamcdn-a.akamaihd.net",
        "media.steampowered.com",
        "cdn.cloudflare.steamstatic.com",
        "cdn.akamai.steamstatic.com"
    };

    /// <summary>已缓存的封面文件，没有则返回 null。</summary>
    public static string? LocalPath(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId)) return null;
        var path = Path.Combine(Dir, appId + ".jpg");
        return File.Exists(path) && new FileInfo(path).Length > 1024 ? path : null;
    }

    public static async Task<bool> DownloadAsync(string appId, string url, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(url)) return false;
        if (LocalPath(appId) != null) return true;

        try
        {
            Directory.CreateDirectory(Dir);
            var bytes = await DownloadFirstAsync(url, token);
            // Steam 返回的是 JPEG；不是图片（比如错误页）就不写入，避免缓存坏文件
            if (bytes == null || bytes.Length < 1024 || bytes[0] != 0xFF || bytes[1] != 0xD8) return false;

            var target = Path.Combine(Dir, appId + ".jpg");
            var temp = target + ".tmp";
            await File.WriteAllBytesAsync(temp, bytes, token);
            File.Move(temp, target, true);
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex)
        {
            Logger.Info($"下载游戏封面失败 {appId}：{ex.Message}");
            return false;
        }
    }

    /// <summary>依次尝试各个 Steam CDN 域名；每个域名都会先走系统代理再直连。</summary>
    private static async Task<byte[]?> DownloadFirstAsync(string url, CancellationToken token)
    {
        foreach (var candidate in Candidates(url))
        {
            var bytes = await NetClient.TryGetBytesAsync(candidate, token);
            if (bytes != null && bytes.Length >= 1024) return bytes;
        }
        return null;
    }

    private static IEnumerable<string> Candidates(string url)
    {
        foreach (var candidate in HostVariants(url)) yield return candidate;

        // 新游戏或区域受限的游戏常常没有 header.jpg，退回商店竖图 / 宽幅英雄图
        if (url.Contains("header.jpg", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var name in new[] { "library_hero.jpg", "library_600x900.jpg", "capsule_616x353.jpg" })
            {
                var replaced = url.Replace("header.jpg", name, StringComparison.OrdinalIgnoreCase);
                foreach (var candidate in HostVariants(replaced)) yield return candidate;
            }
        }
    }

    /// <summary>Steam 同一个图片资源会分布在多个 CDN 域名上，逐个尝试。</summary>
    private static IEnumerable<string> HostVariants(string url)
    {
        yield return url;
        foreach (var host in SteamCdnHosts)
        {
            if (!url.Contains(host, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var other in SteamCdnHosts)
            {
                if (other == host) continue;
                yield return url.Replace(host, other, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
