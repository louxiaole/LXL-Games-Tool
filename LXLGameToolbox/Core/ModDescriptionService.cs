using System.Net;
using System.Text.RegularExpressions;

namespace LXLGameToolbox.Core;

/// <summary>
/// MOD 的完整介绍：按来源站读取详细说明并整理成纯文本（原文），
/// 再配合 ModTranslator.TranslateDocumentAsync 生成中文版，供界面在「原文 / 中文」之间切换。
/// </summary>
public static class ModDescriptionService
{
    /// <summary>介绍最多保留这么多字符，超长说明只截取前一段。</summary>
    public const int MaxLength = 2400;

    private static readonly Dictionary<string, string> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Sync = new();

    /// <summary>读取来源站（CurseForge / Nexus / Factorio）的完整介绍；没有接口的来源返回空串。</summary>
    public static async Task<string> GetFullTextAsync(CatalogMod mod, CancellationToken token = default)
    {
        var key = "catalog|" + mod.Source + "|" +
                  (mod.CurseForgeModId > 0 ? mod.CurseForgeModId.ToString()
                      : mod.NexusModId > 0 ? mod.NexusModId.ToString()
                      : mod.EnglishName.Length > 0 ? mod.EnglishName : mod.Name);
        var cached = Cached(key);
        if (cached.Length > 0) return cached;

        var raw = "";
        try
        {
            switch (mod.Source)
            {
                case "CurseForge":
                    raw = await CurseForgeClient.GetDescriptionAsync(mod.CurseForgeModId, token);
                    break;
                case "Nexus Mods":
                    raw = await NexusClient.GetDescriptionAsync(mod.NexusDomain, mod.NexusModId,
                        mod.EnglishName.Length > 0 ? mod.EnglishName : mod.Name, token);
                    break;
                case "Factorio Mod Portal":
                    raw = await FactorioClient.GetDescriptionAsync(
                        mod.EnglishName.Length > 0 ? mod.EnglishName : mod.Name, token);
                    break;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info($"读取 MOD 完整介绍失败（{mod.Source}）：{ex.Message}");
        }

        var text = PlainText(raw);
        if (text.Length > 0) Store(key, text);
        return text;
    }

    /// <summary>读取 Modrinth 项目的完整介绍（Markdown 正文）。</summary>
    public static async Task<string> GetFullTextAsync(ModHit hit, CancellationToken token = default)
    {
        var key = "modrinth|" + hit.Id;
        var cached = Cached(key);
        if (cached.Length > 0) return cached;

        var raw = "";
        try
        {
            raw = await ModrinthClient.GetBodyAsync(hit.Id, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info($"读取 Modrinth 介绍失败（{hit.Slug}）：{ex.Message}");
        }

        var text = PlainText(raw);
        if (text.Length > 0) Store(key, text);
        return text;
    }

    /// <summary>读取 Factorio 官方门户的完整介绍。</summary>
    public static async Task<string> GetFullTextAsync(FactorioModInfo mod, CancellationToken token = default)
    {
        var key = "factorio|" + mod.Name;
        var cached = Cached(key);
        if (cached.Length > 0) return cached;

        if (mod.Description.Length > 0)
        {
            var plain = PlainText(mod.Description);
            if (plain.Length > 0) Store(key, plain);
            return plain;
        }

        var raw = "";
        try
        {
            raw = await FactorioClient.GetDescriptionAsync(mod.Name, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info($"读取 Factorio 介绍失败（{mod.Name}）：{ex.Message}");
        }

        var text = PlainText(raw);
        if (text.Length > 0) Store(key, text);
        return text;
    }

    /// <summary>把 HTML / BBCode / Markdown 说明整理成适合界面的纯文本，并限制长度。</summary>
    public static string PlainText(string? raw)
    {
        var text = (raw ?? "").Trim();
        if (text.Length == 0) return "";

        text = WebUtility.HtmlDecode(text);

        // HTML：换行标签转换行，图片与其余标签去掉
        text = Regex.Replace(text, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"</(p|div|li|ul|ol|h[1-6]|tr|table|blockquote)>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<img[^>]*>", "", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<[^>]+>", "");

        // Markdown 图片与链接、BBCode 图片（连同里面的地址一起去掉）
        text = Regex.Replace(text, @"!\[[^\]]*\]\([^)]*\)", "");
        text = Regex.Replace(text, @"\[([^\]]+)\]\([^)]*\)", "$1");
        text = Regex.Replace(text, @"\[img[^\]]*\]\s*[^\[\n]*\s*\[/img\]", "", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"\[/?[a-z][a-z0-9]*[^\]]*\]", "", RegexOptions.IgnoreCase);

        // Markdown 标题、分隔线与加粗标记
        text = Regex.Replace(text, @"^#{1,6}\s*", "", RegexOptions.Multiline);
        text = Regex.Replace(text, @"^\s*[-*_]{3,}\s*$", "", RegexOptions.Multiline);
        text = text.Replace("**", "").Replace("__", "").Replace("`", "");

        // 逐行整理：去掉多余空格，丢掉只剩图片地址的行，压掉连续空行
        var lines = new List<string>();
        foreach (var line in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var clean = Regex.Replace(line, @"[ \t]+", " ").Trim();
            if (clean.Length == 0)
            {
                if (lines.Count > 0 && lines[^1].Length == 0) continue;
                lines.Add("");
                continue;
            }

            if (Regex.IsMatch(clean, @"^https?://\S+\.(png|jpg|jpeg|gif|webp|svg)(\?\S*)?$",
                    RegexOptions.IgnoreCase)) continue;

            lines.Add(clean);
        }

        var result = string.Join("\n", lines).Trim();
        if (result.Length > MaxLength)
            result = result[..MaxLength].TrimEnd() + "…";

        return result;
    }

    private static string Cached(string key)
    {
        lock (Sync) return Cache.TryGetValue(key, out var value) ? value : "";
    }

    private static void Store(string key, string value)
    {
        lock (Sync) Cache[key] = value;
    }
}
