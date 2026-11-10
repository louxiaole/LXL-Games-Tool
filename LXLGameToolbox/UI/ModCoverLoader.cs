using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using LXLGameToolbox.Core;

namespace LXLGameToolbox.UI;

/// <summary>
/// 给 MOD 专区卡片补封面：按游戏名在 Steam 商店里解析 appId，再用已有的
/// GameCoverCache 下载官方头图并缓存到 Data\covers，之后离线也能直接显示。
/// 解析结果写在 Data\modcovers.json，避免每次启动都重新搜索。
/// </summary>
public static class ModCoverLoader
{
    private static readonly Dictionary<string, string> Map = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Sync = new();
    private static readonly SemaphoreSlim Gate = new(3, 3);
    private static bool _loaded;

    private static string MapPath => Path.Combine(AppState.DataDir, "modcovers.json");

    private static readonly Regex AppIdPattern = new(@"/app/(\d+)", RegexOptions.Compiled);

    public static async Task<ImageBrush?> LoadAsync(GameModZone zone, CancellationToken token = default)
    {
        await Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var appId = await ResolveAppIdAsync(zone, token).ConfigureAwait(false);
            if (appId.Length == 0) return null;

            var local = GameCoverCache.LocalPath(appId);
            if (local == null)
            {
                var url = "https://cdn.steamstatic.com/steam/apps/" + appId + "/header.jpg";
                if (!await GameCoverCache.DownloadAsync(appId, url, token).ConfigureAwait(false)) return null;
                local = GameCoverCache.LocalPath(appId);
            }

            return local == null ? null : ModAssets.CreateBrushFromFile(local);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            Logger.Info($"补全 MOD 专区封面失败（{zone.Name}）：{ex.Message}");
            return null;
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Steam appId：先查缓存，再读专区里的 Steam 创意工坊链接，最后按游戏名搜索商店。</summary>
    private static async Task<string> ResolveAppIdAsync(GameModZone zone, CancellationToken token)
    {
        EnsureLoaded();
        lock (Sync)
        {
            if (Map.TryGetValue(zone.Id, out var cached)) return cached;
        }

        var appId = AppIdFromSites(zone);
        if (appId.Length == 0)
        {
            foreach (var term in Terms(zone))
            {
                appId = await SearchAsync(term, token).ConfigureAwait(false);
                if (appId.Length > 0) break;
            }
        }

        lock (Sync) Map[zone.Id] = appId;
        Save();
        return appId;
    }

    private static IEnumerable<string> Terms(GameModZone zone)
    {
        if (zone.CurseForgeName.Length > 0) yield return zone.CurseForgeName;
        if (zone.Name.Length > 0) yield return zone.Name;
    }

    private static string AppIdFromSites(GameModZone zone)
    {
        foreach (var site in zone.Sites)
        {
            var match = AppIdPattern.Match(site.Url);
            if (match.Success) return match.Groups[1].Value;
        }
        return "";
    }

    private static async Task<string> SearchAsync(string term, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(term)) return "";

        foreach (var country in new[] { "cn", "us" })
        {
            var url = "https://store.steampowered.com/api/storesearch/?term=" +
                      Uri.EscapeDataString(term) + "&l=schinese&cc=" + country;
            var json = await NetClient.TryGetStringAsync(url, token).ConfigureAwait(false);
            if (json == null) continue;

            try
            {
                using var document = JsonDocument.Parse(json);
                if (!document.RootElement.TryGetProperty("items", out var items) ||
                    items.ValueKind != JsonValueKind.Array || items.GetArrayLength() == 0) continue;

                var wanted = Normalize(term);
                string fallback = "";
                foreach (var item in items.EnumerateArray())
                {
                    if (!item.TryGetProperty("id", out var idValue) || idValue.ValueKind != JsonValueKind.Number)
                        continue;

                    var id = idValue.GetInt32().ToString();
                    var name = item.TryGetProperty("name", out var nameValue) ? nameValue.GetString() ?? "" : "";
                    if (fallback.Length == 0) fallback = id;

                    if (Normalize(name) == wanted) return id;
                }

                if (fallback.Length > 0) return fallback;
            }
            catch (Exception ex)
            {
                Logger.Info($"解析 Steam 搜索 {term} 失败：{ex.Message}");
            }
        }

        return "";
    }

    /// <summary>去掉空格与标点，便于比较「NieR:Automata」与「NieR:Automata™」这类名称。</summary>
    private static string Normalize(string text)
    {
        var chars = text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray();
        return new string(chars);
    }

    // ---------- 本地映射缓存 ----------

    private static void EnsureLoaded()
    {
        if (_loaded) return;
        lock (Sync)
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                if (!File.Exists(MapPath)) return;
                var data = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(MapPath));
                if (data == null) return;
                foreach (var pair in data)
                    if (!string.IsNullOrWhiteSpace(pair.Key)) Map[pair.Key] = pair.Value ?? "";
            }
            catch (Exception ex)
            {
                Logger.Info("读取 MOD 封面映射失败：" + ex.Message);
            }
        }
    }

    private static void Save()
    {
        try
        {
            Dictionary<string, string> snapshot;
            lock (Sync) snapshot = new Dictionary<string, string>(Map, StringComparer.OrdinalIgnoreCase);

            Directory.CreateDirectory(AppState.DataDir);
            File.WriteAllText(MapPath,
                JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            Logger.Info("保存 MOD 封面映射失败：" + ex.Message);
        }
    }
}
