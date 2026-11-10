using System.IO;
using System.Text.Json;

namespace LXLGameToolbox.Core;

/// <summary>从 Steam 商店读取游戏简介，结果缓存到 Data\gameinfo，避免每次打开详情页都请求网络。</summary>
public static class SteamGameInfo
{
    private static string CachePath(string appId) =>
        Path.Combine(AppState.DataDir, "gameinfo", appId + ".txt");

    /// <summary>读取缓存的简介；没有缓存时请求 Steam 商店接口，取不到返回 null。</summary>
    public static async Task<string?> GetDescriptionAsync(string appId, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(appId)) return null;

        try
        {
            var cache = CachePath(appId);
            if (File.Exists(cache))
            {
                var text = (await File.ReadAllTextAsync(cache, token)).Trim();
                if (text.Length > 0) return text;
            }
        }
        catch (Exception ex)
        {
            Logger.Info($"读取游戏简介缓存失败 {appId}：{ex.Message}");
        }

        try
        {
            var url = $"https://store.steampowered.com/api/appdetails?appids={appId}&l=schinese&cc=cn&filters=basic";
            var json = await NetClient.TryGetStringAsync(url, token);
            if (json == null) return null;
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty(appId, out var root) ||
                !root.TryGetProperty("success", out var success) || !success.GetBoolean() ||
                !root.TryGetProperty("data", out var data) ||
                !data.TryGetProperty("short_description", out var description)) return null;

            var text = description.GetString()?.Trim() ?? "";
            if (text.Length == 0) return null;

            Directory.CreateDirectory(Path.GetDirectoryName(CachePath(appId))!);
            await File.WriteAllTextAsync(CachePath(appId), text, token);
            return text;
        }
        catch (Exception ex)
        {
            Logger.Info($"读取 Steam 游戏简介失败 {appId}：{ex.Message}");
            return null;
        }
    }
}
