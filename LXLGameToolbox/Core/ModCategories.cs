namespace LXLGameToolbox.Core;

/// <summary>MOD 的一个功能分类：中文显示名 + 用于本地匹配的中英关键词。</summary>
public sealed record ModFunctionCategory(string Name, string[] Keywords)
{
    /// <summary>第一个英文关键词：分类没有对应的 CurseForge 分类时，用它做站内文本搜索。</summary>
    public string SearchText =>
        Keywords.FirstOrDefault(word => word.Length > 0 && char.IsAsciiLetter(word[0])) ?? "";
}

/// <summary>当前选中的功能分类：有 CurseForge 分类时在服务端筛选，否则退回关键词匹配。</summary>
public sealed record CategoryFilter(string Name, int CurseForgeCategoryId, bool CurseForgeIsClass,
    ModFunctionCategory Local)
{
    public bool UsesCurseForge => CurseForgeCategoryId > 0;
}

/// <summary>
/// MOD 专区的功能分类规则：常见游戏给出中英双语关键词，其余游戏用内置精选的标签派生；
/// 同时把 CurseForge 的英文分类名翻译成中文，供分类胶囊与卡片徽标显示。
/// </summary>
public static class ModCategories
{
    /// <summary>手工精选的分类：关键词里带英文别名，可自动对应到 CurseForge 的分类。</summary>
    private static readonly Dictionary<string, ModFunctionCategory[]> Curated = new(StringComparer.OrdinalIgnoreCase)
    {
        ["sims4"] = new[]
        {
            // 「成人」必须排第一：邪恶包及其配套内容同时含动画 / 玩法 / 服装等关键词，优先归入成人分类
            new ModFunctionCategory("成人", new[]
            {
                "成人", "adult", "wickedwhims", "wicked", "loverslab", "nsfw", "sex animation",
                "fetish", "bdsm", "bondage", "strapon", "dildo", "penis", "boobs", "cum ",
                "basemental", "perversion", "erotique"
            }),
            // 成人子分类：内置精选条目的标签带「成人XX」组合词，精确筛选互不混淆
            new ModFunctionCategory("成人·动画", new[]
            {
                "成人动画", "sex animation", "ww animations", "animations for wickedwhims"
            }),
            new ModFunctionCategory("成人·玩法", new[]
            {
                "成人玩法", "wicked perversion", "basemental", "cinerotique", "flirtyfetish", "cumshine"
            }),
            new ModFunctionCategory("成人·身体", new[]
            {
                "成人身体", "body mesh", "penis mesh", "boobs", "body details", "feet mesh"
            }),
            new ModFunctionCategory("成人·服装", new[]
            {
                "成人服装", "adult cc", "adult clothing"
            }),
            new ModFunctionCategory("成人·道具", new[]
            {
                "成人道具", "bondage", "strapon", "dildo", "bdsm device", "cum mesh", "cum replacer", "cum layer"
            }),
            new ModFunctionCategory("成人·汉化", new[]
            {
                "成人汉化", "wickedwhims 汉化", "wickedwhims translation", "wickedwhims chinese"
            }),
            new ModFunctionCategory("服装", new[]
            {
                "服装", "衣服", "clothing", "clothes", "outfit", "shirts", "dresses", "skirts", "pants",
                "shoes", "swimwear", "sleepwear", "underwear"
            }),
            new ModFunctionCategory("化妆", new[] { "化妆", "妆容", "makeup", "cosmetic", "lipstick" }),
            new ModFunctionCategory("睫毛", new[] { "睫毛", "eyelash", "eyelashes", "lash", "3d eyelashes" }),
            new ModFunctionCategory("发型", new[] { "发型", "头发", "hairstyle", "hairstyles", "hair" }),
            new ModFunctionCategory("皮肤", new[]
            {
                "皮肤", "肤色", "skintone", "skintones", "skin details", "skin overlay", "skin"
            }),
            new ModFunctionCategory("纹身", new[] { "纹身", "tattoo", "tattoos" }),
            new ModFunctionCategory("配饰", new[]
            {
                "配饰", "饰品", "accessories", "accessory", "glasses", "necklace"
            }),
            new ModFunctionCategory("家具", new[] { "家具", "buy mode", "furniture", "clutter" }),
            new ModFunctionCategory("建造", new[]
            {
                "建造", "建筑", "build mode", "walls", "floors", "doors", "windows"
            }),
            new ModFunctionCategory("玩法", new[]
            {
                "玩法", "功能", "gameplay", "traits", "careers", "aspirations", "scenarios"
            }),
            new ModFunctionCategory("动画", new[]
            {
                "动画", "动作", "姿势", "poses and animations", "pose", "poses", "animation", "animations"
            }),
            new ModFunctionCategory("修复", new[]
            {
                "修复", "修正", "bug fixes", "bug fix", "fixes", "override", "overrides"
            }),
            new ModFunctionCategory("汉化", new[]
            {
                "汉化", "中文", "翻译", "chinese", "translations", "translation", "language"
            }),
            new ModFunctionCategory("世界", new[]
            {
                "世界", "地图", "worlds", "world", "map replacements", "maps"
            }),
            new ModFunctionCategory("存档", new[] { "存档", "save files", "save file" }),
            new ModFunctionCategory("工具", new[]
            {
                "工具", "管理", "utilities", "utility", "tool", "toolbox", "mccc", "command center"
            })
        },

        // ---------- 常见游戏的功能分类 ----------

        ["skyrim"] = new[]
        {
            new ModFunctionCategory("玩法大修", new[] { "玩法", "gameplay", "overhaul", "perks", "combat" }),
            new ModFunctionCategory("魔法", new[] { "魔法", "magic", "spells", "spell" }),
            new ModFunctionCategory("装备武器", new[] { "武器", "护甲", "weapons", "armor", "armour", "gear" }),
            new ModFunctionCategory("材质画质", new[] { "画质", "材质", "textures", "texture", "graphics", "retexture" }),
            new ModFunctionCategory("住宅建筑", new[] { "住宅", "建筑", "housing", "home", "player home", "buildings" }),
            new ModFunctionCategory("天气光影", new[] { "天气", "光影", "weather", "lighting", "enb", "reshade" }),
            new ModFunctionCategory("同伴 NPC", new[] { "同伴", "npc", "followers", "follower", "companions" }),
            new ModFunctionCategory("界面", new[] { "界面", "ui", "hud", "interface" }),
            new ModFunctionCategory("任务剧情", new[] { "剧情", "任务", "quest", "quests", "story" }),
            new ModFunctionCategory("汉化", new[] { "汉化", "中文", "chinese", "translation", "translations" }),
            new ModFunctionCategory("工具框架", new[] { "工具", "framework", "utility", "utilities", "library" })
        },
        ["bg3"] = new[]
        {
            new ModFunctionCategory("职业", new[] { "职业", "class", "classes", "subclass" }),
            new ModFunctionCategory("法术", new[] { "法术", "spell", "spells", "magic" }),
            new ModFunctionCategory("外观", new[] { "外观", "cosmetic", "hair", "face", "appearance", "tattoo" }),
            new ModFunctionCategory("装备", new[] { "装备", "armor", "weapons", "equipment", "items" }),
            new ModFunctionCategory("界面", new[] { "界面", "ui", "hud", "interface" }),
            new ModFunctionCategory("平衡", new[] { "平衡", "balance", "difficulty", "rebalance" }),
            new ModFunctionCategory("剧情任务", new[] { "剧情", "任务", "quest", "quests", "story", "campaign" }),
            new ModFunctionCategory("汉化", new[] { "汉化", "中文", "chinese", "translation" }),
            new ModFunctionCategory("工具框架", new[] { "工具", "framework", "utility", "library" })
        },
        ["stardew"] = new[]
        {
            new ModFunctionCategory("玩法", new[] { "玩法", "gameplay", "mechanics", "features" }),
            new ModFunctionCategory("农场地图", new[] { "地图", "农场", "map", "maps", "farm", "world" }),
            new ModFunctionCategory("角色 NPC", new[] { "角色", "npc", "characters", "villagers", "followers" }),
            new ModFunctionCategory("物品作物", new[] { "物品", "作物", "items", "crops", "machines" }),
            new ModFunctionCategory("建筑装饰", new[] { "建筑", "装饰", "buildings", "furniture", "decor" }),
            new ModFunctionCategory("画质外观", new[] { "画质", "外观", "textures", "graphics", "portraits" }),
            new ModFunctionCategory("剧情扩展", new[] { "剧情", "quest", "quests", "story", "expansion" }),
            new ModFunctionCategory("汉化", new[] { "汉化", "中文", "chinese", "translation" }),
            new ModFunctionCategory("工具框架", new[] { "工具", "framework", "utility", "api", "libraries" })
        },
        ["valheim"] = new[]
        {
            new ModFunctionCategory("建筑", new[] { "建筑", "building", "build", "structures" }),
            new ModFunctionCategory("装备武器", new[] { "武器", "装备", "weapons", "armor", "items" }),
            new ModFunctionCategory("生物怪物", new[] { "生物", "怪物", "creatures", "monsters", "pets" }),
            new ModFunctionCategory("地图地形", new[] { "地图", "地形", "maps", "world", "biomes" }),
            new ModFunctionCategory("玩法", new[] { "玩法", "gameplay", "mechanics", "features" }),
            new ModFunctionCategory("平衡", new[] { "平衡", "balance", "difficulty", "rebalance" }),
            new ModFunctionCategory("界面", new[] { "界面", "ui", "hud", "interface" }),
            new ModFunctionCategory("汉化", new[] { "汉化", "中文", "chinese", "translation" })
        },
        ["palworld"] = new[]
        {
            new ModFunctionCategory("帕鲁生物", new[] { "帕鲁", "生物", "pals", "creatures", "monsters", "capture" }),
            new ModFunctionCategory("建筑", new[] { "建筑", "building", "base", "structures" }),
            new ModFunctionCategory("武器装备", new[] { "武器", "装备", "weapons", "armor", "items" }),
            new ModFunctionCategory("外观", new[] { "外观", "cosmetic", "skins", "appearance", "model" }),
            new ModFunctionCategory("玩法", new[] { "玩法", "gameplay", "mechanics", "features" }),
            new ModFunctionCategory("便利", new[] { "便利", "quality of life", "qol", "utility", "cheats" }),
            new ModFunctionCategory("平衡", new[] { "平衡", "balance", "difficulty", "rebalance" }),
            new ModFunctionCategory("界面", new[] { "界面", "ui", "hud", "interface" })
        },
        ["raft"] = new[]
        {
            new ModFunctionCategory("建筑", new[] { "建筑", "building", "build", "structures" }),
            new ModFunctionCategory("物品资源", new[] { "物品", "资源", "items", "resources", "crafting" }),
            new ModFunctionCategory("船只载具", new[] { "载具", "船只", "vehicle", "vehicles", "ships", "boats" }),
            new ModFunctionCategory("生物", new[] { "生物", "creatures", "animals", "monsters", "sharks" }),
            new ModFunctionCategory("玩法", new[] { "玩法", "gameplay", "mechanics", "features" }),
            new ModFunctionCategory("便利", new[] { "便利", "quality of life", "qol", "utility" }),
            new ModFunctionCategory("界面", new[] { "界面", "ui", "hud", "interface" }),
            new ModFunctionCategory("汉化", new[] { "汉化", "中文", "chinese", "translation" })
        },
        ["cyberpunk"] = new[]
        {
            new ModFunctionCategory("外观", new[] { "外观", "cosmetic", "clothes", "hair", "appearance", "body" }),
            new ModFunctionCategory("车辆", new[] { "车辆", "载具", "vehicle", "vehicles", "cars" }),
            new ModFunctionCategory("武器", new[] { "武器", "weapons", "gun", "guns" }),
            new ModFunctionCategory("玩法", new[] { "玩法", "gameplay", "mechanics", "features" }),
            new ModFunctionCategory("画质", new[] { "画质", "graphics", "reshade", "textures", "visual" }),
            new ModFunctionCategory("界面", new[] { "界面", "ui", "hud", "interface" }),
            new ModFunctionCategory("汉化", new[] { "汉化", "中文", "chinese", "translation" }),
            new ModFunctionCategory("工具框架", new[] { "工具", "framework", "utility", "library" })
        },
        ["eldenring"] = new[]
        {
            new ModFunctionCategory("外观", new[] { "外观", "cosmetic", "armor", "appearance", "skins" }),
            new ModFunctionCategory("武器", new[] { "武器", "weapons", "sword", "gear" }),
            new ModFunctionCategory("玩法大修", new[] { "玩法", "gameplay", "overhaul" }),
            new ModFunctionCategory("平衡", new[] { "平衡", "balance", "difficulty", "rebalance" }),
            new ModFunctionCategory("界面", new[] { "界面", "ui", "hud", "interface" }),
            new ModFunctionCategory("地图", new[] { "地图", "map", "maps", "world" }),
            new ModFunctionCategory("汉化", new[] { "汉化", "中文", "chinese", "translation" }),
            new ModFunctionCategory("工具框架", new[] { "工具", "framework", "utility", "library" })
        },
        ["fallout4"] = new[]
        {
            new ModFunctionCategory("武器枪械", new[] { "武器", "gun", "guns", "weapons", "rifle" }),
            new ModFunctionCategory("护甲服装", new[] { "护甲", "服装", "armor", "clothing", "outfit" }),
            new ModFunctionCategory("建造据点", new[] { "建造", "据点", "settlement", "building", "crafting" }),
            new ModFunctionCategory("玩法", new[] { "玩法", "gameplay", "mechanics", "features" }),
            new ModFunctionCategory("画质材质", new[] { "画质", "材质", "textures", "graphics", "retexture" }),
            new ModFunctionCategory("界面", new[] { "界面", "ui", "hud", "interface" }),
            new ModFunctionCategory("同伴", new[] { "同伴", "npc", "companions", "followers" }),
            new ModFunctionCategory("汉化", new[] { "汉化", "中文", "chinese", "translation" })
        },
        ["gta5"] = new[]
        {
            new ModFunctionCategory("载具", new[] { "载具", "车辆", "vehicle", "vehicles", "car", "cars" }),
            new ModFunctionCategory("武器", new[] { "武器", "weapons", "gun", "guns" }),
            new ModFunctionCategory("地图", new[] { "地图", "map", "maps", "world" }),
            new ModFunctionCategory("玩法脚本", new[] { "玩法", "脚本", "script", "scripts", "gameplay", "mods" }),
            new ModFunctionCategory("画质", new[] { "画质", "graphics", "reshade", "visual" }),
            new ModFunctionCategory("界面", new[] { "界面", "ui", "hud", "interface" }),
            new ModFunctionCategory("人物外观", new[] { "外观", "人物", "character", "skins", "outfit" })
        }
    };

    /// <summary>通用功能分类：没有专项规则的游戏也会展示这些，保证每个专区都能按用途筛选。</summary>
    private static readonly ModFunctionCategory[] Generic =
    {
        new("外观", new[] { "外观", "cosmetic", "cosmetics", "skins", "skin", "outfit", "appearance" }),
        new("画质", new[] { "画质", "graphics", "reshade", "texture", "textures", "visual", "performance" }),
        new("玩法", new[] { "玩法", "gameplay", "mechanics", "features", "script", "scripts" }),
        new("便利", new[] { "便利", "quality of life", "qol", "utility", "utilities", "cheats" }),
        new("界面", new[] { "界面", "ui", "interface", "hud", "inventory" }),
        new("武器", new[] { "武器", "weapon", "weapons", "gun", "guns", "sword" }),
        new("地图", new[] { "地图", "map", "maps", "world", "worlds", "level", "levels" }),
        new("剧情", new[] { "剧情", "quest", "quests", "story", "campaign", "narrative" }),
        new("平衡", new[] { "平衡", "balance", "rebalance", "difficulty" }),
        new("汉化", new[] { "汉化", "中文", "chinese", "translation", "translations", "localization" }),
        new("音效", new[] { "音效", "audio", "sound", "music", "sfx" }),
        new("建筑", new[] { "建筑", "build", "building", "construction", "structures" }),
        new("载具", new[] { "载具", "vehicle", "vehicles", "car", "cars", "ship", "ships" }),
        new("工具", new[] { "工具", "tool", "tools", "library", "libraries", "framework" })
    };

    /// <summary>CurseForge 分类名 → 中文简短分类名，用于分类胶囊与卡片徽标。</summary>
    private static readonly Dictionary<string, string> Labels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Mods"] = "模组",
        ["Mod"] = "模组",
        ["Addons"] = "扩展",
        ["Create a Sim"] = "捏人",
        ["Create a Zoi"] = "捏人",
        ["Build / Buy"] = "建造购买",
        ["Build Mode"] = "建造",
        ["Buy Mode"] = "家具",
        ["Rooms / Lots"] = "房屋地段",
        ["Rooms"] = "房间",
        ["Sims / Households"] = "角色家庭",
        ["Worlds"] = "世界",
        ["Translations"] = "汉化",
        ["Save Files"] = "存档",
        ["Gameplay"] = "玩法",
        ["Poses and Animations"] = "动画",
        ["Clothing"] = "服装",
        ["Makeup"] = "化妆",
        ["Hairstyles"] = "发型",
        ["Skintones"] = "皮肤",
        ["Skins"] = "皮肤",
        ["Skin Details"] = "皮肤细节",
        ["Tattoos"] = "纹身",
        ["Body Accessories"] = "配饰",
        ["Head Accessories"] = "配饰",
        ["Facial / Body Hair"] = "体毛",
        ["Bug Fixes"] = "修复",
        ["Utilities"] = "工具",
        ["Maps"] = "地图",
        ["Map Replacements"] = "世界替换",
        ["Texture Packs"] = "材质",
        ["Scripts"] = "脚本模组",
        ["Script Mods"] = "脚本模组",
        ["Lua Code Mods"] = "脚本模组",
        ["C++ Code Mods"] = "脚本模组",
        ["Blueprint Code Mods"] = "蓝图",
        ["Patch Pak Mods"] = "补丁",
        ["Miscellaneous"] = "杂项",
        ["Pets"] = "宠物",
        ["Other Pets"] = "宠物",
        ["Pet Accessories"] = "宠物",
        ["Characters"] = "角色",
        ["Vehicles"] = "载具",
        ["Playsets"] = "玩具",
        ["Patches"] = "补丁",
        ["Modpacks"] = "整合包",
        ["Modpack"] = "整合包",
        ["Traits"] = "特征",
        ["Careers"] = "职业",
        ["Aspirations"] = "抱负",
        ["Scenarios"] = "情景",
        ["Overrides"] = "替换",
        ["Shirts"] = "衬衫",
        ["Shoes"] = "鞋子",
        ["Dresses"] = "连衣裙",
        ["Skirts"] = "裙子",
        ["Pants"] = "裤子",
        ["Swimwear"] = "泳装",
        ["Sleepwear"] = "睡衣",
        ["Sets"] = "套装",
        ["Styled Looks"] = "造型",
        ["Feminine"] = "女性",
        ["Masculine"] = "男性",
        ["Chinese"] = "中文",
        ["English"] = "英文",
        ["Japanese"] = "日文",
        ["Korean"] = "韩文",
        ["German"] = "德文",
        ["French"] = "法文",
        ["Russian"] = "俄文",
        ["Polish"] = "波兰文",
        ["Portuguese"] = "葡萄牙文",
        ["Spanish"] = "西班牙文",
        ["Turkish"] = "土耳其文",
        ["Thai"] = "泰文",
        ["Czech"] = "捷克文",
        // 通用游戏常见分类
        ["Cosmetic"] = "外观",
        ["Cosmetics"] = "外观",
        ["Models"] = "模型",
        ["Armor"] = "护甲",
        ["Armour"] = "护甲",
        ["Weapons"] = "武器",
        ["Items"] = "物品",
        ["Equipment"] = "装备",
        ["Mechanics"] = "玩法",
        ["Features"] = "功能",
        ["Quality of Life"] = "便利",
        ["User Interface"] = "界面",
        ["UI"] = "界面",
        ["HUD"] = "界面",
        ["Audio"] = "音效",
        ["Sound"] = "音效",
        ["Music"] = "音乐",
        ["Graphics"] = "画质",
        ["Visuals"] = "画质",
        ["Textures"] = "材质",
        ["ReShade"] = "画质",
        ["Performance"] = "性能",
        ["Optimization"] = "优化",
        ["Fixes"] = "修复",
        ["Balance"] = "平衡",
        ["Overhauls"] = "大修",
        ["Overhaul"] = "大修",
        ["Quests"] = "任务剧情",
        ["Story"] = "剧情",
        ["NPC"] = "NPC",
        ["Companions"] = "同伴",
        ["Followers"] = "同伴",
        ["World"] = "世界",
        ["Biomes"] = "地形",
        ["Buildings"] = "建筑",
        ["Structures"] = "建筑",
        ["Building"] = "建筑",
        ["Creatures"] = "生物",
        ["Monsters"] = "怪物",
        ["Classes"] = "职业",
        ["Races"] = "种族",
        ["Spells"] = "法术",
        ["Magic"] = "魔法",
        ["Localization"] = "汉化",
        ["Language"] = "语言",
        ["Libraries"] = "前置库",
        ["API and Libraries"] = "前置库",
        ["Tools"] = "工具",
        ["Utility"] = "工具"
    };

    /// <summary>该游戏专区的功能分类：手工精选优先，其余游戏在通用分类后补上内置精选的标签。</summary>
    public static IReadOnlyList<ModFunctionCategory> For(string gameId)
    {
        if (Curated.TryGetValue(gameId, out var list)) return list;

        var result = new List<ModFunctionCategory>(Generic);
        var names = result.Select(category => category.Name).ToList();

        foreach (var tag in ModCatalog.For(gameId)
                     .SelectMany(mod => mod.Tags)
                     .Where(tag => !string.IsNullOrWhiteSpace(tag))
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (names.Contains(tag, StringComparer.OrdinalIgnoreCase)) continue;
            result.Add(new ModFunctionCategory(tag, new[] { tag }));
            names.Add(tag);
            if (result.Count >= 18) break;
        }

        return result;
    }

    /// <summary>CurseForge 英文分类名的中文显示名；没有收录时回退原文。</summary>
    public static string Label(string english)
    {
        var name = (english ?? "").Trim();
        if (name.Length == 0) return "";
        if (Labels.TryGetValue(name, out var label)) return label;

        foreach (var category in Curated.Values.SelectMany(item => item))
        {
            if (category.Keywords.Any(keyword =>
                    char.IsAsciiLetter(keyword[0]) && keyword.Equals(name, StringComparison.OrdinalIgnoreCase)))
                return category.Name;
        }

        return name;
    }

    /// <summary>在 CurseForge 的分类表里找这个功能分类对应的分类（含大类），找不到返回 null。</summary>
    public static CurseForgeCategory? FindCurseForgeCategory(ModFunctionCategory category,
        IReadOnlyList<CurseForgeCategory> list)
    {
        if (list.Count == 0) return null;

        foreach (var keyword in category.Keywords)
        {
            if (keyword.Length == 0 || !char.IsAsciiLetter(keyword[0])) continue;

            CurseForgeCategory? best = null;
            var exact = false;
            foreach (var item in list)
            {
                var isExact = item.Name.Equals(keyword, StringComparison.OrdinalIgnoreCase);
                if (!isExact && !item.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase)) continue;

                if (best == null || (isExact && !exact) ||
                    (isExact == exact && item.Name.Length < best.Name.Length))
                {
                    best = item;
                    exact = isExact;
                }
            }

            if (best != null) return best;
        }

        return null;
    }

    /// <summary>内置精选条目是否属于这个功能分类（名称、英文名、简介、标签任一命中关键词）。</summary>
    public static bool Matches(ModFunctionCategory category, CatalogMod mod)
    {
        var text = mod.Name + " " + mod.EnglishName + " " + mod.Description + " " + mod.Source + " " +
                   string.Join(" ", mod.Tags);
        return category.Keywords.Any(keyword =>
            keyword.Length > 0 && text.Contains(keyword, StringComparison.OrdinalIgnoreCase));
    }
}
