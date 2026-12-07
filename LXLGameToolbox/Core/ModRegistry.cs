namespace LXLGameToolbox.Core;

/// <summary>一个 MOD 下载站点。</summary>
public sealed class ModSite
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string Url { get; init; }
    public string Tag { get; init; } = "";

    // 站点能力：按域名判断，供界面标明哪些站点能自动查版本 / 直接下载
    public bool CanCheckVersion => Url.Contains("modrinth.com") || Url.Contains("thunderstore.io")
                                   || Url.Contains("spacedock.info") || Url.Contains("mods.factorio.com")
                                   || Url.Contains("raftmodding.com");

    public bool CanDirectDownload => Url.Contains("modrinth.com") || Url.Contains("thunderstore.io")
                                     || Url.Contains("spacedock.info") || Url.Contains("raftmodding.com");

    public bool NeedsApiKey => Url.Contains("nexusmods.com") || Url.Contains("curseforge.com")
                               || Url.Contains("steamcommunity.com") || Url.Contains("mod.io");

    public bool OnlyWeb => !CanCheckVersion && !CanDirectDownload && !NeedsApiKey;

    /// <summary>按站点域名生成搜索地址，用于在没有公开接口的站点上打开搜索结果页。</summary>
    public string SearchUrl(string query)
    {
        var q = Uri.EscapeDataString(query ?? "");
        var url = Url;

        if (url.Contains("modrinth.com")) return "https://modrinth.com/mods?q=" + q;
        if (url.Contains("thunderstore.io")) return "https://thunderstore.io/?q=" + q;
        if (url.Contains("spacedock.info")) return "https://spacedock.info/search?query=" + q;
        if (url.Contains("mods.factorio.com")) return "https://mods.factorio.com/search?query=" + q;
        if (url.Contains("nexusmods.com")) return url.TrimEnd('/') + "/search/?gsearch=" + q;
        if (url.Contains("curseforge.com")) return url.TrimEnd('/') + "/search?search=" + q;
        if (url.Contains("steamcommunity.com"))
        {
            var app = url.IndexOf("/app/", StringComparison.OrdinalIgnoreCase);
            if (app >= 0)
            {
                var start = app + 5;
                var end = url.IndexOf('/', start);
                var appId = end > start ? url[start..end] : url[start..];
                return $"https://steamcommunity.com/workshop/browse/?appid={appId}&searchtext={q}";
            }

            return "https://steamcommunity.com/workshop/browse/?searchtext=" + q;
        }

        if (url.Contains("mod.io")) return "https://mod.io/search?q=" + q;
        if (url.Contains("moddb.com")) return "https://www.moddb.com/search?q=" + q;
        if (url.Contains("3dmgame.com")) return "https://mod.3dmgame.com/search/?keyword=" + q;
        if (url.Contains("gta5-mods.com")) return "https://www.gta5-mods.com/search/" + q;
        if (url.Contains("modthesims.info")) return "https://modthesims.info/search/?q=" + q;
        if (url.Contains("mcmod.cn")) return "https://search.mcmod.cn/s?key=" + q;
        if (url.Contains("raftmodding.com")) return "https://www.raftmodding.com/mods?search=" + q;
        if (url.Contains("7daystodiemods.com")) return "https://7daystodiemods.com/?s=" + q;
        if (url.Contains("loverslab.com")) return "https://www.loverslab.com/search/?q=" + q;
        if (url.Contains("umod.org")) return "https://umod.org/search?query=" + q;
        if (url.Contains("codefling.com")) return "https://codefling.com/search/?q=" + q;
        if (url.Contains("paradoxplaza")) return "https://mods.paradoxplaza.com/mods/search?query=" + q;

        return url;
    }
}

/// <summary>单个游戏的 MOD 专区：封面、简介与该游戏常用的 MOD 站点。</summary>
public sealed class GameModZone
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Subtitle { get; init; }
    public required string Description { get; init; }
    public string CoverAsset { get; init; } = "";
    public string ColorHex { get; init; } = "#2E7CF6";
    public string Glyph { get; init; } = "MOD";
    public string[] Tags { get; init; } = Array.Empty<string>();
    public string Tip { get; init; } = "";
    public IReadOnlyList<ModSite> Sites { get; init; } = Array.Empty<ModSite>();

    /// <summary>CurseForge 上的游戏全名，用于解析数字 gameId；留空表示该游戏不在 CurseForge。</summary>
    public string CurseForgeName { get; init; } = "";

    /// <summary>已知的 CurseForge 数字 gameId：自动同步来的游戏直接使用，不再按名称查找。</summary>
    public int CurseForgeGameId { get; init; }

    /// <summary>Nexus 的游戏域名（例如 sekiro）；留空表示只使用其它来源。</summary>
    public string NexusDomain { get; init; } = "";
}

/// <summary>安装 MOD 前必须先装的前置框架 / 工具。</summary>
public sealed class ModFramework
{
    public required string Name { get; init; }
    public required string Note { get; init; }
    public required string Url { get; init; }
    public string Tag { get; init; } = "前置";

    /// <summary>GitHub 仓库（owner/repo），填写后可从最新 Release 直接下载。</summary>
    public string GitHubRepo { get; init; } = "";

    /// <summary>Release 里优先挑选的资产名片段（有些仓库一次发布多个游戏的包）。</summary>
    public string GitHubAsset { get; init; } = "";

    /// <summary>Thunderstore 包（命名空间/包名），填写后可取最新版本直链直接下载。</summary>
    public string ThunderstorePackage { get; init; } = "";

    /// <summary>已知的官方直链文件地址。</summary>
    public string DirectUrl { get; init; } = "";

    /// <summary>直链地址末尾没有文件名时（例如下载接口只有一串 id）用它指定保存的压缩包名。</summary>
    public string DirectFileName { get; init; } = "";

    /// <summary>MOD 模式的启动程序（相对游戏安装目录），为空表示该游戏不需要特殊启动方式。</summary>
    public string LaunchExe { get; init; } = "";

    /// <summary>MOD 模式的启动参数，例如 SCUM 的 -nobattleye -fileopenlog。</summary>
    public string LaunchArgs { get; init; } = "";

    /// <summary>是否支持下载后自动解压安装到识别到的游戏目录。</summary>
    public bool AutoInstall { get; init; }

    /// <summary>安装到游戏目录下的哪个子目录（留空表示游戏根目录）。</summary>
    public string InstallSubDir { get; init; } = "";

    /// <summary>安装完成后出现在游戏目录里的标志文件 / 文件夹（相对游戏根目录），用于检查前置是否已装好。</summary>
    public string DetectPath { get; init; } = "";

    /// <summary>压缩包里官方安装程序的文件名；填了就下载后启动安装程序，而不是直接解压到游戏目录。</summary>
    public string InstallerFile { get; init; } = "";
}

/// <summary>我自己发布的 MOD / 插件，按 GitHub Release 提供下载与版本列表。</summary>
public sealed class MyMod
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    /// <summary>对应的游戏专区 Id。</summary>
    public required string GameId { get; init; }
    public required string Owner { get; init; }
    public required string Repo { get; init; }
    /// <summary>Release 资产名前缀，用于把版本和文件对应到这张卡片。</summary>
    public string AssetPrefix { get; init; } = "";
    public string Glyph { get; init; } = "MOD";
    public string ColorHex { get; init; } = "#CE422B";
    /// <summary>插件功能点，显示为卡片上的标签。</summary>
    public string[] Features { get; init; } = Array.Empty<string>();
    /// <summary>游戏内 / 控制台指令，格式为“指令|说明”。</summary>
    public string[] Commands { get; init; } = Array.Empty<string>();
}

/// <summary>MOD 专区的数据源：游戏专区卡片、综合站点、自制 MOD。</summary>
public static class ModRegistry
{
    public static IReadOnlyList<GameModZone> Games { get; } = new List<GameModZone>
    {
        new()
        {
            Id = "skyrim",
            Name = "上古卷轴 5：天际",
            Subtitle = "开放世界 RPG · 模组生态最老牌",
            Description = "从画质材质、人物美化到全新任务与剧情，天际的模组几乎能重做一个游戏。",
            CoverAsset = "skyrim.jpg",
            ColorHex = "#7C6CFF",
            Glyph = "SK",
            Tags = new[] { "SKSE", "MO2" },
            Tip = "绝大多数模组需要 SKSE 和 Mod Organizer 2；装之前先看模组的依赖和排序要求，避免坏档。",
            Sites = new List<ModSite>
            {
                new() { Name = "Nexus Mods", Description = "天际特别版模组主站，模组最全（需要注册账号）", Url = "https://www.nexusmods.com/skyrimspecialedition", Tag = "英文" },
                new() { Name = "Steam 创意工坊", Description = "天际特别版创意工坊，订阅后自动下载", Url = "https://steamcommunity.com/app/489830/workshop/", Tag = "Steam" },
                new() { Name = "3DM MOD 站", Description = "中文模组搬运与汉化整合，搜游戏名即可", Url = "https://mod.3dmgame.com", Tag = "中文" }
            }
        },
        new()
        {
            Id = "stardew",
            Name = "星露谷物语",
            Subtitle = "种田经营 · 轻量模组上手快",
            Description = "农场、钓鱼、挖矿加上各种便利模组，搭配 SMAPI 就能玩出完全不同的节奏。",
            CoverAsset = "stardew.jpg",
            ColorHex = "#F0A33C",
            Glyph = "SD",
            Tags = new[] { "SMAPI", "1.6" },
            Tip = "先装 SMAPI，再把模组丢进 Mods 文件夹；多数模组都支持中文，装完看一次 SMAPI 控制台有没有报错。",
            Sites = new List<ModSite>
            {
                new() { Name = "Nexus Mods", Description = "星露谷模组主站，更新与兼容信息最全", Url = "https://www.nexusmods.com/stardewvalley", Tag = "英文" },
                new() { Name = "SMAPI 官网", Description = "模组加载器本体，装模组的第一步", Url = "https://smapi.io", Tag = "前置" },
                new() { Name = "3DM MOD 站", Description = "中文模组与汉化补丁", Url = "https://mod.3dmgame.com", Tag = "中文" }
            }
        },
        new()
        {
            Id = "sims4",
            Name = "模拟人生 4",
            Subtitle = "生活模拟 · 自定义内容最丰富",
            Description = "发型、服装、家具、玩法脚本全都能改，社区每天都有新自定义内容。",
            CoverAsset = "sims4.jpg",
            ColorHex = "#4FC3D9",
            Glyph = "S4",
            Tags = new[] { "CC", "脚本模组" },
            Tip = "自定义内容（CC）直接放 Mods 文件夹；脚本模组要确认支持当前游戏版本，进游戏前先在设置里打开脚本模组。",
            Sites = new List<ModSite>
            {
                new() { Name = "Mod The Sims", Description = "老牌模拟人生社区，家具、发型、玩法都有", Url = "https://modthesims.info", Tag = "综合" },
                new() { Name = "CurseForge", Description = "模拟人生 4 模组区，支持一键安装", Url = "https://www.curseforge.com/sims4", Tag = "综合" },
                new() { Name = "Nexus Mods", Description = "模组与工具，适合找功能性模组", Url = "https://www.nexusmods.com/thesims4", Tag = "英文" },
                new() { Name = "WickedCC", Description = "邪恶包官方镜像站：官方收录的成人向动画、身体与服装", Url = "https://wicked.cc/", Tag = "成人" },
                new() { Name = "LoversLab", Description = "成人向模组社区主站，邪恶包动画与配套内容最全", Url = "https://www.loverslab.com/", Tag = "成人" }
            }
        },
        new()
        {
            Id = "gta5",
            Name = "GTA 5",
            Subtitle = "开放世界 · 车辆与画质模组大户",
            Description = "车辆、人物、地图、画质补丁都能装，单机玩法扩展非常多。",
            CoverAsset = "gta5.jpg",
            ColorHex = "#6FBF5A",
            Glyph = "GT",
            Tags = new[] { "车辆", "画质" },
            Tip = "模组只建议在单机模式使用，线上模式装模组有封号风险；装之前先备份原始文件。",
            Sites = new List<ModSite>
            {
                new() { Name = "GTA5-Mods", Description = "GTA 系列模组主站，车辆和脚本最全", Url = "https://www.gta5-mods.com", Tag = "综合" },
                new() { Name = "Nexus Mods", Description = "画质与少量玩法模组", Url = "https://www.nexusmods.com/gta5", Tag = "英文" }
            }
        },
        new()
        {
            Id = "cyberpunk",
            Name = "赛博朋克 2077",
            Subtitle = "次世代 RPG · 画面与玩法模组",
            Description = "画质、车辆、UI、玩法重做都有，装好前置框架后选择非常多。",
            CoverAsset = "cyberpunk.jpg",
            ColorHex = "#F2D22E",
            Glyph = "CP",
            Tags = new[] { "RED4ext", "CET" },
            Tip = "多数模组依赖 Cyber Engine Tweaks / RED4ext，按模组页面的前置说明逐个安装，别一次全塞进去。",
            Sites = new List<ModSite>
            {
                new() { Name = "Nexus Mods", Description = "2077 模组主站，前置与依赖写得很清楚", Url = "https://www.nexusmods.com/cyberpunk2077", Tag = "英文" },
                new() { Name = "3DM MOD 站", Description = "中文模组与整合包", Url = "https://mod.3dmgame.com", Tag = "中文" }
            }
        },
        new()
        {
            Id = "terraria",
            Name = "泰拉瑞亚",
            Subtitle = "2D 沙盒 · tModLoader 模组生态",
            Description = "用 tModLoader 加载大型内容模组，灾厄、瑟银等整合内容能玩上几百小时。",
            CoverAsset = "terraria.jpg",
            ColorHex = "#6CC24A",
            Glyph = "TR",
            Tags = new[] { "tModLoader", "灾厄" },
            Tip = "大型模组基本都要 tModLoader；先在 Steam 装好 tModLoader，再把模组放进 Mods 文件夹。",
            Sites = new List<ModSite>
            {
                new() { Name = "Steam 创意工坊", Description = "tModLoader 模组订阅后自动下载", Url = "https://steamcommunity.com/app/1281930/workshop/", Tag = "Steam" },
                new() { Name = "tModLoader", Description = "模组加载器本体与常见问题", Url = "https://www.tmodloader.net", Tag = "前置" },
                new() { Name = "3DM MOD 站", Description = "中文模组与存档", Url = "https://mod.3dmgame.com", Tag = "中文" }
            }
        },
        new()
        {
            Id = "factorio",
            Name = "异星工厂",
            Subtitle = "自动化工厂 · 官方模组门户",
            Description = "官方自带模组门户，几百个大型 overhaul 模组能彻底改写游戏流程。",
            CoverAsset = "factorio.jpg",
            ColorHex = "#F2994A",
            Glyph = "FT",
            Tags = new[] { "mod portal", "Space Age" },
            Tip = "游戏主菜单里就有「模组」入口，可以直接搜索安装；大型模组记得开新存档，别接在老存档上。",
            Sites = new List<ModSite>
            {
                new() { Name = "Factorio Mod Portal", Description = "官方模组门户，游戏内也能直接装", Url = "https://mods.factorio.com", Tag = "官方" }
            }
        },
        new()
        {
            Id = "cities",
            Name = "城市：天际线",
            Subtitle = "城市建造 · 资产与玩法模组",
            Description = "道路、建筑、地图、经济系统都能改，配合模组能把城市玩到极致。",
            CoverAsset = "cities.jpg",
            ColorHex = "#4A90D9",
            Glyph = "CS",
            Tags = new[] { "资产", "CSM" },
            Tip = "资产类模组注意内存占用；玩法模组之间容易冲突，一次加一两个，确认稳定再加。",
            Sites = new List<ModSite>
            {
                new() { Name = "Steam 创意工坊", Description = "订阅后自动下载，最方便的来源", Url = "https://steamcommunity.com/app/255710/workshop/", Tag = "Steam" },
                new() { Name = "Paradox Mods", Description = "官方模组平台，支持跨平台安装", Url = "https://mods.paradoxplaza.com", Tag = "官方" }
            }
        },
        new()
        {
            Id = "bg3",
            Name = "博德之门 3",
            Subtitle = "CRPG · 职业、UI 与剧情模组",
            Description = "新增职业、法术、UI 优化与队友扩展，配合模组管理器安装更稳。",
            CoverAsset = "bg3.jpg",
            ColorHex = "#C9A227",
            Glyph = "BG",
            Tags = new[] { "BG3MM", "脚本" },
            Tip = "建议用 BG3 Mod Manager 管理加载顺序；剧本类模组改动较大，装之前先备份存档。",
            Sites = new List<ModSite>
            {
                new() { Name = "Nexus Mods", Description = "职业、法术、UI、剧情模组主站", Url = "https://www.nexusmods.com/baldursgate3", Tag = "英文" },
                new() { Name = "BG3 Mod Manager", Description = "模组管理器，负责加载顺序与冲突", Url = "https://github.com/LaughingLeader/BG3ModManager", Tag = "工具" }
            }
        },
        new()
        {
            Id = "rust",
            Name = "Rust",
            Subtitle = "生存联机 · 服务器插件与模组",
            Description = "服务器插件能改采集倍率、传送、堆叠、击杀提示等玩法；下面也能直接下载工具箱收录的插件。",
            CoverAsset = "rust.jpg",
            ColorHex = "#CE422B",
            Glyph = "RU",
            Tags = new[] { "Oxide", "插件" },
            Tip = "插件是给服务器用的：放进 oxide/plugins 目录后由 Oxide 自动编译加载；改配置前先备份。",
            Sites = new List<ModSite>
            {
                new() { Name = "uMod", Description = "Oxide 插件主站，免费插件最多", Url = "https://umod.org/plugins", Tag = "综合" },
                new() { Name = "Codefling", Description = "Rust 插件与地图，付费精品较多", Url = "https://codefling.com", Tag = "综合" }
            }
        },
        new()
        {
            Id = "fallout4",
            Name = "辐射 4",
            Subtitle = "废土 RPG · 建造与人物模组",
            Description = "从定居点建造、人物美型到全新任务，辐射 4 的模组能把废土改造成完全不同的样子。",
            CoverAsset = "fallout4.jpg",
            ColorHex = "#8CBF6A",
            Glyph = "F4",
            Tags = new[] { "F4SE", "MO2" },
            Tip = "先装 F4SE 和 UFO4P；大型模组建议用 Mod Organizer 2 管理，一次只加一两个再进游戏确认。",
            Sites = new List<ModSite>
            {
                new() { Name = "Nexus Mods", Description = "辐射 4 模组主站，模组与前置最全", Url = "https://www.nexusmods.com/fallout4", Tag = "英文" },
                new() { Name = "Steam 创意工坊", Description = "创意工坊订阅后自动下载", Url = "https://steamcommunity.com/app/377160/workshop/", Tag = "Steam" },
                new() { Name = "3DM MOD 站", Description = "中文模组、汉化与整合包", Url = "https://mod.3dmgame.com", Tag = "中文" }
            }
        },
        new()
        {
            Id = "newvegas",
            Name = "辐射：新维加斯",
            Subtitle = "经典废土 RPG · 剧情模组天堂",
            Description = "新维加斯的模组社区一直在维护，画质、修复、任务与玩法扩展都非常成熟。",
            CoverAsset = "newvegas.jpg",
            ColorHex = "#D9A33C",
            Glyph = "NV",
            Tags = new[] { "xNVSE", "4GB" },
            Tip = "先装 xNVSE、JIP LN 与 4GB 补丁；装完用 LOOT 排序，任务类模组优先看冲突说明。",
            Sites = new List<ModSite>
            {
                new() { Name = "Nexus Mods", Description = "新维加斯模组主站，维护中的模组最集中", Url = "https://www.nexusmods.com/newvegas", Tag = "英文" },
                new() { Name = "3DM MOD 站", Description = "中文汉化与整合包", Url = "https://mod.3dmgame.com", Tag = "中文" }
            }
        },
        new()
        {
            Id = "starfield",
            Name = "星空",
            Subtitle = "太空 RPG · 界面与舰船模组",
            Description = "界面优化、舰船建造、画质与玩法扩展都在持续更新，配合 SFSE 使用。",
            CoverAsset = "starfield.jpg",
            ColorHex = "#3A7BD5",
            Glyph = "SF",
            Tags = new[] { "SFSE", "Creations" },
            Tip = "SFSE 需要与游戏版本匹配；官方 Creations 与 Nexus 都可以用，装之前先备份存档。",
            Sites = new List<ModSite>
            {
                new() { Name = "Nexus Mods", Description = "星空模组主站，界面与画质模组最多", Url = "https://www.nexusmods.com/starfield", Tag = "英文" }
            }
        },
        new()
        {
            Id = "eldenring",
            Name = "艾尔登法环",
            Subtitle = "魂系动作 RPG · 离线模组",
            Description = "画质、武器、敌人与大型整合模组都通过 Mod Engine 2 加载，单机离线使用。",
            CoverAsset = "eldenring.jpg",
            ColorHex = "#C9A227",
            Glyph = "ER",
            Tags = new[] { "ModEngine2", "离线" },
            Tip = "模组只在离线模式使用，联机（含无缝联机模组）前先确认不会触发反作弊；装之前备份存档。",
            Sites = new List<ModSite>
            {
                new() { Name = "Nexus Mods", Description = "法环模组主站，武器、外观与整合最全", Url = "https://www.nexusmods.com/eldenring", Tag = "英文" }
            }
        },
        new()
        {
            Id = "witcher3",
            Name = "巫师 3：狂猎",
            Subtitle = "开放世界 RPG · 画质与玩法模组",
            Description = "高清材质、界面优化、战斗调整与新任务模组都很成熟，次世代版也能用。",
            CoverAsset = "witcher3.jpg",
            ColorHex = "#C0392B",
            Glyph = "W3",
            Tags = new[] { "ScriptMerger", "次世代" },
            Tip = "多个模组改同一段脚本时用 Script Merger 合并；装之前先备份 scripts 与 mods 目录。",
            Sites = new List<ModSite>
            {
                new() { Name = "Nexus Mods", Description = "巫师 3 模组主站，画质与玩法模组最全", Url = "https://www.nexusmods.com/witcher3", Tag = "英文" }
            }
        },
        new()
        {
            Id = "rdr2",
            Name = "荒野大镖客 2",
            Subtitle = "西部开放世界 · 外观与玩法模组",
            Description = "服装、马匹、画面与单机玩法扩展都通过 Lenny's Mod Loader 加载。",
            CoverAsset = "rdr2.jpg",
            ColorHex = "#A93226",
            Glyph = "RD",
            Tags = new[] { "LML", "单机" },
            Tip = "只用 Lenny's Mod Loader 加载，线上模式不要装模组；装之前备份 update 与 x64 目录。",
            Sites = new List<ModSite>
            {
                new() { Name = "Nexus Mods", Description = "RDR2 模组主站，服装与玩法模组集中", Url = "https://www.nexusmods.com/reddeadredemption2", Tag = "英文" },
                new() { Name = "RDR2Mods", Description = "RDR2 社区模组站，工具与教程较多", Url = "https://www.rdr2mods.com", Tag = "社区" }
            }
        },
        new()
        {
            Id = "hogwarts",
            Name = "霍格沃茨之遗",
            Subtitle = "魔法开放世界 · UE4SS 模组",
            Description = "外观、飞行、玩法与画质模组通过 UE4SS 与 ~mods 目录加载。",
            CoverAsset = "hogwarts.jpg",
            ColorHex = "#7D5BA6",
            Glyph = "HL",
            Tags = new[] { "UE4SS", "~mods" },
            Tip = "Pak 类模组放进 Content\\Paks\\~mods；脚本类模组需要 UE4SS，装之前备份存档。",
            Sites = new List<ModSite>
            {
                new() { Name = "Nexus Mods", Description = "霍格沃茨之遗模组主站，外观与玩法模组集中", Url = "https://www.nexusmods.com/hogwartslegacy", Tag = "英文" }
            }
        },
        new()
        {
            Id = "bannerlord",
            Name = "骑马与砍杀 2：霸主",
            Subtitle = "中世纪战争 · 大型 overhaul 模组",
            Description = "外交、经济、兵种与地图模组非常多，配合 Harmony 等前置可以大幅改造战役。",
            CoverAsset = "bannerlord.jpg",
            ColorHex = "#8E6B3A",
            Glyph = "BL",
            Tags = new[] { "Harmony", "战役" },
            Tip = "Harmony / ButterLib / UIExtenderEx 是常见前置，按模组页面顺序安装并在启动器里勾选。",
            Sites = new List<ModSite>
            {
                new() { Name = "Nexus Mods", Description = "霸主模组主站，大型战役模组最全", Url = "https://www.nexusmods.com/mountandblade2bannerlord", Tag = "英文" },
                new() { Name = "Steam 创意工坊", Description = "创意工坊订阅后可自动更新", Url = "https://steamcommunity.com/app/261550/workshop/", Tag = "Steam" }
            }
        },
        new()
        {
            Id = "stellaris",
            Name = "群星",
            Subtitle = "太空大战略 · 创意工坊生态",
            Description = "界面、巨型结构、事件与种族模组都很多，订阅创意工坊后在启动器里启用。",
            CoverAsset = "stellaris.jpg",
            ColorHex = "#4A6FA5",
            Glyph = "ST",
            Tags = new[] { "创意工坊", "UI" },
            Tip = "模组在启动器的播放集里启用；大型模组之间容易冲突，先看作者写的兼容列表。",
            Sites = new List<ModSite>
            {
                new() { Name = "Steam 创意工坊", Description = "订阅后自动下载，最方便的来源", Url = "https://steamcommunity.com/app/281990/workshop/", Tag = "Steam" },
                new() { Name = "Paradox Mods", Description = "官方模组平台，支持跨平台订阅", Url = "https://mods.paradoxplaza.com", Tag = "官方" }
            }
        },
        new()
        {
            Id = "hoi4",
            Name = "钢铁雄心 4",
            Subtitle = "二战大战略 · 大型整合模组",
            Description = "Road to 56、Kaiserreich 等大型整合是游戏的主要玩法来源，创意工坊订阅即可。",
            CoverAsset = "hoi4.jpg",
            ColorHex = "#6B7A8F",
            Glyph = "HO",
            Tags = new[] { "创意工坊", "整合" },
            Tip = "大型整合不能和原版存档混用；在启动器播放集里只启用同一套模组，避免国策错乱。",
            Sites = new List<ModSite>
            {
                new() { Name = "Steam 创意工坊", Description = "订阅后自动下载与更新", Url = "https://steamcommunity.com/app/394360/workshop/", Tag = "Steam" },
                new() { Name = "Paradox Mods", Description = "官方模组平台，支持跨平台订阅", Url = "https://mods.paradoxplaza.com", Tag = "官方" }
            }
        },
        new()
        {
            Id = "palworld",
            Name = "幻兽帕鲁",
            Subtitle = "开放世界生存 · UE4SS 模组",
            Description = "帕鲁外观、玩法与界面模组通过 UE4SS 加载，也可以手动替换 Pak 文件。",
            CoverAsset = "palworld.jpg",
            ColorHex = "#4FB3A9",
            Glyph = "PW",
            Tags = new[] { "UE4SS", "Pak" },
            Tip = "脚本类模组需要 UE4SS；Pak 类放进 Pal\\Content\\Paks\\~mods，联机服务器需要双方一致。",
            Sites = new List<ModSite>
            {
                new() { Name = "Nexus Mods", Description = "帕鲁模组主站，外观与玩法模组集中", Url = "https://www.nexusmods.com/palworld", Tag = "英文" },
                new() { Name = "CurseForge", Description = "帕鲁模组与整合包，支持管理器安装", Url = "https://www.curseforge.com/palworld", Tag = "综合" }
            }
        },
        new()
        {
            Id = "valheim",
            Name = "英灵神殿",
            Subtitle = "维京生存 · BepInEx 模组生态",
            Description = "建造、采集、地图与玩法模组都通过 BepInEx 加载，Thunderstore 上更新最集中。",
            CoverAsset = "valheim.jpg",
            ColorHex = "#5D8AA8",
            Glyph = "VH",
            Tags = new[] { "BepInEx", "Thunderstore" },
            Tip = "先装 BepInExPack，再把模组放进 BepInEx\\plugins；联机服务器与客户端要装同一套模组。",
            Sites = new List<ModSite>
            {
                new() { Name = "Thunderstore", Description = "英灵神殿模组主站，更新与依赖最清楚", Url = "https://thunderstore.io/c/valheim/", Tag = "综合" },
                new() { Name = "Nexus Mods", Description = "模组与工具，适合找画质与建造模组", Url = "https://www.nexusmods.com/valheim", Tag = "英文" }
            }
        },
        new()
        {
            Id = "lethalcompany",
            Name = "致命公司",
            Subtitle = "多人合作恐怖 · Thunderstore 模组",
            Description = "模组几乎都在 Thunderstore：新怪物、新地图、语音与更多玩家都能装。",
            CoverAsset = "lethalcompany.jpg",
            ColorHex = "#C0392B",
            Glyph = "LC",
            Tags = new[] { "BepInEx", "联机" },
            Tip = "先装 BepInExPack，再用模组管理器装其它模组；联机时所有玩家要装相同的模组版本。",
            Sites = new List<ModSite>
            {
                new() { Name = "Thunderstore", Description = "致命公司模组主站，几乎所有模组都在这里", Url = "https://thunderstore.io/c/lethal-company/", Tag = "综合" }
            }
        },
        new()
        {
            Id = "monsterhunter",
            Name = "怪物猎人：世界",
            Subtitle = "动作狩猎 · 插件与外观模组",
            Description = "武器、外观、任务与便利插件都很多，Stracker's Loader 是常见前置。",
            CoverAsset = "monsterhunter.jpg",
            ColorHex = "#2E8B57",
            Glyph = "MH",
            Tags = new[] { "Stracker", "外观" },
            Tip = "装 Stracker's Loader 后再装依赖它的插件；联机时不要使用影响数值的模组，避免异常。",
            Sites = new List<ModSite>
            {
                new() { Name = "Nexus Mods", Description = "怪物猎人：世界模组主站，武器与外观最全", Url = "https://www.nexusmods.com/monsterhunterworld", Tag = "英文" }
            }
        }
    }.Concat(BuildMoreGames()).ToList();

    // ---------- 扩充的单机游戏专区（内置共 179 款） ----------
    // 我的世界不在此收录：工具箱里的 LXLPCL 启动器已完整提供。

    private static IEnumerable<GameModZone> BuildMoreGames() => new List<GameModZone>
    {
        Zone("sekiro", "只狼：影逝二度", "动作 · 高难度", "外观、难度与便利模组都有，多数通过 Mod Engine 2 加载。",
            "#8B1E1E", "SK", new[] { "Mod Engine 2", "外观" },
            "外观模组用 Mod Engine 2 加载；联机或改数值前先备份存档。",
            new[] { NexusSite("sekiro"), CfSite("sekiro") }, curseForge: "Sekiro: Shadows Die Twice", nexus: "sekiro"),
        Zone("nierautomata", "尼尔：机械纪元", "动作 RPG · 画质与外观", "高清材质、去雾、性能修复与 2B 外观模组比较集中。",
            "#A08C7D", "NA", new[] { "画质", "修复" },
            "画质模组通常用 Special K 或 FAR 加载；装之前确认模组对应版本。",
            new[] { NexusSite("nierautomata"), CfSite("nierautomata") }, curseForge: "NieR: Automata", nexus: "nierautomata"),
        Zone("dark3", "黑暗之魂 3", "魂系动作 · 大型整合", "武器、外观、Boss 与大型整合模组很活跃，Mod Engine 2 是常用加载器。",
            "#4A4A55", "DS", new[] { "Mod Engine 2", "整合" },
            "大型整合不要和原版存档混用；联机使用模组可能被反作弊限制。",
            new[] { NexusSite("darksouls3"), CfSite("darksouls3") }, curseForge: "Dark Souls III", nexus: "darksouls3"),
        Zone("darkremaster", "黑暗之魂：重制版", "魂系动作 · 高清重制", "画质、平衡与便利模组为主，部分需要 DSFix 类工具。",
            "#3E3E46", "DR", new[] { "画质", "便利" },
            "先备份存档；使用画质模组时关闭游戏内抗锯齿，避免冲突。",
            new[] { NexusSite("darksoulsremastered"), CfSite("darksoulsremastered") },
            curseForge: "Dark Souls: Remastered", nexus: "darksoulsremastered"),
        Zone("armoredcore6", "装甲核心 6", "机甲动作 · 外观与涂装", "机体涂装、贴花与界面模组较多，通过 Mod Engine 类工具加载。",
            "#6D7B8D", "AC", new[] { "涂装", "外观" },
            "联机对战不要使用影响判定的模组；涂装类一般只改客户端显示。",
            new[] { NexusSite("armoredcore6firesofrubicon") },
            curseForge: "ARMORED CORE VI FIRES OF RUBICON", nexus: "armoredcore6firesofrubicon"),
        Zone("divinity2", "神界：原罪 2", "回合制 RPG · 大型战役模组", "职业、技能、界面与全新战役模组都有，创意工坊与 Nexus 都能找到。",
            "#9B6B3F", "DO", new[] { "战役", "职业" },
            "大型战役模组要单独开档；模组之间容易冲突，按作者说明只启用同一套。",
            new[] { NexusSite("divinityoriginalsin2"), SteamSite(435150) },
            curseForge: "Divinity: Original Sin 2", nexus: "divinityoriginalsin2"),
        Zone("kingdomscome", "天国：拯救", "写实中世纪 RPG · 沉浸模组", "真实光照、界面、战斗与生活模拟模组比较集中。",
            "#7C6A4E", "KC", new[] { "沉浸", "画质" },
            "模组之间常改同一批脚本，装之前备份存档并检查兼容列表。",
            new[] { NexusSite("kingdomcomedeliverance"), CfSite("kingdomcomedeliverance") },
            curseForge: "Kingdom Come: Deliverance", nexus: "kingdomcomedeliverance"),
        Zone("kenshi", "剑士", "沙盒生存 · 大型世界改造", "地图、种族、装备与玩法模组很多，创意工坊订阅即可。",
            "#A07A4F", "KN", new[] { "沙盒", "创意工坊" },
            "大型模组需要新开档；地图类模组之间容易冲突，一次只加一套。",
            new[] { SteamSite(233860), NexusSite("kenshi") }, curseForge: "Kenshi", nexus: "kenshi"),
        Zone("rimworld", "环世界", "殖民地模拟 · 模组数量极多", "种族、科技、家具与剧情模组数不胜数，创意工坊一键订阅。",
            "#8B7355", "RW", new[] { "创意工坊", "大型模组" },
            "先装 Harmony 与 HugsLib 等前置；模组加载顺序影响很大，建议用 RimPy 排序。",
            new[] { SteamSite(294100), CfSite("rimworld") }, curseForge: "RimWorld"),
        Zone("oxygen", "缺氧", "殖民地模拟 · 物理与自动化", "新元素、设备、地图与界面模组较多，创意工坊订阅即可。",
            "#2F7FA8", "ON", new[] { "创意工坊", "设备" },
            "大型模组会改变世界生成，旧存档可能不兼容，开新档更稳。",
            new[] { SteamSite(457140), CfSite("oxygen-not-included") }, curseForge: "Oxygen Not Included"),
        Zone("satisfactory", "幸福工厂", "工厂建造 · 模组加载器", "产量、建筑、地图与便利模组通过 SML 加载，Ficsit.app 更新最全。",
            "#D98B2B", "SF", new[] { "SML", "工厂" },
            "先装 Satisfactory Mod Loader；联机时所有玩家要装同一套模组。",
            new[]
            {
                new ModSite { Name = "ficsit.app", Description = "幸福工厂模组主站，一键安装与更新", Url = "https://ficsit.app", Tag = "综合" },
                CfSite("satisfactory")
            },
            curseForge: "Satisfactory"),
        Zone("dyson", "戴森球计划", "太空工厂 · BepInEx 模组", "产量、星系、蓝图与便利模组通过 BepInEx 加载，Thunderstore 最集中。",
            "#3E6FB0", "DS", new[] { "BepInEx", "工厂" },
            "先装 BepInEx 框架，再把模组放进 BepInEx\\plugins；大型模组要开新档。",
            new[]
            {
                new ModSite { Name = "Thunderstore", Description = "戴森球计划模组主站", Url = "https://thunderstore.io/c/dyson-sphere-program/", Tag = "综合" },
                CfSite("dyson-sphere-program")
            },
            curseForge: "Dyson Sphere Program"),
        Zone("anno1800", "纪元 1800", "城市建造 · 大型经济模组", "产业链、人口、界面与地图模组很丰富，多数通过模组加载器安装。",
            "#4E7FA6", "AN", new[] { "建造", "经济" },
            "大型模组之间冲突较多；先看作者的兼容说明，装前备份存档。",
            new[] { NexusSite("anno1800"), CfSite("anno-1800") }, curseForge: "Anno 1800", nexus: "anno1800"),
        Zone("tropico6", "海岛大亨 6", "城市建造 · 剧情与建筑", "新建筑、法令、地图与剧情模组为主，创意工坊订阅即可。",
            "#C98C3A", "T6", new[] { "建造", "创意工坊" },
            "模组改的是同一份建筑数据，装多个同类模组前先确认兼容。",
            new[] { NexusSite("tropico6"), SteamSite(492720) }, curseForge: "Tropico 6", nexus: "tropico6"),
        Zone("twwh3", "全面战争：战锤 3", "奇幻战略 · 大型整合", "派系、兵种、地图与大型整合模组非常多，创意工坊订阅即用。",
            "#7A3E3E", "TW", new[] { "创意工坊", "整合" },
            "大型整合需要新开战役；多个整合同时启用容易崩溃，只选一套。",
            new[] { SteamSite(1142710), NexusSite("totalwarwarhammer3") },
            curseForge: "Total War: WARHAMMER III", nexus: "totalwarwarhammer3"),
        Zone("tw3k", "全面战争：三国", "历史战略 · 派系与兵种", "派系解锁、兵种、地图与平衡模组比较集中。",
            "#A8743F", "T3", new[] { "创意工坊", "派系" },
            "模组会改变战役平衡；联机对战前先确认双方启用同一套。",
            new[] { SteamSite(779340), NexusSite("totalwarthreekingdoms") },
            curseForge: "Total War: THREE KINGDOMS", nexus: "totalwarthreekingdoms"),
        Zone("ck3", "十字军之王 3", "大战略 · 大型 overhaul", "宗教、文化、地图与大型 overhaul 模组很多，创意工坊为主。",
            "#8A5A44", "CK", new[] { "创意工坊", "overhaul" },
            "大型模组不能和原版存档混用；加载顺序按作者说明排列。",
            new[] { SteamSite(1158310), CfSite("crusader-kings-iii") },
            curseForge: "Crusader Kings III", nexus: "crusaderkings3"),
        Zone("eu4", "欧陆风云 4", "大战略 · 大型整合", "地图、事件、任务树与大型整合模组长期活跃。",
            "#3F6E8C", "EU", new[] { "创意工坊", "整合" },
            "大型整合会改大量国策与事件，旧存档基本不能继续用。",
            new[] { SteamSite(236850), CfSite("europa-universalis-iv") }, curseForge: "Europa Universalis IV"),
        Zone("vic3", "维多利亚 3", "经济大战略 · overhaul 模组", "经济、法律、地图与大型 overhaul 模组正在快速增加。",
            "#6C5A7A", "V3", new[] { "创意工坊", "经济" },
            "大型模组会改变经济平衡；先用新档测试再投入长时间游玩。",
            new[] { SteamSite(529340), CfSite("victoria-3") }, curseForge: "Victoria 3"),
        Zone("civ6", "文明 6", "回合制策略 · 文明与地图", "新文明、地图、界面与平衡模组非常多，创意工坊订阅即用。",
            "#3E7FA0", "C6", new[] { "创意工坊", "文明" },
            "自定义文明模组之间容易冲突；联机时所有玩家需要相同模组。",
            new[] { SteamSite(289070), CfSite("sid-meiers-civilization-vi") },
            curseForge: "Sid Meier's Civilization VI"),
        Zone("civ5", "文明 5", "回合制策略 · 经典模组", "Brave New World 的大型模组与地图包依旧活跃。",
            "#4B7FA5", "C5", new[] { "创意工坊", "地图" },
            "先确认模组对应的是原版还是全资料片版本，否则会启动失败。",
            new[] { SteamSite(8930), CfSite("sid-meiers-civilization-v") },
            curseForge: "Sid Meier's Civilization V"),
        Zone("aoe2de", "帝国时代 2：决定版", "即时战略 · 战役与数据", "战役、地图、单位与界面模组很多，创意工坊订阅即可。",
            "#9A6B2F", "A2", new[] { "创意工坊", "战役" },
            "数据模组会影响联机同步，对战前确认双方版本与模组一致。",
            new[] { SteamSite(813780), CfSite("age-of-empires-ii-definitive-edition") },
            curseForge: "Age of Empires II: Definitive Edition"),
        Zone("aoe4", "帝国时代 4", "即时战略 · 地图与平衡", "地图、文明平衡与界面模组为主，创意工坊订阅。",
            "#8B7A3F", "A4", new[] { "创意工坊", "地图" },
            "排位对战不要装改动数据的模组；地图类模组通常只影响自定义局。",
            new[] { SteamSite(1466860), CfSite("age-of-empires-iv") }, curseForge: "Age of Empires IV"),
        Zone("coh3", "英雄连 3", "即时战术 · 单位与地图", "单位、阵营、地图与界面模组逐步增多。",
            "#6B6B55", "CH", new[] { "创意工坊", "单位" },
            "模组改单位数据会影响联机；单人战役使用最稳。",
            new[] { SteamSite(1677280), CfSite("company-of-heroes-3") }, curseForge: "Company of Heroes 3"),
        Zone("xcom2", "XCOM 2", "回合制战术 · 大型模组", "Long War 2 等大型模组与士兵外观模组长期活跃。",
            "#3F5F7F", "XC", new[] { "创意工坊", "大型模组" },
            "大型模组要开新战役；多个职业模组同时启用容易冲突。",
            new[] { SteamSite(268500), NexusSite("xcom2") }, curseForge: "XCOM 2", nexus: "xcom2"),
        Zone("battletech", "战斗机甲", "回合制战术 · ModTek 模组", "机甲、武器、地图与大型战役模组通过 ModTek 加载。",
            "#7A6A4A", "BT", new[] { "ModTek", "战役" },
            "先装 ModTek 与常用前置；模组加载失败时看 Mods 目录下的日志。",
            new[] { NexusSite("battletech"), CfSite("battletech") }, curseForge: "BATTLETECH", nexus: "battletech"),
        Zone("wasteland3", "废土 3", "回合制 RPG · 平衡与外观", "平衡、外观与便利模组为主，数量不大但更新稳定。",
            "#8B5A3C", "WL", new[] { "RPG", "平衡" },
            "模组之间改动重叠较少；装前备份存档即可。",
            new[] { NexusSite("wasteland3"), CfSite("wasteland-3") }, curseForge: "Wasteland 3", nexus: "wasteland3"),
        Zone("fallout3", "辐射 3", "废土 RPG · 大型整合", "画质、修复与大型整合模组很多，常用 FOSE 与脚本扩展。",
            "#7A7A55", "F3", new[] { "FOSE", "画质" },
            "大型整合需要新档；先装 FOSE 与对应补丁，避免启动崩溃。",
            new[] { NexusSite("fallout3"), CfSite("fallout-3") }, curseForge: "Fallout 3", nexus: "fallout3"),
        Zone("oblivion", "上古卷轴 4：湮灭", "开放世界 RPG · 经典模组", "画质、玩法与大型 overhaul 模组长期活跃。",
            "#6A8A5A", "OB", new[] { "OBSE", "overhaul" },
            "先装 OBSE 与前置库；大型模组要新开档，旧存档容易损坏。",
            new[] { NexusSite("oblivion"), CfSite("the-elder-scrolls-iv-oblivion") },
            curseForge: "The Elder Scrolls IV: Oblivion", nexus: "oblivion"),
        Zone("morrowind", "上古卷轴 3：晨风", "开放世界 RPG · 元老级模组", "画质、地图与大型剧情模组依旧在更新，MWSE 是常用脚本扩展。",
            "#8A7A5A", "MW", new[] { "MWSE", "画质" },
            "先装 MWSE 与 Morrowind Code Patch；大型模组建议用独立存档。",
            new[] { NexusSite("morrowind"), CfSite("the-elder-scrolls-iii-morrowind") },
            curseForge: "The Elder Scrolls III: Morrowind", nexus: "morrowind"),
        Zone("massEffectLE", "质量效应：传奇版", "科幻 RPG · 画质与便利", "高清材质、界面与便利模组为主，几部作品共用同一套工具。",
            "#3F6FA5", "ME", new[] { "画质", "便利" },
            "三部曲的模组目录不同，按作品分别安装；装前备份存档。",
            new[] { NexusSite("masseffectlegendaryedition") },
            curseForge: "Mass Effect Legendary Edition", nexus: "masseffectlegendaryedition"),
        Zone("dao", "龙腾世纪：起源", "CRPG · 大型剧情模组", "职业、剧情与画质模组长期活跃，需要 DAO Mod Manager 类工具。",
            "#7A5A4A", "DA", new[] { "剧情", "职业" },
            "大型剧情模组要新开档；模组用管理器安装并调整加载顺序。",
            new[] { NexusSite("dragonageorigins"), CfSite("dragon-age-origins") },
            curseForge: "Dragon Age: Origins", nexus: "dragonageorigins"),
        Zone("dragonsdogma", "龙之信条：黑暗觉者", "动作 RPG · 战斗与外观", "技能、平衡、外观与难度模组较多。",
            "#6A5A3F", "DD", new[] { "战斗", "外观" },
            "改数值的模组会影响联机随从体验；只改外观更安全。",
            new[] { NexusSite("dragonsdogma"), CfSite("dragons-dogma-dark-arisen") },
            curseForge: "Dragon's Dogma: Dark Arisen", nexus: "dragonsdogma"),
        Zone("witcher2", "巫师 2：国王刺客", "动作 RPG · 画质与玩法", "画质、平衡与便利模组为主，部分需要脚本合并工具。",
            "#8A5A3A", "W2", new[] { "画质", "平衡" },
            "多个模组改动同一脚本时要用合并工具；装前备份存档。",
            new[] { NexusSite("witcher2"), CfSite("the-witcher-2") },
            curseForge: "The Witcher 2: Assassins of Kings Enhanced Edition", nexus: "witcher2"),
        Zone("noita", "女巫", "魔法 roguelike · 创意工坊", "法术、魔杖、地图与玩法模组非常多，创意工坊订阅即可。",
            "#6A3F8A", "NO", new[] { "创意工坊", "法术" },
            "模组之间容易冲突；一次只加几个，出问题先禁用最近安装的。",
            new[] { SteamSite(881100), CfSite("noita") }, curseForge: "Noita"),
        Zone("starbound", "星界边境", "沙盒探索 · 创意工坊", "种族、飞船、武器与大型整合模组活跃，创意工坊为主。",
            "#3F7A7A", "SB", new[] { "创意工坊", "整合" },
            "大型整合要新开档；先装作者列出的前置模组。",
            new[] { SteamSite(211820), CfSite("starbound") }, curseForge: "Starbound"),
        Zone("corekeeper", "核心守护者", "沙盒冒险 · 创意工坊", "地图、装备与便利模组为主，更新频率较高。",
            "#4A8A6A", "CK", new[] { "创意工坊", "便利" },
            "存档共用度高，装模组前先备份世界文件。",
            new[] { SteamSite(1621690), CfSite("core-keeper") }, curseForge: "Core Keeper"),
        Zone("dontstarve", "饥荒：联机版", "生存冒险 · 创意工坊", "角色、道具、地图与玩法模组数量很多，订阅即用。",
            "#7A5A2F", "DS", new[] { "创意工坊", "生存" },
            "服务器模组需要客户端也安装对应模组；版本要一致。",
            new[] { SteamSite(322330), CfSite("dont-starve-together") }, curseForge: "Don't Starve Together"),
        Zone("projectzomboid", "僵尸毁灭工程", "硬核生存 · 创意工坊", "车辆、地图、武器与玩法模组非常多，创意工坊订阅。",
            "#6B6B3F", "PZ", new[] { "创意工坊", "生存" },
            "地图模组需要新开档；大量模组会拖慢加载，按需启用。",
            new[] { SteamSite(108600), CfSite("project-zomboid") }, curseForge: "Project Zomboid"),
        Zone("sevenDays", "七日杀", "丧尸生存 · 大型模组", "地图、武器、僵尸与大型 overhaul 模组很多，需要模组启动器。",
            "#7A3F3F", "7D", new[] { "大型模组", "生存" },
            "先装 7D2D Mod Launcher；大型模组要新开世界，联机双方一致。",
            new[]
            {
                NexusSite("7daystodie"), SteamSite(251570), CfSite("7-days-to-die"),
                new ModSite { Name = "7D2D Mods", Description = "七日杀专门模组站，overhaul 与汉化搬运较多", Url = "https://7daystodiemods.com", Tag = "综合" }
            }, curseForge: "7 Days to Die", nexus: "7daystodie"),
        Zone("theforest", "森林", "生存恐怖 · 建筑与地图", "建筑、武器与地图模组为主，部分需要模组加载器。",
            "#3F5A3F", "TF", new[] { "生存", "建筑" },
            "联机时所有玩家要装同一套模组，否则会不同步。",
            new[] { SteamSite(242760), CfSite("the-forest") }, curseForge: "The Forest"),
        Zone("forest2", "森林之子", "生存恐怖 · 建造与外观", "建筑、地图、外观与便利模组逐步增多。",
            "#4A6A5A", "F2", new[] { "建造", "外观" },
            "联机模组需要主机与客户端一致；装前备份存档。",
            new[] { SteamSite(1326470), CfSite("sons-of-the-forest") }, curseForge: "Sons of The Forest"),
        Zone("ark", "方舟：生存进化", "恐龙生存 · 模组地图", "新生物、地图、建筑与大型模组非常多，创意工坊订阅。",
            "#5A7A3F", "AR", new[] { "创意工坊", "地图" },
            "大型模组地图需要额外下载；服务器与客户端模组必须一致。",
            new[] { SteamSite(346110), CfSite("ark-survival-evolved") }, curseForge: "ARK: Survival Evolved"),
        Zone("arkascended", "方舟：生存飞升", "恐龙生存 · UE5 重制", "重制版模组生态正在成长，以地图、生物与画质为主。",
            "#4A6A3F", "AA", new[] { "地图", "生物" },
            "重制版对模组兼容要求更高；只装作者确认适配的版本。",
            new[] { SteamSite(2399830), CfSite("ark-survival-ascended") }, curseForge: "ARK: Survival Ascended"),
        Zone("conan", "流放者柯南", "生存建造 · 创意工坊", "建筑、装备、地图与玩法模组很多，创意工坊订阅。",
            "#7A5A4A", "CE", new[] { "创意工坊", "建造" },
            "服务器模组与客户端一致；大型模组会改数据库，装前备份。",
            new[] { SteamSite(440900), CfSite("conan-exiles") }, curseForge: "Conan Exiles"),
        Zone("dayz", "僵尸末日", "硬核生存 · 创意工坊", "武器、地图、车辆与硬核生存模组较多。",
            "#5A6A4A", "DZ", new[] { "创意工坊", "生存" },
            "服务器与客户端模组必须完全一致，包括版本号。",
            new[] { SteamSite(221100), CfSite("dayz") }, curseForge: "DayZ"),
        Zone("scum", "人渣", "生存射击 · 服务器模组", "武器、地图与服务器玩法模组为主。",
            "#6A5A3F", "SC", new[] { "生存", "服务器" },
            "联机服务器装模组，客户端通常不需要；注意服务器版本。",
            new[] { SteamSite(513710), CfSite("scum") }, curseForge: "SCUM"),
        Zone("vrising", "夜族崛起", "吸血鬼生存 · BepInEx 模组", "建筑、装备、技能与服务器模组通过 BepInEx 加载。",
            "#6A2F5A", "VR", new[] { "BepInEx", "服务器" },
            "先装 BepInExPack；服务器与客户端模组版本要一致。",
            new[]
            {
                new ModSite { Name = "Thunderstore", Description = "夜族崛起模组主站，依赖关系最清楚", Url = "https://thunderstore.io/c/v-rising/", Tag = "综合" },
                CfSite("v-rising")
            },
            curseForge: "V Rising"),
        Zone("enshrouded", "雾锁王国", "生存建造 · 模组初步", "建筑、地图与便利模组开始出现，以单人使用为主。",
            "#5A6A5A", "EN", new[] { "建造", "便利" },
            "联机使用模组前先确认服务器是否允许，避免被判定异常。",
            new[] { NexusSite("enshrouded"), CfSite("enshrouded") }, curseForge: "Enshrouded", nexus: "enshrouded"),
        Zone("grounded", "禁闭求生", "生存冒险 · 外观与便利", "外观、界面与便利模组为主，数量适中。",
            "#5A8A3F", "GR", new[] { "外观", "便利" },
            "联机时模组只影响客户端显示更安全；改数值类慎用。",
            new[] { NexusSite("grounded"), CfSite("grounded") }, curseForge: "Grounded", nexus: "grounded"),
        Zone("subnautica", "深海迷航", "水下生存 · QModManager", "地图、载具、物品与画质模组很多，通过 BepInEx / QModManager 加载。",
            "#2F6A9A", "SN", new[] { "BepInEx", "地图" },
            "先装 BepInEx 与 QModManager；大型模组需要新开档。",
            new[] { NexusSite("subnautica"), CfSite("subnautica") }, curseForge: "Subnautica", nexus: "subnautica"),
        Zone("subnauticaBZ", "深海迷航：零度之下", "水下生存 · 模组扩展", "载具、地图与便利模组为主，加载方式与初代类似。",
            "#2F7A9A", "SB", new[] { "BepInEx", "载具" },
            "先装加载框架；大型地图模组会覆盖原版区域，注意兼容。",
            new[] { NexusSite("subnauticabelowzero"), CfSite("subnautica-below-zero") },
            curseForge: "Subnautica: Below Zero", nexus: "subnauticabelowzero"),
        Zone("noMansSky", "无人深空", "太空探索 · 模组工具", "画质、建造、飞船与便利模组较多，多数通过 MBIN 工具修改。",
            "#6A4A9A", "NM", new[] { "画质", "建造" },
            "每次游戏大更新后模组都要等作者适配，更新前先禁用模组。",
            new[] { NexusSite("nomanssky"), CfSite("no-mans-sky") }, curseForge: "No Man's Sky", nexus: "nomanssky"),
        Zone("spaceEngineers", "太空工程师", "沙盒建造 · 创意工坊", "方块、脚本、地图与服务器模组非常多。",
            "#3F6A8A", "SE", new[] { "创意工坊", "脚本" },
            "脚本模组要在世界设置里允许脚本；服务器需单独配置。",
            new[] { SteamSite(244850), CfSite("space-engineers") }, curseForge: "Space Engineers"),
        Zone("astroneer", "异星探险家", "太空沙盒 · 创意工坊", "载具、地形与便利模组为主，创意工坊订阅。",
            "#3F8A8A", "AS", new[] { "创意工坊", "载具" },
            "联机使用模组需要双方一致；装前备份存档。",
            new[] { SteamSite(361420), CfSite("astroneer") }, curseForge: "Astroneer"),
        Zone("kerbal", "坎巴拉太空计划", "航天模拟 · 模组生态庞大", "部件、行星、真实气动与大型整合模组非常多。",
            "#3F5A6A", "KS", new[] { "部件", "大型模组" },
            "先装 ModuleManager 等前置；大型整合需要新存档并注意内存占用。",
            new[] { NexusSite("kerbalspaceprogram"), CfSite("kerbal-space-program") },
            curseForge: "Kerbal Space Program", nexus: "kerbalspaceprogram"),
        Zone("farming25", "模拟农场 25", "农业模拟 · 车辆与地图", "车辆、农具、地图与真实物理模组很多。",
            "#6A8A3F", "FS", new[] { "车辆", "地图" },
            "模组车辆需要对应游戏版本；从官方 ModHub 下载兼容性最好。",
            new[] { NexusSite("farmingsimulator25"), CfSite("farming-simulator-25") },
            curseForge: "Farming Simulator 25", nexus: "farmingsimulator25"),
        Zone("ets2", "欧洲卡车模拟 2", "模拟驾驶 · 创意工坊", "地图、卡车、涂装与真实物理模组非常多。",
            "#3F6A7A", "ET", new[] { "创意工坊", "地图" },
            "地图模组之间冲突较多，按作者要求的加载顺序排列。",
            new[] { SteamSite(227300), CfSite("euro-truck-simulator-2") }, curseForge: "Euro Truck Simulator 2"),
        Zone("ats", "美国卡车模拟", "模拟驾驶 · 创意工坊", "地图、卡车与涂装模组丰富，与欧卡生态相近。",
            "#6A5A3F", "AT", new[] { "创意工坊", "地图" },
            "地图模组之间容易冲突；更新游戏前先禁用模组。",
            new[] { SteamSite(270880), CfSite("american-truck-simulator") }, curseForge: "American Truck Simulator"),
        Zone("beamng", "BeamNG.drive", "物理驾驶 · 车辆与地图", "车辆、地图与物理参数模组较多，通过 mods 目录安装。",
            "#3F6A6A", "BN", new[] { "车辆", "物理" },
            "模组放进用户 mods 目录；车辆模组版本不匹配会导致报错。",
            new[] { CfSite("beamng-drive") }, curseForge: "BeamNG.drive"),
        Zone("assetto", "神力科莎", "拟真赛车 · 车辆与赛道", "车辆、赛道与画面模组极多，通常用 Content Manager 管理。",
            "#8A3F3F", "AC", new[] { "Content Manager", "车辆" },
            "先用 Content Manager 安装车辆与赛道；联机服务器会校验模组。",
            new[] { CfSite("assetto-corsa") }, curseForge: "Assetto Corsa"),
        Zone("l4d2", "求生之路 2", "合作射击 · 创意工坊", "地图、武器、角色与服务器模组非常多。",
            "#6A3F3F", "L4", new[] { "创意工坊", "地图" },
            "服务器模组需要客户端也订阅；地图模组要注意文件大小。",
            new[] { SteamSite(550), CfSite("left-4-dead-2") }, curseForge: "Left 4 Dead 2"),
        Zone("payday2", "收获日 2", "合作射击 · SuperBLT 模组", "武器、界面、地图与大型模组通过 SuperBLT 加载。",
            "#3F5A7A", "PD", new[] { "SuperBLT", "武器" },
            "先装 SuperBLT 与 BeardLib；联机时双方模组要一致。",
            new[] { SteamSite(218620), CfSite("payday-2") }, curseForge: "PAYDAY 2"),
        Zone("drg", "深岩银河", "合作射击 · mod.io", "外观、武器与便利模组通过游戏内 mod.io 订阅。",
            "#8A6A2F", "DG", new[] { "mod.io", "外观" },
            "模组通过游戏内 mod.io 订阅最稳；联机时只有外观模组对他人可见。",
            new[]
            {
                new ModSite { Name = "mod.io", Description = "深岩银河官方模组平台，游戏内可直接订阅", Url = "https://mod.io/g/drg", Tag = "官方" }
            },
            curseForge: "Deep Rock Galactic"),
        Zone("ror2", "雨中冒险 2", "roguelike 射击 · BepInEx 模组", "角色、道具与玩法模组非常多，Thunderstore 更新最全。",
            "#3F7A6A", "R2", new[] { "BepInEx", "角色" },
            "先用模组管理器装 BepInExPack；联机所有人要装同一套模组。",
            new[]
            {
                new ModSite { Name = "Thunderstore", Description = "雨中冒险 2 模组主站，支持一键安装", Url = "https://thunderstore.io/c/riskofrain2/", Tag = "综合" }
            },
            curseForge: "Risk of Rain 2"),
        Zone("deadcells", "死亡细胞", "动作 roguelike · 创意工坊", "武器、皮肤与玩法模组为主，创意工坊订阅。",
            "#8A3F5A", "DC", new[] { "创意工坊", "武器" },
            "模组会影响每次更新的兼容性；更新游戏前先禁用。",
            new[] { SteamSite(588650), CfSite("dead-cells") }, curseForge: "Dead Cells"),
        Zone("hollowknight", "空洞骑士", "银河恶魔城 · 模组 API", "随机化、新 Boss 与便利模组很多，通过 Modding API 加载。",
            "#2F4A6A", "HK", new[] { "Modding API", "随机化" },
            "先用 Lumafly 安装 Modding API；大型模组需要开新档。",
            new[] { NexusSite("hollowknight"), CfSite("hollow-knight") }, curseForge: "Hollow Knight", nexus: "hollowknight"),
        Zone("celeste", "蔚蓝", "平台跳跃 · Everest 模组", "新关卡、皮肤与玩法模组通过 Everest 加载。",
            "#8A3F6A", "CE", new[] { "Everest", "关卡" },
            "先装 Everest；不同版本的游戏需要对应版本的 Everest。",
            new[] { CfSite("celeste") }, curseForge: "Celeste"),
        Zone("graveyard", "守墓人", "模拟经营 · 创意工坊", "便利、平衡与外观模组为主。",
            "#5A5A3F", "GK", new[] { "创意工坊", "便利" },
            "模组改动游戏数据，更新前备份存档。",
            new[] { SteamSite(1121440), CfSite("graveyard-keeper") }, curseForge: "Graveyard Keeper"),
        Zone("portia", "波西亚时光", "模拟经营 · 创意工坊", "便利、外观与玩法模组为主，数量适中。",
            "#8A7A3F", "MP", new[] { "创意工坊", "便利" },
            "模组与游戏版本绑定较紧；更新前先禁用模组。",
            new[] { SteamSite(666140), CfSite("my-time-at-portia") }, curseForge: "My Time at Portia"),
        Zone("sandrock", "沙石镇时光", "模拟经营 · 创意工坊", "便利、建筑与外观模组逐步增多。",
            "#8A6A3F", "MS", new[] { "创意工坊", "建筑" },
            "联机合作时双方需要相同模组；装前备份存档。",
            new[] { SteamSite(1084600), CfSite("my-time-at-sandrock") }, curseForge: "My Time at Sandrock"),
        Zone("coralisland", "珊瑚岛", "海岛经营 · 模组初步", "便利、建筑与外观模组开始增加。",
            "#3F8A7A", "CI", new[] { "经营", "外观" },
            "游戏仍在更新，模组适配滞后时先禁用等待作者更新。",
            new[] { CfSite("coral-island") }, curseForge: "Coral Island"),
        Zone("sunhaven", "太阳港", "农场 RPG · 创意工坊", "便利、地图与玩法模组为主。",
            "#8A7A2F", "SH", new[] { "农场", "便利" },
            "模组会改存档数据，装前先备份。",
            new[] { CfSite("sun-haven") }, curseForge: "Sun Haven"),
        Zone("dinkum", "金垦小镇", "岛屿经营 · 模组初步", "便利、建筑与外观模组较少但更新稳定。",
            "#7A8A3F", "DK", new[] { "经营", "建筑" },
            "模组数量不多，优先用作者提供的安装说明。",
            new[] { CfSite("dinkum") }, curseForge: "Dinkum"),
        Zone("sims3", "模拟人生 3", "生活模拟 · 海量自定义内容", "发型、服装、家具与玩法模组数量惊人，Package 文件直接放入模组目录。",
            "#3F8A5A", "S3", new[] { "自定义内容", "家具" },
            "注意 Package 文件冲突检测；装前备份「模拟人生 3」文件夹。",
            new[] { NexusSite("thesims3"), CfSite("the-sims-3") }, curseForge: "The Sims 3", nexus: "thesims3"),
        Zone("planetcoaster", "过山车之星", "主题乐园 · 创意工坊", "建筑、设施与场景模组非常多，创意工坊订阅即用。",
            "#3F7A8A", "PC", new[] { "创意工坊", "建筑" },
            "大量模组会拖慢加载，按需订阅；更新前取消订阅不兼容项。",
            new[] { SteamSite(493340), CfSite("planet-coaster") }, curseForge: "Planet Coaster"),
        Zone("planetzoo", "动物园之星", "动物园经营 · 创意工坊", "动物、建筑与场景模组丰富。",
            "#3F8A5A", "PZ", new[] { "创意工坊", "建筑" },
            "模组动物需要对应版本；联机社区挑战前先确认允许模组。",
            new[] { SteamSite(703080), CfSite("planet-zoo") }, curseForge: "Planet Zoo"),
        Zone("tph", "双点医院", "医院经营 · 创意工坊", "房间、道具与关卡模组为主。",
            "#3F8A8A", "TP", new[] { "创意工坊", "经营" },
            "模组数量适中；更新游戏前先备份关卡进度。",
            new[] { SteamSite(535930), CfSite("two-point-hospital") }, curseForge: "Two Point Hospital"),
        Zone("northgard", "北境之地", "即时战略 · 创意工坊", "派系、地图与玩法模组为主。",
            "#3F6A6A", "NG", new[] { "创意工坊", "派系" },
            "联机对战前确认双方模组一致，避免不同步。",
            new[] { SteamSite(466560), CfSite("northgard") }, curseForge: "Northgard"),
        Zone("tab", "亿万僵尸", "生存 RTS · 地图与平衡", "地图、难度与平衡模组较多。",
            "#6A5A3F", "TB", new[] { "地图", "平衡" },
            "自定义地图放进对应目录；挑战模式使用模组前先备份存档。",
            new[] { CfSite("they-are-billions") }, curseForge: "They Are Billions"),
        Zone("aow4", "奇迹时代 4", "奇幻策略 · 创意工坊", "种族、派系、地图与大型模组逐步增多。",
            "#6A4A8A", "AW", new[] { "创意工坊", "种族" },
            "大型模组会改变战役平衡；只用同一套模组开档。",
            new[] { SteamSite(1669000), CfSite("age-of-wonders-4") }, curseForge: "Age of Wonders 4"),
        Zone("outward", "物质世界", "硬核 RPG · 模组工具", "平衡、地图与便利模组较多，部分通过 BepInEx 加载。",
            "#6A6A4A", "OW", new[] { "RPG", "平衡" },
            "联机模组需要双方一致；装前备份存档。",
            new[] { NexusSite("outward"), CfSite("outward") }, curseForge: "Outward", nexus: "outward"),
        Zone("greedfall", "贪婪之秋", "动作 RPG · 外观与便利", "外观、界面与便利模组为主。",
            "#7A5A3F", "GF", new[] { "外观", "便利" },
            "模组数量不多，按作者说明安装即可。",
            new[] { NexusSite("greedfall"), CfSite("greedfall") }, curseForge: "GreedFall", nexus: "greedfall"),
        Zone("pathfinderwrath", "开拓者：正义之怒", "CRPG · 大型职业模组", "职业、法术、平衡与大型模组很多，通过 Unity Mod Manager 加载。",
            "#7A4A4A", "PW", new[] { "UMM", "职业" },
            "先装 Unity Mod Manager；大型模组要新开档并注意加载顺序。",
            new[] { NexusSite("pathfinderwrathoftherighteous"), CfSite("pathfinder-wrath-of-the-righteous") },
            curseForge: "Pathfinder: Wrath of the Righteous", nexus: "pathfinderwrathoftherighteous"),
        Zone("pathfinderking", "开拓者：拥王者", "CRPG · 职业与平衡", "职业、平衡与便利模组较多，同样使用 Unity Mod Manager。",
            "#7A4A3F", "PK", new[] { "UMM", "职业" },
            "先装 Unity Mod Manager；模组版本要与游戏版本对应。",
            new[] { NexusSite("pathfinderkingmaker"), CfSite("pathfinder-kingmaker") },
            curseForge: "Pathfinder: Kingmaker", nexus: "pathfinderkingmaker"),
        Zone("solasta", "索拉斯塔", "回合制 CRPG · 自定义战役", "自定义战役、职业与规则模组较多。",
            "#5A6A8A", "SO", new[] { "战役", "职业" },
            "自定义战役需要在游戏内订阅；大型模组单独开档。",
            new[] { NexusSite("solasta"), CfSite("solasta-crown-of-the-magister") },
            curseForge: "Solasta: Crown of the Magister", nexus: "solasta"),
        Zone("mhrise", "怪物猎人：崛起", "动作狩猎 · REFramework", "外观、武器与便利插件通过 REFramework 加载。",
            "#3F8A5A", "MR", new[] { "REFramework", "外观" },
            "先装 REFramework；联机不要使用影响数值的模组。",
            new[] { NexusSite("monsterhunterrise"), CfSite("monster-hunter-rise") },
            curseForge: "Monster Hunter Rise", nexus: "monsterhunterrise"),
        Zone("mhwilds", "怪物猎人：荒野", "动作狩猎 · 新作模组", "新作模组正在增长，以外观与便利插件为主。",
            "#6A8A3F", "MW", new[] { "REFramework", "外观" },
            "先确认 REFramework 已适配当前版本；更新游戏后先禁用模组。",
            new[] { NexusSite("monsterhunterwilds"), CfSite("monster-hunter-wilds") },
            curseForge: "Monster Hunter Wilds", nexus: "monsterhunterwilds"),
        Zone("ff7remake", "最终幻想 7 重制版", "动作 RPG · 外观与界面", "角色外观、界面与便利模组较多。",
            "#3F5A8A", "FF", new[] { "外观", "界面" },
            "模组通过模组管理器安装；更新游戏前先禁用避免崩溃。",
            new[] { NexusSite("finalfantasy7remake"), CfSite("final-fantasy-vii-remake-intergrade") },
            curseForge: "FINAL FANTASY VII REMAKE INTERGRADE", nexus: "finalfantasy7remake"),
        Zone("persona5r", "女神异闻录 5 皇家版", "回合制 RPG · 外观与便利", "角色外观、界面与便利模组较多。",
            "#8A2F3F", "P5", new[] { "外观", "界面" },
            "模组数量适中，按作者说明安装即可。",
            new[] { NexusSite("persona5royal"), CfSite("persona-5-royal") },
            curseForge: "Persona 5 Royal", nexus: "persona5royal"),
        Zone("re4", "生化危机 4 重制版", "生存恐怖 · REFramework", "外观、武器与便利模组通过 REFramework 加载。",
            "#8A3F2F", "RE", new[] { "REFramework", "外观" },
            "先装 REFramework；联机或挑战模式不要使用改数值模组。",
            new[] { NexusSite("residentevil42023"), CfSite("resident-evil-4") },
            curseForge: "Resident Evil 4", nexus: "residentevil42023"),
        Zone("dmc5", "鬼泣 5", "动作 · 外观与玩法", "角色外观、武器与玩法模组较多。",
            "#8A2F2F", "DM", new[] { "外观", "武器" },
            "改动作与数值的模组可能影响评分；装前备份存档。",
            new[] { NexusSite("devilmaycry5"), CfSite("devil-may-cry-5") },
            curseForge: "Devil May Cry 5", nexus: "devilmaycry5"),
        Zone("godofwar", "战神", "动作冒险 · 外观与便利", "外观、界面与画质模组为主。",
            "#6A5A4A", "GW", new[] { "外观", "画质" },
            "模组数量适中；更新游戏前先禁用避免冲突。",
            new[] { NexusSite("godofwar"), CfSite("god-of-war") }, curseForge: "God of War", nexus: "godofwar"),
        Zone("horizon", "地平线：零之曙光", "开放世界动作 · 画质与便利", "画质、界面与便利模组为主。",
            "#8A5A3F", "HZ", new[] { "画质", "便利" },
            "模组与游戏版本绑定；更新前先禁用。",
            new[] { NexusSite("horizonzerodawn"), CfSite("horizon-zero-dawn") },
            curseForge: "Horizon Zero Dawn", nexus: "horizonzerodawn"),
        Zone("daysgone", "往日不再", "开放世界生存 · 画质与玩法", "画质、平衡与便利模组较多。",
            "#5A5A4A", "DG", new[] { "画质", "平衡" },
            "模组数量适中；装前备份存档。",
            new[] { NexusSite("daysgone"), CfSite("days-gone") }, curseForge: "Days Gone", nexus: "daysgone"),
        // ---------- 生存建造与热门新作 ----------
        Zone("raft", "木筏求生", "海上漂流生存 · 建造与多人", "建筑、船只、物品与多人玩法的模组较多，主要靠 RaftModLoader 加载。",
            "#2F7C8A", "RF", new[] { "生存", "建筑", "多人", "载具" },
            "装模组前先安装 RaftModLoader；联机时双方要装同一套模组。",
            new[] { RaftSite(), NexusSite("raft"), SteamSite(648800) }, nexus: "raft"),
        Zone("planetcrafter", "星球工匠", "外星地形改造 · 建造与便利", "建造、地形改造与便利类模组较多，通过 BepInEx 加载。",
            "#3F8A7A", "PC", new[] { "建造", "便利", "地图" },
            "先装 BepInEx；模组随游戏更新可能失效，更新后先禁用。",
            new[] { NexusSite("theplanetcrafter"), SteamSite(1284190) }, nexus: "theplanetcrafter"),
        Zone("greenhell", "绿色地狱", "硬核雨林生存 · 建造与玩法", "建筑、物品与生存平衡模组为主，多用创意工坊订阅。",
            "#3F7A3F", "GH", new[] { "生存", "建筑", "玩法" },
            "联机模组要双方一致；硬核模式慎用降低难度的模组。",
            new[] { SteamSite(815370) }),
        Zone("thelongdark", "漫漫长夜", "极寒生存 · 平衡与便利", "天气、生存平衡、界面与便利模组较多，通过 MelonLoader 加载。",
            "#4A6A8A", "TL", new[] { "生存", "平衡", "界面" },
            "先装 MelonLoader；模组可能影响成就，装前备份存档。",
            new[] { NexusSite("thelongdark"), SteamSite(305620) }, nexus: "thelongdark"),
        Zone("cities2", "城市：天际线 II", "城市建造 · 大型经济系统", "道路、分区、经济与画面模组较多，官方 Mods 平台与创意工坊都能订阅。",
            "#2F6A8A", "C2", new[] { "建造", "交通", "界面" },
            "大型模组可能影响存档兼容，升级前先备份城市存档。",
            new[] { CfSite("cities-skylines-2"), SteamSite(949230) }, curseForge: "Cities: Skylines II"),
        Zone("ghosts", "对马岛之魂", "开放世界动作 · 外观与画质", "外观、画质与拍照模组开始增多，部分通过专用加载器。",
            "#8A5A5A", "GO", new[] { "外观", "画质", "剧情" },
            "模组与游戏版本绑定，更新后先移除旧版模组。",
            new[] { NexusSite("ghostoftsushima"), SteamSite(2215430) }, nexus: "ghostoftsushima"),
        Zone("ff16", "最终幻想 16", "动作 RPG · 外观与画质", "角色外观、画质与照片模式模组为主。",
            "#4A4A8A", "F16", new[] { "外观", "画质", "界面" },
            "模组数量适中；更新游戏前先禁用避免崩溃。",
            new[] { NexusSite("finalfantasy16"), SteamSite(2515020) }, nexus: "finalfantasy16"),
        Zone("wolong", "卧龙：苍天陨落", "硬核动作 · 外观与玩法", "外观、武器与战斗平衡模组较多，部分需要专用加载器。",
            "#8A4A3F", "WL", new[] { "外观", "武器", "平衡" },
            "联机不要使用改数值模组；装前备份存档。",
            new[] { NexusSite("wolongfallendynasty"), SteamSite(1448440) }, nexus: "wolongfallendynasty"),
        Zone("godofwarragnarok", "战神：诸神黄昏", "动作冒险 · 外观与画质", "外观、画质与界面模组正在增加。",
            "#6A5A3F", "GR", new[] { "外观", "画质", "界面" },
            "模组与版本绑定，更新游戏前先禁用。",
            new[] { NexusSite("godofwarragnarok"), SteamSite(2322010) }, nexus: "godofwarragnarok"),
        Zone("lastofus", "最后生还者 第一部", "剧情冒险 · 画质与外观", "画质、性能修复与角色外观模组为主。",
            "#5A6A4A", "TLoU", new[] { "画质", "外观", "性能" },
            "部分模组依赖专用加载器；更新后先确认兼容。",
            new[] { NexusSite("thelastofuspart1"), SteamSite(1888930) }, nexus: "thelastofuspart1"),
        Zone("forzah5", "极限竞速：地平线 5", "开放世界竞速 · 车辆与涂装", "车辆、涂装、地图与画面模组很多，通过 mods 目录安装。",
            "#8A6A2F", "FH5", new[] { "载具", "外观", "画质" },
            "替换车辆与涂装前先备份；联机不要使用改性能模组。",
            new[] { NexusSite("forzahorizon5"), SteamSite(1551360) }, nexus: "forzahorizon5"),
        Zone("manorlords", "庄园领主", "中世纪城建 · 地图与玩法", "地图、建筑与玩法模组正在快速增加，通过专用模组加载器。",
            "#6A6A3F", "ML", new[] { "建造", "地图", "玩法" },
            "大型模组需要新开档；更新后先禁用再逐个启用。",
            new[] { NexusSite("manorlords"), CfSite("manor-lords"), SteamSite(1363080) },
            curseForge: "Manor Lords", nexus: "manorlords"),
        Zone("againstthestorm", "风暴之城", "策略城建 · 平衡与便利", "平衡、地图与界面模组较多，通过 BepInEx 加载。",
            "#3F6A6A", "AS", new[] { "平衡", "地图", "界面" },
            "先装 BepInEx；模组版本要与游戏版本对应。",
            new[] { NexusSite("againstthestorm"), CfSite("against-the-storm") },
            curseForge: "Against the Storm", nexus: "againstthestorm"),
        // ---------- 新收录：热门新作与独立游戏 ----------
        Zone("slaythespire", "杀戮尖塔", "卡牌 roguelike · 角色与卡牌模组", "新角色、卡牌、遗物与大型模组很多，通过 ModTheSpire / BaseMod 加载。",
            "#8A4A2F", "SS", new[] { "ModTheSpire", "卡牌" },
            "先装 ModTheSpire 与 BaseMod；大型角色模组要新开一局，勿与旧档混用。",
            new[] { NexusSite("slaythespire"), CfSite("slay-the-spire"), SteamSite(646570) },
            curseForge: "Slay the Spire", nexus: "slaythespire"),
        Zone("blackmythwukong", "黑神话：悟空", "动作 RPG · 外观与便利", "外观替换、画质、便利与 Boss 挑战模组增长很快。",
            "#8A6A3F", "BW", new[] { "外观", "画质", "便利" },
            "多数模组直接放进 b1\\Content\\Paks\\~mods；改数值模组先用新档测试。",
            new[] { NexusSite("blackmythwukong") }, nexus: "blackmythwukong"),
        Zone("helldivers2", "绝地潜兵 2", "合作射击 · 外观与音效", "外观、音效与界面模组为主，通过专用加载器安装。",
            "#5A5A2F", "HD", new[] { "外观", "音效", "界面" },
            "模组只影响本地显示；官方对改数值类模组态度严格，慎用。",
            new[] { NexusSite("helldivers2") }, nexus: "helldivers2"),
        Zone("eldenringnightreign", "艾尔登法环：黑夜君临", "多人合作动作 · 便利与平衡", "便利、平衡与界面模组开始出现，多数通过 Mod Engine 2 加载。",
            "#4A4A6A", "ER", new[] { "Mod Engine 2", "便利" },
            "联机使用模组可能被反作弊限制，建议只在离线或私人房间使用。",
            new[] { NexusSite("eldenringnightreign") }, nexus: "eldenringnightreign"),
        Zone("silksong", "空洞骑士：丝之歌", "银河恶魔城 · 随机化与便利", "随机化、皮肤与便利模组正在增加，加载方式与初代类似。",
            "#3F5A7A", "SS", new[] { "随机化", "皮肤" },
            "模组与游戏版本绑定较紧；更新游戏后先禁用等待作者适配。",
            new[] { NexusSite("hollowknightsilksong") }, nexus: "hollowknightsilksong"),
        Zone("hades", "哈迪斯", "动作 roguelike · 玩法扩展", "新武器形态、祝福与玩法模组较多，通过专用模组工具加载。",
            "#8A3F3F", "HD", new[] { "玩法", "武器" },
            "先装作者要求的加载工具；大型玩法模组建议新开存档。",
            new[] { NexusSite("hades") }, nexus: "hades"),
        Zone("hades2", "哈迪斯 2", "动作 roguelike · 新作模组", "武器、祝福与便利模组正在快速增长。",
            "#6A3F5A", "H2", new[] { "玩法", "便利" },
            "抢先体验期间更新频繁，模组失效时先禁用等更新。",
            new[] { NexusSite("hades2") }, nexus: "hades2"),
        Zone("warhammer40kspacemarine2", "战锤 40K：星际战士 2", "第三人称射击 · 外观与涂装", "盔甲涂装、武器外观与画质模组较多。",
            "#3F5A8A", "SM", new[] { "涂装", "外观" },
            "涂装类只改客户端显示；联机不要使用影响数值的模组。",
            new[] { NexusSite("warhammer40kspacemarine2") }, nexus: "warhammer40kspacemarine2"),
        Zone("stalker2", "潜行者 2：切尔诺贝利之心", "开放世界射击 · 平衡与画质", "平衡、画质、界面与生存向模组增长很快。",
            "#5A6A3F", "S2", new[] { "平衡", "画质", "生存" },
            "模组多放在 ~mods 目录；同一数据文件被多个模组改动时按作者要求排序。",
            new[] { NexusSite("stalker2heartofchornobyl") }, nexus: "stalker2heartofchornobyl"),
        Zone("dragonageveilguard", "龙腾世纪：影障守护者", "动作 RPG · 外观与画质", "角色外观、画质与照片模式模组为主。",
            "#7A4A5A", "DV", new[] { "外观", "画质" },
            "模组与游戏版本绑定；更新后先禁用再逐个启用排查。",
            new[] { NexusSite("dragonagetheveilguard") }, nexus: "dragonagetheveilguard"),
        Zone("warhammer40kdarktide", "战锤 40K：暗潮", "合作射击 · 便利与界面", "便利、界面与数值显示模组较多，通过 Darktide Mod Loader 加载。",
            "#4A5A3F", "DT", new[] { "Mod Loader", "界面" },
            "先装 Darktide Mod Loader 与 Mod Framework；联机只用官方允许的 QoL 模组。",
            new[] { NexusSite("warhammer40kdarktide") }, nexus: "warhammer40kdarktide"),
        Zone("warhammer40kroguetrader", "战锤 40K：行商浪人", "CRPG · 职业与便利", "职业、平衡与便利模组为主，通过 Unity Mod Manager 类工具加载。",
            "#6A4A3F", "RT", new[] { "CRPG", "职业" },
            "大型模组建议新开档；模组版本要与游戏版本对应。",
            new[] { NexusSite("warhammer40kroguetrader") }, nexus: "warhammer40kroguetrader"),
        Zone("riskofrainreturns", "雨中冒险：回归", "roguelike 射击 · BepInEx 模组", "角色、道具与便利模组通过 BepInEx 加载，Thunderstore 最集中。",
            "#3F6A5A", "RR", new[] { "BepInEx", "角色" },
            "推荐用 r2modman 一键安装；联机所有人要装同一套模组。",
            new[]
            {
                new ModSite { Name = "Thunderstore", Description = "雨中冒险：回归模组主站，支持一键安装", Url = "https://thunderstore.io/c/risk-of-rain-returns/", Tag = "综合" }
            }),
        Zone("nuclearoption", "核选项", "载具射击 · BepInEx 模组", "新载具、地图与玩法模组通过 BepInEx 加载。",
            "#8A7A2F", "NO", new[] { "BepInEx", "载具" },
            "推荐用 r2modman 安装；联机时双方模组要一致。",
            new[]
            {
                new ModSite { Name = "Thunderstore", Description = "核选项模组主站，支持一键安装", Url = "https://thunderstore.io/c/nuclear-option/", Tag = "综合" }
            }),
        Zone("contentwarning", "内容警告", "合作恐怖 · 玩法与地图", "地图、怪物与玩法模组很多，通过 BepInEx 加载。",
            "#5A5A6A", "CW", new[] { "BepInEx", "地图", "玩法" },
            "推荐用 r2modman 安装；联机所有人要装同一套模组，否则无法进房。",
            new[]
            {
                new ModSite { Name = "Thunderstore", Description = "内容警告模组主站，支持一键安装", Url = "https://thunderstore.io/c/content-warning/", Tag = "综合" }
            }),
        Zone("schedulei", "Schedule I", "模拟经营 · 玩法扩展", "新物品、地图与玩法模组增长很快，通过 BepInEx 加载。",
            "#3F7A5A", "S1", new[] { "BepInEx", "玩法" },
            "推荐用 r2modman 安装；抢先体验更新后先检查模组是否适配。",
            new[]
            {
                new ModSite { Name = "Thunderstore", Description = "Schedule I 模组主站，支持一键安装", Url = "https://thunderstore.io/c/schedule-i/", Tag = "综合" }
            }),
        Zone("peak", "PEAK", "合作攀爬 · 玩法与地图", "地图、难度与玩法模组很多，通过 BepInEx 加载。",
            "#4A8A6A", "PK", new[] { "BepInEx", "地图", "玩法" },
            "推荐用 r2modman 安装；联机所有人要装同一套模组。",
            new[]
            {
                new ModSite { Name = "Thunderstore", Description = "PEAK 模组主站，支持一键安装", Url = "https://thunderstore.io/c/peak/", Tag = "综合" }
            }),
        Zone("repoz", "R.E.P.O.", "合作恐怖 · 怪物与地图", "怪物、地图与玩法模组数量极多，通过 BepInEx 加载。",
            "#7A3F5A", "RE", new[] { "BepInEx", "怪物", "地图" },
            "推荐用 r2modman 安装；联机所有人要装同一套模组，否则同步会出问题。",
            new[]
            {
                new ModSite { Name = "Thunderstore", Description = "R.E.P.O. 模组主站，支持一键安装", Url = "https://thunderstore.io/c/repo/", Tag = "综合" }
            }),
        Zone("amongus", "我们之中", "聚会推理 · 玩法与皮肤", "新玩法、皮肤与地图模组为主，多通过 BepInEx 类加载器安装。",
            "#C94A3F", "AU", new[] { "BepInEx", "皮肤", "玩法" },
            "模组只建议用在私人房间；官方服务器使用模组可能被封禁。",
            new[] { CfSite("among-us") }, curseForge: "Among Us"),
        Zone("ultrakill", "ULTRAKILL", "复古射击 · 关卡与玩法", "自定义关卡、武器与玩法模组很多，通过 BepInEx 加载。",
            "#8A2F4A", "UK", new[] { "BepInEx", "关卡" },
            "推荐用 r2modman 安装；抢先体验更新后先禁用旧模组。",
            new[]
            {
                new ModSite { Name = "Thunderstore", Description = "ULTRAKILL 模组主站，支持一键安装", Url = "https://thunderstore.io/c/ultrakill/", Tag = "综合" }
            }),
        Zone("deltarune", "三角符文", "回合制 RPG · 汉化与玩法", "汉化补丁、皮肤与玩法模组为主，按作者说明直接替换文件。",
            "#3F4A8A", "DR", new[] { "汉化", "皮肤" },
            "替换文件类模组装前务必备份原文件；章节更新后需等待适配。",
            new[] { NexusSite("deltarune") }, nexus: "deltarune"),
        Zone("fallout76", "辐射 76", "开放世界生存 · 辅助与画质", "界面优化、画质与便利模组为主，多数需要手动安装到 Data 目录。",
            "#4A5A6A", "F7", new[] { "手动安装", "画质" },
            "模组放进 Data 文件夹，部分需要改 ini 开启加载；联机使用有封号风险。",
            new[] { NexusSite("fallout76") }, nexus: "fallout76"),
        Zone("residentevilvillage", "生化危机 8：村庄", "生存恐怖 · 外观与优化", "角色外观、武器与性能优化模组较多，多用 Fluffy 类管理器安装。",
            "#8A2F2F", "RV", new[] { "RE 引擎", "外观" },
            "用 Fluffy Mod Manager 之类的管理器安装 .rar 包；游戏大更新后先等模组适配。",
            new[] { NexusSite("residentevilvillage") }, nexus: "residentevilvillage"),
        Zone("re2remake", "生化危机 2：重制版", "生存恐怖 · 外观与优化", "RE 引擎重制版，外观替换、画质与便利模组丰富。",
            "#7A2F3F", "R2", new[] { "RE 引擎", "外观" },
            "推荐用 Fluffy Mod Manager 安装；替换资源前先备份原文件。",
            new[] { NexusSite("residentevil22019") }, nexus: "residentevil22019"),
        Zone("metroexodus", "地铁：离去", "第一人称射击 · 画质与平衡", "画质增强、武器与生存平衡模组为主。",
            "#5A6A4A", "ME", new[] { "画质", "平衡" },
            "模组版本要与游戏版本对应；增强版与原版模组不通用。",
            new[] { NexusSite("metroexodus") }, nexus: "metroexodus"),
        Zone("dyinglight", "消逝的光芒", "开放世界丧尸 · 玩法与画质", "武器、皮肤、配方与画质模组较多，创意工坊也有社区内容。",
            "#C4A13C", "DL", new[] { "玩法", "画质" },
            "替换源文件前先备份；联机房主与客人模组不一致可能同步异常。",
            new[] { NexusSite("dyinglight"), SteamSite(239140) }, nexus: "dyinglight"),
        Zone("dyinglight2", "消逝的光芒 2", "开放世界丧尸 · 玩法与画质", "武器外观、滑翔与跑酷手感优化模组较多。",
            "#B0912C", "D2", new[] { "玩法", "画质" },
            "大版本更新容易导致模组失效，更新游戏前先看模组页面的适配声明。",
            new[] { NexusSite("dyinglight2") }, nexus: "dyinglight2"),
        Zone("titanfall2", "泰坦陨落 2", "机甲射击 · Northstar 客户端", "官方服务器之外，Northstar 社区客户端带来完整的模组生态。",
            "#8A3F2F", "TF", new[] { "Northstar", "多人" },
            "先装 Northstar 客户端再装模组；只限社区服务器，官方服务器不加载模组。",
            new[]
            {
                NexusSite("titanfall2"),
                new ModSite { Name = "Northstar", Description = "社区客户端本体与文档，模组生态的核心", Url = "https://northstar.tf", Tag = "前置" }
            }, nexus: "titanfall2"),
        Zone("jedifallenorder", "星球大战 绝地：陨落的武士团", "动作冒险 · 外观与优化", "光剑颜色、服装外观与性能优化模组较多。",
            "#3F5A8A", "JO", new[] { "外观", "优化" },
            "模组多为 pak 替换，按作者说明放入对应目录，先备份原文件。",
            new[] { NexusSite("starwarsjedifallenorder") }, nexus: "starwarsjedifallenorder"),
        Zone("jedisurvivor", "星球大战 绝地：幸存者", "动作冒险 · 优化与外观", "Ultra+ 系列性能优化模组与光剑、外观模组很受欢迎。",
            "#2F5A7A", "JS", new[] { "Ultra+", "外观" },
            "先用 Ultra+ 类优化模组改善卡顿；外观模组配合 Outfit Manager 管理更方便。",
            new[] { NexusSite("starwarsjedisurvivor") }, nexus: "starwarsjedisurvivor"),
        Zone("atomicheart", "原子之心", "第一人称冒险 · 外观与画质", "外观、画质与少量玩法模组为主。",
            "#B03A2E", "AH", new[] { "外观", "画质" },
            "模组与游戏版本绑定，更新后失效先禁用排查。",
            new[] { NexusSite("atomicheart") }, nexus: "atomicheart"),
        Zone("medieval2", "中世纪 2：全面战争", "历史战略 · 老牌大型整合", "王国战役扩展、历史重构等大型整合模组非常成熟，模组寿命极长。",
            "#6A5A3F", "M2", new[] { "大型整合", "历史" },
            "大型整合要按说明安装到 mods 目录独立运行，勿与本体混装。",
            new[] { NexusSite("totalwarmedievalii"), SteamSite(4700) }, nexus: "totalwarmedievalii"),
        Zone("shogun2", "幕府将军 2：全面战争", "历史战略 · 兵种与平衡", "兵种美化、平衡与画质模组为主，创意工坊订阅即用。",
            "#4A6A5A", "SG", new[] { "平衡", "兵种" },
            "创意工坊订阅后注意模组加载顺序；大型平衡模组要新开局生效。",
            new[] { NexusSite("totalwarshogun2"), SteamSite(34330) }, nexus: "totalwarshogun2"),
        Zone("rome2", "罗马 2：全面战争", "历史战略 · 派系与平衡", "派系扩展、兵种与历史还原模组较多，Divide et Impera 等大型模组出名。",
            "#7A6A3F", "RM", new[] { "派系", "历史" },
            "大型模组需要专用加载器，按作者说明安装；版本敏感，更新前先看兼容声明。",
            new[] { NexusSite("totalwarrome2"), SteamSite(214950) }, nexus: "totalwarrome2"),
        Zone("attila", "阿提拉：全面战争", "历史战略 · 大型整合", "以 1212AD 为代表的大型美化与时代重构模组非常出名。",
            "#5A5A3F", "AT", new[] { "大型整合", "美化" },
            "大型整合对版本敏感，更新游戏前先确认模组兼容声明。",
            new[] { NexusSite("totalwarattila"), SteamSite(325610) }, nexus: "totalwarattila"),
        Zone("twwh2", "全面战争：战锤 2", "奇幻战略 · 派系与大型整合", "派系扩展、兵种与大型整合（SFO、Cataph 等）生态成熟，创意工坊订阅即用。",
            "#4A3F6A", "W2", new[] { "创意工坊", "大型整合" },
            "大型整合之间可能冲突，按作者推荐的加载顺序启用。",
            new[] { NexusSite("totalwarwarhammer2"), SteamSite(594570) }, nexus: "totalwarwarhammer2"),
        Zone("civ7", "文明 7", "回合制战略 · UI 与平衡", "UI 增强、平衡调整与文明扩展模组正在增长。",
            "#5A4A8A", "C7", new[] { "UI", "平衡" },
            "模组按说明放入对应目录；大版本更新后先禁用旧模组。",
            new[] { NexusSite("civilizationvii") }, nexus: "civilizationvii"),
        Zone("transportfever2", "狂热运输 2", "运输经营 · 载具与地图", "载具、地图与产业模组极多，创意工坊是主要来源。",
            "#3F7A6A", "TR", new[] { "创意工坊", "载具", "地图" },
            "订阅模组过多会影响加载速度；联机时同一地图的模组清单要一致。",
            new[] { NexusSite("transportfever2"), SteamSite(1066780) }, nexus: "transportfever2"),
        Zone("mysummercar", "我的夏季汽车", "硬核改装模拟 · MSCLoader", "新零件、车辆与便利模组非常多，通过 MSCLoader 加载。",
            "#C4713C", "MC", new[] { "MSCLoader", "改装" },
            "先装 MSCLoader，模组放进游戏目录的 Mods 文件夹；模组冲突会卡加载。",
            new[] { NexusSite("mysummercar"), SteamSite(516750) }, nexus: "mysummercar"),
        Zone("scrapmechanic", "废品机械师", "沙盒建造 · 创意工坊", "世界、机械与生存玩法内容主要来自创意工坊。",
            "#D98E2B", "SC", new[] { "创意工坊", "建造" },
            "订阅内容在创意工坊；多人联机要装同一套世界模组。",
            new[] { SteamSite(387990) }),
        Zone("garrysmod", "盖瑞模组", "沙盒游乐 · 创意工坊海量内容", "NPC、武器、地图、游戏模式应有尽有，创意工坊订阅即用。",
            "#3C5E8E", "GM", new[] { "创意工坊", "沙盒" },
            "内容基本全在创意工坊；部分 addon 需要额外内容包（CSS 等）支持。",
            new[] { SteamSite(4000) }),
        Zone("stateofdecay2", "腐烂国度 2", "丧尸生存 · 玩法与画质", "社区扩展、丧尸刷新与画质模组为主。",
            "#4A7A3F", "SD", new[] { "玩法", "画质" },
            "微软商店版与 Steam 版模组路径不同，注意对应版本。",
            new[] { NexusSite("stateofdecay2") }, nexus: "stateofdecay2"),
        Zone("farcry5", "孤岛惊魂 5", "开放世界射击 · 玩法与画质", "武器、画面与玩法调整模组为主。",
            "#7A8A3F", "FC", new[] { "玩法", "画质" },
            "模组按说明放入对应目录并启用；动模组前先备份存档。",
            new[] { NexusSite("farcry5") }, nexus: "farcry5"),
        Zone("dark2sotfs", "黑暗之魂 2：原罪学者", "魂系 ARPG · 平衡与外观", "平衡调整、外观与画质模组为主。",
            "#3F3F4A", "DS", new[] { "平衡", "外观" },
            "装模组前备份存档；联机使用模组可能被判定作弊，建议离线使用。",
            new[] { NexusSite("darksouls2") }, nexus: "darksouls2"),
        Zone("isaac", "以撒的结合：忏悔", "随机地牢 · 创意工坊模组海量", "新角色、道具、诅咒与大型内容模组极多，创意工坊订阅即用。",
            "#8A4A3F", "II", new[] { "创意工坊", "角色" },
            "订阅后进游戏自动加载；Epic 版与 Steam 版模组不通用。",
            new[] { SteamSite(250900) }),
        Zone("barotrauma", "潜渊症", "合作潜艇生存 · 玩法与内容", "新怪物、装备、船只与玩法模组很多，创意工坊订阅即用。",
            "#3F5E6E", "BT", new[] { "创意工坊", "联机" },
            "联机由主机决定模组清单，客人会自动同步；本地模组放 LocalMods 目录。",
            new[] { NexusSite("barotrauma"), SteamSite(602960) }, nexus: "barotrauma"),
        Zone("liesofp", "匹诺曹的谎言", "魂系 ARPG · 外观与平衡", "服装外观、平衡与优化模组为主。",
            "#2F4A5A", "LP", new[] { "外观", "平衡" },
            "大版本更新后模组可能失效，先禁用再逐个启用排查。",
            new[] { NexusSite("liesofp") }, nexus: "liesofp")
    };

    private static GameModZone Zone(string id, string name, string subtitle, string description,
        string color, string glyph, string[] tags, string tip, ModSite[] sites,
        string curseForge = "", string nexus = "", string cover = "") => new()
    {
        Id = id,
        Name = name,
        Subtitle = subtitle,
        Description = description,
        ColorHex = color,
        Glyph = glyph,
        Tags = tags,
        Tip = tip,
        Sites = sites,
        CurseForgeName = curseForge,
        NexusDomain = nexus,
        // 新游戏默认用「专区 Id.jpg」作为随包封面，文件不存在时界面自动回退到色块
        CoverAsset = cover.Length > 0 ? cover : id + ".jpg"
    };

    private static ModSite NexusSite(string domain) => new()
    {
        Name = "Nexus Mods",
        Description = "该游戏的模组主站，模组数量最多（需要注册账号）",
        Url = "https://www.nexusmods.com/" + domain,
        Tag = "英文"
    };

    private static ModSite CfSite(string slug) => new()
    {
        Name = "CurseForge",
        Description = "CurseForge 模组页，可用管理器一键安装",
        Url = "https://www.curseforge.com/" + slug,
        Tag = "综合"
    };

    private static ModSite SteamSite(int appId) => new()
    {
        Name = "Steam 创意工坊",
        Description = "创意工坊订阅后自动下载与更新",
        Url = $"https://steamcommunity.com/app/{appId}/workshop/",
        Tag = "Steam"
    };

    private static ModSite RaftSite() => new()
    {
        Name = "RaftModding",
        Description = "木筏求生官方模组站，300+ 模组，可直接下载 .rmod",
        Url = "https://www.raftmodding.com/mods",
        Tag = "直连下载"
    };

    // ---------- 前置框架（装 MOD 前先装） ----------

    private static readonly Dictionary<string, IReadOnlyList<ModFramework>> Frameworks =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["scum"] = new[]
            {
                new ModFramework
                {
                    Name = "UE4SS（SCUM 脚本加载器）",
                    Note = "SCUM 客户端脚本 MOD 的前置，自动解压到 SCUM\\Binaries\\Win64，MOD 放 ue4ss\\Mods 下。",
                    Url = "https://scum-mod.com/ue4ss",
                    DirectUrl = "https://scum-mod.com/api/ue4ss-download/cmsbk4qev0002ol27k509kqp6",
                    DirectFileName = "UE4SS_SCUM-Clean.zip",
                    AutoInstall = true,
                    InstallSubDir = "SCUM/Binaries/Win64",
                    DetectPath = "SCUM/Binaries/Win64/ue4ss/UE4SS.dll",
                    LaunchExe = "SCUM/Binaries/Win64/SCUM.exe",
                    LaunchArgs = "-nobattleye -fileopenlog"
                }
            },
            ["skyrim"] = new[]
            {
                new ModFramework { Name = "SKSE", Note = "天际脚本扩展，绝大多数插件的前置。", Url = "https://skse.silverlock.org", DetectPath = "skse64_loader.exe" },
                new ModFramework { Name = "Address Library for SKSE", Note = "让 SKSE 插件在游戏更新后继续可用。", Url = "https://www.nexusmods.com/skyrimspecialedition/mods/32444" },
                new ModFramework { Name = "Mod Organizer 2", Note = "模组管理器，负责安装、排序与冲突处理。", Url = "https://www.nexusmods.com/skyrimspecialedition/mods/6194", GitHubRepo = "ModOrganizer2/modorganizer", GitHubAsset = ".exe" }
            },
            ["stardew"] = new[]
            {
                new ModFramework { Name = "SMAPI", Note = "星露谷模组 API，所有模组的前置。", Url = "https://smapi.io", GitHubRepo = "Pathoschild/SMAPI", GitHubAsset = "installer.zip", AutoInstall = true, InstallerFile = "install on Windows.bat", DetectPath = "StardewModdingAPI.exe" },
                new ModFramework { Name = "Content Patcher", Note = "大部分内容类模组的前置。", Url = "https://www.nexusmods.com/stardewvalley/mods/1915" }
            },
            ["fallout4"] = new[]
            {
                new ModFramework { Name = "F4SE", Note = "辐射 4 脚本扩展。", Url = "https://f4se.silverlock.org", DetectPath = "f4se_loader.exe" },
                new ModFramework { Name = "Address Library for F4SE", Note = "脚本插件的地址库前置。", Url = "https://www.nexusmods.com/fallout4/mods/47327" }
            },
            ["newvegas"] = new[]
            {
                new ModFramework { Name = "NVSE", Note = "新维加斯脚本扩展。", Url = "https://github.com/xNVSE/NVSE/releases", GitHubRepo = "xNVSE/NVSE", DetectPath = "nvse_loader.exe" },
                new ModFramework { Name = "JIP LN NVSE", Note = "大量玩法模组的前置插件。", Url = "https://www.nexusmods.com/newvegas/mods/58277" }
            },
            ["starfield"] = new[]
            {
                new ModFramework { Name = "SFSE", Note = "星空脚本扩展。", Url = "https://sfse.silverlock.org", DetectPath = "sfse_loader.exe" }
            },
            ["bg3"] = new[]
            {
                new ModFramework { Name = "BG3 Mod Manager", Note = "博德之门 3 模组管理器，负责加载与排序。", Url = "https://github.com/LaughingLeader-DnD/BG3ModManager/releases" },
                new ModFramework { Name = "Native Mod Loader", Note = "部分原生插件的前置。", Url = "https://www.nexusmods.com/baldursgate3/mods/944" }
            },
            ["terraria"] = new[]
            {
                new ModFramework { Name = "tModLoader", Note = "泰拉瑞亚模组加载器，Steam 上免费安装。", Url = "https://store.steampowered.com/app/1281930/tModLoader/" }
            },
            ["gta5"] = new[]
            {
                new ModFramework { Name = "ScriptHookV", Note = "脚本与修改器类模组的加载器。", Url = "http://www.dev-c.com/gtav/scripthookv/", DetectPath = "ScriptHookV.dll" },
                new ModFramework { Name = "OpenIV", Note = "编辑游戏文件与安装替换类模组。", Url = "https://openiv.com" }
            },
            ["cyberpunk"] = new[]
            {
                new ModFramework { Name = "Cyber Engine Tweaks", Note = "控制台与脚本模组的前置。", Url = "https://github.com/maximegmd/CyberEngineTweaks/releases", GitHubRepo = "maximegmd/CyberEngineTweaks", AutoInstall = true, DetectPath = "bin\\x64\\plugins\\cyber_engine_tweaks" },
                new ModFramework { Name = "RED4ext", Note = "RED4 脚本扩展，许多插件依赖。", Url = "https://github.com/WopsS/RED4ext/releases", GitHubRepo = "WopsS/RED4ext", GitHubAsset = "red4ext-1", AutoInstall = true, DetectPath = "red4ext.dll" },
                new ModFramework { Name = "ArchiveXL", Note = "归档类模组的加载前置。", Url = "https://github.com/psiberx/cp2077-archive-xl/releases", GitHubRepo = "psiberx/cp2077-archive-xl", AutoInstall = true }
            },
            ["eldenring"] = new[]
            {
                new ModFramework { Name = "Mod Engine 2", Note = "大多数法环模组的加载器。", Url = "https://github.com/soulsmods/ModEngine2/releases", GitHubRepo = "soulsmods/ModEngine2", AutoInstall = true, DetectPath = "modengine2_launcher.exe" }
            },
            ["witcher3"] = new[]
            {
                new ModFramework { Name = "Script Merger", Note = "多个模组改动同一脚本时用于合并。", Url = "https://www.nexusmods.com/witcher3/mods/484" }
            },
            ["palworld"] = new[]
            {
                new ModFramework { Name = "UE4SS", Note = "帕鲁脚本类模组的前置。", Url = "https://github.com/UE4SS-RE/RE-UE4SS/releases", GitHubRepo = "UE4SS-RE/RE-UE4SS", GitHubAsset = "UE4SS_v", AutoInstall = true, InstallSubDir = "Pal\\Binaries\\Win64", DetectPath = "Pal\\Binaries\\Win64\\UE4SS.dll" }
            },
            ["valheim"] = new[]
            {
                new ModFramework { Name = "BepInExPack", Note = "英灵神殿模组加载框架。", Url = "https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/", ThunderstorePackage = "denikson/BepInExPack_Valheim", AutoInstall = true, DetectPath = "BepInEx" }
            },
            ["lethalcompany"] = new[]
            {
                new ModFramework { Name = "BepInExPack", Note = "致命公司所有模组的前置。", Url = "https://thunderstore.io/c/lethal-company/p/BepInEx/BepInExPack/", ThunderstorePackage = "BepInEx/BepInExPack", AutoInstall = true, DetectPath = "BepInEx" }
            },
            ["monsterhunter"] = new[]
            {
                new ModFramework { Name = "Stracker's Loader", Note = "怪物猎人：世界插件的前置加载器。", Url = "https://www.nexusmods.com/monsterhunterworld/mods/1982" }
            },
            ["bannerlord"] = new[]
            {
                new ModFramework { Name = "Harmony", Note = "霸主模组常用的补丁库。", Url = "https://www.nexusmods.com/mountandblade2bannerlord/mods/2006" },
                new ModFramework { Name = "ButterLib", Note = "多数大型模组的共同前置。", Url = "https://www.nexusmods.com/mountandblade2bannerlord/mods/2018" },
                new ModFramework { Name = "UIExtenderEx", Note = "界面类模组的前置。", Url = "https://www.nexusmods.com/mountandblade2bannerlord/mods/2102" }
            },
            ["rimworld"] = new[]
            {
                new ModFramework { Name = "Harmony", Note = "绝大多数模组的前置补丁库。", Url = "https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077" },
                new ModFramework { Name = "HugsLib", Note = "很多大型模组的共同前置。", Url = "https://steamcommunity.com/sharedfiles/filedetails/?id=818773962" }
            },
            ["satisfactory"] = new[]
            {
                new ModFramework { Name = "Satisfactory Mod Loader", Note = "幸福工厂模组加载器。", Url = "https://ficsit.app" }
            },
            ["dyson"] = new[]
            {
                new ModFramework { Name = "BepInEx", Note = "戴森球计划模组加载框架。", Url = "https://thunderstore.io/c/dyson-sphere-program/p/BepInEx/BepInExPack/", ThunderstorePackage = "BepInEx/BepInExPack", AutoInstall = true, DetectPath = "BepInEx" }
            },
            ["vrising"] = new[]
            {
                new ModFramework { Name = "BepInExPack", Note = "夜族崛起模组加载框架。", Url = "https://thunderstore.io/c/v-rising/p/BepInEx/BepInExPack_V_Rising/", ThunderstorePackage = "BepInEx/BepInExPack_V_Rising", AutoInstall = true, DetectPath = "BepInEx" }
            },
            ["subnautica"] = new[]
            {
                new ModFramework { Name = "BepInEx + QModManager", Note = "深海迷航模组的加载框架。", Url = "https://www.nexusmods.com/subnautica/mods/1262" }
            },
            ["subnauticaBZ"] = new[]
            {
                new ModFramework { Name = "BepInEx + QModManager", Note = "零度之下模组的加载框架。", Url = "https://www.nexusmods.com/subnauticabelowzero/mods/374" }
            },
            ["hollowknight"] = new[]
            {
                new ModFramework { Name = "Lumafly / Modding API", Note = "空洞骑士模组管理器与 API。", Url = "https://github.com/TheMulhima/Lumafly/releases", GitHubRepo = "TheMulhima/Lumafly" }
            },
            ["celeste"] = new[]
            {
                new ModFramework { Name = "Everest", Note = "蔚蓝模组框架。", Url = "https://everestapi.github.io" }
            },
            ["payday2"] = new[]
            {
                new ModFramework { Name = "SuperBLT", Note = "收获日 2 的模组加载框架。", Url = "https://superblt.znix.xyz" }
            },
            ["battletech"] = new[]
            {
                new ModFramework { Name = "ModTek", Note = "战斗机甲模组加载框架。", Url = "https://github.com/BattletechModders/ModTek/releases", GitHubRepo = "BattletechModders/ModTek", DetectPath = "Mods\\ModTek" }
            },
            ["pathfinderwrath"] = new[]
            {
                new ModFramework { Name = "Unity Mod Manager", Note = "开拓者模组的加载与管理工具。", Url = "https://www.nexusmods.com/site/mods/21" }
            },
            ["pathfinderking"] = new[]
            {
                new ModFramework { Name = "Unity Mod Manager", Note = "开拓者模组的加载与管理工具。", Url = "https://www.nexusmods.com/site/mods/21" }
            },
            ["mhrise"] = new[]
            {
                new ModFramework { Name = "REFramework", Note = "怪物猎人崛起的插件框架。", Url = "https://github.com/praydog/REFramework/releases", GitHubRepo = "praydog/REFramework", GitHubAsset = "MHRISE", AutoInstall = true, DetectPath = "dinput8.dll" }
            },
            ["mhwilds"] = new[]
            {
                new ModFramework { Name = "REFramework", Note = "怪物猎人荒野的插件框架。", Url = "https://github.com/praydog/REFramework/releases", GitHubRepo = "praydog/REFramework", GitHubAsset = "MHWILDS", AutoInstall = true, DetectPath = "dinput8.dll" }
            },
            ["re4"] = new[]
            {
                new ModFramework { Name = "REFramework", Note = "生化危机 4 重制版的插件框架。", Url = "https://github.com/praydog/REFramework/releases", GitHubRepo = "praydog/REFramework", GitHubAsset = "RE4", AutoInstall = true, DetectPath = "dinput8.dll" }
            },
            ["assetto"] = new[]
            {
                new ModFramework { Name = "Content Manager", Note = "神力科莎车辆与赛道的安装管理器。", Url = "https://acstuff.ru/app/" }
            },
            ["sevenDays"] = new[]
            {
                new ModFramework { Name = "7D2D Mod Launcher", Note = "七日杀模组安装与切换工具。", Url = "https://7d2dmodlauncher.org" }
            },
            ["raft"] = new[]
            {
                new ModFramework { Name = "RaftModLoader", Note = "木筏求生模组加载器，大多数木筏模组的前置。", Url = "https://www.raftmodding.com", DetectPath = "RaftModLoader" }
            },
            ["planetcrafter"] = new[]
            {
                new ModFramework { Name = "BepInEx", Note = "星球工匠模组加载框架。", Url = "https://github.com/BepInEx/BepInEx/releases", GitHubRepo = "BepInEx/BepInEx", GitHubAsset = "BepInEx_win_x64", AutoInstall = true, DetectPath = "BepInEx" }
            },
            ["againstthestorm"] = new[]
            {
                new ModFramework { Name = "BepInEx", Note = "风暴之城模组加载框架。", Url = "https://github.com/BepInEx/BepInEx/releases", GitHubRepo = "BepInEx/BepInEx", GitHubAsset = "BepInEx_win_x64", AutoInstall = true, DetectPath = "BepInEx" }
            },
            ["thelongdark"] = new[]
            {
                new ModFramework { Name = "MelonLoader", Note = "漫漫长夜模组加载框架，模组兼容性依赖新版。", Url = "https://melonwiki.xyz", DetectPath = "MelonLoader" }
            }
        };

    /// <summary>该游戏安装 MOD 前必须准备的前置框架；没有收录时返回空列表。</summary>
    public static IReadOnlyList<ModFramework> FrameworksFor(string gameId) =>
        Frameworks.TryGetValue(gameId, out var list) ? list : Array.Empty<ModFramework>();

    /// <summary>不针对单个游戏的综合 MOD 站点（只保留仍在高频更新的活跃站点）。</summary>
    public static IReadOnlyList<ModSite> Sites { get; } = new List<ModSite>
    {
        new() { Name = "Nexus Mods", Description = "全球最大的单机模组站，几乎覆盖所有 3A 单机游戏（需注册）", Url = "https://www.nexusmods.com", Tag = "综合" },
        new() { Name = "CurseForge", Description = "模组与整合包平台，支持一键安装与管理", Url = "https://www.curseforge.com", Tag = "综合" },
        new() { Name = "Steam 创意工坊", Description = "带创意工坊的游戏可直接订阅安装", Url = "https://steamcommunity.com/workshop/", Tag = "Steam" },
        new() { Name = "3DM MOD 站", Description = "中文模组搬运、汉化与整合包", Url = "https://mod.3dmgame.com", Tag = "中文" },
        new() { Name = "mod.io", Description = "跨平台模组服务，不少独立游戏内置它", Url = "https://mod.io", Tag = "跨平台" },
        new() { Name = "Thunderstore", Description = "Lethal Company、雨中冒险 2 等游戏的模组平台", Url = "https://thunderstore.io", Tag = "综合" }
    };

    /// <summary>我自己制作的 MOD / 插件，按游戏分类，每个插件一张卡片、独立版本。</summary>
    public static IReadOnlyList<MyMod> MyMods { get; } = new List<MyMod>
    {
        new()
        {
            Id = "aisurvivors",
            Name = "AI Survivors",
            Description = "让服务器自己“长出”敌人：AI 小队会拆家、进攻玩家基地，难度、速度和野外生成概率都能调。",
            GameId = "rust",
            Owner = "louxiaole",
            Repo = "RustPlugins",
            AssetPrefix = "AISurvivors",
            Glyph = "AI",
            ColorHex = "#CE422B",
            Features = new[] { "AI 小队", "拆家事件", "难度倍率", "野外生成", "重写寻路" },
            Commands = new[]
            {
                "/ais invade [人数]|立即组织 AI 小队进攻随机玩家基地",
                "/ais invadestop|取消所有正在进行的进攻",
                "/ais event on / off|开关自动拆家事件",
                "/ais wild <0~1>|设置野外随机生成概率",
                "/ais move <米/秒>|设置 AI 移动速度",
                "/ais help|查看完整指令列表"
            }
        },
        new()
        {
            Id = "teleportsystem",
            Name = "Teleport System",
            Description = "玩家传送与防卡死工具：传送点创建、命名、删除，卡住自救，载具一键修复。",
            GameId = "rust",
            Owner = "louxiaole",
            Repo = "RustPlugins",
            AssetPrefix = "TeleportSystem",
            Glyph = "TP",
            ColorHex = "#4A90D9",
            Features = new[] { "传送点", "防卡死", "载具修复", "死亡传送" },
            Commands = new[]
            {
                "/tp|打开传送界面",
                "/tpname|给当前位置命名传送点",
                "/tpc|创建传送点",
                "/tpd|删除传送点",
                "/stuck|卡住时自救脱困",
                "/unstuck|解除卡死状态",
                "/fixvehicle|修复载具",
                "tp.listall|列出全部传送点（控制台）",
                "tp.reload|重载插件配置"
            }
        },
        new()
        {
            Id = "stackmultiplier",
            Name = "Stack Multiplier",
            Description = "自定义物品堆叠倍率，支持 Oxide / Carbon，改完实时生效，不用重启服务器。",
            GameId = "rust",
            Owner = "louxiaole",
            Repo = "RustPlugins",
            AssetPrefix = "StackMultiplier",
            Glyph = "ST",
            ColorHex = "#6FBF5A",
            Features = new[] { "堆叠倍率", "实时调整", "Oxide / Carbon" },
            Commands = new[]
            {
                "/stack|查看当前堆叠倍率",
                "/stackinfo|显示详细堆叠信息",
                "/stackhelp|查看指令帮助",
                "stackmultiplier.set <倍率>|设置堆叠倍率（控制台）",
                "stackmultiplier.toggle|开关堆叠倍率",
                "stackmultiplier.status|查看运行状态",
                "stackmultiplier.reload|重载配置"
            }
        },
        new()
        {
            Id = "resourcegathermultiplier",
            Name = "Resource Gather Multiplier",
            Description = "采集与战利品倍率：资源、战利品、商人战利品分别设置，适合调整服务器经济节奏。",
            GameId = "rust",
            Owner = "louxiaole",
            Repo = "RustPlugins",
            AssetPrefix = "ResourceGatherMultiplier",
            Glyph = "RG",
            ColorHex = "#F2994A",
            Features = new[] { "采集倍率", "战利品倍率", "商人倍率" },
            Commands = new[]
            {
                "/gather|查看当前采集倍率",
                "/loot|查看战利品倍率",
                "/gatherinfo|显示详细倍率设置",
                "/gatherhelp|查看指令帮助",
                "gathermultiplier.resource <倍率>|设置资源采集倍率",
                "gathermultiplier.loot <倍率>|设置战利品倍率",
                "gathermultiplier.merchantloot <倍率>|设置商人战利品倍率",
                "gathermultiplier.toggle|开关倍率",
                "gathermultiplier.status|查看状态",
                "gathermultiplier.reload|重载配置"
            }
        },
        new()
        {
            Id = "killfeed",
            Name = "Kill Feed",
            Description = "击杀提示增强：显示击杀者、武器与距离，并可按规则广播到全服。",
            GameId = "rust",
            Owner = "louxiaole",
            Repo = "RustPlugins",
            AssetPrefix = "KillFeed",
            Glyph = "KF",
            ColorHex = "#C9A227",
            Features = new[] { "击杀提示", "武器信息", "服务器广播" },
            Commands = new[]
            {
                "/killfeed|查看击杀提示设置",
                "/killfeed on / off|开关击杀提示",
                "/help4|查看指令帮助",
                "killfeed.toggle|开关插件",
                "killfeed.status|查看状态",
                "killfeed.reload|重载配置"
            }
        },
        new()
        {
            Id = "keycarddetector",
            Name = "Keycard Detector",
            Description = "钥匙卡雷达：检测附近的刷卡点并提示方向与距离，范围和刷新间隔都能调。",
            GameId = "rust",
            Owner = "louxiaole",
            Repo = "RustPlugins",
            AssetPrefix = "KeycardDetector",
            Glyph = "KD",
            ColorHex = "#4FC3D9",
            Features = new[] { "卡片检测", "方向距离", "范围可调" },
            Commands = new[]
            {
                "/carddetect（/cd）|开关卡片检测",
                "/cardtest（/cdtest）|测试当前检测范围",
                "/help3|查看指令帮助",
                "carddetector.range <米>|设置检测范围",
                "carddetector.interval <秒>|设置检测间隔",
                "carddetector.status|查看状态",
                "carddetector.reload|重载配置"
            }
        }
    };

    // ---------- CurseForge 自动同步补充的游戏 ----------

    private static readonly List<GameModZone> Synced = new();
    private static readonly object SyncedSync = new();

    /// <summary>全部专区：内置 119 款 + CurseForge 自动同步补充的游戏。</summary>
    public static IReadOnlyList<GameModZone> AllGames
    {
        get
        {
            lock (SyncedSync) return Games.Concat(Synced).ToList();
        }
    }

    /// <summary>把 CurseForge 上的游戏补进专区列表；重复时不添加。</summary>
    public static bool AddSyncedGame(GameModZone game)
    {
        lock (SyncedSync)
        {
            if (Synced.Any(item => item.Id == game.Id)) return false;
            if (Games.Any(item => item.CurseForgeName.Length > 0 &&
                                  string.Equals(item.CurseForgeName, game.CurseForgeName,
                                      StringComparison.OrdinalIgnoreCase))) return false;
            Synced.Add(game);
            return true;
        }
    }

    /// <summary>用 CurseForge 返回的游戏信息创建一个可直接浏览的专区。</summary>
    public static GameModZone CreateSyncedGame(int cfGameId, string name, string slug)
    {
        var glyph = string.IsNullOrWhiteSpace(name) ? "CF" : name[..Math.Min(2, name.Length)].ToUpperInvariant();
        var url = slug.Length > 0 ? "https://www.curseforge.com/" + slug : "https://www.curseforge.com";

        return new GameModZone
        {
            Id = "cf-" + cfGameId,
            Name = name,
            Subtitle = "CurseForge 自动同步",
            Description = "从 CurseForge 自动补充的游戏：填好 API Key 后可分页浏览该游戏的全部 MOD。",
            ColorHex = "#F16436",
            Glyph = glyph,
            Tags = new[] { "CurseForge", "自动同步" },
            Tip = "该游戏由 CurseForge 自动收录；配置 API Key 后可在工具内分页浏览并直接下载。",
            CurseForgeName = name,
            CurseForgeGameId = cfGameId,
            Sites = new List<ModSite>
            {
                new() { Name = "CurseForge", Description = "该游戏的 CurseForge 模组页", Url = url, Tag = "综合" }
            }
        };
    }

    public static GameModZone? FindGame(string id)
    {
        var builtin = Games.FirstOrDefault(game => game.Id == id);
        if (builtin != null) return builtin;

        lock (SyncedSync) return Synced.FirstOrDefault(game => game.Id == id);
    }

    /// <summary>按 Steam appId 在专区的商店链接里匹配游戏，用于「我的游戏」与专区自动对应。</summary>
    public static GameModZone? FindGameByAppId(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId)) return null;

        var needle = "/app/" + appId.Trim() + "/";
        return Games.FirstOrDefault(game => game.Sites.Any(site =>
            site.Url.Contains(needle, StringComparison.OrdinalIgnoreCase)));
    }
}
