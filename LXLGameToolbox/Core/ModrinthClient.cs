using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace LXLGameToolbox.Core;

/// <summary>Modrinth 搜索结果中的一条 MOD。</summary>
public sealed class ModHit
{
    public required string Id { get; init; }
    public required string Slug { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public string ProjectType { get; init; } = "mod";
    public string[] Categories { get; init; } = Array.Empty<string>();
    public string[] Versions { get; init; } = Array.Empty<string>();
    public string IconUrl { get; init; } = "";
    public string Author { get; init; } = "";
    public long Downloads { get; init; }
    public DateTime Updated { get; init; }
}

/// <summary>某个 MOD 的一个可用文件。</summary>
public sealed class ModFile
{
    public required string FileName { get; init; }
    public required string Url { get; init; }
    public long Size { get; init; }
}

/// <summary>某个 MOD 的一个版本。</summary>
public sealed class ModVersion
{
    public required string Id { get; init; }
    public required string Number { get; init; }
    public string[] GameVersions { get; init; } = Array.Empty<string>();
    public string[] Loaders { get; init; } = Array.Empty<string>();
    public DateTime Published { get; init; }
    public IReadOnlyList<ModFile> Files { get; init; } = Array.Empty<ModFile>();
    public IReadOnlyList<ModDependency> Dependencies { get; init; } = Array.Empty<ModDependency>();

    public ModFile? Primary =>
        Files.FirstOrDefault(file => file.FileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
        ?? Files.FirstOrDefault();
}

/// <summary>版本里记录的一条前置依赖。</summary>
public sealed class ModDependency
{
    public string ProjectId { get; init; } = "";
    public string VersionId { get; init; } = "";
    public string FileName { get; init; } = "";
    /// <summary>required / optional / incompatible / embedded。</summary>
    public string Type { get; init; } = "";
}

/// <summary>Modrinth 的分类标签。</summary>
public sealed class ModCategory
{
    public required string Slug { get; init; }
    public required string Name { get; init; }
    public string Header { get; init; } = "";
}

/// <summary>Modrinth 公开接口：搜索 MOD、读取版本与文件，不需要 API Key。</summary>
public static class ModrinthClient
{
    private const string BaseUrl = "https://api.modrinth.com/v2";

    private static readonly HttpClient Http = CreateClient();
    private static IReadOnlyList<string>? _gameVersions;
    private static IReadOnlyList<ModCategory>? _categories;
    private static readonly Dictionary<string, string> ProjectTitles = new();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
            "LXLGameToolbox/" + AppState.VersionText + " (https://github.com/louxiaole/LXL-Games-Tool)");
        return client;
    }

    public static async Task<string> SearchAsync(string query, string projectType, string gameVersion,
        string loader, string category, int limit = 30, string index = "relevance",
        int offset = 0, CancellationToken token = default)
    {
        var groups = new List<string>();
        if (!string.IsNullOrWhiteSpace(projectType)) groups.Add(Facet("project_type:" + projectType));
        if (!string.IsNullOrWhiteSpace(gameVersion)) groups.Add(Facet("versions:" + gameVersion));
        if (!string.IsNullOrWhiteSpace(loader)) groups.Add(Facet("categories:" + loader));
        if (!string.IsNullOrWhiteSpace(category)) groups.Add(Facet("categories:" + category));

        var url = $"{BaseUrl}/search?limit={limit}&index={index}&offset={offset}" +
                  $"&query={Uri.EscapeDataString(query ?? "")}" +
                  $"&facets={Uri.EscapeDataString("[" + string.Join(",", groups) + "]")}";
        return await Http.GetStringAsync(url, token);
    }

    private static string Facet(string value) => "[\"" + value.Replace("\"", "") + "\"]";

    public static (IReadOnlyList<ModHit> Hits, int Total) ParseSearch(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var total = root.TryGetProperty("total_hits", out var t) ? t.GetInt32() : 0;

        var hits = new List<ModHit>();
        if (root.TryGetProperty("hits", out var array))
        {
            foreach (var item in array.EnumerateArray())
            {
                hits.Add(new ModHit
                {
                    Id = GetString(item, "project_id"),
                    Slug = GetString(item, "slug"),
                    Title = GetString(item, "title"),
                    Description = GetString(item, "description"),
                    ProjectType = GetString(item, "project_type"),
                    Categories = GetStrings(item, "categories"),
                    Versions = GetStrings(item, "versions"),
                    IconUrl = GetString(item, "icon_url"),
                    Author = GetString(item, "author"),
                    Downloads = item.TryGetProperty("downloads", out var d) ? d.GetInt64() : 0,
                    Updated = ParseDate(GetString(item, "date_modified"))
                });
            }
        }

        return (hits, total);
    }

    /// <summary>读取项目的完整介绍（Markdown 正文），用于「原文 / 中文」介绍切换。</summary>
    public static async Task<string> GetBodyAsync(string projectId, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(projectId)) return "";
        var json = await Http.GetStringAsync(
            $"{BaseUrl}/project/{Uri.EscapeDataString(projectId)}", token);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty("body", out var body) &&
               body.ValueKind == JsonValueKind.String
            ? body.GetString() ?? ""
            : "";
    }

    public static async Task<IReadOnlyList<ModVersion>> GetVersionsAsync(string projectId, CancellationToken token = default)
    {
        var json = await Http.GetStringAsync($"{BaseUrl}/project/{projectId}/version", token);
        using var doc = JsonDocument.Parse(json);
        var list = new List<ModVersion>();

        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var files = new List<ModFile>();
            if (item.TryGetProperty("files", out var filesArray))
            {
                foreach (var file in filesArray.EnumerateArray())
                {
                    var url = GetString(file, "url");
                    if (url.Length == 0) continue;
                    files.Add(new ModFile
                    {
                        FileName = GetString(file, "filename"),
                        Url = url,
                        Size = file.TryGetProperty("size", out var size) ? size.GetInt64() : 0
                    });
                }
            }

            var dependencies = new List<ModDependency>();
            if (item.TryGetProperty("dependencies", out var depsArray))
            {
                foreach (var dep in depsArray.EnumerateArray())
                {
                    var depProjectId = GetString(dep, "project_id");
                    var depVersionId = GetString(dep, "version_id");
                    if (depProjectId.Length == 0 && depVersionId.Length == 0) continue;
                    dependencies.Add(new ModDependency
                    {
                        ProjectId = depProjectId,
                        VersionId = depVersionId,
                        FileName = GetString(dep, "file_name"),
                        Type = GetString(dep, "dependency_type")
                    });
                }
            }

            list.Add(new ModVersion
            {
                Id = GetString(item, "id"),
                Number = GetString(item, "version_number"),
                GameVersions = GetStrings(item, "game_versions"),
                Loaders = GetStrings(item, "loaders"),
                Published = ParseDate(GetString(item, "date_published")),
                Files = files,
                Dependencies = dependencies
            });
        }

        return list;
    }

    /// <summary>读取正式版游戏版本列表（用于下拉框），结果缓存。</summary>
    public static async Task<IReadOnlyList<string>> GetGameVersionsAsync(CancellationToken token = default)
    {
        if (_gameVersions != null) return _gameVersions;

        var json = await Http.GetStringAsync($"{BaseUrl}/tag/game_version", token);
        using var doc = JsonDocument.Parse(json);
        var list = new List<string>();

        foreach (var item in doc.RootElement.EnumerateArray())
        {
            if (!item.TryGetProperty("version_type", out var type) || type.GetString() != "release") continue;
            var version = GetString(item, "version");
            if (version.Length > 0) list.Add(version);
        }

        _gameVersions = list;
        return list;
    }

    private static readonly Dictionary<string, string> CategoryNames = new()
    {
        ["adventure"] = "冒险",
        ["cursed"] = "诅咒",
        ["decoration"] = "装饰",
        ["economy"] = "经济",
        ["equipment"] = "装备",
        ["food"] = "食物与烹饪",
        ["game-mechanics"] = "游戏机制",
        ["library"] = "前置库 / 支持库",
        ["magic"] = "魔法",
        ["management"] = "管理",
        ["minigame"] = "小游戏",
        ["mobs"] = "生物",
        ["optimization"] = "优化",
        ["social"] = "社交",
        ["storage"] = "存储",
        ["technology"] = "科技",
        ["transportation"] = "运输",
        ["utility"] = "实用工具",
        ["worldgen"] = "世界生成"
    };

    private static readonly Dictionary<string, string> HeaderNames = new()
    {
        ["categories"] = "玩法分类",
        ["features"] = "特性",
        ["performance impact"] = "性能影响",
        ["resolutions"] = "分辨率"
    };

    /// <summary>常见热门 MOD 的中文名（PCL 风格：中文名 + 英文名）。</summary>
    private static readonly Dictionary<string, string> ChineseNames = new()
    {
        ["fabric-api"] = "Fabric API",
        ["sodium"] = "钠",
        ["iris"] = "虹膜",
        ["lithium"] = "锂",
        ["ferrite-core"] = "铁氧体磁芯",
        ["cloth-config"] = "布匹配置",
        ["modmenu"] = "模组菜单",
        ["jei"] = "物品管理器 JEI",
        ["roughly-enough-items"] = "REI 物品管理器",
        ["create"] = "机械动力",
        ["ae2"] = "应用能源 2",
        ["botania"] = "植物魔法",
        ["twilightforest"] = "暮色森林",
        ["alexsmobs"] = "Alex 的生物",
        ["farmers-delight"] = "农夫乐事",
        ["architectury-api"] = "Architectury API",
        ["geckolib"] = "GeckoLib",
        ["appleskin"] = "苹果皮",
        ["jade"] = "Jade 信息显示",
        ["journeymap"] = "旅行地图",
        ["xaeros-minimap"] = "Xaero 小地图",
        ["xaeros-world-map"] = "Xaero 世界地图",
        ["distant-horizons"] = "遥远地平线",
        ["sodium-extra"] = "钠扩展",
        ["indium"] = "铟",
        ["c2me"] = "C2ME 并发优化",
        ["krypton"] = "氪网络优化",
        ["lazydfu"] = "惰性 DFU 优化",
        ["puzzles-lib"] = "Puzzles Lib",
        ["balm"] = "Balm",
        ["patchouli"] = "Patchouli 手册",
        ["trinkets"] = "饰品栏",
        ["curios"] = "Curios API",
        ["terrablender"] = "TerraBlender",
        ["bclib"] = "BCLib",
        ["treeharp"] = "树镰",
        ["starlight"] = "星光照明优化",
        ["canary"] = "Canary 性能优化",
        ["modernfix"] = "ModernFix",
        ["embeddium"] = "Embeddium",
        ["oculus"] = "Oculus 光影",
        ["dungeons-and-mobs"] = "地牢与生物",
        ["waystones"] = "路石传送",
        ["structory"] = "遗迹结构",
        ["bettercombat"] = "更好战斗",
        ["lootr"] = "Lootr 独立战利品",
        ["elytraslot"] = "鞘翅槽位",
        ["toastcontrol"] = "提示控制"
    };

    /// <summary>把 Modrinth 的小写分类名翻译成中文，读不到时原样返回。</summary>
    public static string CategoryName(string slug) =>
        CategoryNames.TryGetValue(slug, out var name) ? name : slug;

    /// <summary>常见热门 MOD 的中文名，没有收录时返回空串。</summary>
    public static string ChineseName(ModHit hit) =>
        ChineseNames.TryGetValue(hit.Slug, out var name) ? name : "";


    /// <summary>读取 MOD 的分类标签（用于「分类」筛选），结果缓存。</summary>
    public static async Task<IReadOnlyList<ModCategory>> GetCategoriesAsync(CancellationToken token = default)
    {
        if (_categories != null) return _categories;

        var json = await Http.GetStringAsync($"{BaseUrl}/tag/category", token);
        using var doc = JsonDocument.Parse(json);
        var list = new List<ModCategory>();

        foreach (var item in doc.RootElement.EnumerateArray())
        {
            if (GetString(item, "project_type") != "mod") continue;
            var slug = GetString(item, "name");
            if (slug.Length == 0) continue;
            var header = GetString(item, "header");
            list.Add(new ModCategory
            {
                Slug = slug,
                Name = CategoryNames.TryGetValue(slug, out var chinese) ? chinese : slug,
                Header = HeaderNames.TryGetValue(header, out var headerName) ? headerName : "其它"
            });
        }

        _categories = list;
        return list;
    }

    /// <summary>批量读取项目名称（用于显示前置依赖的名字）。</summary>
    public static async Task<IReadOnlyDictionary<string, string>> GetProjectTitlesAsync(
        IEnumerable<string> projectIds, CancellationToken token = default)
    {
        var wanted = projectIds.Where(id => id.Length > 0).Distinct().ToArray();
        if (wanted.Length == 0) return new Dictionary<string, string>();

        var missing = wanted.Where(id => !ProjectTitles.ContainsKey(id)).ToArray();
        if (missing.Length > 0)
        {
            var idsJson = "[" + string.Join(",", missing.Select(id => "\"" + id.Replace("\"", "") + "\"")) + "]";
            var json = await Http.GetStringAsync($"{BaseUrl}/projects?ids={Uri.EscapeDataString(idsJson)}", token);

            using var doc = JsonDocument.Parse(json);
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                var id = GetString(item, "id");
                var title = GetString(item, "title");
                if (id.Length > 0 && title.Length > 0) ProjectTitles[id] = title;
            }
        }

        var result = new Dictionary<string, string>();
        foreach (var id in wanted)
            if (ProjectTitles.TryGetValue(id, out var title)) result[id] = title;
        return result;
    }

    private static string GetString(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static string[] GetStrings(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var array) || array.ValueKind != JsonValueKind.Array)
            return Array.Empty<string>();
        return array.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString() ?? "")
            .Where(text => text.Length > 0)
            .ToArray();
    }

    private static DateTime ParseDate(string text)
        => DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date)
            ? date.ToLocalTime()
            : DateTime.MinValue;

    public static string FormatCount(long value)
    {
        if (value >= 100_000_000) return (value / 100_000_000d).ToString("0.00") + " 亿";
        if (value >= 10_000) return (value / 10_000d).ToString("0.0") + " 万";
        return value.ToString();
    }

    public static string FormatAgo(DateTime time)
    {
        if (time == DateTime.MinValue) return "未知";
        var span = DateTime.Now - time;
        if (span.TotalDays >= 365) return $"{(int)(span.TotalDays / 365)} 年前";
        if (span.TotalDays >= 30) return $"{(int)(span.TotalDays / 30)} 个月前";
        if (span.TotalDays >= 1) return $"{(int)span.TotalDays} 天前";
        if (span.TotalHours >= 1) return $"{(int)span.TotalHours} 小时前";
        return "刚刚";
    }
}
