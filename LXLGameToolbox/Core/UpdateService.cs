using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace LXLGameToolbox.Core;

/// <summary>
/// 工具箱自身的在线更新：读取 LXL-Games-Tool 的 Release，下载 zip 包，
/// 退出后由脚本替换程序文件并重新启动。
/// </summary>
public static class UpdateService
{
    public const string Owner = "louxiaole";
    public const string Repo = "LXL-Games-Tool";

    /// <summary>用于查询 Release 的虚拟工具定义（不属于工具列表）。</summary>
    public static readonly ToolDefinition Toolbox = new()
    {
        Id = "toolbox-self",
        Name = AppState.AppName,
        Description = "工具箱自身",
        Category = "工具箱",
        ZoneId = ZoneRegistry.Self,
        Owner = Owner,
        Repo = Repo,
        ExeName = "LXLGameToolbox.exe",
        Vendor = "小乐自制"
    };

    /// <summary>当前版本的内置更新说明：获取不到线上日志时作为兜底。</summary>
    public static string BuiltInNotes =>
        $"{AppState.VersionText} 更新内容\n" +
        "【本次更新】网站更新：启动时先查自建更新站（app-update-server）登记的版本，没有新版本或站点不可用时回退 GitHub Releases；更新说明、发布时间、安装包大小取自站点\n" +
        "【本次更新】工具详情新增「下载网站」，发布时间与安装包大小不再留空；小乐商店百科接入自动更新，可直接在工具箱内下载安装\n" +
        "【本次更新】工具与 MOD 页面改为按分类展示，专区更名「游戏工具专区」，工具介绍写明支持的游戏版本、开服与联机方式、可修改的数值等实际功能\n" +
        "【本次更新】本机 MOD 识别改为读取 MOD 自带的 mod.json / manifest.json，显示真实名称、版本与作用；mods.txt 等加载器配置不再算作 MOD，框架目录单独标注\n" +
        "【本次更新】MOD 管理重做（搜索、多选批量操作、从文件安装、导出、内置教程）与新增的「我的游戏」「游戏启动」「人渣专区」等内容，见下方完整列表\n" +
        "· 工具与 MOD 页面改为按分类展示：专区更名为「游戏工具专区」，工具卡片与详情直接介绍用途（启动器 / 服务器管理 / 百科查询 / 实时修改器），不再标注作者；MOD 页的「我自制」统一改为「工具箱收录」「精选 MOD」\n" +
        "· 新增「我的游戏」：自动识别本机 Steam / Epic / GOG 游戏，卡片显示封面、中文名、英文原名、类型与安装路径，点卡片进入该游戏的管理页\n" +
        "· 每个游戏都能管理 MOD：自动推测 MOD 目录，已安装的 MOD 支持启用 / 禁用、删除（移入回收站）与检查更新\n" +
        "· 「我的游戏」自动补齐 Steam 游戏的中文名、官方封面、商店简介与游戏类型（缓存到本地，搜索中文名也能命中）；商店本身没有中文名的游戏用内置译名兜底，卡片与管理页都同时显示英文原名\n" +
        "· MOD 专区扩展到 179 款单机游戏（我的世界由 LXLPCL 启动器提供，不重复收录）；缺少封面的游戏会自动从 Steam 官方图下载并缓存\n" +
        "· MOD 名称自动识别中文：内置词典 + 本地缓存 + 免费在线翻译，标题显示「中文名 | 英文原名」，翻译失败保留英文\n" +
        "· 每个游戏专区新增置顶「前置框架」卡：先装 SKSE / SMAPI / tModLoader / BepInEx / REFramework 等框架，再装依赖它的 MOD；有官方直链的框架提供「下载」和「下载安装」两种方式，下载安装会按识别到的游戏目录自动解压，其余保留官网入口；「使用提示」与「前置框架」都可以点标题收起或展开\n" +
        "· 前置框架自动检测是否已安装：按标志文件（如 SMAPI 的 StardewModdingAPI.exe、BepInEx 目录）判断并显示「已安装 / 未安装」；MOD 卡片固定提供「下载」与「下载安装」，前置装好前「下载安装」置灰，装好后自动可点击，下载完直接解压到 MOD 目录；SMAPI 这类安装包会在下载后启动官方安装程序并自动等待检测\n" +
        "· 模拟人生 4 专区补上邪恶包 WickedWhims 与简体汉化语言包，并补充 WickedWhims / MCCC 等常用模组的中文名映射\n" +
        "· 游戏 MOD 专区新增搜索框：按游戏名称、英文标识、副标题或标签即时筛选，没匹配时提示去常用 MOD 网站搜索\n" +
        "· MOD 专区新增「功能分类」胶囊：模拟人生 4 提供服装、化妆、睫毛、发型、皮肤、家具、建造、玩法、汉化等分类并自动对应 CurseForge 分类，其余游戏使用通用分类并补充 CurseForge 大类，点一下即可按分类筛选\n" +
        "· 配置 CurseForge API Key 后，启动时自动补充平台上的游戏专区（最多 60 个）\n" +
        "· MOD 榜单卡片点一下即展开详情：来源、完整简介、可下载的历史版本与对应更新日期\n" +
        "· 每个版本都可以「下载」到默认下载目录，或「直接安装」到该游戏的 MOD 目录\n" +
        "· Rust 专区接入 uMod 插件直链：无需登录即可下载 .cs 插件，并读取文件头部的版本号；「直接安装」会放进服务端的 oxide/plugins 目录\n" +
        "· 修复 Rust 专区只识别出少量 MOD、也不能直接下载：接入 uMod 全量插件列表（站点共 1710 个，其中 Rust 约 1600 个），按下载量分页列出，列表直接带回版本号、作者、下载量与图标，点「下载安装」即把 .cs 放进 oxide/plugins\n" +
        "· Nexus Mods 列表改为匿名读取公开接口：不填 API Key 也能分页浏览该游戏的全部 MOD（天际 14 万+、赛博朋克 2077 2.5 万+），点卡片去网页下载；填 Key 可读版本，Premium 会员可在工具内直接下载\n" +
        "· MOD 专区新增「中文 / 原文」显示切换：默认把 MOD 名称与简介翻译成中文（在线机器翻译，鼠标悬停可看原文），切到「原文」显示来源站原版；详情页也能对照完整原文，选择会记住\n" +
        "· 英灵神殿、致命公司等 25 个专区接入 Thunderstore 公开接口：无需 API Key 即可按下载量分页浏览社区全部模组（英灵神殿 8000+、致命公司 39000+、R.E.P.O. 5000+、PEAK 2000+），展开卡片可下载并安装任意历史版本\n" +
        "· 工具箱首页与「关于」页新增「桌面快捷方式」：一键在桌面生成工具箱图标，双击即启动\n" +
        "· MOD 专区改为按来源分页列出该游戏的全部 MOD（每页可选 20 / 50 / 100 个），参照 PCL 的浏览列表\n" +
        "· 设置页新增 CurseForge API Key：填好后可分页收录全部 MOD，并在工具内直接下载安装；Nexus 列表无需 Key 也能浏览，填免费 Key 可读取版本信息（下载仍受官方 Premium 限制）\n" +
        "· 网络请求自动读取 Windows 系统代理，代理不可用时回退直连，开着代理工具也能正常下载\n" +
        "· MOD 专区新增 13 款游戏：木筏求生、星球工匠、绿色地狱、漫漫长夜、城市：天际线 II、对马岛之魂、最终幻想 16、卧龙：苍天陨落、战神：诸神黄昏、最后生还者 第一部、极限竞速：地平线 5、庄园领主、风暴之城\n" +
        "· MOD 专区再扩充 21 款游戏：杀戮尖塔、黑神话：悟空、绝地潜兵 2、艾尔登法环：黑夜君临、空洞骑士：丝之歌、哈迪斯、哈迪斯 2、战锤 40K：星际战士 2、潜行者 2、龙腾世纪：影障守护者、战锤 40K：暗潮、战锤 40K：行商浪人、雨中冒险：回归、核选项、内容警告、Schedule I、PEAK、R.E.P.O.、我们之中、ULTRAKILL、三角符文，全部补齐随包封面与对应来源站点\n" +
        "· MOD 专区第三批扩充 26 款游戏：辐射 76、生化危机 8 / 2 重制版、地铁：离去、消逝的光芒 1 / 2、泰坦陨落 2（Northstar）、星球大战 绝地两部曲、原子之心、全面战争系列补齐（中世纪 2 / 幕府将军 2 / 罗马 2 / 阿提拉 / 战锤 2）、文明 7、狂热运输 2、我的夏季汽车、废品机械师、盖瑞模组、腐烂国度 2、孤岛惊魂 5、黑暗之魂 2、以撒的结合、潜渊症、匹诺曹的谎言，并修复全面战争与黑暗之魂系列安装后匹配不到专区的遗漏\n" +
        "· 修复七日杀专区搜不到任何 MOD：补上 Nexus Mods 来源（7000+ 模组）与 7D2D Mods 专门模组站，「我的游戏」也能按名称识别七日杀\n" +
        "· 模拟人生 4 新增「成人」功能分类：邪恶包官网下载页推荐内容全部收录——35 位官方动画作者、官方扩展、核心模组（邪恶癖好 / 成人电视 / 地下室等）、身体网格、服装、道具与 10 种语言翻译共 83 条；成人分类下再细分动画 / 玩法 / 身体 / 服装 / 道具 / 汉化六个子分类，站点新增 WickedCC 与 LoversLab\n" +
        "· 修复 MOD 介绍机翻：模组名 / 品牌词不再被音译（占位保护后翻译），残留英文的句子自动换引擎重翻\n" +
        "· 机翻强化：新增有道神经翻译主引擎（国内直连质量更好），有道 → MyMemory → Google 自动降级；单句失败不再拖垮整篇，译后自动修正常见误译\n" +
        "· 模拟人生 4 成人向条目支持版本识别与直接下载：WickedCC 镜像站约 30 个条目自动解析版本号与直链，中 / 西 / 俄 / 日 / 德翻译也都能一键下载安装\n" +
        "· 所有游戏补齐功能分类：通用外观、画质、玩法、便利、界面、武器、地图、剧情、平衡、汉化、音效、建筑、载具、工具，天际、博德之门 3、星露谷、英灵神殿、幻兽帕鲁、木筏求生、赛博朋克 2077、艾尔登法环、辐射 4、GTA 5 还有专属分类\n" +
        "· 扩充热门 MOD 中文词条，并补充 CurseForge 分类名中文映射，MOD 列表中文显示更完整\n" +
        "· 深色主题文字进一步提亮、壁纸遮罩加深，偏暗主题下说明文字也清晰可读\n" +
        "· 设置页新增「字体大小」：小 / 标准 / 大 / 特大，整体放大文字、按钮与列表\n" +
        "· 每次打开工具箱都会弹窗展示当前版本的更新日志，弹窗内可勾选「不再提示」，设置页可随时重新开启\n" +
        "· 启动检测到新版本时弹出更新窗口：显示更新内容，可立即更新（带进度）或稍后再说；左上角版本号旁会常驻「发现新版本」提示，随时可点开更新\n" +
        "· 新增 6 套动漫人物主题与壁纸：初音未来·演唱会、蕾姆·月夜森林、亚丝娜·城堡、时崎狂三·时钟塔、祢豆子·紫藤夜、02·樱花黄昏\n" +
        "· 下载前可先选择保存位置，勾选「以后都用这个文件夹」后不再询问；默认保存到工具箱根目录「下载」；MOD「下载安装」直接装进游戏 MOD 目录\n" +
        "· MOD 专区新增「只看已安装的游戏」筛选：按「我的游戏」识别到的本机游戏，只显示能在工具箱里下载 MOD 的专区，并显示本机识别了多少款\n" +
        "· 游戏 MOD 管理页新增「去 MOD 专区下载」：一键跳到这款游戏的 MOD 下载板块，没有对应专区时打开 MOD 专区首页\n" +
        "· 「我的游戏」与 MOD 专区的对应更准：除了游戏名称，还会按 Steam appId 匹配，新收录的游戏也能自动对应\n" +
        "· MOD 展开与详情新增「MOD 介绍」：自动读取来源站的完整说明并翻译成中文，可随时在「中文 / 原文」之间切换对照\n" +
        "· MOD 专区「全部」改为同时汇总所有可用来源：不再只显示第一个有数据的站点，同名模组去重后按下载量排序，条目少的站点不会再挡住其他站点的全量列表\n" +
        "· 木筏求生专区接入 RaftModding 官方接口：无需登录即可按下载量浏览全部 384 个模组（Thunderstore 社区只有 3 个），「下载安装」会把 .rmod 原样放进游戏的 mods 目录\n" +
        "· 工具详情新增「下载网站」一行：自制工具直接打开 GitHub Releases，第三方工具打开官网下载页；「发布时间 / 安装包大小」优先显示线上版本信息，取不到时用本机程序的文件日期与所在目录大小补上\n" +
        "· 小乐商店百科接入 GitHub Release 自动更新：详情页显示最新版本、发布时间、安装包大小与更新说明，可直接在工具箱内下载安装 / 更新\n" +
        "· 游戏工具专区的介绍写得更具体：分别列出支持的游戏版本与加载器、开服与联机方式、百科收录的数据量、可修改的数值与画廊解锁等实际功能\n" +
        "· 本机 MOD 识别更准确：读取 SCUM / UE4SS 的 mod.json 显示真实名称、版本与玩法说明，mods.txt 等加载器配置不再算作 MOD，框架目录补上中文说明\n" +
        "· 补齐木筏求生、星球工匠、绿色地狱等 13 款游戏的专区封面，进入专区不再显示空白横幅";

    /// <summary>取指定版本的更新说明：优先更新站登记的更新日志，其次线上 Release 正文，取不到时用内置说明。</summary>
    public static async Task<string> GetNotesAsync(string version, CancellationToken token = default)
    {
        try
        {
            var site = await CheckSiteAsync(false, token);
            if (site != null && !string.IsNullOrWhiteSpace(site.Body) &&
                string.Equals(site.DisplayVersion, VersionUtil.Normalize(version), StringComparison.OrdinalIgnoreCase))
            {
                return site.Body.Trim();
            }
        }
        catch (Exception ex)
        {
            Logger.Info("读取站点更新说明失败：" + ex.Message);
        }

        try
        {
            var release = await FindReleaseAsync(version, token);
            if (release != null && !string.IsNullOrWhiteSpace(release.Body)) return release.Body.Trim();
        }
        catch (Exception ex)
        {
            Logger.Info("读取线上更新说明失败：" + ex.Message);
        }

        return BuiltInNotes;
    }

    /// <summary>更新站（app-update-server）上登记的工具箱版本信息，取不到时返回 null。</summary>
    public static async Task<ReleaseInfo?> CheckSiteAsync(bool forceRefresh = false,
        CancellationToken token = default) =>
        await SiteUpdateClient.GetLatestAsync(SiteUpdateClient.AppName, AppState.VersionText,
            forceRefresh, token);

    public static async Task<ReleaseInfo?> CheckLatestAsync(bool forceRefresh = false,
        CancellationToken token = default) =>
        await GitHubClient.GetLatestAsync(Toolbox, forceRefresh, token);

    public static async Task<IReadOnlyList<ReleaseInfo>> GetReleasesAsync(int count = 20,
        bool forceRefresh = false, CancellationToken token = default) =>
        await GitHubClient.GetReleasesAsync(Toolbox, count, forceRefresh, token);

    /// <summary>线上版本是否比当前版本新。</summary>
    public static bool IsNewer(ReleaseInfo? release) =>
        release != null && VersionUtil.IsNewer(release.DisplayVersion, AppState.VersionText);

    /// <summary>
    /// 检查线上是否有新版本：先查自建更新站登记的版本，站点没有新版本或不可用时回退 GitHub Releases；
    /// GitHub 的 /releases/latest 不含预发布版本，未命中时再扫描版本列表。
    /// </summary>
    public static async Task<ReleaseInfo?> CheckNewerAsync(bool forceRefresh = false,
        CancellationToken token = default)
    {
        try
        {
            var site = await CheckSiteAsync(forceRefresh, token);
            if (IsNewer(site)) return site;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info("站点更新检查失败：" + ex.Message);
        }

        var latest = await CheckLatestAsync(forceRefresh, token);
        if (IsNewer(latest)) return latest;

        IReadOnlyList<ReleaseInfo> releases;
        try
        {
            releases = await GetReleasesAsync(20, forceRefresh, token);
        }
        catch (Exception ex)
        {
            Logger.Info("扫描全部版本失败：" + ex.Message);
            return null;
        }

        ReleaseInfo? best = null;
        foreach (var release in releases)
        {
            if (!IsNewer(release)) continue;
            if (best == null || VersionUtil.Compare(release.DisplayVersion, best.DisplayVersion) > 0)
                best = release;
        }
        return best;
    }

    /// <summary>找到与指定版本对应的 Release（用于版本更新后的说明弹窗）。</summary>
    public static async Task<ReleaseInfo?> FindReleaseAsync(string version, CancellationToken token = default)
    {
        var releases = await GetReleasesAsync(20, false, token);
        return releases.FirstOrDefault(release =>
            string.Equals(release.DisplayVersion, VersionUtil.Normalize(version), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 下载并安装新版本：下载 zip → 解压到 Data\update → 启动替换脚本 → 关闭工具箱。
    /// </summary>
    public static async Task ApplyAsync(ReleaseInfo release, IProgress<DownloadInfo>? progress = null,
        CancellationToken token = default)
    {
        if (string.IsNullOrEmpty(release.AssetUrl))
            throw new InvalidOperationException("该版本没有提供 zip 更新包，请前往官网或 Releases 页面手动下载。");

        var version = release.DisplayVersion;
        var zipPath = Path.Combine(ConfigStore.DownloadDir, $"toolbox-{version}.zip");
        var extractDir = Path.Combine(AppState.DataDir, "update", version);

        AppState.SetStatus($"正在下载工具箱 {version} ...");
        await Downloader.DownloadAsync(release.AssetUrl, zipPath, progress, token);

        if (Directory.Exists(extractDir))
        {
            try { Directory.Delete(extractDir, true); }
            catch (Exception ex) { Logger.Info($"清理旧更新目录失败：{ex.Message}"); }
        }

        Directory.CreateDirectory(extractDir);
        ZipFile.ExtractToDirectory(zipPath, extractDir, true);

        var sourceDir = ResolveSourceDir(extractDir);
        if (!File.Exists(Path.Combine(sourceDir, ExeFile)))
        {
            throw new InvalidOperationException(
                "更新包里没有找到 LXLGameToolbox.exe，请前往 Releases 页面手动下载完整压缩包。");
        }

        AppState.SetStatus($"工具箱 {version} 下载完成，正在准备更新 ...");
        Logger.Info($"工具箱更新包已解压：{sourceDir}");

        LaunchReplacer(sourceDir);
    }

    private const string ExeFile = "LXLGameToolbox.exe";

    /// <summary>更新包偶尔会套一层文件夹，这里定位真正放着 exe 的目录。</summary>
    private static string ResolveSourceDir(string extractDir)
    {
        if (File.Exists(Path.Combine(extractDir, ExeFile))) return extractDir;

        var found = Directory.GetFiles(extractDir, ExeFile, SearchOption.AllDirectories).FirstOrDefault();
        return found == null ? extractDir : Path.GetDirectoryName(found)!;
    }

    /// <summary>
    /// 写一个等待本进程退出后替换文件并重新启动的脚本。
    /// 脚本必须带 BOM 保存：Windows PowerShell 5.1 用 ANSI 解码无 BOM 的 UTF-8 脚本，
    /// 中文路径会变成乱码，导致替换静默失败。
    /// </summary>
    private static void LaunchReplacer(string extractDir)
    {
        var updateDir = Path.Combine(AppState.DataDir, "update");
        Directory.CreateDirectory(updateDir);
        var scriptPath = Path.Combine(updateDir, "apply-update.ps1");
        var logPath = Path.Combine(AppState.LogDir, "update.log");
        Directory.CreateDirectory(AppState.LogDir);

        var script = new StringBuilder()
            .AppendLine("$ErrorActionPreference = 'Continue'")
            .AppendLine($"$target = {Quote(AppState.BaseDir.TrimEnd('\\'))}")
            .AppendLine($"$source = {Quote(extractDir.TrimEnd('\\'))}")
            .AppendLine($"$exe = {Quote(Path.Combine(AppState.BaseDir, ExeFile))}")
            .AppendLine($"$log = {Quote(logPath)}")
            .AppendLine("function Write-Log([string]$text) {")
            .AppendLine("    Add-Content -LiteralPath $log -Value ((Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + '  ' + $text) -Encoding UTF8")
            .AppendLine("}")
            .AppendLine("Write-Log \"开始替换：$source -> $target\"")
            .AppendLine($"$procId = {Environment.ProcessId}")
            .AppendLine("for ($i = 0; $i -lt 120; $i++) {")
            .AppendLine("    if (-not (Get-Process -Id $procId -ErrorAction SilentlyContinue)) { break }")
            .AppendLine("    Start-Sleep -Milliseconds 500")
            .AppendLine("}")
            .AppendLine("Start-Sleep -Milliseconds 800")
            .AppendLine("$failed = @()")
            .AppendLine("$files = Get-ChildItem -LiteralPath $source -File -Recurse -ErrorAction SilentlyContinue | Where-Object { $_.Extension -ne '.ps1' }")
            .AppendLine("foreach ($file in $files) {")
            .AppendLine("    $relative = $file.FullName.Substring($source.Length).TrimStart('\\')")
            .AppendLine("    $dest = Join-Path $target $relative")
            .AppendLine("    $destDir = Split-Path -Parent $dest")
            .AppendLine("    if ($relative -match '\\\\' -and -not (Test-Path -LiteralPath $destDir)) { New-Item -ItemType Directory -Path $destDir -Force | Out-Null }")
            .AppendLine("    $ok = $false")
            .AppendLine("    for ($attempt = 0; $attempt -lt 30; $attempt++) {")
            .AppendLine("        try {")
            .AppendLine("            Copy-Item -LiteralPath $file.FullName -Destination $dest -Force -ErrorAction Stop")
            .AppendLine("            $ok = $true")
            .AppendLine("            break")
            .AppendLine("        } catch { Start-Sleep -Milliseconds 300 }")
            .AppendLine("    }")
            .AppendLine("    if (-not $ok) { $failed += $relative }")
            .AppendLine("}")
            .AppendLine("if ($failed.Count -gt 0) {")
            .AppendLine("    Write-Log ('替换失败：' + ($failed -join ', '))")
            .AppendLine("} else {")
            .AppendLine("    Write-Log '文件替换完成'")
            .AppendLine("}")
            .AppendLine("Start-Sleep -Milliseconds 500")
            .AppendLine("Start-Process -FilePath $exe -ErrorAction SilentlyContinue")
            .AppendLine("Start-Sleep -Seconds 2")
            .AppendLine("Remove-Item -LiteralPath $source -Recurse -Force -ErrorAction SilentlyContinue")
            .AppendLine("Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue")
            .ToString();

        File.WriteAllText(scriptPath, script, new UTF8Encoding(true));

        Process.Start(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        });

        Logger.Info("更新脚本已启动，工具箱即将退出并自动替换文件");
        AppState.SetStatus("正在更新工具箱，程序将自动重启 ...");
    }

    /// <summary>脚本里的路径用单引号包起来，单引号本身需要转义成两个。</summary>
    private static string Quote(string path) => $"'{path.Replace("'", "''")}'";
}
