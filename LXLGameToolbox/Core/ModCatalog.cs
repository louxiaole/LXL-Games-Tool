namespace LXLGameToolbox.Core;

/// <summary>没有公开 API 的游戏所用的内置热门 MOD 榜单条目。</summary>
public sealed class CatalogMod
{
    public required string GameId { get; init; }
    /// <summary>中文名，列表与详情的主标题。</summary>
    public required string Name { get; init; }
    public string EnglishName { get; init; } = "";
    public required string Description { get; init; }
    public string[] Tags { get; init; } = Array.Empty<string>();
    /// <summary>来源站点名称。</summary>
    public required string Source { get; init; }
    /// <summary>来源页面地址（指向该站点的模组页或精确搜索）。</summary>
    public required string Url { get; init; }
    /// <summary>属于前置 / 框架 / 工具类。</summary>
    public bool IsFramework { get; init; }

    /// <summary>已知的公开直链（可直接下载，无需登录）。</summary>
    public string DownloadUrl { get; init; } = "";

    /// <summary>GitHub 仓库（owner/repo），下载时读取最新 Release 资产。</summary>
    public string GitHubRepo { get; init; } = "";

    /// <summary>GitHub 资产名前缀，用于筛选正确的文件。</summary>
    public string GitHubAsset { get; init; } = "";

    /// <summary>Thunderstore 包坐标（命名空间/包名），下载时读取最新版本的直链。</summary>
    public string ThunderstorePackage { get; init; } = "";

    /// <summary>Nexus 的游戏域名（例如 stardewvalley）。</summary>
    public string NexusDomain { get; init; } = "";

    /// <summary>Nexus 的数字模组 Id；填了才能在工具内通过 API 下载。</summary>
    public int NexusModId { get; init; }

    /// <summary>CurseForge 的数字模组 Id，填了才能在工具内直接下载。</summary>
    public int CurseForgeModId { get; init; }

    /// <summary>uMod（Rust 服务端插件站）的插件标识；可直接下载 .cs，无需登录。</summary>
    public string UmodSlug
    {
        get
        {
            const string prefix = "https://umod.org/plugins/";
            return Url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? Url[prefix.Length..].Trim('/')
                : "";
        }
    }

    /// <summary>远程图标地址；为空时用首字母色块。</summary>
    public string IconUrl { get; init; } = "";

    /// <summary>接口列表直接带回来的最新版本号，避免每张卡片再发一次请求。</summary>
    public string Version { get; init; } = "";

    /// <summary>接口列表直接带回来的更新时间。</summary>
    public DateTime? UpdatedAt { get; init; }

    /// <summary>下载量，用于列表展示与排序。</summary>
    public long Downloads { get; init; }

    /// <summary>是否有可用的公开下载来源（Nexus / CurseForge 还需要在设置里填 API Key）。</summary>
    public bool CanDownload =>
        DownloadUrl.Length > 0 || GitHubRepo.Length > 0 || ThunderstorePackage.Length > 0 ||
        UmodSlug.Length > 0 || HasNexus || HasCurseForge || WickedCcClient.IsWickedCc(Url);

    /// <summary>配置了 Nexus API Key 后，可以按名称搜索并尝试在工具内直接下载。</summary>
    public bool HasNexus => NexusDomain.Length > 0 && NexusClient.IsConfigured;

    /// <summary>配置了 CurseForge API Key 后，可以直接读取文件列表并下载。</summary>
    public bool HasCurseForge => CurseForgeClient.IsConfigured &&
        (CurseForgeModId > 0 ||
         (Source == "CurseForge" && CurseForgeClient.Knows(GameId)));

    public string SearchTerm => EnglishName.Length > 0 ? EnglishName : Name;
}

/// <summary>
/// 内置热门 MOD 榜单：只收录各游戏当前仍在维护、玩家常用的模组。
/// 这些游戏没有开放的搜索接口，榜单用于进入专区后直接列出常用模组，
/// 版本与更新日期以来源页为准。
/// </summary>
public static class ModCatalog
{
    private static readonly Dictionary<string, IReadOnlyList<CatalogMod>> Entries = new(StringComparer.OrdinalIgnoreCase)
    {
        ["skyrim"] = BuildSkyrim(),
        ["stardew"] = BuildStardew(),
        ["sims4"] = BuildSims4(),
        ["gta5"] = BuildGta5(),
        ["cyberpunk"] = BuildCyberpunk(),
        ["terraria"] = BuildTerraria(),
        ["cities"] = BuildCities(),
        ["bg3"] = BuildBg3(),
        ["rust"] = BuildRust(),
        ["fallout4"] = BuildFallout4(),
        ["newvegas"] = BuildNewVegas(),
        ["starfield"] = BuildStarfield(),
        ["eldenring"] = BuildEldenRing(),
        ["witcher3"] = BuildWitcher3(),
        ["rdr2"] = BuildRdr2(),
        ["hogwarts"] = BuildHogwarts(),
        ["bannerlord"] = BuildBannerlord(),
        ["stellaris"] = BuildStellaris(),
        ["hoi4"] = BuildHoi4(),
        ["palworld"] = BuildPalworld(),
        ["valheim"] = BuildValheim(),
        ["lethalcompany"] = BuildLethalCompany(),
        ["monsterhunter"] = BuildMonsterHunter(),
        ["scum"] = BuildScum()
    };

    public static IReadOnlyList<CatalogMod> For(string gameId) =>
        Entries.TryGetValue(gameId, out var list) ? list : Array.Empty<CatalogMod>();

    // ---------- 站点地址生成 ----------

    private static string Nexus(string game, string term) =>
        $"https://www.nexusmods.com/{game}/search/?gsearch={Uri.EscapeDataString(term)}";

    private static string Workshop(int appId, string term) =>
        $"https://steamcommunity.com/workshop/browse/?appid={appId}&searchtext={Uri.EscapeDataString(term)}";

    private static string CurseForge(string game, string term) =>
        $"https://www.curseforge.com/{game}/search?search={Uri.EscapeDataString(term)}";

    private static string ModTheSims(string term) =>
        "https://modthesims.info/search/?q=" + Uri.EscapeDataString(term);

    private static string GtaMods(string term) =>
        "https://www.gta5-mods.com/search/" + Uri.EscapeDataString(term);

    private static string Umod(string slug) => "https://umod.org/plugins/" + slug;

    private static CatalogMod NexusMod(string gameId, string game, string name, string en,
        string description, string[] tags, bool framework = false, int modId = 0) => new()
    {
        GameId = gameId, Name = name, EnglishName = en, Description = description,
        Tags = tags, Source = "Nexus Mods", Url = Nexus(game, en), IsFramework = framework,
        NexusDomain = game, NexusModId = modId
    };

    /// <summary>GitHub Release 提供直接下载的模组 / 工具。</summary>
    private static CatalogMod GitHubMod(string gameId, string name, string en, string description,
        string[] tags, string pageUrl, string repo, string asset, bool framework = false) => new()
    {
        GameId = gameId, Name = name, EnglishName = en, Description = description,
        Tags = tags, Source = "GitHub", Url = pageUrl, IsFramework = framework,
        GitHubRepo = repo, GitHubAsset = asset
    };

    /// <summary>Thunderstore 提供公开直链的模组。</summary>
    private static CatalogMod ThunderstoreMod(string gameId, string name, string en, string description,
        string[] tags, string package, bool framework = false) => new()
    {
        GameId = gameId, Name = name, EnglishName = en, Description = description,
        Tags = tags, Source = "Thunderstore",
        Url = "https://thunderstore.io/package/" + package, IsFramework = framework,
        ThunderstorePackage = package
    };

    private static string WorkshopPage(int appId, string term) =>
        $"https://steamcommunity.com/workshop/browse/?appid={appId}&searchtext={Uri.EscapeDataString(term)}";

    // ---------- 上古卷轴 5：天际 ----------

    private static IReadOnlyList<CatalogMod> BuildSkyrim() => new List<CatalogMod>
    {
        NexusMod("skyrim", "skyrimspecialedition", "SKSE64 脚本扩展", "SKSE64",
            "绝大多数脚本模组的前置，装模组第一步。下载后把文件放进游戏根目录。",
            new[] { "前置", "框架" }, true, 30379),
        NexusMod("skyrim", "skyrimspecialedition", "SkyUI 界面重制", "SkyUI",
            "把原版笨重的物品栏换成可搜索、可排序的界面，几乎是所有模组的标配前置。", new[] { "界面", "前置" }, true),
        NexusMod("skyrim", "skyrimspecialedition", "非官方补丁 USSEP", "Unofficial Skyrim Special Edition Patch",
            "修复上千个原版 Bug 与任务断层，稳定性和兼容性的基础。", new[] { "修复", "必备" }, true),
        NexusMod("skyrim", "skyrimspecialedition", "SKSE 地址库", "Address Library for SKSE Plugins",
            "让 SKSE 插件跨游戏版本通用，很多 DLL 插件都依赖它。", new[] { "前置", "插件" }, true),
        NexusMod("skyrim", "skyrimspecialedition", "引擎修复", "SSE Engine Fixes",
            "修掉特别版引擎的常见崩溃与卡顿，提升长时间游玩稳定性。", new[] { "稳定性", "优化" }),
        NexusMod("skyrim", "skyrimspecialedition", "不一样的人生", "Alternate Start - Live Another Life",
            "跳过开场马车，自选身份与开局地点，重开档最常用的模组。", new[] { "开局", "剧情" }),
        NexusMod("skyrim", "skyrimspecialedition", "天赋大修 Ordinator", "Ordinator - Perks of Skyrim",
            "重写全部技能树，新增数百个天赋，玩法扩展的经典选择。", new[] { "技能", "玩法" }),
        NexusMod("skyrim", "skyrimspecialedition", "魔法大修 Apocalypse", "Apocalypse - Magic of Skyrim",
            "新增大量法术与魔法流派，和 Ordinator 搭配使用体验最好。", new[] { "魔法", "玩法" }),
        NexusMod("skyrim", "skyrimspecialedition", "沉浸式盔甲", "Immersive Armors",
            "成套新增符合原设的盔甲，模型与数值都做了平衡。", new[] { "装备", "外观" }),
        NexusMod("skyrim", "skyrimspecialedition", "天气与季节", "Cathedral Weathers and Seasons",
            "重新设计天气、云层与光照，画面氛围提升明显。", new[] { "画质", "环境" }),
        NexusMod("skyrim", "skyrimspecialedition", "全面材质 Skyland", "Skyland AIO",
            "一次性替换地表、建筑、洞穴材质，省去逐个装的麻烦。", new[] { "画质", "材质" }),
        NexusMod("skyrim", "skyrimspecialedition", "龙裔博物馆", "Legacy of the Dragonborn",
            "超大型任务与收藏模组，新增博物馆、任务线与专属装备。", new[] { "大型内容", "剧情" }),
        NexusMod("skyrim", "skyrimspecialedition", "有趣 NPC", "Interesting NPCs",
            "新增大量带配音的 NPC 与支线，让城镇更有生活感。", new[] { "剧情", "NPC" })
    };

    // ---------- 星露谷物语 ----------

    private static IReadOnlyList<CatalogMod> BuildStardew() => new List<CatalogMod>
    {
        new()
        {
            GameId = "stardew", Name = "SMAPI 模组加载器", EnglishName = "SMAPI",
            Description = "所有模组的前置加载器，先装它才能用其它模组；装完会在游戏目录生成 Mods 文件夹。",
            Tags = new[] { "前置", "加载器" }, Source = "SMAPI 官网", Url = "https://smapi.io/", IsFramework = true
        },
        NexusMod("stardew", "stardewvalley", "星露谷扩展 SVE", "Stardew Valley Expanded",
            "新增地图、NPC、剧情与农场的超大型扩展，最受欢迎的整合内容。", new[] { "大型内容", "剧情" }),
        NexusMod("stardew", "stardewvalley", "山脊村", "Ridgeside Village",
            "新增一整个山脊村与数十位 NPC，和 SVE 可以一起用。", new[] { "大型内容", "NPC" }),
        NexusMod("stardew", "stardewvalley", "自动化", "Automate",
            "箱子挨着机器就会自动加工，解放双手的经典便利模组。", new[] { "便利", "自动化" }),
        NexusMod("stardew", "stardewvalley", "快捷查询", "Lookup Anything",
            "鼠标指哪查哪：作物生长、NPC 喜好、物品价格一目了然。", new[] { "便利", "查询" }),
        NexusMod("stardew", "stardewvalley", "信息面板", "UI Info Suite 2",
            "在 HUD 上显示运气、天气、节日倒计时与技能进度。", new[] { "界面", "信息" }),
        NexusMod("stardew", "stardewvalley", "NPC 地图位置", "NPC Map Locations",
            "在地图上实时显示 NPC 位置，找人送礼不再满镇跑。", new[] { "界面", "便利" }),
        NexusMod("stardew", "stardewvalley", "作弊菜单", "CJB Cheats Menu",
            "调整时间、金钱、天气与技能，调试和休闲玩法都能用。", new[] { "便利", "调试" }),
        NexusMod("stardew", "stardewvalley", "物品生成器", "CJB Item Spawner",
            "按分类生成任意物品，测试建筑布局很方便。", new[] { "便利", "调试" }),
        NexusMod("stardew", "stardewvalley", "拖拉机", "Tractor Mod",
            "开着拖拉机耕地、浇水、收割，大农场效率翻倍。", new[] { "玩法", "农场" }),
        NexusMod("stardew", "stardewvalley", "更好的祝尼魔", "Better Junimos",
            "让祝尼魔自动补种、浇水并扩大工作范围。", new[] { "玩法", "农场" }),
        NexusMod("stardew", "stardewvalley", "骷髅洞电梯", "Skull Cavern Elevator",
            "在骷髅洞设置电梯楼层，不用每次从一层往下打。", new[] { "便利", "探索" })
    };

    // ---------- 模拟人生 4 ----------

    private static IReadOnlyList<CatalogMod> BuildSims4() => new List<CatalogMod>
    {
        new()
        {
            GameId = "sims4", Name = "邪恶包 WickedWhims", EnglishName = "WickedWhims",
            Description = "模拟人生 4 最知名的成人向玩法模组：吸引力、生理需求、互动动画与自主行为都能配置。" +
                          "把解压后的 WickedWhimsMod 文件夹放进 Mods 目录，进游戏前在设置里勾选「启用自定义内容与模组」和「允许脚本模组」；" +
                          "只装官网对应当前游戏版本的公开版，和「美好愿望 WonderfulWhims」冲突，二选一。",
            Tags = new[] { "成人向", "玩法", "动画" }, Source = "WickedWhims 官网", Url = "https://wickedwhimsmod.com/download/"
        },
        new()
        {
            GameId = "sims4", Name = "邪恶包简体汉化语言包", EnglishName = "WickedWhims CHS Translation",
            Description = "把邪恶包 WickedWhims 的界面、提示与选项翻译成简体中文：下载与本体同版本的汉化包，把解压出的 .package 和本体一起放进 Mods 目录；" +
                          "本体换版本后要及时换用同版本汉化，否则游戏内会出现空白文本。",
            Tags = new[] { "汉化", "语言包" }, Source = "Sim File Share", Url = "https://simfileshare.net/folder/139068/"
        },
        new()
        {
            GameId = "sims4", Name = "MC 主控中心 MCCC", EnglishName = "MC Command Center",
            Description = "模拟人生 4 最核心的管理模组：人口、怀孕、故事进程、年龄与关系都能统一配置。",
            Tags = new[] { "核心", "管理" }, Source = "CurseForge", Url = "https://www.curseforge.com/sims4/mods/mccc"
        },
        new()
        {
            GameId = "sims4", Name = "美好愿望", EnglishName = "Wonderful Whims",
            Description = "补充吸引力、恋爱与生理系统，并带一套可调的自主行为设置。",
            Tags = new[] { "玩法", "关系" }, Source = "CurseForge", Url = "https://www.curseforge.com/sims4/mods/wonderful-whims"
        },
        new()
        {
            GameId = "sims4", Name = "界面作弊扩展", EnglishName = "UI Cheats Extension",
            Description = "直接在界面上点需求条、拖金钱、改关系，不用记秘籍。",
            Tags = new[] { "界面", "便利" }, Source = "Patreon", Url = "https://www.patreon.com/weerbesu"
        },
        new()
        {
            GameId = "sims4", Name = "更好的建造购买", EnglishName = "Better BuildBuy",
            Description = "解锁隐藏物品、自由旋转与摆放，建造模式必备。",
            Tags = new[] { "建造", "便利" }, Source = "TwistedMexi", Url = "https://twistedmexi.com/"
        },
        new()
        {
            GameId = "sims4", Name = "物品自由摆放 T.O.O.L", EnglishName = "T.O.O.L Mod",
            Description = "把任意物品拖到任意高度与角度，配合建造模组使用效果最好。",
            Tags = new[] { "建造", "摆放" }, Source = "TwistedMexi", Url = "https://twistedmexi.com/"
        },
        new()
        {
            GameId = "sims4", Name = "生活切片", EnglishName = "Slice of Life",
            Description = "给模拟市民加上情绪、记忆与生理周期，日常更有代入感。",
            Tags = new[] { "玩法", "情绪" }, Source = "Mod The Sims", Url = ModTheSims("Slice of Life")
        },
        new()
        {
            GameId = "sims4", Name = "小功能合集", EnglishName = "LittleMsSam Random Small Mods",
            Description = "大量小而实用的功能补丁：自动补货、更多座位、修理限制等。",
            Tags = new[] { "便利", "合集" }, Source = "LittleMsSam", Url = "https://littlemssam.tumblr.com/"
        },
        new()
        {
            GameId = "sims4", Name = "家具与建造精选", EnglishName = "Ravasheen",
            Description = "高质量自定义家具与建造功能物件，风格统一、更新勤快。",
            Tags = new[] { "建造", "家具" }, Source = "Ravasheen", Url = "https://ravasheen.com/"
        }
    }.Concat(BuildSims4Adult()).ToList();

    // ---------- 模拟人生 4：邪恶包官网下载页收录的成人向推荐（动画 / 核心 / 身体 / 服装 / 道具 / 翻译） ----------

    private static IReadOnlyList<CatalogMod> BuildSims4Adult()
    {
        // 标签自动加「成人」前缀（动画 → 成人动画），供成人子分类胶囊精确筛选，不与普通分类混淆
        CatalogMod Adult(string name, string english, string desc, string source, string url,
            string directUrl = "", params string[] tags) =>
            new()
            {
                GameId = "sims4", Name = name, EnglishName = english, Description = desc,
                Tags = new[] { "成人向" }.Concat(tags.Select(t => "成人" + t)).ToArray(), Source = source,
                Url = url, DownloadUrl = directUrl
            };

        var list = new List<CatalogMod>();

        // 官网下载页推荐的 WickedWhims 兼容动画作者（荣誉 / 活跃 / 停更三档）
        var animators = new (string Author, string Status, string Source, string Url)[]
        {
            ("azmodan22", "荣誉动画作者", "WickedCC", "https://wicked.cc/animations/azmodan22/whickedwhims-sex-animations/"),
            ("GreyNaya", "荣誉动画作者", "WickedCC", "https://wicked.cc/animations/greynaya/greynaya-animations/"),
            ("Khlas", "荣誉动画作者", "WickedCC", "https://wicked.cc/animations/khlas/khlas-sex-animations-11-06-2023/"),
            ("lupobianco", "荣誉动画作者", "WickedCC", "https://wicked.cc/animations/lupobianco/lupobianco-animations/"),
            ("Mike24", "荣誉动画作者", "WickedCC", "https://wicked.cc/animations/mike24/mike24-animations-for-wicked-whims/"),
            ("0nizu", "荣誉动画作者", "WickedCC", "https://wicked.cc/animations/0nizu/0nizu-animations-for-wickedwhims/"),
            ("ooOLalaWorld", "荣誉动画作者", "WickedCC", "https://wicked.cc/animations/ooolalaworld/%f0%9f%94%a5-sims-4wip-ooolala-worlds-sex-animations-for-wickedwhims-ts4/"),
            ("SexyLunella", "荣誉动画作者", "WickedCC", "https://wicked.cc/animations/sexylunella/sexylunella-animations/"),
            ("wild_guy", "荣誉动画作者", "WickedCC", "https://wicked.cc/animations/wild_guy/wild_guys-animations-for-wickedwhims/"),
            ("Amra72", "活跃动画作者", "LoversLab", "https://www.loverslab.com/files/file/3140-wip-amra72s-sex-animation-for-wickedwhims/"),
            ("Anarcis", "活跃动画作者", "WickedCC", "https://wicked.cc/animations/anarcis/anarcis-animations-for-wickedwhims/"),
            ("Beebavel", "活跃动画作者", "WickedCC", "https://wicked.cc/animations/beebavel/beebavel-animations-vanilla-harem-yaoi-bdsm/"),
            ("Cipher", "活跃动画作者", "WickedCC", "https://wicked.cc/animations/cipher/cipher-uvs-wicked-animations/"),
            ("Creamydelicious", "活跃动画作者", "WickedCC", "https://wicked.cc/animations/creamydelicious/creamydelicious-animations/"),
            ("E404P", "活跃动画作者", "LoversLab", "https://www.loverslab.com/files/file/7027-e404p-animations-downloadupdated-813/"),
            ("Fruitydelicious", "活跃动画作者", "WickedCC", "https://wicked.cc/animations/fruitydelicious/%f0%9d%93%95%f0%9d%93%bb%f0%9d%93%be%f0%9d%93%b2%f0%9d%93%bd%f0%9d%94%82%f0%9d%93%ad%f0%9d%93%ae%f0%9d%93%b5%f0%9d%93%b2%f0%9d%93%ac%f0%9d%93%b2%f0%9d%93%b8%f0%9d%93%be%f0%9d%93%bc-animations-v2-8/"),
            ("Nevely42", "活跃动画作者", "WickedCC", "https://wicked.cc/animations/nevely42/nevely42s-animations-%f0%9f%92%9c/"),
            ("QuinSims", "活跃动画作者", "WickedCC", "https://wicked.cc/animations/quinsims/quinsims-fetish-animations/"),
            ("Yummy-o-Tummy", "活跃动画作者", "WickedCC", "https://wicked.cc/animations/yummy-o-tummy/yummy-o-tummy-sex-animation-pack/"),
            ("Adakasay", "停更动画作者", "LoversLab", "https://www.loverslab.com/files/file/34506-adakasays-wickedwhims-animations/"),
            ("AftermathDNA", "停更动画作者", "LoversLab", "https://www.loverslab.com/files/file/35783-the-sims-4-aftermathdnas-animations-for-wicked-whims/"),
            ("Avélie", "停更动画作者", "LoversLab", "https://www.loverslab.com/files/file/38099-sims-4-av%C3%A9lie-lesbian-sex-animations-for-wickedwhims/"),
            ("BigBadBunny", "停更动画作者", "LoversLab", "https://www.loverslab.com/files/file/23426-sims-4-bigbadbunnys-animations-for-wickedwhims-update-december-3/"),
            ("DMort", "停更动画作者", "LoversLab", "https://www.loverslab.com/files/file/28583-sims-4wip-dmort-animations-for-wickedwhims-6-new-animations-06122023/"),
            ("FEMDOMANIA", "停更动画作者", "LoversLab", "https://www.loverslab.com/files/file/13549-femdom-animations-foot-fetish-cuckold-cunnilingus-bondage-and-torture/"),
            ("Jade Scorpion", "停更动画作者", "LoversLab", "https://www.loverslab.com/files/file/21361-ww-jade-scorpions-animations-v10/"),
            ("OOVO", "停更动画作者", "LoversLab", "https://www.loverslab.com/files/file/37829-oovo-bondage-and-tickling-animations/"),
            ("Primavera", "停更动画作者", "LoversLab", "https://www.loverslab.com/files/file/41839-ww_primavera_animations-081225-updated-with-new-animations/"),
            ("Simpossible_xx", "停更动画作者", "LoversLab", "https://www.loverslab.com/files/file/40853-simpossible/"),
            ("SQWERTY", "停更动画作者", "LoversLab", "https://www.loverslab.com/files/file/31219-sims-4-sqwerty-animations-for-wickedwhims/"),
            ("StubbornDevil", "停更动画作者", "LoversLab", "https://www.loverslab.com/files/file/24768-sims-4-stubborndevilanimations-2-new-animations/"),
            ("Swee3", "停更动画作者", "LoversLab", "https://www.loverslab.com/files/file/25203-swee3-animations-for-wickedwhims-update-07-09-23/"),
            ("SyntheticX", "停更动画作者", "LoversLab", "https://www.loverslab.com/files/file/28437-syntheticxs-wickedwhims-animations-for-ts4/"),
            ("Tibo131", "停更动画作者", "LoversLab", "https://www.loverslab.com/files/file/42518-tibo131_ww_animations/"),
            ("Yr_Sa", "停更动画作者", "LoversLab", "https://www.loverslab.com/files/file/3973-sims4-yrsa-animations/")
        };

        foreach (var (author, status, source, url) in animators)
        {
            list.Add(Adult($"{author} 动画包", author,
                $"WickedWhims 兼容动画包：官网下载页推荐的{status}；下载后连同邪恶包本体一起放进 Mods 目录。",
                source, url, "动画"));
        }

        // WickedWhims 官方扩展
        list.Add(Adult("WickedWhims 额外肤色", "WickedWhims Extra Skin Tones",
            "邪恶包官方扩展：为 WickedWhims 互动提供额外的身体肤色细节。",
            "itch.io", "https://turbodriver.itch.io/wickedwhims-extra-skintones", "皮肤", "扩展"));
        list.Add(Adult("WickedWhims 主播模式", "WickedWhims Censorship Mode",
            "官方审查模式：直播或录屏时自动打码敏感画面，一键切换。",
            "itch.io", "https://turbodriver.itch.io/ww-streamer-mode", "工具", "扩展"));
        list.Add(Adult("CAS 默认内衣", "CAS Default Underwear",
            "官方扩展：替换捏人界面的默认内衣外观。",
            "itch.io", "https://turbodriver.itch.io/cas-default-underwear", "服装", "扩展"));

        // 官网推荐核心模组
        list.Add(Adult("妮萨的邪恶癖好", "Nisa's Wicked Perversions",
            "官网推荐核心模组：给 WickedWhims 增加更多互动、状态与生涯玩法。",
            "WickedCC", "https://wicked.cc/mods/nisa-k/nisas-wicked-perversions/", "玩法"));
        list.Add(Adult("CinErotique 成人电视", "CinErotique TV",
            "官网推荐核心模组：游戏内电视增加成人频道，风格贴合原版。",
            "WickedCC", "https://wicked.cc/mods/peco/cinerotique-tv-a-lore-friendly-porn-tv-mod/", "玩法"));
        list.Add(Adult("FlirtyFetishes BDSM", "FlirtyFetishes",
            "官网推荐核心模组：BDSM 倾向与互动系统，配合邪恶包使用。",
            "WickedCC", "https://wicked.cc/mods/ellanoir/flirtyfetishes-bdsim/", "玩法"));
        list.Add(Adult("Cumshine 特效增强", "Cumshine",
            "官网推荐核心模组：优化 WickedWhims 的特效表现。",
            "WickedCC", "https://wicked.cc/mods/spent/cumshine/", "玩法"));
        list.Add(Adult("Basemental 地下室", "Basemental Drugs",
            "知名成人向玩法系列：地下交易、成瘾与相关生涯系统，有独立汉化。",
            "WickedCC", "https://wicked.cc/mods/basemental/basemental-drugs/", "玩法"));

        // 身体网格与细节
        list.Add(Adult("BANK42n 身体网格", "BANK42n Body Mesh",
            "官网推荐身体网格：WickedWhims 兼容的高精度身体模型。",
            "WickedCC", "https://wicked.cc/body/bank42n/", "身体"));
        list.Add(Adult("SM Sims 身体网格", "SM Sims Body Mesh",
            "官网推荐身体网格：EVE 身体模型，邪恶包兼容。",
            "WickedCC", "https://wicked.cc/body/sm-sims/", "身体"));
        list.Add(Adult("Dumbaby 身体网格", "Dumbaby Body Mesh",
            "官网推荐身体网格：男女身体网格与预设合集。",
            "LoversLab", "https://www.loverslab.com/files/file/7542-body-meshes-presets-by-dumbaby-for-males-females-wickedwhims-compatible/", "身体"));
        list.Add(Adult("Hiroki 更好身体", "Hiroki Better Body",
            "官网推荐身体网格：Better Body 身体模型与脚部更新。",
            "LoversLab", "https://www.loverslab.com/files/file/3682-better-body-may-13-feet-update/", "身体"));
        list.Add(Adult("Sopor Allure 胸部网格", "Sopor Allure Boobs",
            "官网推荐身体网格：重制胸部模型与穿孔饰品。",
            "LoversLab", "https://www.loverslab.com/files/file/7047-sims-4-sopors-allure-a-revised-breast-mesh-nipple-piercings-241118-pink-nipples/", "身体"));
        list.Add(Adult("Heliotropic 重型胸部", "Heliotropic Heavy Boobs",
            "官网推荐身体网格：夸张体型胸部模型。",
            "LoversLab", "https://www.loverslab.com/files/file/4185-sims-4-heavy-boobs/", "身体"));
        list.Add(Adult("wild_guy 身体细节", "wild_guy Body Details",
            "官网推荐身体细节：女性身体皮肤细节。",
            "LoversLab", "https://www.loverslab.com/files/file/3476-sims-4-wild_guys-female-body-details-12052020/", "身体"));
        list.Add(Adult("Magic Bot 脚部网格", "Magic Bot Feet Mesh",
            "官网推荐脚部网格：默认脚型重制。",
            "Tumblr", "https://magic-bot.tumblr.com/post/704744253230825472/feet-1v-remaster-default-feet-bgc-midpoly", "身体"));
        list.Add(Adult("DallasGirl 脚部网格", "DallasGirl Feet Mesh",
            "官网推荐脚部网格：小巧脚型模型。",
            "Tumblr", "https://dallasgirl79.tumblr.com/post/189875407628/petite-feet-v2-new-mesh-merry-christmas-and", "身体"));
        list.Add(Adult("Necrodog 脚部网格", "Necrodog Feet Mesh",
            "官网推荐脚部网格：默认脚部替换。",
            "Patreon", "https://www.patreon.com/posts/default-feet-43952346", "身体"));

        // 男性身体网格
        list.Add(Adult("Noir 男性网格", "Noir Penis Mesh",
            "官网推荐男性身体网格：邪恶包兼容。",
            "WickedCC", "https://wicked.cc/body/noir/", "身体"));
        list.Add(Adult("BANK42n 男性网格", "BANK42n Penis Mesh",
            "官网推荐男性身体网格。",
            "WickedCC", "https://wicked.cc/body/bank42n/", "身体"));
        list.Add(Adult("Simdulgence 男性网格", "Simdulgence Penis Mesh",
            "官网推荐男性身体网格：SimplePenis 2.0。",
            "WickedCC", "https://wicked.cc/body/simdulgence/simplepenis-2-0/", "身体"));
        list.Add(Adult("Supern4tural 男性网格", "Supern4tural Penis Mesh",
            "官网推荐男性身体网格：带 CAS 滑条。",
            "LoversLab", "https://www.loverslab.com/files/file/26641-supern4tural-ww-penis-meshes-for-male-sims-cas-sliders/", "身体"));
        list.Add(Adult("MiniGiles 男性网格", "MiniGiles Penis Mesh",
            "官网推荐男性身体网格：Incubus Dreams。",
            "LoversLab", "https://www.loverslab.com/files/file/11206-incubus-dreams/", "身体"));
        list.Add(Adult("LunarisEclipse 男性网格", "LunarisEclipse Penis Mesh",
            "官网推荐男性身体网格：Simple Lunar Eclipse。",
            "LoversLab", "https://www.loverslab.com/files/file/7534-simple-lunar-eclipse-for-wickedwhims/", "身体"));

        // 服装
        list.Add(Adult("Blue Craving 服装", "Blue Craving Clothing",
            "官网推荐服装：邪恶包兼容的可脱服装系列。",
            "WickedCC", "https://wicked.cc/clothing/blue-craving/", "服装"));
        list.Add(Adult("Beto 服装", "Beto Clothing",
            "官网推荐服装：Beto 的成人向服装合集。",
            "WickedCC", "https://wicked.cc/clothing/beto/", "服装"));
        list.Add(Adult("GrayVixen 服装", "GrayVixen Clothing",
            "官网推荐服装：GrayVixen 的成人向服装。",
            "WickedCC", "https://wicked.cc/clothing/grayvixen/", "服装"));
        list.Add(Adult("Harmonia 服装", "CherryOrchard / Harmonia Clothing",
            "官网推荐服装：CherryOrchard 的 Harmonia 系列。",
            "WickedCC", "https://wicked.cc/clothing/harmonia/", "服装"));
        list.Add(Adult("SM Sims 服装", "SM Sims Clothing",
            "官网推荐服装：EVE 与 Kleos 服装合集。",
            "WickedCC", "https://wicked.cc/clothing/sm-sims/", "服装"));
        list.Add(Adult("Noir 服装", "Noir Clothing",
            "官网推荐服装：Noir 的成人向服装。",
            "WickedCC", "https://wicked.cc/clothing/noir/", "服装"));
        list.Add(Adult("LittleDoxy 服装档案", "Athena / LittleDoxy Clothing",
            "官网推荐服装：350+ 成人向自定义服装存档合集。",
            "LoversLab", "https://www.loverslab.com/files/file/22719-350-adult-cc-littledoxy-archives/", "服装"));

        // 道具与配件
        list.Add(Adult("Azmodan22 束缚道具", "Azmodan22 Bondage Devices",
            "官网推荐道具：束缚装置家具。",
            "WickedCC", "https://wicked.cc/objects/azmodan22/", "道具"));
        list.Add(Adult("Azmodan22 穿戴配件", "Azmodan22 Strapon Collection",
            "官网推荐配件：女性穿戴配件合集。",
            "WickedCC", "https://wicked.cc/accessories/azmodan22/", "道具"));
        list.Add(Adult("YrSa 束缚道具", "YrSa BDSM Devices",
            "官网推荐道具：Yr_Sa 的 BDSM 装置。",
            "LoversLab", "https://www.loverslab.com/files/file/4070-sims4-yrsa-bdsm-devices/", "道具"));
        list.Add(Adult("Supern4tural 道具", "Supern4tural Dildos",
            "官网推荐道具：带动画骨骼的功能道具。",
            "LoversLab", "https://www.loverslab.com/files/file/26033-supern4tural-dildos-with-functional-rig-for-animations/", "道具"));

        // 特效物件
        list.Add(Adult("Cherry_Pie 特效网格", "Cherry_Pie Cum Mesh",
            "官网推荐特效物件：特效网格。",
            "LoversLab", "https://www.loverslab.com/files/file/9366-sims-4-cherry_pie-cum-mesh-wip/", "道具"));
        list.Add(Adult("ecobotstar 特效替换", "STOC WW Cum Replacer",
            "官网推荐特效物件：特效材质替换。",
            "LoversLab", "https://www.loverslab.com/files/file/11293-stoc-ww-cum-replacer/", "道具"));
        list.Add(Adult("Spent 特效图层", "SpentCL Cum Layers",
            "官网推荐特效物件：特效皮肤图层。",
            "LoversLab", "https://www.loverslab.com/files/file/21423-spentcl-cum-layers/", "道具"));

        // 官网收录的翻译（简体中文已有独立汉化条目，这里收录官网社区版与其余语言）
        list.Add(Adult("邪恶包官方社区中文翻译", "WickedWhims Chinese Translation",
            "官网收录的社区中文翻译：跟随本体版本更新，放进 Mods 目录即可。",
            "GitHub", "https://github.com/TURBODRIVER/WickedWhims/tree/master/Translations",
            "https://raw.githubusercontent.com/TURBODRIVER/WickedWhims/master/Translations/WickedWhims_Translation_100_CHS.PACKAGE", "汉化"));
        list.Add(Adult("邪恶包波兰语翻译", "WickedWhims Polish Translation",
            "官网收录的波兰语翻译，由 nenusia 维护。",
            "WickedCC", "https://wicked.cc/translations/nenusia/wickedwhims-tlumaczenie-na-jezyk-polski/", "汉化"));
        list.Add(Adult("邪恶包葡萄牙语翻译", "WickedWhims Portuguese Translation",
            "官网收录的巴西葡萄牙语翻译，由 mutsvki 维护。",
            "WickedCC", "https://wicked.cc/translations/mutsvki/traducao-pt-br-wickedwhims-v180a-e-v182/", "汉化"));
        list.Add(Adult("邪恶包西班牙语翻译", "WickedWhims Spanish Translation",
            "官网收录的社区西班牙语翻译。",
            "GitHub", "https://github.com/TURBODRIVER/WickedWhims/tree/master/Translations",
            "https://raw.githubusercontent.com/TURBODRIVER/WickedWhims/master/Translations/WickedWhims_Translation_100_SPA.PACKAGE", "汉化"));
        list.Add(Adult("邪恶包俄语翻译", "WickedWhims Russian Translation",
            "官网收录的社区俄语翻译。",
            "GitHub", "https://github.com/TURBODRIVER/WickedWhims/tree/master/Translations",
            "https://raw.githubusercontent.com/TURBODRIVER/WickedWhims/master/Translations/WickedWhims_Translation_94_RUS.PACKAGE", "汉化"));
        list.Add(Adult("邪恶包日语翻译", "WickedWhims Japanese Translation",
            "官网收录的社区日语翻译。",
            "GitHub", "https://github.com/TURBODRIVER/WickedWhims/tree/master/Translations",
            "https://raw.githubusercontent.com/TURBODRIVER/WickedWhims/master/Translations/WickedWhims_Translation_96_JPN.PACKAGE", "汉化"));
        list.Add(Adult("邪恶包捷克语翻译", "WickedWhims Czech Translation",
            "官网收录的捷克语翻译，由 SimsCzechTeam 维护。",
            "LoversLab", "https://www.loverslab.com/files/file/12842-czech-translation-for-wickedwhims/", "汉化"));
        list.Add(Adult("邪恶包德语翻译", "WickedWhims German Translation",
            "官网收录的德语翻译，由 Crogowski 维护。",
            "Dropbox", "https://www.dropbox.com/sh/wgkdp7ajw6snu7m/AACYsjGRutsLxTMjquu_QI0ka?dl=0",
            "https://www.dropbox.com/sh/wgkdp7ajw6snu7m/AACYsjGRutsLxTMjquu_QI0ka?dl=1", "汉化"));
        list.Add(Adult("邪恶包土耳其语翻译", "WickedWhims Turkish Translation",
            "官网收录的土耳其语翻译，由 CT 维护。",
            "LoversLab", "https://www.loverslab.com/files/file/18586-wickedwhims-turkish-translation-v169b/", "汉化"));
        list.Add(Adult("邪恶包泰语翻译", "WickedWhims Thai Translation",
            "官网收录的泰语翻译，由 pubat 维护。",
            "SimsColony", "https://simscolony.github.io/WickedWhimsTH/", "汉化"));

        return list;
    }

    // ---------- GTA 5 ----------

    private static IReadOnlyList<CatalogMod> BuildGta5() => new List<CatalogMod>
    {
        new()
        {
            GameId = "gta5", Name = "LSPDFR 警察模组", EnglishName = "LSPDFR",
            Description = "扮演警察接警、追捕、开罚单的完整玩法框架，配套插件非常多。",
            Tags = new[] { "玩法", "角色扮演" }, Source = "LSPDFR", Url = "https://www.lspdfr.com/"
        },
        new()
        {
            GameId = "gta5", Name = "Script Hook V", EnglishName = "Script Hook V",
            Description = "多数脚本模组的运行基础，装脚本前必须先装它。",
            Tags = new[] { "前置", "脚本" }, Source = "Dev-C", Url = "http://www.dev-c.com/gtav/scripthookv/", IsFramework = true
        },
        new()
        {
            GameId = "gta5", Name = "OpenIV 文件编辑", EnglishName = "OpenIV",
            Description = "编辑游戏资源与安装车辆、地图模组的必备工具。",
            Tags = new[] { "工具", "资源" }, Source = "OpenIV", Url = "https://openiv.com/", IsFramework = true
        },
        new()
        {
            GameId = "gta5", Name = "简易修改器", EnglishName = "Simple Trainer",
            Description = "刷车、传送、改天气与无敌，单机测试最常用的修改菜单。",
            Tags = new[] { "修改器", "工具" }, Source = "GTA5-Mods", Url = "https://www.gta5-mods.com/scripts/simple-trainer-for-gtav"
        },
        new()
        {
            GameId = "gta5", Name = "Menyoo 修改菜单", EnglishName = "Menyoo",
            Description = "功能全面的中文友好修改菜单，支持刷车、刷物与场景编辑。",
            Tags = new[] { "修改器", "工具" }, Source = "GTA5-Mods", Url = "https://www.gta5-mods.com/scripts/menyoo-pc"
        },
        new()
        {
            GameId = "gta5", Name = "NaturalVision 画质", EnglishName = "NaturalVision Evolved",
            Description = "重做光照、天气与色彩，是目前最主流的画质整合包。",
            Tags = new[] { "画质", "环境" }, Source = "GTA5-Mods", Url = GtaMods("NaturalVision Evolved")
        },
        new()
        {
            GameId = "gta5", Name = "警灯系统 ELS", EnglishName = "Emergency Lighting System",
            Description = "给警车加上真实警灯与灯光模式，配合 LSPDFR 使用。",
            Tags = new[] { "车辆", "角色扮演" }, Source = "GTA5-Mods", Url = GtaMods("Emergency Lighting System")
        },
        new()
        {
            GameId = "gta5", Name = "车辆与地图模组", EnglishName = "Add-On Vehicles",
            Description = "GTA5-Mods 上更新最勤的车辆区，按下载量排序挑热门车包。",
            Tags = new[] { "车辆", "地图" }, Source = "GTA5-Mods", Url = "https://www.gta5-mods.com/vehicles"
        }
    };

    // ---------- 赛博朋克 2077 ----------

    private static IReadOnlyList<CatalogMod> BuildCyberpunk() => new List<CatalogMod>
    {
        NexusMod("cyberpunk", "cyberpunk2077", "Cyber Engine Tweaks", "Cyber Engine Tweaks",
            "2077 的脚本控制台与模组框架，大量玩法模组依赖它。", new[] { "前置", "框架" }, true),
        NexusMod("cyberpunk", "cyberpunk2077", "RED4ext 脚本扩展", "RED4ext",
            "为游戏添加脚本扩展接口，是多数 DLL 模组的前置。", new[] { "前置", "框架" }, true),
        NexusMod("cyberpunk", "cyberpunk2077", "ArchiveXL 资源加载", "ArchiveXL",
            "让模组可以加载自定义资源与档案，服装与车辆模组常用。", new[] { "前置", "资源" }, true),
        NexusMod("cyberpunk", "cyberpunk2077", "TweakXL 数值调整", "TweakXL",
            "配合 ArchiveXL 调整游戏数值与物品定义。", new[] { "前置", "数值" }, true),
        NexusMod("cyberpunk", "cyberpunk2077", "夜之城画质增强", "Night City Reborn",
            "调整光照、雾效与色彩，让夜之城更有电影感。", new[] { "画质", "环境" }),
        NexusMod("cyberpunk", "cyberpunk2077", "车辆操控改进", "Improved Vehicle Handling",
            "重新调校车辆物理与相机，开车手感更稳。", new[] { "载具", "玩法" }),
        NexusMod("cyberpunk", "cyberpunk2077", "地铁系统", "Night City Metro",
            "解锁完整地铁线路与车站，替代部分快速旅行。", new[] { "玩法", "交通" }),
        NexusMod("cyberpunk", "cyberpunk2077", "沉浸式第一人称", "Immersive First Person",
            "增强第一人称视角下的身体与镜头表现。", new[] { "视角", "沉浸" })
    };

    // ---------- 泰拉瑞亚 ----------

    private static IReadOnlyList<CatalogMod> BuildTerraria() => new List<CatalogMod>
    {
        new()
        {
            GameId = "terraria", Name = "tModLoader 模组加载器", EnglishName = "tModLoader",
            Description = "泰拉瑞亚模组的运行平台，Steam 上免费安装，内置模组浏览器。",
            Tags = new[] { "前置", "加载器" }, Source = "tModLoader", Url = "https://www.tmodloader.net/", IsFramework = true
        },
        new()
        {
            GameId = "terraria", Name = "灾厄 Calamity", EnglishName = "Calamity Mod",
            Description = "内容量最大的大型模组：新 Boss、新装备、新生物群系与终局流程。",
            Tags = new[] { "大型内容", "Boss" }, Source = "Steam 创意工坊", Url = Workshop(1281930, "Calamity Mod")
        },
        new()
        {
            GameId = "terraria", Name = "瑟银 Thorium", EnglishName = "Thorium Mod",
            Description = "老牌大型内容模组，新增职业、Boss 与大量装备。",
            Tags = new[] { "大型内容", "职业" }, Source = "Steam 创意工坊", Url = Workshop(1281930, "Thorium Mod")
        },
        new()
        {
            GameId = "terraria", Name = "法狗的魂", EnglishName = "Fargo's Souls Mod",
            Description = "把各种效果整合成魂系统，并新增大量终局内容。",
            Tags = new[] { "大型内容", "装备" }, Source = "Steam 创意工坊", Url = Workshop(1281930, "Fargo's Souls Mod")
        },
        new()
        {
            GameId = "terraria", Name = "Boss 清单", EnglishName = "Boss Checklist",
            Description = "按进度列出 Boss 与召唤物，模组整合包必备的指引工具。",
            Tags = new[] { "界面", "指引" }, Source = "Steam 创意工坊", Url = Workshop(1281930, "Boss Checklist")
        },
        new()
        {
            GameId = "terraria", Name = "合成查询", EnglishName = "Recipe Browser",
            Description = "搜索物品与合成配方，省去反复翻 Wiki。",
            Tags = new[] { "界面", "查询" }, Source = "Steam 创意工坊", Url = Workshop(1281930, "Recipe Browser")
        },
        new()
        {
            GameId = "terraria", Name = "魔法存储", EnglishName = "Magic Storage",
            Description = "把箱子合成一个可搜索的存储网络，大型整合包必备。",
            Tags = new[] { "存储", "便利" }, Source = "Steam 创意工坊", Url = Workshop(1281930, "Magic Storage")
        },
        new()
        {
            GameId = "terraria", Name = "Boss 血条增强", EnglishName = "Yet Another Boss Health Bar",
            Description = "在屏幕顶部显示 Boss 血量与阶段，战斗信息更清楚。",
            Tags = new[] { "界面", "战斗" }, Source = "Steam 创意工坊", Url = Workshop(1281930, "Boss Health Bar")
        }
    };

    // ---------- 城市：天际线 ----------

    private static IReadOnlyList<CatalogMod> BuildCities() => new List<CatalogMod>
    {
        new()
        {
            GameId = "cities", Name = "交通管理 TM:PE", EnglishName = "Traffic Manager: President Edition",
            Description = "红绿灯、车道、限速与路口规则全都能调，城市建设必备。",
            Tags = new[] { "交通", "必备" }, Source = "Steam 创意工坊", Url = Workshop(255710, "Traffic Manager President Edition")
        },
        new()
        {
            GameId = "cities", Name = "Move It 移动工具", EnglishName = "Move It",
            Description = "移动、复制、旋转道路与建筑，规划城市的核心工具。",
            Tags = new[] { "建造", "必备" }, Source = "Steam 创意工坊", Url = Workshop(255710, "Move It")
        },
        new()
        {
            GameId = "cities", Name = "道路扩展 Network Extensions 2", EnglishName = "Network Extensions 2",
            Description = "新增大量道路类型与车道组合，交通规划更自由。",
            Tags = new[] { "道路", "建造" }, Source = "Steam 创意工坊", Url = Workshop(255710, "Network Extensions 2")
        },
        new()
        {
            GameId = "cities", Name = "路口标线工具", EnglishName = "Intersection Marking Tool",
            Description = "手动画车道线、箭头与斑马线，路口更真实。",
            Tags = new[] { "道路", "细节" }, Source = "Steam 创意工坊", Url = Workshop(255710, "Intersection Marking Tool")
        },
        new()
        {
            GameId = "cities", Name = "自由道路", EnglishName = "Fine Road Anarchy",
            Description = "解除道路角度与坡度限制，做出更自然的路网。",
            Tags = new[] { "道路", "建造" }, Source = "Steam 创意工坊", Url = Workshop(255710, "Fine Road Anarchy")
        },
        new()
        {
            GameId = "cities", Name = "节点控制", EnglishName = "Node Controller Renewal",
            Description = "精细调整道路节点角度与平滑度，修掉难看的路口。",
            Tags = new[] { "道路", "细节" }, Source = "Steam 创意工坊", Url = Workshop(255710, "Node Controller Renewal")
        },
        new()
        {
            GameId = "cities", Name = "资产查找 Find It!", EnglishName = "Find It!",
            Description = "快速搜索并放置资产，省去在菜单里翻找。",
            Tags = new[] { "界面", "资产" }, Source = "Steam 创意工坊", Url = Workshop(255710, "Find It")
        },
        new()
        {
            GameId = "cities", Name = "加载优化", EnglishName = "Loading Screen Mod",
            Description = "减少资产加载卡顿、显示加载进度，大资产量必备。",
            Tags = new[] { "优化", "性能" }, Source = "Steam 创意工坊", Url = Workshop(255710, "Loading Screen Mod")
        },
        new()
        {
            GameId = "cities", Name = "81 格解锁", EnglishName = "81 Tiles 2",
            Description = "一次性解锁全部 81 格地图，建造超大都市。",
            Tags = new[] { "玩法", "地图" }, Source = "Steam 创意工坊", Url = Workshop(255710, "81 Tiles 2")
        }
    };

    // ---------- 博德之门 3 ----------

    private static IReadOnlyList<CatalogMod> BuildBg3() => new List<CatalogMod>
    {
        new()
        {
            GameId = "bg3", Name = "BG3 Mod Manager", EnglishName = "BG3 Mod Manager",
            Description = "管理模组加载顺序、解决冲突的官方社区工具，装模组先装它。",
            Tags = new[] { "工具", "前置" }, Source = "GitHub", Url = "https://github.com/LaughingLeader/BG3ModManager", IsFramework = true
        },
        NexusMod("bg3", "baldursgate3", "原生模组加载器", "Native Mod Loader",
            "让游戏读取原生 DLL 模组，很多框架模组的前置。", new[] { "前置", "框架" }, true),
        NexusMod("bg3", "baldursgate3", "界面改进 ImprovedUI", "ImprovedUI",
            "优化角色创建、物品栏与对话界面，兼容大量 UI 模组。", new[] { "界面", "前置" }, true),
        NexusMod("bg3", "baldursgate3", "更多法术 5e Spells", "5e Spells",
            "按 D&D 5e 规则新增大量法术与戏法，法系玩法大扩展。", new[] { "法术", "玩法" }),
        NexusMod("bg3", "baldursgate3", "等级扩展", "Expansion",
            "解锁更高等级与对应能力，配合更多法术模组使用。", new[] { "等级", "玩法" }),
        NexusMod("bg3", "baldursgate3", "装备包 Basket of Equipment", "Basket of Equipment",
            "新增大量可穿装备与外观，兼容性做得比较好。", new[] { "装备", "外观" }),
        NexusMod("bg3", "baldursgate3", "次元袋扩展", "Bag of Holding",
            "扩大背包容量并整理分类，长时间冒险很实用。", new[] { "便利", "背包" }),
        NexusMod("bg3", "baldursgate3", "队伍上限解除", "Party Limit Begone",
            "解除四人队伍限制，带上全部队友一起冒险。", new[] { "玩法", "队伍" }),
        NexusMod("bg3", "baldursgate3", "发型合集", "Tav's Hair Salon",
            "给主角与队友新增大量发型，外观党必备。", new[] { "外观", "角色" })
    };

    // ---------- Rust ----------

    private static IReadOnlyList<CatalogMod> BuildRust() => new List<CatalogMod>
    {
        // ---- 前置 / 框架 ----
        new()
        {
            GameId = "rust", Name = "图像库 Image Library", EnglishName = "Image Library",
            Description = "给其他插件提供图片存储与加载能力，带 UI 的插件大多依赖它。",
            Tags = new[] { "前置", "服务端" }, Source = "uMod", Url = Umod("image-library"), IsFramework = true
        },
        new()
        {
            GameId = "rust", Name = "区域管理 Zone Manager", EnglishName = "Zone Manager",
            Description = "在地图上划分子区域并设置规则，是传送、商店、活动类插件的常用前置。",
            Tags = new[] { "前置", "地图" }, Source = "uMod", Url = Umod("zone-manager"), IsFramework = true
        },
        new()
        {
            GameId = "rust", Name = "经济系统 Economics", EnglishName = "Economics",
            Description = "服务器货币与转账的基础插件，商店、奖励类插件的前置。",
            Tags = new[] { "服务端", "经济" }, Source = "uMod", Url = Umod("economics")
        },
        // ---- 经济 / 商店 / 礼包 ----
        new()
        {
            GameId = "rust", Name = "奖励商店 Server Rewards", EnglishName = "Server Rewards",
            Description = "用服务器货币兑换物品与权限，配合 Economics 使用。",
            Tags = new[] { "服务端", "商店" }, Source = "uMod", Url = Umod("server-rewards")
        },
        new()
        {
            GameId = "rust", Name = "礼包 Rust Kits", EnglishName = "Rust Kits",
            Description = "给玩家发放新手礼包与定期补给，支持冷却、权限与花币购买，开服必备。",
            Tags = new[] { "服务端", "礼包" }, Source = "uMod", Url = Umod("rust-kits")
        },
        new()
        {
            GameId = "rust", Name = "任务系统 Quests", EnglishName = "Quests",
            Description = "用图形界面创建任务与目标，完成后发放奖励，给服务器加长期目标。",
            Tags = new[] { "服务端", "玩法" }, Source = "uMod", Url = Umod("quests")
        },
        // ---- 传送 / 便利 ----
        new()
        {
            GameId = "rust", Name = "定点传送 Teleport", EnglishName = "Teleport",
            Description = "带权限的定点传送，适合管理员与活动服使用。",
            Tags = new[] { "服务端", "传送" }, Source = "uMod", Url = Umod("teleport")
        },
        new()
        {
            GameId = "rust", Name = "传送 NTeleportation", EnglishName = "NTeleportation",
            Description = "功能更全的传送插件：回家、随机传送、玩家互传与冷却限制。",
            Tags = new[] { "服务端", "传送" }, Source = "uMod", Url = Umod("nteleportation")
        },
        new()
        {
            GameId = "rust", Name = "背包扩展 Backpacks", EnglishName = "Backpacks",
            Description = "给玩家额外背包空间，可按权限调整容量，死亡后背包单独保留。",
            Tags = new[] { "服务端", "便利" }, Source = "uMod", Url = Umod("backpacks")
        },
        new()
        {
            GameId = "rust", Name = "拆除工具 Remover Tool", EnglishName = "Remover Tool",
            Description = "让玩家按价格拆除自己建造的物件，退还部分材料，建造党常用。",
            Tags = new[] { "服务端", "工具" }, Source = "uMod", Url = Umod("remover-tool")
        },
        new()
        {
            GameId = "rust", Name = "复制粘贴 Copy Paste", EnglishName = "Copy Paste",
            Description = "保存与粘贴建筑，管理服装修、活动地图搭建的必备工具。",
            Tags = new[] { "服务端", "工具" }, Source = "uMod", Url = Umod("copy-paste")
        },
        new()
        {
            GameId = "rust", Name = "牌子绘图 Sign Artist", EnglishName = "Sign Artist",
            Description = "把图片直接画到牌子与画框上，社区服的招牌与广告牌都靠它。",
            Tags = new[] { "服务端", "便利" }, Source = "uMod", Url = Umod("sign-artist")
        },
        new()
        {
            GameId = "rust", Name = "载具驾照 Vehicle License", EnglishName = "Vehicle License",
            Description = "按权限发放载具：花服务器货币购买汽车、直升机与船，撞毁后按规则退燃料。",
            Tags = new[] { "服务端", "载具" }, Source = "uMod", Url = Umod("vehicle-license")
        },
        new()
        {
            GameId = "rust", Name = "自动加油 Auto Fuel", EnglishName = "Auto Fuel",
            Description = "把燃料放进工具柜，范围内的灯、熔炉、发电机自动取用，省去挨个添燃料。",
            Tags = new[] { "服务端", "便利" }, Source = "uMod", Url = Umod("auto-fuel")
        },
        new()
        {
            GameId = "rust", Name = "回收站管理 Recycle Manager", EnglishName = "Recycle Manager",
            Description = "按权限调整回收站速度，普通玩家正常、会员可加速甚至瞬间回收。",
            Tags = new[] { "服务端", "便利" }, Source = "uMod", Url = Umod("recycle-manager")
        },
        new()
        {
            GameId = "rust", Name = "自动升级 BGrade", EnglishName = "BGrade",
            Description = "放置建筑时自动升级到指定材质，照着蓝图直接盖出金属或高金家。",
            Tags = new[] { "服务端", "建筑" }, Source = "uMod", Url = Umod("bgrade")
        },
        new()
        {
            GameId = "rust", Name = "瞬间制作 Instant Craft", EnglishName = "Instant Craft",
            Description = "按权限让制作瞬间完成，可按物品单独设置，也能配合背包容量限制。",
            Tags = new[] { "服务端", "便利" }, Source = "uMod", Url = Umod("instant-craft")
        },
        // ---- 倍率 / 采集 / 生产 ----
        new()
        {
            GameId = "rust", Name = "堆叠控制 Stack Size Controller", EnglishName = "Stack Size Controller",
            Description = "自定义物品堆叠上限，可按分类或单个物品设置，调整服务器节奏。",
            Tags = new[] { "服务端", "平衡" }, Source = "uMod", Url = Umod("stack-size-controller")
        },
        new()
        {
            GameId = "rust", Name = "采集倍率 Gather Manager", EnglishName = "Gather Manager",
            Description = "统一调整资源采集倍率，公益服与高倍服常用。",
            Tags = new[] { "服务端", "平衡" }, Source = "uMod", Url = Umod("gather-manager")
        },
        new()
        {
            GameId = "rust", Name = "熔炉分流 Furnace Splitter", EnglishName = "Furnace Splitter",
            Description = "自动把矿石与燃料分到多个熔炉，烧矿效率更高。",
            Tags = new[] { "服务端", "便利" }, Source = "uMod", Url = Umod("furnace-splitter")
        },
        new()
        {
            GameId = "rust", Name = "快速熔炼 Quick Smelt", EnglishName = "Quick Smelt",
            Description = "提高熔炉冶炼速度，可按熔炉类型设置倍率，配合高倍服使用。",
            Tags = new[] { "服务端", "便利" }, Source = "uMod", Url = Umod("quick-smelt")
        },
        // ---- 管理 / 信息面板 ----
        new()
        {
            GameId = "rust", Name = "信息面板 Info Panel", EnglishName = "Info Panel",
            Description = "屏幕角落常驻显示在线人数、商城、Heli 与空投倒计时，社区服标配。",
            Tags = new[] { "服务端", "界面" }, Source = "uMod", Url = Umod("info-panel")
        },
        new()
        {
            GameId = "rust", Name = "公告横幅 GUI Announcements", EnglishName = "GUI Announcements",
            Description = "在屏幕顶部显示服务器公告、活动与重启倒计时，支持多行横幅。",
            Tags = new[] { "服务端", "界面" }, Source = "uMod", Url = Umod("gui-announcements")
        },
        new()
        {
            GameId = "rust", Name = "管理员雷达 Admin Radar", EnglishName = "Admin Radar",
            Description = "管理员用的实体雷达，可高亮玩家、建筑与可疑载具，查外挂和异常建筑很方便。",
            Tags = new[] { "服务端", "工具" }, Source = "uMod", Url = Umod("admin-radar")
        },
        new()
        {
            GameId = "rust", Name = "限时权限 Timed Permissions", EnglishName = "Timed Permissions",
            Description = "按时间发放权限或用户组，会员到期自动失效，配合礼包做付费会员很方便。",
            Tags = new[] { "服务端", "工具" }, Source = "uMod", Url = Umod("timed-permissions")
        },
        // ---- 玩法 / 服务器规则 ----
        new()
        {
            GameId = "rust", Name = "PVP 规则 True PVE", EnglishName = "True PVE",
            Description = "细化 PVE 与 PVP 伤害规则：谁能打谁、哪些区域免伤，PVE 服与混合服的核心插件。",
            Tags = new[] { "服务端", "玩法" }, Source = "uMod", Url = Umod("true-pve")
        },
        new()
        {
            GameId = "rust", Name = "死亡提示 Death Notes", EnglishName = "Death Notes",
            Description = "把击杀信息发到聊天栏：武器、距离与命中部位，社区服提升战斗氛围的常用插件。",
            Tags = new[] { "服务端", "界面" }, Source = "uMod", Url = Umod("death-notes")
        },
        new()
        {
            GameId = "rust", Name = "战利品控制 BetterLoot", EnglishName = "BetterLoot",
            Description = "统一配置箱子掉落、资源生成与采集量，可自定义掉落池。",
            Tags = new[] { "服务端", "玩法" }, Source = "uMod", Url = Umod("better-loot")
        },
        new()
        {
            GameId = "rust", Name = "建筑无损耗 No Decay", EnglishName = "No Decay",
            Description = "关闭或缩放建筑损耗，适合养老服、建筑服与活动地图。",
            Tags = new[] { "服务端", "建筑" }, Source = "uMod", Url = Umod("no-decay")
        },
        new()
        {
            GameId = "rust", Name = "玩家排行 Player Rankings", EnglishName = "Player Rankings",
            Description = "按游戏时长自动给玩家分级并显示排行，社区服的活跃度工具。",
            Tags = new[] { "服务端", "玩法" }, Source = "uMod", Url = Umod("player-rankings")
        },
        new()
        {
            GameId = "rust", Name = "可掠夺基地 Raidable Bases", EnglishName = "Raidable Bases",
            Description = "在野外生成可攻打的 NPC 基地，掉落战利品。",
            Tags = new[] { "服务端", "玩法" }, Source = "Codefling", Url = "https://codefling.com/search/?q=Raidable%20Bases"
        }
    };

    // ---------- 辐射 4 ----------

    private static IReadOnlyList<CatalogMod> BuildFallout4() => new List<CatalogMod>
    {
        new()
        {
            GameId = "fallout4", Name = "F4SE 脚本扩展", EnglishName = "Fallout 4 Script Extender",
            Description = "大量脚本模组的前置，先装它再装依赖它的模组。",
            Tags = new[] { "前置", "框架" }, Source = "F4SE 官网", Url = "https://f4se.silverlock.org/",
            IsFramework = true, NexusDomain = "fallout4", NexusModId = 42147
        },
        GitHubMod("fallout4", "Mod Organizer 2", "Mod Organizer 2",
            "最常用的模组管理器：独立配置、冲突提示与虚拟文件系统，装大型整合包必备。",
            new[] { "工具", "管理器" }, "https://github.com/ModOrganizer2/modorganizer",
            "ModOrganizer2/modorganizer", "Mod.Organizer", true),
        NexusMod("fallout4", "fallout4", "非官方补丁 UFO4P", "Unofficial Fallout 4 Patch",
            "修复原版任务、对话与物件 Bug，稳定性基础补丁。", new[] { "修复", "必备" }, true),
        NexusMod("fallout4", "fallout4", "CBBE 身形", "CBBE",
            "最主流的女性身形模组，大量服装与人物模组依赖它。", new[] { "身形", "前置" }, true),
        NexusMod("fallout4", "fallout4", "LooksMenu 捏脸", "LooksMenu",
            "扩展捏脸与外观系统，人物美化类模组的常用前置。", new[] { "人物", "界面" }),
        NexusMod("fallout4", "fallout4", "随处建造", "Place Everywhere",
            "自由旋转、缩放与摆放物件，建造玩家的必备插件。", new[] { "建造", "便利" }),
        NexusMod("fallout4", "fallout4", "模拟定居点 2", "Sim Settlements 2",
            "让定居点自行建造与运转，附带完整任务线的超大型模组。", new[] { "大型内容", "建造" }),
        NexusMod("fallout4", "fallout4", "真实风暴", "True Storms",
            "新增暴雨、辐射风暴与雷暴音效，废土氛围提升明显。", new[] { "环境", "天气" })
    };

    // ---------- 辐射：新维加斯 ----------

    private static IReadOnlyList<CatalogMod> BuildNewVegas() => new List<CatalogMod>
    {
        GitHubMod("newvegas", "xNVSE 脚本扩展", "xNVSE",
            "新维加斯脚本扩展的现代维护版，几乎所有模组都依赖它。",
            new[] { "前置", "框架" }, "https://github.com/xNVSE/NVSE", "xNVSE/NVSE", "nvse", true),
        NexusMod("newvegas", "newvegas", "JIP LN NVSE 插件", "JIP LN NVSE Plugin",
            "扩展脚本函数与引擎功能，大量玩法模组的前置。", new[] { "前置", "插件" }, true),
        NexusMod("newvegas", "newvegas", "4GB 内存补丁", "4GB Patcher",
            "让游戏能用满 4GB 内存，装大量模组后减少崩溃。", new[] { "工具", "稳定性" }, true),
        NexusMod("newvegas", "newvegas", "YUP 非官方补丁", "YUP - Base Game and All DLC",
            "修复本体与全部 DLC 的任务、数值与物件问题。", new[] { "修复", "必备" }),
        NexusMod("newvegas", "newvegas", "Tick Fix 帧率修复", "New Vegas Tick Fix",
            "改善高帧率下的物理与 AI 异常，现代电脑上建议常驻。", new[] { "优化", "稳定性" }),
        NexusMod("newvegas", "newvegas", "JSawyer 终极版", "JSawyer Ultimate Edition",
            "重做数值与生存压力，更硬核的平衡向整合。", new[] { "玩法", "平衡" })
    };

    // ---------- 星空 ----------

    private static IReadOnlyList<CatalogMod> BuildStarfield() => new List<CatalogMod>
    {
        GitHubMod("starfield", "SFSE 脚本扩展", "Starfield Script Extender",
            "星空脚本扩展，插件类模组的运行基础。",
            new[] { "前置", "框架" }, "https://github.com/ianpatt/sfse", "ianpatt/sfse", "sfse", true),
        NexusMod("starfield", "starfield", "StarUI 背包界面", "StarUI Inventory",
            "重做背包与物品栏，支持排序、筛选与分类，界面清爽很多。", new[] { "界面", "便利" }),
        NexusMod("starfield", "starfield", "StarUI HUD", "StarUI HUD",
            "精简并重排 HUD 信息，战斗与探索时更好读。", new[] { "界面", "HUD" }),
        NexusMod("starfield", "starfield", "BetterHUD", "BetterHUD",
            "可自定义的血条、罗盘与提示位置，适配超宽屏。", new[] { "界面", "HUD" })
    };

    // ---------- 艾尔登法环 ----------

    private static IReadOnlyList<CatalogMod> BuildEldenRing() => new List<CatalogMod>
    {
        GitHubMod("eldenring", "Mod Engine 2 加载器", "Mod Engine 2",
            "法环最常用的模组加载方式，支持替换规则文件与加载 DLL，离线使用。",
            new[] { "前置", "加载器" }, "https://github.com/soulsmods/ModEngine2",
            "soulsmods/ModEngine2", "modengine2", true),
        NexusMod("eldenring", "eldenring", "无缝联机", "Seamless Co-op",
            "和朋友一起在开放世界联机，无需入侵机制，安装前先看版本要求。", new[] { "联机", "玩法" }),
        NexusMod("eldenring", "eldenring", "法环重生", "Elden Ring Reforged",
            "大幅重做战斗、成长与探索的大型整合模组。", new[] { "大型内容", "玩法" })
    };

    // ---------- 巫师 3 ----------

    private static IReadOnlyList<CatalogMod> BuildWitcher3() => new List<CatalogMod>
    {
        NexusMod("witcher3", "witcher3", "脚本合并工具", "Script Merger",
            "合并多个模组修改过的脚本，解决冲突的必备工具。", new[] { "工具", "冲突" }, true),
        NexusMod("witcher3", "witcher3", "高清材质重制", "The Witcher 3 HD Reworked Project",
            "重制地表、建筑与物件贴图，画面细节提升明显。", new[] { "画质", "材质" }),
        NexusMod("witcher3", "witcher3", "友好 HUD", "Friendly HUD",
            "可自定义任务追踪、小地图与战斗提示，界面更顺手。", new[] { "界面", "HUD" }),
        NexusMod("witcher3", "witcher3", "战斗增强", "Better Combat Enhanced",
            "调整闪避、格挡与敌人进攻节奏，战斗更接近动作游戏。", new[] { "战斗", "玩法" }),
        NexusMod("witcher3", "witcher3", "自动涂油", "Auto Apply Oils",
            "遇敌自动使用对应剑油，省去反复打开背包。", new[] { "便利", "战斗" })
    };

    // ---------- 荒野大镖客 2 ----------

    private static IReadOnlyList<CatalogMod> BuildRdr2() => new List<CatalogMod>
    {
        NexusMod("rdr2", "reddeadredemption2", "Lenny 模组加载器", "Lenny's Mod Loader",
            "RDR2 最主流的模组加载器，大多数模组都通过它加载。", new[] { "前置", "加载器" }, true),
        NexusMod("rdr2", "reddeadredemption2", "WhyEm 服装包", "WhyEm's DLC",
            "新增大量服装、马匹与配件，单机模式外观扩展首选。", new[] { "外观", "服装" }),
        NexusMod("rdr2", "reddeadredemption2", "RDR2 修改器", "Red Dead Trainer",
            "单机调试与玩法扩展工具，可调整天气、通缉与生成物。", new[] { "工具", "调试" })
    };

    // ---------- 霍格沃茨之遗 ----------

    private static IReadOnlyList<CatalogMod> BuildHogwarts() => new List<CatalogMod>
    {
        GitHubMod("hogwarts", "UE4SS 模组加载器", "UE4SS",
            "虚幻引擎通用模组框架，霍格沃茨之遗、幻兽帕鲁等游戏的脚本模组都靠它。",
            new[] { "前置", "框架" }, "https://github.com/UE4SS-RE/RE-UE4SS",
            "UE4SS-RE/RE-UE4SS", "UE4SS", true),
        NexusMod("hogwarts", "hogwartslegacy", "Ascendio 飞行增强", "Ascendio",
            "提升飞行速度与手感，并解锁部分空中动作。", new[] { "玩法", "移动" })
    };

    // ---------- 骑马与砍杀 2：霸主 ----------

    private static IReadOnlyList<CatalogMod> BuildBannerlord() => new List<CatalogMod>
    {
        NexusMod("bannerlord", "mountandblade2bannerlord", "Harmony 前置", "Harmony",
            "绝大多数模组的代码补丁基础，必须第一个装。", new[] { "前置", "框架" }, true),
        NexusMod("bannerlord", "mountandblade2bannerlord", "ButterLib 前置", "ButterLib",
            "修复引擎问题并提供公共库，大型模组的前置。", new[] { "前置", "框架" }, true),
        NexusMod("bannerlord", "mountandblade2bannerlord", "UIExtenderEx 前置", "UIExtenderEx",
            "让模组可以安全地扩展界面，UI 类模组依赖它。", new[] { "前置", "界面" }, true),
        NexusMod("bannerlord", "mountandblade2bannerlord", "外交系统", "Diplomacy",
            "新增停战、结盟、宣战理由等外交玩法，战略层更完整。", new[] { "玩法", "战略" }),
        NexusMod("bannerlord", "mountandblade2bannerlord", "驻军增强", "Improved Garrisons",
            "自动招募、训练与巡逻，减少来回跑城镇的管理负担。", new[] { "玩法", "管理" })
    };

    // ---------- 群星 ----------

    private static IReadOnlyList<CatalogMod> BuildStellaris() => new List<CatalogMod>
    {
        new()
        {
            GameId = "stellaris", Name = "UI 大修", EnglishName = "UI Overhaul Dynamic",
            Description = "重排全部界面并支持超宽屏，几乎所有整合包都推荐先装。",
            Tags = new[] { "界面", "前置" }, Source = "Steam 创意工坊",
            Url = WorkshopPage(281990, "UI Overhaul Dynamic"), IsFramework = true
        },
        new()
        {
            GameId = "stellaris", Name = "巨型结构工程", EnglishName = "Gigastructural Engineering",
            Description = "新增大量巨型结构与终极工程，后期玩法扩展的代表模组。",
            Tags = new[] { "大型内容", "玩法" }, Source = "Steam 创意工坊",
            Url = WorkshopPage(281990, "Gigastructural Engineering")
        },
        new()
        {
            GameId = "stellaris", Name = "伦理与公民经典", EnglishName = "Ethics and Civics Classic",
            Description = "扩充思潮与公民传统，让帝国构筑更有差异化。",
            Tags = new[] { "玩法", "构筑" }, Source = "Steam 创意工坊",
            Url = WorkshopPage(281990, "Ethics and Civics Classic")
        }
    };

    // ---------- 钢铁雄心 4 ----------

    private static IReadOnlyList<CatalogMod> BuildHoi4() => new List<CatalogMod>
    {
        new()
        {
            GameId = "hoi4", Name = "Road to 56", EnglishName = "Road to 56",
            Description = "延长游戏时间线并扩展大量国家焦点树，最主流的玩法整合。",
            Tags = new[] { "大型内容", "焦点树" }, Source = "Steam 创意工坊",
            Url = WorkshopPage(394360, "Road to 56")
        },
        new()
        {
            GameId = "hoi4", Name = "Kaiserreich 帝国终结", EnglishName = "Kaiserreich",
            Description = "架空历史大型整合，重做世界观、国策与事件。",
            Tags = new[] { "大型内容", "架空" }, Source = "Steam 创意工坊",
            Url = WorkshopPage(394360, "Kaiserreich")
        },
        new()
        {
            GameId = "hoi4", Name = "玩家主导和平会议", EnglishName = "Player-Led Peace Conferences",
            Description = "战后和谈由玩家自己划分领土，避免 AI 乱分地。",
            Tags = new[] { "便利", "外交" }, Source = "Steam 创意工坊",
            Url = WorkshopPage(394360, "Player-Led Peace Conferences")
        },
        new()
        {
            GameId = "hoi4", Name = "Toolpack 工具包", EnglishName = "Toolpack",
            Description = "提供大量调试与剧本工具，做模组和测试时很实用。",
            Tags = new[] { "工具", "调试" }, Source = "Steam 创意工坊",
            Url = WorkshopPage(394360, "Toolpack")
        }
    };

    // ---------- 幻兽帕鲁 ----------

    private static IReadOnlyList<CatalogMod> BuildPalworld() => new List<CatalogMod>
    {
        GitHubMod("palworld", "UE4SS 模组加载器", "UE4SS",
            "帕鲁的脚本与蓝图模组都通过它加载，装模组的第一步。",
            new[] { "前置", "框架" }, "https://github.com/UE4SS-RE/RE-UE4SS",
            "UE4SS-RE/RE-UE4SS", "UE4SS", true),
        new CatalogMod
        {
            GameId = "palworld", Name = "帕鲁外观与模型", EnglishName = "Palworld Mods",
            Description = "Nexus 上的帕鲁模组合集入口，可按热门排序挑选。",
            Tags = new[] { "综合", "外观" }, Source = "Nexus Mods",
            Url = "https://www.nexusmods.com/palworld/mods/"
        }
    };

    // ---------- 英灵神殿 ----------

    private static IReadOnlyList<CatalogMod> BuildValheim() => new List<CatalogMod>
    {
        ThunderstoreMod("valheim", "BepInExPack 前置", "BepInExPack_Valheim",
            "英灵神殿模组的运行框架，先装它再把其它模组放进 BepInEx/plugins。",
            new[] { "前置", "框架" }, "BepInEx/BepInExPack_Valheim", true),
        ThunderstoreMod("valheim", "ValheimPlus 大型整合", "ValheimPlus",
            "老牌大型调整模组：建造、采集、耐力与界面都能改；使用前先确认支持当前游戏版本。",
            new[] { "大型内容", "配置" }, "ValheimPlus/ValheimPlus")
    };

    // ---------- 致命公司 ----------

    private static IReadOnlyList<CatalogMod> BuildLethalCompany() => new List<CatalogMod>
    {
        ThunderstoreMod("lethalcompany", "BepInExPack 前置", "BepInExPack",
            "致命公司模组的运行框架，几乎全部模组都依赖它。",
            new[] { "前置", "框架" }, "BepInEx/BepInExPack", true),
        ThunderstoreMod("lethalcompany", "LethalLib 模组库", "LethalLib",
            "大量模组依赖的公共库，新增物品、怪物与地图的模组常需要它。",
            new[] { "前置", "库" }, "Evaisa/LethalLib", true)
    };

    // ---------- 怪物猎人：世界 ----------

    private static IReadOnlyList<CatalogMod> BuildMonsterHunter() => new List<CatalogMod>
    {
        NexusMod("monsterhunter", "monsterhunterworld", "Stracker 加载器", "Stracker's Loader",
            "怪物猎人：世界模组的前置加载器，多数插件类模组都需要它。", new[] { "前置", "加载器" }, true),
        new CatalogMod
        {
            GameId = "monsterhunter", Name = "外观与武器模组", EnglishName = "Monster Hunter World Mods",
            Description = "Nexus 模组合集入口，按热门排序挑选武器、外观与任务模组。",
            Tags = new[] { "综合", "外观" }, Source = "Nexus Mods",
            Url = "https://www.nexusmods.com/monsterhunterworld/mods/"
        }
    };

    // ---------- SCUM 人渣 ----------

    private static CatalogMod ScumWorkshop(string name, string en, string description,
        string[] tags, string term) => new()
    {
        GameId = "scum", Name = name, EnglishName = en, Description = description,
        Tags = tags, Source = "Steam 创意工坊", Url = WorkshopPage(513710, term)
    };

    private static IReadOnlyList<CatalogMod> BuildScum() => new List<CatalogMod>
    {
        ScumWorkshop("载具与船只模组", "SCUM Vehicle Mods",
            "额外车辆、船只与载具性能调整，服务器装好后所有玩家进服即可用。",
            new[] { "载具" }, "vehicle"),
        ScumWorkshop("武器与装备模组", "SCUM Weapon Mods",
            "新增枪械、近战武器与配件，注意服务器与客户端版本要一致。",
            new[] { "武器" }, "weapon"),
        ScumWorkshop("地图与自定义区域", "SCUM Map Mods",
            "新地堡、据点、事件区域与地图玩法扩展，适合做长期服。",
            new[] { "地图" }, "map"),
        ScumWorkshop("物资与掉落调整", "SCUM Loot Mods",
            "调整物资刷新、掉落概率与商人库存，用来控制服务器经济节奏。",
            new[] { "玩法", "平衡" }, "loot"),
        ScumWorkshop("生物与难度调整", "SCUM Puppet Difficulty",
            "调节丧尸数量、血量、伤害与刷新频率，改硬核或养老都靠它。",
            new[] { "玩法", "平衡" }, "puppet"),
        ScumWorkshop("服务器管理工具", "SCUM Server Tools",
            "管理员指令、玩家管理与日志类模组，开服必备。",
            new[] { "工具" }, "server"),
        ScumWorkshop("界面与便利模组", "SCUM UI and QoL",
            "小地图、物品提示、快捷操作等改善体验的模组。",
            new[] { "界面", "便利" }, "ui"),
        ScumWorkshop("玩法模式扩展", "SCUM Gameplay Mods",
            "技能、建造、贸易与自定义规则类模组，按服务器玩法挑选。",
            new[] { "玩法" }, "gamemode"),
        new CatalogMod
        {
            GameId = "scum", Name = "CurseForge 模组页", EnglishName = "SCUM CurseForge",
            Description = "CurseForge 的 SCUM 专区，模组按分类整理，适合按用途慢慢翻。",
            Tags = new[] { "综合" }, Source = "CurseForge",
            Url = "https://www.curseforge.com/scum"
        }
    };
}
