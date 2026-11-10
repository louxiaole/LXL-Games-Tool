namespace LXLGameToolbox.Core;

/// <summary>
/// 按名称从远程站点返回的候选列表里挑出最可能是同一个模组的条目：
/// 优先完全同名，其次以目标名开头 / 包含目标名，再用下载量压过翻译版与附属模组。
/// </summary>
internal static class ModNameMatch
{
    /// <summary>候选条目的匹配分；0 表示完全不像，调用方应跳过。</summary>
    public static int Score(string candidate, string wanted, long downloads)
    {
        var name = Normalize(candidate);
        var target = Normalize(wanted);
        if (name.Length == 0 || target.Length == 0) return 0;

        int score;
        if (name == target) score = 1000;
        else if (name.StartsWith(target, StringComparison.Ordinal)) score = 620;
        else if (name.Contains(target, StringComparison.Ordinal)) score = 520;
        else score = (int)(400 * Overlap(candidate, wanted));

        if (score <= 0) return 0;

        score += downloads >= 5_000_000 ? 250
            : downloads >= 1_000_000 ? 180
            : downloads >= 100_000 ? 110
            : downloads >= 10_000 ? 60
            : 0;

        // 翻译版、汉化版一般是独立页面，除非目标名本身也带语言词
        if (IsLocalization(candidate) && !IsLocalization(wanted)) score -= 260;

        // 同名前缀的附属模组通常名字更长，略降权
        score -= Math.Min(60, Math.Max(0, name.Length - target.Length) / 6);
        return score;
    }

    /// <summary>按词计算两个名称的重合比例（0~1）。</summary>
    private static double Overlap(string candidate, string wanted)
    {
        var targetWords = Words(wanted);
        if (targetWords.Count == 0) return 0;

        var nameWords = Words(candidate);
        var hit = targetWords.Count(word => nameWords.Contains(word));
        return (double)hit / targetWords.Count;
    }

    private static List<string> Words(string text)
    {
        var words = new List<string>();
        var buffer = new System.Text.StringBuilder();
        foreach (var ch in text)
        {
            if (char.IsLetterOrDigit(ch)) buffer.Append(char.ToLowerInvariant(ch));
            else if (buffer.Length > 0)
            {
                if (buffer.Length >= 2) words.Add(buffer.ToString());
                buffer.Clear();
            }
        }
        if (buffer.Length >= 2) words.Add(buffer.ToString());
        return words;
    }

    private static readonly string[] LocalizationWords =
    {
        "translation", "traducao", "traducciones", "traduction", "traduzione", "traduccion",
        "spolszczenie", "tlumaczenie", "ubersetzung", "汉化", "汉化版", "简体", "繁体",
        "german", "french", "spanish", "italian", "polish", "russian", "turkish", "portuguese",
        "japanese", "chinese", "korean", "deutsch"
    };

    public static bool IsLocalization(string name)
    {
        var raw = name.ToLowerInvariant();
        if (LocalizationWords.Any(word => raw.Contains(word, StringComparison.Ordinal))) return true;

        var tokens = Words(name);
        return tokens.Any(token => token is "rus" or "ptbr" or "cn" or "jp" or "kr");
    }

    public static string Normalize(string text) =>
        new(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static readonly Dictionary<string, string> AliasNames = new()
    {
        ["skse"] = "Skyrim Script Extender",
        ["skse64"] = "Skyrim Script Extender",
        ["f4se"] = "Fallout 4 Script Extender",
        ["nvse"] = "New Vegas Script Extender",
        ["xnvse"] = "New Vegas Script Extender",
        ["sfse"] = "Starfield Script Extender",
        ["cbbe"] = "Caliente's Beautiful Bodies Enhancer",
        ["smapi"] = "Stardew Modding API",
        ["mcm"] = "MC Command Center",
        ["mccc"] = "MC Command Center",
        ["mo2"] = "Mod Organizer 2"
    };

    /// <summary>常见的缩写名对应的完整模组名；没有收录时返回空串。</summary>
    public static string Alias(string name)
    {
        var key = Normalize(name);
        return AliasNames.TryGetValue(key, out var alias) ? alias : "";
    }

    /// <summary>
    /// 生成远程搜索用的候选词：原名、别名、前两个词、去复数形式。
    /// 站点的名称搜索对短名（SkyUI、LooksMenu）常常漏掉本体，换几种写法能显著提高命中率。
    /// </summary>
    public static IReadOnlyList<string> SearchTerms(string name)
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string? term)
        {
            var text = (term ?? "").Trim();
            if (text.Length == 0 || !seen.Add(text)) return;
            list.Add(text);
        }

        // 缩写名（SKSE64 / CBBE）先换成完整名，避免搜到同名的附属小模组
        Add(Alias(name));
        Add(name);

        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 2) Add(string.Join(" ", words.Take(2)));

        // 「Sim Settlements」在站点上的本体叫「Sim Settlements 2」，用单数写法才能搜到
        foreach (var term in list.ToArray())
        {
            var parts = term.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
            if (parts.Count == 0) continue;

            var last = parts[^1];
            if (last.Length > 3 && last.EndsWith('s') && !last.EndsWith("ss", StringComparison.Ordinal))
            {
                parts[^1] = last[..^1];
                Add(string.Join(" ", parts));
            }
        }

        return list;
    }
}
