using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LXLGameToolbox.Core;

/// <summary>
/// MOD / 框架名称的中文显示：先查内置词典，再查本地缓存（Data\translations.json），
/// 最后调用免费在线翻译。任何一步失败都保留英文原名，不影响列表显示。
/// </summary>
public static class ModTranslator
{
    private static readonly Dictionary<string, string> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Sync = new();
    private static readonly SemaphoreSlim Gate = new(4);
    private static bool _loaded;

    // Google 在某些网络不可达：只让一个请求去试探，失败后 10 分钟内直接走备用翻译
    private static int _googleProbing;
    private static DateTime _googleBlockedUntil;

    // 有道免费翻译接口不可用时的熔断时间
    private static DateTime _youdaoBlockedUntil;

    private static string CachePath => Path.Combine(AppState.DataDir, "translations.json");

    /// <summary>常见框架与热门 MOD 的内置中文名，命中时不用联网。</summary>
    private static readonly Dictionary<string, string> Builtin = new(StringComparer.OrdinalIgnoreCase)
    {
        // 前置框架 / 工具
        ["SKSE"] = "天际脚本扩展 SKSE",
        ["SkyUI"] = "天际界面 SkyUI",
        ["Address Library for SKSE Plugins"] = "SKSE 插件地址库",
        ["Mod Organizer 2"] = "模组管理器 MO2",
        ["SMAPI"] = "星露谷模组 API SMAPI",
        ["Content Patcher"] = "内容补丁 Content Patcher",
        ["F4SE"] = "辐射 4 脚本扩展 F4SE",
        ["NVSE"] = "新维加斯脚本扩展 NVSE",
        ["JIP LN NVSE Plugin"] = "JIP LN NVSE 插件",
        ["SFSE"] = "星空脚本扩展 SFSE",
        ["tModLoader"] = "泰拉瑞亚模组加载器 tModLoader",
        ["ScriptHookV"] = "GTA5 脚本钩子 ScriptHookV",
        ["OpenIV"] = "GTA5 文件工具 OpenIV",
        ["Cyber Engine Tweaks"] = "赛博朋克控制台 CET",
        ["RED4ext"] = "RED4 脚本扩展",
        ["ArchiveXL"] = "归档扩展 ArchiveXL",
        ["Mod Engine 2"] = "模组引擎 Mod Engine 2",
        ["UE4SS"] = "虚幻脚本系统 UE4SS",
        ["BepInEx"] = "插件加载框架 BepInEx",
        ["BepInExPack"] = "BepInEx 整合包",
        ["Harmony"] = "Harmony 补丁库",
        ["ButterLib"] = "ButterLib 前置库",
        ["UIExtenderEx"] = "界面扩展 UIExtenderEx",
        ["Stracker's Loader"] = "怪物猎人插件加载器",
        ["REFramework"] = "RE 引擎框架 REFramework",
        ["ModTek"] = "战斗科技模组框架 ModTek",
        ["Satisfactory Mod Loader"] = "幸福工厂模组加载器 SML",
        ["Everest"] = "蔚蓝模组框架 Everest",
        ["Lumafly"] = "空洞骑士模组管理器 Lumafly",
        ["SuperBLT"] = "收获日 2 模组框架 SuperBLT",
        ["Content Manager"] = "神力科莎内容管理器",
        ["BG3 Mod Manager"] = "博德之门 3 模组管理器",
        ["7D2D Mod Launcher"] = "七日杀模组启动器",

        // 常见热门 MOD
        ["Sodium"] = "钠 · 渲染优化",
        ["Iris Shaders"] = "虹膜光影",
        ["Lithium"] = "锂 · 性能优化",
        ["Fabric API"] = "Fabric API",
        ["JEI"] = "物品管理器 JEI",
        ["Create"] = "机械动力",
        ["JourneyMap"] = "旅行地图",
        ["Just Enough Items"] = "物品管理器 JEI",
        ["Terralith"] = "大陆地形 Terralith",
        ["Skyrim 202X"] = "天际 202X 材质",
        ["True Storms"] = "真实暴风雨",
        ["Immersive Armors"] = "沉浸式护甲",
        ["Ordinator"] = "技能大修 Ordinator",
        ["Apocalypse"] = "启示录魔法",
        ["Community Center Bundles"] = "社区中心收集包",
        ["Stardew Valley Expanded"] = "星露谷扩展 SVE",
        ["Ridgeside Village"] = "山脊村",
        ["Simple Veins"] = "简易矿脉",
        ["Twilight Forest"] = "暮色森林",
        ["Calamity Mod"] = "灾厄模组",
        ["Thorium Mod"] = "钍模组",
        ["Shadows of Abaddon"] = "阿巴顿之影",
        ["Bullet Time"] = "子弹时间",
        ["RimHUD"] = "边缘世界 HUD",
        ["Vanilla Expanded Framework"] = "原版扩展框架",
        ["Realistic Room Rental"] = "真实房间出租",
        ["The Dance of the Fireflies"] = "萤火之舞",
        ["Nier Automata Fix"] = "尼尔自动人形修复补丁",
        ["Special K"] = "Special K 画质补丁",
        ["FAR"] = "FAR 远景优化",
        ["Sekiro FPS Unlock"] = "只狼帧数解锁",
        ["ModEngine2"] = "模组引擎 Mod Engine 2",
        ["BetterInventory"] = "更好的背包",
        ["Seamless Co-op"] = "无缝合作模式",
        ["Elden Ring Reforged"] = "艾尔登法环 Reforged",
        ["Unlock The Framerate"] = "解锁帧率上限",
        ["Photo Mode"] = "拍照模式",
        ["W3EE"] = "巫师 3 增强版 W3EE",
        ["Friendly HUD"] = "友好界面 HUD",
        ["Absolute Camera"] = "自由视角",
        ["Enhanced Native Trainer"] = "增强原版修改器",
        ["GTAV LSPDFR"] = "洛圣都警察模组 LSPDFR",
        ["FiveM"] = "FiveM 联机框架",
        ["NaturalVision Evolved"] = "自然视觉 Evolved 画质",
        ["Better Call Saul"] = "风骚律师剧情模组",

        // 模拟人生 4
        ["WickedWhims"] = "邪恶包 WickedWhims",
        ["Wicked Whims"] = "邪恶包 WickedWhims",
        ["WickedWhimsMod"] = "邪恶包 WickedWhims",
        ["WickedWhims Animations"] = "邪恶包动画合集",
        ["WickedWhims CHS Translation"] = "邪恶包简体汉化",
        ["WickedCC"] = "WickedCC 官方镜像站",
        ["LoversLab"] = "LoversLab 成人社区",
        ["FlirtyFetishes"] = "FlirtyFetishes BDSM 模组",
        ["FlirtyFetishes BDSM"] = "FlirtyFetishes BDSM 模组",
        ["CinErotique TV"] = "CinErotique 成人电视",
        ["Cumshine"] = "Cumshine 特效增强",
        ["WickedWhims Extra Skin Tones"] = "邪恶包额外肤色",
        ["CAS Default Underwear"] = "CAS 默认内衣",
        ["WonderfulWhims"] = "美好愿望 WonderfulWhims",
        ["Wonderful Whims"] = "美好愿望 WonderfulWhims",
        ["MC Command Center"] = "MC 主控中心 MCCC",
        ["MCCC"] = "MC 主控中心 MCCC",
        ["UI Cheats Extension"] = "界面作弊扩展",
        ["Better BuildBuy"] = "更好的建造购买",
        ["T.O.O.L Mod"] = "物品自由摆放 T.O.O.L",
        ["T.O.O.L"] = "物品自由摆放 T.O.O.L",
        ["Slice of Life"] = "生活切片",
        ["Basemental Drugs"] = "地下室违禁品模组",
        ["Nisa's Wicked Perversions"] = "妮莎的邪恶玩法",
        ["LittleMsSam"] = "小功能合集",
        ["Ravasheen"] = "家具与建造精选",

        // 上古卷轴 5
        ["Unofficial Skyrim Special Edition Patch"] = "非官方天际补丁 USSEP",
        ["USSEP"] = "非官方天际补丁 USSEP",
        ["Immersive Weapons"] = "沉浸式武器",
        ["Frostfall"] = "寒霜之秋",
        ["Skyrim Flora Overhaul"] = "天际植被大修",
        ["Static Mesh Improvement Mod"] = "静态模型优化 SMIM",
        ["SMIM"] = "静态模型优化 SMIM",
        ["Quality World Map"] = "高质量世界地图",
        ["Alternate Start"] = "不一样的人生",
        ["SkyHUD"] = "天际界面 SkyHUD",

        // 博德之门 3
        ["ImprovedUI"] = "改进界面 ImprovedUI",
        ["5e Spells"] = "5e 法术扩展",
        ["Fantastical Multiverse"] = "奇幻多元宇宙",
        ["Party Limit Begone"] = "队伍人数上限解除",
        ["Baldur's Gate 3 Mod Fixer"] = "博德之门 3 模组修复器",
        ["Native Mod Loader"] = "原生模组加载器",
        ["Basket Full of Equipment"] = "装备合集",
        ["Kay's Hair Mod"] = "凯的发型模组",

        // 星露谷物语
        ["Automate"] = "自动化",
        ["Lookup Anything"] = "查询任何物品",
        ["UI Info Suite"] = "界面信息套件",
        ["Tractor Mod"] = "拖拉机模组",
        ["CJB Item Spawner"] = "CJB 物品生成器",
        ["CJB Cheats Menu"] = "CJB 作弊菜单",
        ["Seasonal Outfits"] = "季节性服装",

        // 英灵神殿
        ["Valheim Plus"] = "英灵神殿增强",
        ["Jotunn"] = "约顿前置库 Jotunn",
        ["Better Stacks"] = "更好的堆叠",
        ["Farmable Everything"] = "万物可种植",

        // 帕鲁 / 木筏 / 其他生存
        ["Palworld Modding Kit"] = "幻兽帕鲁模组工具包",
        ["Pal Analyzer"] = "帕鲁分析器",
        ["Better Palworld"] = "更好的幻兽帕鲁",
        ["RaftModLoader"] = "木筏求生模组加载器",
        ["Raft Modding"] = "木筏模组社区 RaftModding",
        ["BepInExPack Valheim"] = "英灵神殿 BepInEx 框架",

        // 赛博朋克 2077
        ["TweakXL"] = "数值调整 TweakXL",
        ["Codeware"] = "代码库 Codeware",
        ["Redscript"] = "红脚本 Redscript",
        ["Native Settings UI"] = "原生设置界面",
        ["Better Vehicle Handling"] = "更好的车辆操控",
        ["Immersive First Person"] = "沉浸式第一人称",

        // 艾尔登法环
        ["Map for All Sites of Grace"] = "全赐福点地图",
        ["Regulation Bin Patcher"] = "规则文件补丁工具",

        // 通用画质与性能
        ["DLSS Upscaler"] = "DLSS 超分辨率",
        ["FSR Upscaler"] = "FSR 超分辨率",
        ["FPS Unlocker"] = "帧率解锁器",
        ["Ultrawide Fix"] = "超宽屏修复",
        ["Skip Intro"] = "跳过开场动画",
        ["No Intro Videos"] = "关闭开场动画",
        ["Fast Travel"] = "快速旅行",
        ["Better Camera"] = "更好的镜头",
        ["Darker Nights"] = "更真实的夜晚",
        ["Richer Textures"] = "高清材质增强"
    };

    /// <summary>
    /// 文本是否需要翻译：只要外文明显多于中文就翻（含中英混排的说明），
    /// 纯中文、纯数字符号、空文本都不翻。
    /// </summary>
    public static bool NeedsTranslation(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;

        var (chinese, other) = CountScripts(text);
        if (other == 0) return false;
        // 中文占比超过五分之一时认为本身就是中文说明，避免把中文标题再翻一遍
        return chinese * 5 < other;
    }

    /// <summary>
    /// 粗判源语言：返回引擎通用的语言代码（en/ja/ko/ru/el），空串表示无需翻译（中文为主或没有文字）。
    /// 中英混排时按外文部分判断，不再因为出现一个汉字就整段跳过。
    /// </summary>
    public static string DetectSourceLanguage(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";

        var (chinese, latin, cyrillic, kana, hangul, greek) = CountScriptDetail(text);
        var other = latin + cyrillic + kana + hangul + greek;
        if (other == 0) return "";
        if (chinese >= other) return "";

        var rest = Math.Max(latin, Math.Max(cyrillic, greek));
        if (kana >= rest) return "ja";
        if (hangul >= Math.Max(latin, Math.Max(cyrillic, greek))) return "ko";
        if (cyrillic >= Math.Max(latin, greek)) return "ru";
        if (greek >= latin) return "el";
        return "en";
    }

    /// <summary>统计中文与外文字符数（只算文字，标点数字不计）。</summary>
    private static (int Chinese, int Other) CountScripts(string text)
    {
        var (chinese, latin, cyrillic, kana, hangul, greek) = CountScriptDetail(text);
        return (chinese, latin + cyrillic + kana + hangul + greek);
    }

    private static (int Chinese, int Latin, int Cyrillic, int Kana, int Hangul, int Greek)
        CountScriptDetail(string text)
    {
        int chinese = 0, latin = 0, cyrillic = 0, kana = 0, hangul = 0, greek = 0;
        foreach (var ch in text)
        {
            if (IsChinese(ch)) chinese++;
            else if (ch < 0x80) { if (char.IsLetter(ch)) latin++; }
            else if (ch >= 0x00C0 && ch <= 0x024F) latin++;      // 带音标的拉丁字母
            else if (ch >= 0x0400 && ch <= 0x04FF) cyrillic++;
            else if (ch >= 0x3040 && ch <= 0x30FF) kana++;
            else if (ch >= 0xAC00 && ch <= 0xD7AF) hangul++;
            else if (ch >= 0x0370 && ch <= 0x03FF) greek++;
        }

        return (chinese, latin, cyrillic, kana, hangul, greek);
    }

    /// <summary>只查内置词典与本地缓存（同步），没有结果返回空串。</summary>
    public static string Cached(string? english)
    {
        var key = (english ?? "").Trim();
        if (key.Length == 0) return "";
        if (Builtin.TryGetValue(key, out var builtin)) return builtin;

        EnsureLoaded();
        lock (Sync) return Cache.TryGetValue(key, out var cached) ? cached : "";
    }

    /// <summary>翻译成中文：本来就是中文时原样返回；翻译失败返回空串，由调用方保留英文。</summary>
    public static async Task<string> TranslateAsync(string? english, CancellationToken token = default)
    {
        var key = (english ?? "").Trim();
        if (key.Length == 0) return "";

        var cached = Cached(key);
        if (cached.Length > 0) return cached;
        if (!NeedsTranslation(key)) return key;
        if (key.Length > 80) return "";

        await Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            EnsureLoaded();
            lock (Sync)
            {
                if (Cache.TryGetValue(key, out var again)) return again;
            }

            // 专名先占位再翻译，译后还原，避免模组名被音译
            var slots = new List<(string Slot, string Name)>();
            var masked = MaskProperNouns(key, slots);

            var result = await TranslateWithEnginesAsync(masked, token).ConfigureAwait(false);
            if (result.Length > 0) result = PostFix(UnmaskProperNouns(result, slots));
            if (result.Length == 0 || !ContainsChinese(result)) return "";

            lock (Sync) Cache[key] = result;
            SaveCache();
            return result;
        }
        catch (OperationCanceledException)
        {
            return "";
        }
        catch (Exception ex)
        {
            Logger.Info("MOD 名称翻译失败：" + ex.Message);
            return "";
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>
    /// 批量翻译一组短文本（MOD 名称列表）：未命中缓存的项合并成一次请求翻译，
    /// 行数对不上时回退逐条翻译；返回与输入等长的数组，失败项为空串。
    /// </summary>
    public static async Task<string[]> TranslateManyAsync(IReadOnlyList<string> texts, CancellationToken token = default)
    {
        var results = new string[texts.Count];
        var pending = new List<int>();
        for (var i = 0; i < texts.Count; i++)
        {
            var key = (texts[i] ?? "").Trim();
            if (key.Length == 0) continue;
            var cached = Cached(key);
            if (cached.Length > 0) { results[i] = cached; continue; }
            if (!NeedsTranslation(key) || key.Length > 80) { results[i] = key; continue; }
            pending.Add(i);
        }
        if (pending.Count == 0) return results;

        // 合并成一段多行文本一次翻译，减少请求数；每行先屏蔽专有名词，避免名字被音译
        var maskedLines = new List<string>(pending.Count);
        var slotsList = new List<List<(string Slot, string Name)>>(pending.Count);
        foreach (var i in pending)
        {
            var slots = new List<(string Slot, string Name)>();
            maskedLines.Add(MaskProperNouns(texts[i].Trim(), slots));
            slotsList.Add(slots);
        }

        var joined = string.Join("\n", maskedLines);
        await Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var translated = await TranslateWithEnginesAsync(joined, token).ConfigureAwait(false);
            var lines = translated.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == pending.Count)
            {
                for (var n = 0; n < pending.Count; n++)
                {
                    var value = PostFix(UnmaskProperNouns(lines[n], slotsList[n]));
                    if (value.Length == 0 || !ContainsChinese(value)) continue;
                    results[pending[n]] = value;
                    lock (Sync) Cache[texts[pending[n]].Trim()] = value;
                }
                SaveCache();
                return results;
            }
        }
        catch (OperationCanceledException)
        {
            return results;
        }
        catch (Exception ex)
        {
            Logger.Info("批量翻译失败，回退逐条：" + ex.Message);
        }
        finally
        {
            Gate.Release();
        }

        // 合并结果行数不匹配（引擎吞了换行）时逐条翻译
        foreach (var i in pending)
            results[i] = await TranslateAsync(texts[i], token).ConfigureAwait(false);
        return results;
    }

    // ---------- 在线翻译 ----------

    /// <summary>
    /// 翻译列表里的一句话简介：过长时截到最后一个句号或空格，避免为一张卡片请求整篇介绍。
    /// 结果沿用长文本缓存，再次刷新列表时不用重新联网。
    /// </summary>
    public static async Task<string> TranslateSummaryAsync(string? text, int maxLength = 320,
        CancellationToken token = default)
    {
        var source = (text ?? "").Trim();
        if (source.Length == 0) return "";
        if (!NeedsTranslation(source)) return source;
        if (source.Length <= 80) return await TranslateAsync(source, token).ConfigureAwait(false);

        if (source.Length > maxLength)
        {
            var cut = source[..maxLength];
            var end = cut.LastIndexOfAny(new[] { '.', '!', '?', '。', '！', '？', '\n' });
            if (end <= maxLength / 2) end = cut.LastIndexOf(' ');
            if (end > maxLength / 2) cut = cut[..end];
            source = cut.TrimEnd() + "…";
        }

        return await TranslateDocumentAsync(source, token).ConfigureAwait(false);
    }

    /// <summary>
    /// 长文本翻译（MOD 完整介绍）：按段落切块后逐块调用在线翻译，
    /// 结果是整段缓存到 Data\translations.json，再次展开同一个 MOD 时不用重新联网。
    /// 任一块翻译失败就返回空串，由界面退回显示原文。
    /// </summary>
    public static async Task<string> TranslateDocumentAsync(string? text, CancellationToken token = default)
    {
        var source = (text ?? "").Trim();
        if (source.Length == 0) return "";
        if (!NeedsTranslation(source)) return source;
        if (source.Length <= 80) return await TranslateAsync(source, token).ConfigureAwait(false);

        var key = "doc:" + Hash(source);
        var cached = Cached(key);
        if (cached.Length > 0) return cached;

        await Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            EnsureLoaded();
            lock (Sync)
            {
                if (Cache.TryGetValue(key, out var again)) return again;
            }

            var builder = new StringBuilder();
            foreach (var chunk in Chunks(source, 450))
            {
                var chunkText = await TranslateChunkAsync(chunk, token).ConfigureAwait(false);

                if (chunkText.Length == 0)
                {
                    // 长块常被免费接口限流：拆成小段再试一次，尽量避免中文介绍里夹着英文原文
                    var parts = new List<string>();
                    foreach (var small in Chunks(chunk, 140))
                    {
                        var part = await TranslateChunkAsync(small, token).ConfigureAwait(false);
                        parts.Add(part.Length > 0 ? part : small);
                    }
                    chunkText = string.Join("\n", parts);
                }

                builder.AppendLine(chunkText);
            }

            var translated = builder.ToString().Trim();
            // 中文占比过低说明大部分块都没翻出来，整篇回退原文
            if (translated.Length == 0 || ChineseRatio(translated) < 0.15) return "";

            lock (Sync) Cache[key] = translated;
            SaveCache();
            return translated;
        }
        catch (OperationCanceledException)
        {
            return "";
        }
        catch (Exception ex)
        {
            Logger.Info("MOD 介绍翻译失败：" + ex.Message);
            return "";
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>把长文本按换行与句末标点切成不超过 limit 个字符的块。</summary>
    private static IEnumerable<string> Chunks(string text, int limit)
    {
        var piece = new StringBuilder();
        foreach (var line in text.Split('\n'))
        {
            var sentence = line.Trim();
            if (sentence.Length == 0) continue;

            if (piece.Length + sentence.Length + 1 > limit && piece.Length > 0)
            {
                yield return piece.ToString().Trim();
                piece.Clear();
            }

            // 单行本身就超过上限时，再按英文句号切开
            if (sentence.Length > limit)
            {
                var buffer = new StringBuilder();
                foreach (var part in System.Text.RegularExpressions.Regex.Split(sentence, @"(?<=[.!?。！？])\s+"))
                {
                    if (part.Length == 0) continue;
                    if (buffer.Length + part.Length > limit && buffer.Length > 0)
                    {
                        yield return buffer.ToString().Trim();
                        buffer.Clear();
                    }
                    var rest = part;
                    while (rest.Length > limit)
                    {
                        yield return rest[..limit];
                        rest = rest[limit..];
                    }
                    buffer.Append(rest).Append(' ');
                }
                if (buffer.Length > 0)
                {
                    piece.Append(buffer.ToString().Trim()).Append('\n');
                    if (piece.Length >= limit)
                    {
                        yield return piece.ToString().Trim();
                        piece.Clear();
                    }
                }
                continue;
            }

            piece.Append(sentence).Append('\n');
        }

        if (piece.Length > 0) yield return piece.ToString().Trim();
    }

    /// <summary>翻译一个文本块：先屏蔽专有名词，翻完还原并修正常见误译；失败返回空串。</summary>
    private static async Task<string> TranslateChunkAsync(string text, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";

        var slots = new List<(string Slot, string Name)>();
        var masked = MaskProperNouns(text, slots);
        var result = await TranslateWithEnginesAsync(masked, token).ConfigureAwait(false);
        return result.Length == 0 ? "" : PostFix(UnmaskProperNouns(result, slots));
    }

    private static string Hash(string text)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes)[..16];
    }

    // ---------- 专有名词保护 ----------

    /// <summary>
    /// 模组名 / 品牌词不该被机翻音译（例如 FlirtyFetishes → “弗拉蒂费蒂希斯”）。
    /// 翻译前替换为 ⟦n⟧ 占位符，译后还原；名单自动取内置词典里较长的键。
    /// </summary>
    private static readonly string[] ProperNouns = BuildProperNouns();

    private static string[] BuildProperNouns()
    {
        var extra = new[]
        {
            "The Sims 4", "The Sims 3", "The Sims", "Sims 4", "SimCity",
            "WickedWhims", "WickedCC", "LoversLab", "Basemental", "FlirtyFetishes",
            "CinErotique", "Cumshine", "azmodan22", "ooOLalaWorld", "BDSM", "NSFW",
            "BepInEx", "SMAPI", "SKSE", "Nexus Mods", "CurseForge", "Thunderstore",
            "Steam", "GitHub", "Patreon", "itch.io", "Tumblr", "Dropbox", "CAS"
        };

        return Builtin.Keys.Where(k => k.Length >= 4)
            .Concat(extra)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(k => k.Length)
            .ToArray();
    }

    private static string MaskProperNouns(string text, List<(string Slot, string Name)> slots)
    {
        foreach (var name in ProperNouns)
        {
            var index = text.IndexOf(name, StringComparison.OrdinalIgnoreCase);
            while (index >= 0)
            {
                var slot = "⟦" + slots.Count + "⟧";
                var actual = text.Substring(index, name.Length);
                text = text.Remove(index, name.Length).Insert(index, slot);
                slots.Add((slot, actual));
                index = text.IndexOf(name, StringComparison.OrdinalIgnoreCase);
            }
        }

        return text;
    }

    private static string UnmaskProperNouns(string text, List<(string Slot, string Name)> slots)
    {
        foreach (var (slot, name) in slots)
        {
            // 机翻有时会在占位符数字两侧加空格，宽松还原
            var number = slot.Trim('⟦', '⟧');
            text = System.Text.RegularExpressions.Regex.Replace(
                text, @"⟦\s*" + number + @"\s*⟧", name);
        }

        return text;
    }

    /// <summary>
    /// 引擎链：用户配置了官方 API Key 时优先走官方接口（百度 / DeepL / 有道智云），
    /// 其后依次是 有道免费接口 → Bing → MyMemory → Google；某引擎返回纯原文（等于没翻）时自动落到下一引擎。
    /// </summary>
    private static async Task<string> TranslateWithEnginesAsync(string text, CancellationToken token)
    {
        var source = DetectSourceLanguage(text);
        if (source.Length == 0) return "";

        // 用户自选的官方引擎（需 Key），失败仍回落到免费链
        var official = await TryOfficialEngineAsync(text, source, token).ConfigureAwait(false);
        if (official.Length > 0) return official;

        string result;
        try
        {
            result = await YoudaoAsync(text, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info("有道翻译失败：" + ex.Message);
            result = "";
        }

        if (result.Length > 0) return result;

        try
        {
            result = await BingAsync(text, source, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info("Bing 翻译失败：" + ex.Message);
            result = "";
        }

        if (result.Length > 0) return result;

        try
        {
            result = await MyMemoryAsync(text, source, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info("MyMemory 翻译失败：" + ex.Message);
            result = "";
        }

        // MyMemory 偶尔整句原样返回原文：视为失败
        if (result.Length > 0 && NeedsTranslation(result)) result = "";
        if (result.Length > 0) return result;

        try
        {
            return await GoogleAsync(text, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info("Google 翻译失败：" + ex.Message);
            return "";
        }
    }

    /// <summary>用户在设置里配置了官方翻译 Key 时优先使用；返回空串表示未配置或翻译失败。</summary>
    private static async Task<string> TryOfficialEngineAsync(string text, string source, CancellationToken token)
    {
        var config = ConfigStore.Current;
        try
        {
            switch ((config.TranslateEngine ?? "auto").ToLowerInvariant())
            {
                case "baidu" when config.BaiduTranslateAppId.Length > 0 && config.BaiduTranslateKey.Length > 0:
                    return await BaiduAsync(text, source, token).ConfigureAwait(false);
                case "deepl" when config.DeepLKey.Length > 0:
                    return await DeepLAsync(text, token).ConfigureAwait(false);
                case "youdao" when config.YoudaoTranslateAppId.Length > 0 && config.YoudaoTranslateKey.Length > 0:
                    return await YoudaoZhiyunAsync(text, source, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info("官方翻译接口失败：" + ex.Message);
        }
        return "";
    }

    /// <summary>百度翻译开放平台（需 APP ID + 密钥）：按量计费，质量稳定。</summary>
    private static async Task<string> BaiduAsync(string text, string source, CancellationToken token)
    {
        var config = ConfigStore.Current;
        var salt = Random.Shared.Next(10000, 99999).ToString();
        var sign = Md5Hex(config.BaiduTranslateAppId + text + salt + config.BaiduTranslateKey);
        var form = "q=" + Uri.EscapeDataString(text) +
                   "&from=" + (source == "en" ? "en" : source) +
                   "&to=zh&appid=" + Uri.EscapeDataString(config.BaiduTranslateAppId) +
                   "&salt=" + salt + "&sign=" + sign;

        using var content = new StringContent(form, Encoding.UTF8, "application/x-www-form-urlencoded");
        using var response = await NetClient.FastProxied.PostAsync(
            "https://fanyi-api.baidu.com/api/trans/vip/translate", content, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return "";

        var json = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("trans_result", out var list)) return "";

        var builder = new StringBuilder();
        foreach (var item in list.EnumerateArray())
        {
            if (item.TryGetProperty("dst", out var dst)) builder.AppendLine(dst.GetString());
        }
        return Clean(builder.ToString().Trim(), text);
    }

    /// <summary>DeepL API Free（需 auth_key）：长文本质量最好。</summary>
    private static async Task<string> DeepLAsync(string text, CancellationToken token)
    {
        var form = "text=" + Uri.EscapeDataString(text) + "&target_lang=ZH";
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api-free.deepl.com/v2/translate")
        {
            Content = new StringContent(form, Encoding.UTF8, "application/x-www-form-urlencoded")
        };
        request.Headers.TryAddWithoutValidation("Authorization", "DeepL-Auth-Key " + ConfigStore.Current.DeepLKey);

        using var response = await NetClient.FastProxied.SendAsync(request, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return "";

        var json = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("translations", out var list)) return "";

        var builder = new StringBuilder();
        foreach (var item in list.EnumerateArray())
        {
            if (item.TryGetProperty("text", out var value)) builder.AppendLine(value.GetString());
        }
        return Clean(builder.ToString().Trim(), text);
    }

    /// <summary>有道智云正式接口（需应用 ID + 密钥），与免费接口同系但稳定不限流。</summary>
    private static async Task<string> YoudaoZhiyunAsync(string text, string source, CancellationToken token)
    {
        var config = ConfigStore.Current;
        var salt = Guid.NewGuid().ToString("N");
        var curtime = ((long)(DateTime.UtcNow - DateTime.UnixEpoch).TotalSeconds).ToString();
        var input = text.Length <= 20 ? text : text[..10] + text.Length + text[^10..];
        var sign = Sha256Hex(config.YoudaoTranslateAppId + input + salt + curtime + config.YoudaoTranslateKey);

        var form = "q=" + Uri.EscapeDataString(text) +
                   "&from=" + source + "&to=zh-CHS" +
                   "&appKey=" + Uri.EscapeDataString(config.YoudaoTranslateAppId) +
                   "&salt=" + salt + "&sign=" + sign + "&signType=v3&curtime=" + curtime;

        using var content = new StringContent(form, Encoding.UTF8, "application/x-www-form-urlencoded");
        using var response = await NetClient.FastProxied.PostAsync(
            "https://openapi.youdao.com/api", content, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return "";

        var json = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.TryGetProperty("errorCode", out var code) &&
            code.GetString() is { } error && error != "0") return "";
        if (!document.RootElement.TryGetProperty("translation", out var translation)) return "";

        var builder = new StringBuilder();
        foreach (var segment in translation.EnumerateArray())
            builder.AppendLine(segment.GetString());
        return Clean(builder.ToString().Trim(), text);
    }

    /// <summary>
    /// Bing 翻译（Edge 内置免费端点，无需 Key）：质量接近官方，国内可直连。
    /// 失败时熔断 10 分钟。
    /// </summary>
    private static DateTime _bingBlockedUntil;

    private static async Task<string> BingAsync(string text, string source, CancellationToken token)
    {
        if (DateTime.UtcNow < _bingBlockedUntil) return "";

        var url = "https://api-edge.cognitive.microsofttranslator.com/translate?api-version=3.0&to=zh-Hans" +
                  (source == "en" ? "" : "&from=" + source);
        var body = JsonSerializer.Serialize(new[] { new { Text = text } });

        foreach (var client in new[] { NetClient.FastProxied, NetClient.FastDirect })
        {
            try
            {
                using var content = new StringContent(body, Encoding.UTF8, "application/json");
                using var response = await client.PostAsync(url, content, token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) continue;

                var json = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
                using var document = JsonDocument.Parse(json);
                if (document.RootElement.ValueKind != JsonValueKind.Array ||
                    document.RootElement.GetArrayLength() == 0) return "";

                var builder = new StringBuilder();
                foreach (var segment in document.RootElement[0].GetProperty("translations").EnumerateArray())
                    builder.AppendLine(segment.GetProperty("text").GetString());

                return Clean(builder.ToString().Trim(), text);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Info("Bing 翻译请求失败：" + ex.Message);
            }
        }

        _bingBlockedUntil = DateTime.UtcNow.AddMinutes(10);
        return "";
    }

    private static string Md5Hex(string input)
    {
        var bytes = MD5.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private static string Sha256Hex(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    /// <summary>
    /// 有道免费翻译接口（神经网络）：质量明显好于 MyMemory，国内直连快。
    /// 失败时熔断 10 分钟，期间直接用备用引擎。
    /// </summary>
    private static async Task<string> YoudaoAsync(string text, CancellationToken token)
    {
        if (DateTime.UtcNow < _youdaoBlockedUntil) return "";

        const string url = "https://aidemo.youdao.com/trans";
        var form = "q=" + Uri.EscapeDataString(text) + "&from=auto&to=zh-CHS";

        foreach (var client in new[] { NetClient.FastProxied, NetClient.FastDirect })
        {
            try
            {
                using var content = new StringContent(form, Encoding.UTF8, "application/x-www-form-urlencoded");
                using var response = await client.PostAsync(url, content, token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) continue;

                var json = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
                using var document = JsonDocument.Parse(json);
                var root = document.RootElement;

                // errorCode 非 0 表示限流或参数错误
                if (root.TryGetProperty("errorCode", out var code) &&
                    code.ValueKind == JsonValueKind.Number && code.GetInt32() != 0) continue;

                if (!root.TryGetProperty("translation", out var translation) ||
                    translation.ValueKind != JsonValueKind.Array ||
                    translation.GetArrayLength() == 0) return "";

                var builder = new StringBuilder();
                foreach (var segment in translation.EnumerateArray())
                    builder.Append(segment.GetString());

                return Clean(builder.ToString(), text);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Info("有道翻译请求失败：" + ex.Message);
            }
        }

        _youdaoBlockedUntil = DateTime.UtcNow.AddMinutes(10);
        return "";
    }

    /// <summary>机翻常见误译的译后修正（只列几乎必错的）。</summary>
    private static string PostFix(string text)
    {
        return text
            .Replace("国防部", "模组")
            .Replace("Mod 菜单", "MOD 菜单")
            .Replace("mod 菜单", "MOD 菜单")
            .Replace("加载订单", "加载顺序")
            .Replace("加载命令", "加载顺序")
            .Replace("国防部设置", "MOD 设置")
            .Replace("改装件", "MOD")
            .Replace("前度mod", "前置 MOD")
            .Replace("mod 合集", "MOD 合集")
            .Replace("MODS", "MOD");
    }

    /// <summary>中文字符在「文字」中的占比，用于判断一篇翻译是否真的翻出来了（标点、链接不计）。</summary>
    private static double ChineseRatio(string text)
    {
        var (chinese, other) = CountScripts(text);
        var total = chinese + other;
        return total == 0 ? 0 : (double)chinese / total;
    }

    private static async Task<string> GoogleAsync(string text, CancellationToken token)
    {
        // 当前网络到不了 Google 时，10 分钟内不再尝试，直接用 MyMemory，避免整页卡片等超时
        if (DateTime.UtcNow < _googleBlockedUntil) return "";

        // 同一时间只放一个请求试探 Google，其它卡片立即走备用接口
        if (Interlocked.CompareExchange(ref _googleProbing, 1, 0) != 0) return "";

        try
        {
            var url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl=zh-CN&dt=t&q=" +
                      Uri.EscapeDataString(text);

            var json = await NetClient.TryGetStringFastAsync(url, token).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(json))
            {
                _googleBlockedUntil = DateTime.UtcNow.AddMinutes(10);
                return "";
            }

            try
            {
                using var document = JsonDocument.Parse(json);
                if (document.RootElement.ValueKind != JsonValueKind.Array ||
                    document.RootElement.GetArrayLength() == 0) return "";

                var segments = document.RootElement[0];
                if (segments.ValueKind != JsonValueKind.Array) return "";

                var builder = new StringBuilder();
                foreach (var segment in segments.EnumerateArray())
                {
                    if (segment.ValueKind != JsonValueKind.Array || segment.GetArrayLength() == 0) continue;
                    if (segment[0].ValueKind != JsonValueKind.String) continue;
                    builder.Append(segment[0].GetString());
                }

                return Clean(builder.ToString(), text);
            }
            catch (Exception ex)
            {
                Logger.Info("解析 Google 翻译结果失败：" + ex.Message);
                return "";
            }
        }
        finally
        {
            Volatile.Write(ref _googleProbing, 0);
        }
    }

    private static async Task<string> MyMemoryAsync(string text, string source, CancellationToken token)
    {
        var url = "https://api.mymemory.translated.net/get?q=" + Uri.EscapeDataString(text) +
                  "&langpair=" + source + "%7Czh-CN";

        var json = await NetClient.TryGetStringAsync(url, token).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(json)) return "";

        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("responseData", out var data) ||
                !data.TryGetProperty("translatedText", out var translated)) return "";

            var value = translated.GetString() ?? "";
            if (value.Contains("MYMEMORY WARNING", StringComparison.OrdinalIgnoreCase)) return "";
            return Clean(value, text);
        }
        catch (Exception ex)
        {
            Logger.Info("解析 MyMemory 翻译结果失败：" + ex.Message);
            return "";
        }
    }

    private static string Clean(string value, string source)
    {
        var clean = value.Trim();
        if (clean.Length == 0) return "";
        if (string.Equals(clean, source, StringComparison.OrdinalIgnoreCase)) return "";
        return clean;
    }

    private static bool ContainsChinese(string text)
    {
        foreach (var ch in text)
            if (IsChinese(ch)) return true;
        return false;
    }

    private static bool IsChinese(char ch) => ch >= 0x4E00 && ch <= 0x9FFF;

    // ---------- 本地缓存 ----------

    private static void EnsureLoaded()
    {
        if (_loaded) return;

        lock (Sync)
        {
            if (_loaded) return;
            _loaded = true;

            try
            {
                if (!File.Exists(CachePath)) return;
                var data = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(CachePath));
                if (data == null) return;

                foreach (var pair in data)
                {
                    if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value)) continue;
                    Cache[pair.Key] = pair.Value;
                }
            }
            catch (Exception ex)
            {
                Logger.Info("读取翻译缓存失败：" + ex.Message);
            }
        }
    }

    private static void SaveCache()
    {
        try
        {
            Dictionary<string, string> snapshot;
            lock (Sync) snapshot = new Dictionary<string, string>(Cache, StringComparer.OrdinalIgnoreCase);

            Directory.CreateDirectory(AppState.DataDir);
            File.WriteAllText(CachePath,
                JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            Logger.Info("保存翻译缓存失败：" + ex.Message);
        }
    }
}
