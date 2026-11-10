namespace LXLGameToolbox.Core;

/// <summary>一页 MOD 列表：条目、总数、是否还有下一页，以及来源说明。</summary>
public sealed record SourceResult(IReadOnlyList<CatalogMod> Items, int Total, bool HasMore,
    string Provider, string Note, int Page, int PageSize);

/// <summary>
/// MOD 专区的数据编排层：按游戏把 CurseForge、Nexus、Factorio 的公开接口
/// 统一成分页列表，接口不可用时回退到内置精选榜单。
/// </summary>
public static class ModSources
{
    /// <summary>内置榜单没有记录 Nexus 域名的游戏，在这里补上，用于分页列出全部 MOD。</summary>
    private static readonly Dictionary<string, string> NexusDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gta5"] = "gta5",
        ["terraria"] = "terraria",
        ["rust"] = "rust",
        ["cities"] = "cities-skylines",
        ["stellaris"] = "stellaris",
        ["hoi4"] = "hearts-of-iron-iv",
        ["valheim"] = "valheim",
        ["lethalcompany"] = "lethalcompany"
    };

    /// <summary>取该游戏使用的 Nexus 域名：先看专区配置，再看内置榜单与补充表。</summary>
    public static string NexusDomainFor(string gameId)
    {
        var zone = ModRegistry.FindGame(gameId);
        if (zone != null && zone.NexusDomain.Length > 0) return zone.NexusDomain;

        var domain = ModCatalog.For(gameId).FirstOrDefault(mod => mod.NexusDomain.Length > 0)?.NexusDomain;
        if (!string.IsNullOrWhiteSpace(domain)) return domain;
        return NexusDomains.TryGetValue(gameId, out var fallback) ? fallback : "";
    }

    /// <summary>支持 uMod 全量插件列表的游戏：专区 Id → uMod 游戏 slug。</summary>
    private static readonly Dictionary<string, string> UmodGames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["rust"] = "rust"
    };

    /// <summary>「来源」下拉框的候选项，顺序即自动选择的优先级。</summary>
    public static IReadOnlyList<string> SourceNames(string gameId)
    {
        var list = new List<string> { "全部" };
        if (gameId == "raft") list.Add("RaftModding");
        if (UmodGames.ContainsKey(gameId)) list.Add("uMod");
        if (CurseForgeClient.Knows(gameId)) list.Add("CurseForge");
        if (ThunderstoreClient.CommunityFor(gameId).Length > 0) list.Add("Thunderstore");
        if (NexusDomainFor(gameId).Length > 0) list.Add("Nexus Mods");
        if (gameId == "factorio") list.Add("Factorio Mod Portal");
        list.Add("内置精选");
        return list;
    }

    /// <summary>读取某个来源的第 page 页数据；「全部」会按优先级挑选第一个能返回数据的来源。</summary>
    public static async Task<SourceResult> QueryAsync(GameModZone game, string source, string query,
        int page, int pageSize, CategoryFilter? category = null, CancellationToken token = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var wanted = (source ?? "").Trim();

        if (wanted.Length > 0 && wanted != "全部")
        {
            return wanted switch
            {
                "CurseForge" => await QueryCurseForgeAsync(game.Id, query, page, pageSize, category, token),
                "uMod" => await QueryUmodAsync(game.Id, query, page, pageSize, token),
                "RaftModding" => await QueryRaftModdingAsync(query, page, pageSize, token),
                "Thunderstore" => await QueryThunderstoreAsync(game.Id, query, page, pageSize, token),
                "Nexus Mods" => await QueryNexusAsync(game.Id, query, page, pageSize, category, token),
                "Factorio Mod Portal" => await QueryFactorioAsync(query, page, pageSize, category, token),
                _ => QueryCatalog(game.Id, query, page, pageSize, "", category)
            };
        }

        // 选了功能分类时只有 CurseForge 支持服务端分类，其余来源先按关键词搜索再本地过滤；
        // 同样把所有来源合并显示，避免某一个来源分类结果少就挡住其他来源
        if (category != null)
        {
            var term = query.Length > 0 ? query : category.Local.SearchText;
            var categoryProviders = new List<ProviderEntry>();
            var filter = new Func<CatalogMod, bool>(mod => ModCategories.Matches(category.Local, mod));

            // 没填 Key 也加入，汇总说明里会提示「未配置 Key」，而不是悄悄漏掉这个来源
            if (CurseForgeClient.Knows(game.Id))
                categoryProviders.Add(new ProviderEntry("CurseForge",
                    () => QueryCurseForgeAsync(game.Id, query, page, pageSize, category, token, false)));
            if (game.Id == "raft")
                categoryProviders.Add(new ProviderEntry("RaftModding",
                    () => QueryRaftModdingAsync(term, page, pageSize, token, false), filter));
            if (UmodGames.ContainsKey(game.Id))
                categoryProviders.Add(new ProviderEntry("uMod",
                    () => QueryUmodAsync(game.Id, term, page, pageSize, token, false), filter));
            if (ThunderstoreClient.CommunityFor(game.Id).Length > 0)
                categoryProviders.Add(new ProviderEntry("Thunderstore",
                    () => QueryThunderstoreAsync(game.Id, term, page, pageSize, token, false), filter));
            if (NexusDomainFor(game.Id).Length > 0)
                categoryProviders.Add(new ProviderEntry("Nexus Mods",
                    () => QueryNexusAsync(game.Id, term, page, pageSize, null, token, false), filter));

            if (categoryProviders.Count == 0)
                return QueryCatalog(game.Id, query, page, pageSize,
                    "这个分类下没有可直接收录的在线来源，以下是内置精选里符合该分类的模组。", category);

            return await MergeProviderResultsAsync(game.Id, query, page, pageSize, categoryProviders,
                token, "这个分类下没有读取到更多 MOD，以下是内置精选里符合该分类的模组。", category);
        }

        // 「全部」：同时汇总所有可用来源。只取第一个有数据的来源会让条目少的站点
        // （例如 Thunderstore 的木筏求生社区只有 3 个）挡住其他站点的成千上万个模组
        var providers = new List<ProviderEntry>();
        if (game.Id == "raft")
            providers.Add(new ProviderEntry("RaftModding",
                () => QueryRaftModdingAsync(query, page, pageSize, token, false)));
        if (UmodGames.ContainsKey(game.Id))
            providers.Add(new ProviderEntry("uMod",
                () => QueryUmodAsync(game.Id, query, page, pageSize, token, false)));
        if (ThunderstoreClient.CommunityFor(game.Id).Length > 0)
            providers.Add(new ProviderEntry("Thunderstore",
                () => QueryThunderstoreAsync(game.Id, query, page, pageSize, token, false)));
        if (NexusDomainFor(game.Id).Length > 0)
            providers.Add(new ProviderEntry("Nexus Mods",
                () => QueryNexusAsync(game.Id, query, page, pageSize, null, token, false)));
        if (game.Id == "factorio")
            providers.Add(new ProviderEntry("Factorio Mod Portal",
                () => QueryFactorioAsync(query, page, pageSize, null, token)));
        if (CurseForgeClient.Knows(game.Id))
            providers.Add(new ProviderEntry("CurseForge",
                () => QueryCurseForgeAsync(game.Id, query, page, pageSize, null, token, false)));

        if (providers.Count == 0)
            return QueryCatalog(game.Id, query, page, pageSize,
                "这个游戏暂时没有可直接分页收录的在线来源，以下是内置精选；也可以点「打开站内搜索」去站点查看。", null);

        return await MergeProviderResultsAsync(game.Id, query, page, pageSize, providers, token,
            "在线来源暂时都没有返回数据，先显示内置精选；检查网络后再刷新即可重新按游戏全量收录。", null);
    }

    // ---------- 多来源汇总 ----------

    /// <summary>参与「全部」汇总的一个来源；Filter 用于不支持分类参数站点的本地过滤。</summary>
    private sealed record ProviderEntry(string Name, Func<Task<SourceResult>> Query,
        Func<CatalogMod, bool>? Filter = null);

    /// <summary>
    /// 同时读取每个来源的同一页并合并：同名模组只保留优先级最高的一条，再按下载量排序。
    /// 这样任何一个来源的条目都会出现在列表里，不会被别的来源挡住。
    /// </summary>
    private static async Task<SourceResult> MergeProviderResultsAsync(string gameId, string query,
        int page, int pageSize, IReadOnlyList<ProviderEntry> providers, CancellationToken token,
        string fallbackNote, CategoryFilter? category)
    {
        var tasks = providers.Select(async provider =>
        {
            try
            {
                return (provider, Result: (SourceResult?)await provider.Query());
            }
            catch (Exception ex)
            {
                Logger.Info($"读取 {provider.Name} 失败：{ex.Message}");
                return (provider, Result: null);
            }
        });
        var results = await Task.WhenAll(tasks);
        var answered = results.Where(pair => pair.Result != null).ToList();

        // 单个来源且有数据、也不需要过滤时保持原来的行为（沿用该站点自己的分页与说明）
        if (providers.Count == 1 && providers[0].Filter == null && answered.Count == 1 &&
            answered[0].Result!.Total > 0)
            return answered[0].Result!;

        // 所有来源都没有数据（未配置 Key、网络失败等）时回退内置精选，并把各来源的原因一起说明
        if (answered.Count == 0 || answered.All(pair => pair.Result!.Total == 0))
        {
            var reasons = answered
                .Where(pair => pair.Result!.Note.Length > 0)
                .Select(pair => pair.provider.Name + "：" + pair.Result!.Note)
                .ToList();
            if (reasons.Count > 0)
                fallbackNote += "\n" + string.Join("\n", reasons);
            var fallback = QueryCatalog(gameId, query, page, pageSize, fallbackNote, category);
            // 内置榜单也没有这款游戏时，明确提示去站点搜索，避免只看到空列表
            if (fallback.Items.Count == 0)
                return fallback with
                {
                    Note = fallback.Note + "\n内置精选里也没有这款游戏的条目，可点「打开站内搜索」去站点查看。"
                };
            return fallback;
        }

        var items = new List<CatalogMod>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in answered)
        {
            foreach (var mod in pair.Result!.Items)
            {
                if (pair.provider.Filter != null && !pair.provider.Filter(mod)) continue;
                if (seen.Add(DedupeKey(mod))) items.Add(mod);
            }
        }

        items.Sort(CompareMods);

        var lines = new List<string>();
        var summary = answered.Where(pair => pair.Result!.Total > 0)
            .Select(pair => $"{pair.provider.Name} {pair.Result!.Total:N0} 个")
            .ToList();
        // 只有一个来源有数据时仍然显示该来源名，避免「多来源汇总」误导
        var providerName = summary.Count == 1
            ? answered.First(pair => pair.Result!.Total > 0).provider.Name
            : "多来源汇总";

        // 各来源合计（同名模组会重复计数，所以是粗略值）；按分类筛选时各来源总数是没过滤的，只能统计本页
        var total = category != null ? items.Count : answered.Sum(pair => pair.Result!.Total);
        var hasMore = answered.Any(pair => pair.Result!.HasMore);

        if (summary.Count > 0)
            lines.Add("本页已同时列出 " + string.Join("、", summary) +
                      "，同名模组只保留一条，按下载量排序。");
        // 只在第一页说明哪些来源没参与，避免翻页时每页都重复
        if (page == 1)
        {
            foreach (var pair in answered.Where(pair => pair.Result!.Total == 0 && pair.Result!.Note.Length > 0))
            {
                var reason = pair.Result!.Note;
                lines.Add(reason.StartsWith(pair.provider.Name) ? reason : $"{pair.provider.Name}：{reason}");
            }
        }
        if (page > 1)
            lines.Add($"第 {page} 页对应各来源各自的第 {page} 页。");

        return new SourceResult(items, total, hasMore, providerName, string.Join("\n", lines),
            page, pageSize);
    }

    /// <summary>判重用的键：去掉空格与符号后比较模组原名，跨站点同名模组只保留一条。</summary>
    private static string DedupeKey(CatalogMod mod)
    {
        var name = mod.EnglishName.Length > 0 ? mod.EnglishName : mod.Name;
        var chars = name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray();
        return new string(chars);
    }

    /// <summary>汇总后的排序：下载量高的在前，其次按更新时间、名称。</summary>
    private static int CompareMods(CatalogMod left, CatalogMod right)
    {
        var byDownloads = right.Downloads.CompareTo(left.Downloads);
        if (byDownloads != 0) return byDownloads;

        var leftTime = left.UpdatedAt ?? DateTime.MinValue;
        var rightTime = right.UpdatedAt ?? DateTime.MinValue;
        if (leftTime != rightTime) return rightTime.CompareTo(leftTime);

        var leftName = left.EnglishName.Length > 0 ? left.EnglishName : left.Name;
        var rightName = right.EnglishName.Length > 0 ? right.EnglishName : right.Name;
        return string.Compare(leftName, rightName, StringComparison.OrdinalIgnoreCase);
    }

    // ---------- CurseForge ----------

    private static async Task<SourceResult> QueryCurseForgeAsync(string gameId, string query,
        int page, int pageSize, CategoryFilter? category, CancellationToken token,
        bool fallbackToCatalog = true)
    {
        if (!CurseForgeClient.IsConfigured)
            return fallbackToCatalog
                ? QueryCatalog(gameId, query, page, pageSize,
                    "未填写 CurseForge API Key，先显示内置精选；在 MOD 下载页的「站点 API Key」里填入免费 Key 后会分页列出该游戏的全部 MOD。",
                    category)
                : new SourceResult(Array.Empty<CatalogMod>(), 0, false, "CurseForge", "未配置 Key。", page, pageSize);

        var cfGameId = await CurseForgeClient.ResolveGameIdAsync(gameId, token);
        if (cfGameId <= 0)
            return fallbackToCatalog
                ? QueryCatalog(gameId, query, page, pageSize, "CurseForge 上没有找到这个游戏，先显示内置精选。", category)
                : new SourceResult(Array.Empty<CatalogMod>(), 0, false, "CurseForge", "未找到游戏。", page, pageSize);

        // 分类没有对应的 CurseForge 分类时，用分类的英文关键词做文本搜索（例如「睫毛」→ eyelash）
        var search = query;
        if (search.Length == 0 && category != null && !category.UsesCurseForge)
            search = category.Local.SearchText;

        var (items, total) = await CurseForgeClient.SearchAsync(
            cfGameId, search, (page - 1) * pageSize, pageSize, token,
            category?.UsesCurseForge == true && !category.CurseForgeIsClass ? category.CurseForgeCategoryId : 0,
            category?.UsesCurseForge == true && category.CurseForgeIsClass ? category.CurseForgeCategoryId : 0);

        var list = items.Select(mod => new CatalogMod
        {
            GameId = gameId,
            Name = mod.Name,
            EnglishName = mod.Name,
            Description = mod.Summary.Length > 0 ? CleanText(mod.Summary) : "CurseForge 模组",
            Tags = mod.CategoryName.Length > 0
                ? new[] { ModCategories.Label(mod.CategoryName) }
                : Array.Empty<string>(),
            Source = "CurseForge",
            Url = mod.PageUrl.Length > 0
                ? mod.PageUrl
                : "https://www.curseforge.com/minecraft/mc-mods",
            CurseForgeModId = mod.Id,
            DownloadUrl = mod.LatestDownloadUrl,
            IconUrl = mod.IconUrl,
            Version = mod.LatestVersion,
            UpdatedAt = mod.Updated,
            Downloads = mod.Downloads
        }).ToList();

        // 没有对应分类 Id、又带了关键词时，再按关键词过滤一遍，避免混进不相关的结果
        var note = "";
        if (category != null && !category.UsesCurseForge)
        {
            list = list.Where(mod => ModCategories.Matches(category.Local, mod)).ToList();
            total = list.Count;
        }

        var hasMore = category != null && !category.UsesCurseForge
            ? false
            : (page - 1) * pageSize + list.Count < total;

        if (list.Count == 0 && total == 0)
            note = "没有读取到 CurseForge 数据，请检查 API Key 与网络后重试。";

        return new SourceResult(list, total, hasMore, "CurseForge", note, page, pageSize);
    }

    // ---------- Nexus ----------

    private static async Task<SourceResult> QueryNexusAsync(string gameId, string query,
        int page, int pageSize, CategoryFilter? category, CancellationToken token,
        bool fallbackToCatalog = true)
    {
        var domain = NexusDomainFor(gameId);
        if (domain.Length == 0)
            return fallbackToCatalog
                ? QueryCatalog(gameId, query, page, pageSize, "这个游戏没有对应的 Nexus 专区，先显示内置精选。", category)
                : new SourceResult(Array.Empty<CatalogMod>(), 0, false, "Nexus Mods", "没有 Nexus 专区。", page, pageSize);

        // 未填 Key 时 Nexus 仍可匿名列出公开模组，只是不能直接下载
        var (items, total, hasMore) = await NexusClient.QueryModsAsync(
            domain, query, (page - 1) * pageSize, pageSize, token);

        if (items.Count == 0)
            return fallbackToCatalog
                ? QueryCatalog(gameId, query, page, pageSize,
                    "Nexus 没有返回数据，已回退到内置精选；可稍后重试或在浏览器打开 Nexus 查看。", category)
                : new SourceResult(Array.Empty<CatalogMod>(), 0, false, "Nexus Mods", "Nexus 没有返回数据。", page, pageSize);

        var list = items.Select(mod => new CatalogMod
        {
            GameId = gameId,
            Name = mod.Name,
            EnglishName = mod.Name,
            Description = mod.Summary.Length > 0 ? CleanText(mod.Summary) : "Nexus Mods 模组",
            Tags = Array.Empty<string>(),
            Source = "Nexus Mods",
            Url = $"https://www.nexusmods.com/{domain}/mods/{mod.ModId}",
            NexusDomain = domain,
            NexusModId = mod.ModId,
            IconUrl = mod.PictureUrl,
            Downloads = mod.Downloads
        }).ToList();

        var note = category != null
            ? "Nexus 不支持按功能分类筛选，这里显示的是该关键词下的全部 MOD。"
            : !NexusClient.IsConfigured
                ? "未填写 Nexus API Key：已匿名列出该游戏的全部 MOD，点卡片可去 Nexus 网页下载；填入免费 Key 后能读取版本信息，Premium 会员可在工具内直接下载。"
                : "";

        return new SourceResult(list, total, hasMore, "Nexus Mods", note, page, pageSize);
    }

    // ---------- Factorio ----------

    private static async Task<SourceResult> QueryFactorioAsync(string query, int page, int pageSize,
        CategoryFilter? category, CancellationToken token)
    {
        var (items, total) = await FactorioClient.QueryAsync(query, page, pageSize, token);
        var list = items.Select(mod => new CatalogMod
        {
            GameId = "factorio",
            Name = mod.Title,
            EnglishName = mod.Name,
            Description = mod.Summary.Length > 0 ? CleanText(mod.Summary) : "Factorio Mod Portal 模组",
            Tags = mod.Category.Length > 0 ? new[] { mod.Category } : Array.Empty<string>(),
            Source = "Factorio Mod Portal",
            Url = mod.PageUrl,
            DownloadUrl = "",
            IconUrl = mod.ThumbnailUrl,
            Version = mod.Latest?.Version ?? "",
            UpdatedAt = mod.UpdatedAt,
            Downloads = mod.Downloads
        }).ToList();

        var note = list.Count == 0 && total == 0
            ? "没有读取到 Factorio 模组，可点「打开站内搜索」去官方门户查看。"
            : "Factorio 模组文件需要登录官方账号下载：点卡片可打开门户页面。";
        if (category != null && list.Count > 0)
            note = "Factorio 门户不支持按功能分类筛选，这里显示的是该关键词下的全部模组。" + note;

        return new SourceResult(list, total, page * pageSize < total,
            "Factorio Mod Portal", note, page, pageSize);
    }

    // ---------- RaftModding（木筏求生） ----------

    private static async Task<SourceResult> QueryRaftModdingAsync(string query, int page, int pageSize,
        CancellationToken token, bool fallbackToCatalog = true)
    {
        var (items, total, hasMore) = await RaftModdingClient.SearchAsync(
            query, (page - 1) * pageSize, pageSize, token);

        if (items.Count == 0)
            return fallbackToCatalog
                ? QueryCatalog("raft", query, page, pageSize,
                    "RaftModding 暂时没有返回数据，可以先点「打开站内搜索」去官方站点查看。", null)
                : new SourceResult(Array.Empty<CatalogMod>(), 0, false, "RaftModding",
                    "RaftModding 没有返回数据。", page, pageSize);

        var list = items.Select(mod => new CatalogMod
        {
            GameId = "raft",
            Name = mod.Title,
            EnglishName = mod.Title,
            Description = mod.Description.Length > 0 ? CleanText(mod.Description) : "RaftModding 模组",
            Tags = mod.Category.Length > 0 ? new[] { ModCategories.Label(mod.Category) } : Array.Empty<string>(),
            Source = "RaftModding",
            Url = mod.PageUrl,
            DownloadUrl = mod.DownloadUrl,
            IconUrl = mod.IconUrl,
            Version = mod.Version,
            UpdatedAt = mod.Updated,
            Downloads = mod.Downloads
        }).ToList();

        var note = query.Trim().Length == 0
            ? $"RaftModding 官方接口：按下载量分页列出全部 {total} 个模组，点「下载安装」会把 .rmod 原样放进游戏的 mods 目录。"
            : $"RaftModding 站内搜索「{query.Trim()}」共 {total} 个模组，点「下载安装」会把 .rmod 原样放进游戏的 mods 目录。";

        return new SourceResult(list, total, hasMore, "RaftModding", note, page, pageSize);
    }

    // ---------- uMod ----------

    private static async Task<SourceResult> QueryUmodAsync(string gameId, string query,
        int page, int pageSize, CancellationToken token, bool fallbackToCatalog = true)
    {
        var gameSlug = UmodGames.TryGetValue(gameId, out var slug) ? slug : "";
        var result = gameSlug.Length == 0
            ? null
            : await UmodClient.SearchAsync(gameSlug, query, page, pageSize, token);

        if (result == null || result.Items.Count == 0)
            return fallbackToCatalog
                ? QueryCatalog(gameId, query, page, pageSize,
                    "uMod 暂时没有返回数据，先显示内置精选；检查网络后刷新即可重新全量收录。", null)
                : new SourceResult(Array.Empty<CatalogMod>(), 0, false, "uMod",
                    "uMod 没有返回数据。", page, pageSize);

        var list = result.Items.Select(item => new CatalogMod
        {
            GameId = gameId,
            Name = item.Name,
            EnglishName = item.Name,
            Description = item.Description.Length > 0
                ? CleanText(item.Description)
                : "uMod Oxide 服务端插件，下载后放进 oxide/plugins 目录。",
            Tags = new[] { item.Author.Length > 0 ? item.Author : "uMod" },
            Source = "uMod",
            Url = item.PageUrl,
            DownloadUrl = item.FileUrl,
            IconUrl = item.IconUrl,
            Version = item.Version,
            UpdatedAt = item.Updated,
            Downloads = item.Downloads
        }).ToList();

        var note = query.Trim().Length == 0
            ? $"uMod 插件站：按下载量分页列出全部 Rust 插件（约 {result.Total} 个），点「下载安装」会把 .cs 放进 oxide/plugins；版本号取自插件列表。"
            : $"uMod 站内搜索「{query.Trim()}」共约 {result.Total} 个插件，点「下载安装」会把 .cs 放进 oxide/plugins。";

        return new SourceResult(list, result.Total, result.HasMore, "uMod", note, page, pageSize);
    }

    // ---------- Thunderstore ----------

    private static async Task<SourceResult> QueryThunderstoreAsync(string gameId, string query,
        int page, int pageSize, CancellationToken token, bool fallbackToCatalog = true)
    {
        // Thunderstore 列表接口固定 20 条/页，翻页与总数都按这个值计算
        const int perPage = 20;

        var community = ThunderstoreClient.CommunityFor(gameId);
        if (community.Length == 0)
            return fallbackToCatalog
                ? QueryCatalog(gameId, query, page, pageSize, "这个游戏没有 Thunderstore 社区，先显示内置精选。", null)
                : new SourceResult(Array.Empty<CatalogMod>(), 0, false, "Thunderstore", "没有社区。", page, pageSize);

        var result = await ThunderstoreClient.GetListingAsync(community, page, query, token);
        if (result == null || result.Items.Count == 0)
            return fallbackToCatalog
                ? QueryCatalog(gameId, query, page, pageSize,
                    "Thunderstore 暂时没有返回数据，先显示内置精选；也可以点「打开站内搜索」去社区页查看。", null)
                : new SourceResult(Array.Empty<CatalogMod>(), 0, false, "Thunderstore", "Thunderstore 没有返回数据。", page, pageSize);

        var list = result.Items.Select(item => new CatalogMod
        {
            GameId = gameId,
            Name = item.Name,
            EnglishName = item.Name,
            Description = item.Description.Length > 0 ? CleanText(item.Description) : "Thunderstore 社区模组",
            Tags = item.Categories.Take(3).ToArray(),
            Source = "Thunderstore",
            Url = item.PageUrl,
            ThunderstorePackage = item.Package,
            IconUrl = item.IconUrl,
            Downloads = item.Downloads,
            // 列表里已经带了更新时间，卡片就不必再逐条请求版本接口
            UpdatedAt = item.Updated
        }).ToList();

        var note = query.Trim().Length == 0
            ? $"Thunderstore 公开接口：按下载量分页列出社区全部 {result.Total} 个模组，展开卡片可直接下载历史版本。"
            : $"Thunderstore 站内搜索「{query.Trim()}」共 {result.Total} 个模组，展开卡片可直接下载历史版本。";

        return new SourceResult(list, result.Total, page * perPage < result.Total,
            "Thunderstore", note, page, perPage);
    }

    // ---------- 内置精选 ----------

    private static SourceResult QueryCatalog(string gameId, string query, int page, int pageSize,
        string note, CategoryFilter? category = null)
    {
        var key = query.Trim();
        var filtered = ModCatalog.For(gameId)
            .Where(mod => key.Length == 0 || Matches(mod, key))
            .Where(mod => category == null || ModCategories.Matches(category.Local, mod))
            .ToList();

        var total = filtered.Count;
        var items = filtered.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        if (note.Length == 0)
            note = "内置精选只收录常用热门模组，其中只有少数 GitHub 托管的能直接下载；在 MOD 下载页的「站点 API Key」里填好免费 Key 后可分页浏览全部 MOD。";

        return new SourceResult(items, total, page * pageSize < total,
            "内置精选", note, page, pageSize);
    }

    private static bool Matches(CatalogMod mod, string key) =>
        mod.Name.Contains(key, StringComparison.OrdinalIgnoreCase)
        || mod.EnglishName.Contains(key, StringComparison.OrdinalIgnoreCase)
        || mod.Description.Contains(key, StringComparison.OrdinalIgnoreCase)
        || mod.Tags.Any(tag => tag.Contains(key, StringComparison.OrdinalIgnoreCase));

    private static string CleanText(string text)
    {
        var clean = string.Join(" ", text.Replace("\r", " ").Replace("\n", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return clean.Length > 200 ? clean[..200] + "..." : clean;
    }
}
