using System.IO;
using System.Text.Json;

namespace LXLGameToolbox.Core;

/// <summary>Steam 商店里的基础信息：中文名称、官方封面、简介与类型。</summary>
public sealed record SteamGameInfoEntry(
    string Name,
    string HeaderUrl,
    string Description = "",
    string Genres = "",
    bool NoChinese = false,
    string EnglishName = "");

/// <summary>
/// 逐款读取 Steam 游戏的中文名、官方封面、商店简介与类型，结果缓存在 Data\steamgames.json。
/// Steam 的 appdetails 接口一次只接受一个 appid，这里限制 4 个并发并缓存，避免拖慢界面。
/// </summary>
public static class SteamGameDetails
{
    private static readonly Dictionary<string, SteamGameInfoEntry> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Sync = new();
    private static readonly SemaphoreSlim FetchGate = new(1, 1);
    private static bool _loaded;

    private static string CachePath => Path.Combine(AppState.DataDir, "steamgames.json");

    public static SteamGameInfoEntry? Local(string appId)
    {
        LoadCache();
        lock (Sync)
        {
            if (!Cache.TryGetValue(appId, out var value)) return null;

            // 旧缓存里存的可能是英文名：有内置译名就直接在本地换成中文，不用再联网
            if (value.NoChinese || !HasChinese(value.Name))
            {
                var chinese = ChineseNameFor(value.Name);
                if (chinese.Length > 0) return value with { Name = chinese, NoChinese = false };
            }

            return value;
        }
    }

    /// <summary>旧缓存里只有名称和封面，补全简介与类型时需要重新请求一次；名称是纯英文的也重查一次中文名。</summary>
    public static bool NeedsRefresh(string appId)
    {
        LoadCache();
        lock (Sync)
        {
            if (!Cache.TryGetValue(appId, out var cached)) return true;
            if (cached.Description.Length == 0 && cached.Genres.Length == 0) return true;
            if (cached.NoChinese || HasChinese(cached.Name)) return false;

            // 纯英文名：内置译名能直接换中文，就不必再联网；查不到才去港区 / 台区再试一次
            return ChineseNameFor(cached.Name).Length == 0;
        }
    }

    /// <summary>名称里是否含中文，用来判断要不要继续找中文名。</summary>
    public static bool HasChinese(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        foreach (var c in text)
            if (c >= '\u4E00' && c <= '\u9FFF') return true;

        return false;
    }

    /// <summary>
    /// 商店不提供中文名时（部分游戏国区不可见、或本身没有简体中文），用内置常用译名兜底。
    /// 传入英文名，返回中文名；没有对应条目时返回空字符串。
    /// </summary>
    public static string ChineseNameFor(string? name)
    {
        if (!HasChinese(name) && GameNameFallbacks.TryGetValue(NormalizeName(name ?? ""), out var chinese))
            return chinese;

        return "";
    }

    /// <summary>游戏库里只有中文名时（如 Steam 库显示「修仙立志传」），去英文商店页取一次英文原名，用于对照 MOD 网站。</summary>
    public static async Task<string> EnglishNameAsync(string appId, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(appId)) return "";
        LoadCache();
        lock (Sync)
        {
            if (Cache.TryGetValue(appId, out var cached) && cached.EnglishName.Length > 0)
                return cached.EnglishName;
        }

        var url = "https://store.steampowered.com/api/appdetails?appids=" + appId +
                  "&l=english&cc=us&filters=basic";
        var json = await NetClient.TryGetStringAsync(url, token);
        if (json == null) return "";

        string name;
        using (var document = JsonDocument.Parse(json))
        {
            if (!document.RootElement.TryGetProperty(appId, out var entry)) return "";
            if (!entry.TryGetProperty("success", out var success) || !success.GetBoolean()) return "";
            if (!entry.TryGetProperty("data", out var data)) return "";
            name = data.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
        }

        if (name.Length == 0) return "";

        lock (Sync)
        {
            if (Cache.TryGetValue(appId, out var cached))
            {
                Cache[appId] = cached with { EnglishName = name };
            }
        }
        SaveCache();
        return name;
    }

    private static readonly Dictionary<string, string> GameNameFallbacks = BuildNameFallbacks();

    private static Dictionary<string, string> BuildNameFallbacks()
    {
        var pairs = new (string English, string Chinese)[]
        {
            ("Call of Duty: Black Ops III", "使命召唤：黑色行动 3"),
            ("Call of Duty: Black Ops II", "使命召唤：黑色行动 2"),
            ("Call of Duty: Modern Warfare", "使命召唤：现代战争"),
            ("Call of Duty: Modern Warfare II", "使命召唤：现代战争 II"),
            ("Call of Duty: Modern Warfare III", "使命召唤：现代战争 III"),
            ("Call of Duty: WWII", "使命召唤：二战"),
            ("Call of Duty: Infinite Warfare", "使命召唤：无限战争"),
            ("Call of Duty: Advanced Warfare", "使命召唤：高级战争"),
            ("Call of Duty: Ghosts", "使命召唤：幽灵"),
            ("Cartel Tycoon", "卡特尔大亨"),
            ("Big Ambitions", "雄心壮志"),
            ("Barotrauma", "潜渊症"),
            ("Academia: School Simulator", "学院模拟器"),
            ("Breeders of the Nephelym", "尼菲力姆饲养员"),
            ("Motor Town: Behind The Wheel", "汽车小镇"),
            ("Unaware in The City", "城中未知"),
            ("American Fugitive", "美国逃亡者"),
            ("Farthest Frontier", "最远边境"),
            ("Foundation", "奠基"),
            ("Songs of Conquest", "征服之歌"),
            ("Norland", "诺兰德"),
            ("Diplomacy is Not an Option", "外交不是选项"),
            ("Kingdoms Reborn", "王国重生"),
            ("Stranded: Alien Dawn", "滞困：异星黎明"),
            ("Sengoku Dynasty", "战国王朝"),
            ("Cult of the Lamb", "咩咩启示录"),
            ("V Rising", "夜族崛起"),
            ("Core Keeper", "地心护核者"),
            ("My Time at Sandrock", "沙石镇时光"),
            ("My Time at Portia", "波西亚时光"),
            ("Dave the Diver", "潜水员戴夫"),
            ("Astroneer", "异星探险家"),
            ("Satisfactory", "幸福工厂"),
            ("Dyson Sphere Program", "戴森球计划"),
            ("Oxygen Not Included", "缺氧"),
            ("Project Zomboid", "僵尸毁灭工程"),
            ("7 Days to Die", "七日杀"),
            ("Left 4 Dead 2", "求生之路 2"),
            ("Payday 2", "收获日 2"),
            ("Monster Hunter: World", "怪物猎人：世界"),
            ("Monster Hunter Rise", "怪物猎人：崛起"),
            ("Sekiro: Shadows Die Twice", "只狼：影逝二度"),
            ("ELDEN RING", "艾尔登法环"),
            ("Dark Souls III", "黑暗之魂 3"),
            ("Farming Simulator 22", "模拟农场 22"),
            ("Car Mechanic Simulator 2021", "汽车机械模拟器 2021"),
            ("PC Building Simulator 2", "装机模拟器 2"),
            ("House Flipper 2", "房产达人 2"),
            ("Euro Truck Simulator 2", "欧洲卡车模拟 2"),
            ("American Truck Simulator", "美国卡车模拟"),
            ("Cities: Skylines", "城市：天际线"),
            ("The Sims 4", "模拟人生 4"),
            ("Rust", "腐蚀"),
            ("Terraria", "泰拉瑞亚"),

            // Steam 商店本身没有中文名的常见游戏（商店名始终是英文）
            ("Stardew Valley", "星露谷物语"),
            ("Hollow Knight", "空洞骑士"),
            ("Hollow Knight: Silksong", "空洞骑士：丝之歌"),
            ("Counter-Strike 2", "反恐精英 2"),
            ("Dying Light", "消逝的光芒"),
            ("Fallout 76", "辐射 76"),
            ("Far Cry 5", "孤岛惊魂 5"),
            ("Far Cry 6", "孤岛惊魂 6"),
            ("Far Cry New Dawn", "孤岛惊魂：新曙光"),
            ("Far Cry Primal", "孤岛惊魂：原始杀戮"),
            ("Kenshi", "剑士"),
            ("Kingdom Come: Deliverance", "天国：拯救"),
            ("Kingdom: Classic", "王国：经典"),
            ("Kingdom: New Lands", "王国：新大陆"),
            ("Lethal Company", "致命公司"),
            ("Lobotomy Corporation | Monster Management Simulation", "脑叶公司"),
            ("Lobotomy Corporation", "脑叶公司"),
            ("Mad Island", "疯狂岛"),
            ("Marvel's Spider-Man Remastered", "漫威蜘蛛侠：重制版"),
            ("Monster Train", "怪物火车"),
            ("Mount & Blade II: Bannerlord", "骑马与砍杀 2：霸主"),
            ("Need for Speed Heat", "极品飞车：热度"),
            ("Need for Speed", "极品飞车"),
            ("Night of the Dead", "死亡之夜"),
            ("Police Stories", "警察故事"),
            ("Project Hospital", "医院计划"),
            ("PUBG: BATTLEGROUNDS", "绝地求生"),
            ("Red Dead Redemption 2", "荒野大镖客：救赎 2"),
            ("Saints Row", "黑道圣徒"),
            ("Sons Of The Forest", "森林之子"),
            ("Space Engineers", "太空工程师"),
            ("State of Decay 2: Juggernaut Edition", "腐烂国度 2：巨霸版"),
            ("Stellaris", "群星"),
            ("Thief Simulator 2", "小偷模拟器 2"),
            ("This War of Mine", "这是我的战争"),
            ("Transport Fever 2", "运输狂热 2"),
            ("Trine 4: The Nightmare Prince", "三位一体 4：噩梦王子"),
            ("Used Cars Simulator", "二手车模拟器"),
            ("Watch_Dogs 2", "看门狗 2"),
            ("Craft The World", "打造世界"),
            ("Graveyard Keeper", "墓场物语"),
            ("Hobo: Tough Life", "流浪汉：艰难生活"),
            ("911 Operator", "911 接线员"),
            ("Aseprite", "Aseprite 像素画"),
            ("Blender", "Blender 三维建模"),
            ("RPG Maker MV", "RPG 制作大师 MV"),
            ("RPG Maker MZ", "RPG 制作大师 MZ"),
            ("tModLoader", "泰拉瑞亚模组加载器"),
            ("Survivalist: Invisible Strain", "生存主义者：隐形菌株"),
            ("Volcanoids", "火山钻地车")
        };

        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in pairs) map[NormalizeName(pair.English)] = pair.Chinese;
        return map;
    }

    /// <summary>统一英文字符：去掉商标符号、标点与多余空格，方便比对译名。</summary>
    private static string NormalizeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";

        var builder = new System.Text.StringBuilder(name.Length);
        foreach (var c in name.Trim())
        {
            if (c is '®' or '™' or '©' or ':' or '-' or '_' or '：' or '—'
                or '《' or '》' or '’' or '‘' or '\'' or '"' or '“' or '”') continue;
            if (char.IsWhiteSpace(c)) continue;
            builder.Append(char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }

    /// <summary>补齐尚未缓存（或信息不全）的 appid，每拿到一条就回调一次，返回本次新拿到的结果。</summary>
    public static async Task<IReadOnlyList<(string AppId, SteamGameInfoEntry Details)>> FetchAsync(
        IEnumerable<string> appIds,
        Action<string, SteamGameInfoEntry>? onItem = null,
        CancellationToken token = default)
    {
        LoadCache();
        var pending = appIds
            .Where(id => !string.IsNullOrWhiteSpace(id) && NeedsRefresh(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (pending.Count == 0) return Array.Empty<(string, SteamGameInfoEntry)>();

        // 首页和详情页可能同时触发补齐，这里串行执行，避免重复请求和并发读写缓存
        await FetchGate.WaitAsync(token);
        try
        {
            return await FetchCoreAsync(pending, onItem, token);
        }
        finally
        {
            FetchGate.Release();
        }
    }

    private static async Task<IReadOnlyList<(string AppId, SteamGameInfoEntry Details)>> FetchCoreAsync(
        List<string> pending,
        Action<string, SteamGameInfoEntry>? onItem,
        CancellationToken token)
    {
        var results = new List<(string, SteamGameInfoEntry)>();
        using var gate = new SemaphoreSlim(4);

        var tasks = pending.Select(async appId =>
        {
            await gate.WaitAsync(token);
            try
            {
                // 部分地区不返回商店信息：依次尝试国区、港区、台区，最后用美区拿基础信息
                foreach (var country in new[] { "cn", "hk", "tw", "us" })
                {
                    var url = "https://store.steampowered.com/api/appdetails?appids=" + appId +
                              "&l=schinese&cc=" + country + "&filters=basic,genres";
                    var json = await NetClient.TryGetStringAsync(url, token);
                    if (json == null) continue;

                    using var document = JsonDocument.Parse(json);
                    if (!document.RootElement.TryGetProperty(appId, out var entry)) continue;
                    if (!entry.TryGetProperty("success", out var success) || !success.GetBoolean()) continue;
                    if (!entry.TryGetProperty("data", out var data)) continue;

                    var name = data.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    if (name.Length == 0) continue;

                    // 商店只给英文名时，用内置常用译名兜底（例如部分国区不可见或没有简体中文的游戏）
                    var fallbackName = ChineseNameFor(name);
                    if (fallbackName.Length > 0) name = fallbackName;

                    var header = data.TryGetProperty("header_image", out var h) ? h.GetString() ?? "" : "";
                    var description = data.TryGetProperty("short_description", out var d) ? d.GetString() ?? "" : "";
                    var genres = "";
                    if (data.TryGetProperty("genres", out var genreArray) && genreArray.ValueKind == JsonValueKind.Array)
                    {
                        var names = genreArray
                            .EnumerateArray()
                            .Select(item => item.TryGetProperty("description", out var g) ? g.GetString() ?? "" : "")
                            .Where(text => text.Length > 0)
                            .ToList();
                        genres = string.Join(" / ", names);
                    }

                    // 实在找不到中文名时记下标记，下次启动不再为这款游戏反复请求
                    var details = new SteamGameInfoEntry(name, header, description.Trim(), genres, !HasChinese(name));
                    lock (Sync)
                    {
                        Cache[appId] = details;
                        results.Add((appId, details));
                    }
                    onItem?.Invoke(appId, details);
                    return;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Info("读取 Steam 游戏信息失败 " + appId + "：" + ex.Message);
            }
            finally
            {
                gate.Release();
            }
        }).ToList();

        await Task.WhenAll(tasks);
        SaveCache();
        return results;
    }

    private static bool LoadCache()
    {
        lock (Sync)
        {
            if (_loaded) return true;
            _loaded = true;
            try
            {
                if (!File.Exists(CachePath)) return false;
                var json = File.ReadAllText(CachePath);
                var data = JsonSerializer.Deserialize<Dictionary<string, SteamGameInfoEntry>>(json);
                if (data == null) return false;
                foreach (var pair in data) Cache[pair.Key] = pair.Value;
                return true;
            }
            catch (Exception ex)
            {
                Logger.Info("读取 Steam 游戏缓存失败：" + ex.Message);
                return false;
            }
        }
    }

    private static void SaveCache()
    {
        try
        {
            Dictionary<string, SteamGameInfoEntry> snapshot;
            lock (Sync) snapshot = new Dictionary<string, SteamGameInfoEntry>(Cache, StringComparer.OrdinalIgnoreCase);

            Directory.CreateDirectory(AppState.DataDir);
            File.WriteAllText(CachePath,
                JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = false }));
        }
        catch (Exception ex)
        {
            Logger.Info("保存 Steam 游戏缓存失败：" + ex.Message);
        }
    }
}
