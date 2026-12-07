using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace LXLGameToolbox.Core;

/// <summary>解析出的前置框架官方文件：直链 + 文件名。</summary>
public sealed record FrameworkFile(string Url, string FileName)
{
    public bool IsArchive => FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
}

/// <summary>自动安装完成后的结果：下载文件、实际安装目录与文件数；InstallerStarted 表示已启动官方安装程序。</summary>
public sealed record FrameworkInstallResult(string FilePath, string TargetDir, int FileCount, bool InstallerStarted = false);

/// <summary>
/// 前置框架直链解析与下载：GitHub Release、Thunderstore 包与已知直链都能在工具箱内直接下载，
/// 只有必须人工登录 / 走 Steam 的框架保留「前往官网」。
/// </summary>
public static class FrameworkDownloader
{
    private const string ThunderstoreApi = "https://thunderstore.io/api/experimental/package/";

    /// <summary>该框架是否能在工具箱内直接下载。</summary>
    public static bool CanDownload(ModFramework framework) =>
        framework.DirectUrl.Length > 0
        || framework.GitHubRepo.Length > 0
        || framework.ThunderstorePackage.Length > 0;

    /// <summary>框架文件统一保存到「默认下载目录\frameworks」。</summary>
    public static string TargetDir => Path.Combine(ConfigStore.DownloadDir, "frameworks");

    /// <summary>解析最新官方文件地址；无法解析时返回 null（界面会提示前往官网）。</summary>
    public static async Task<FrameworkFile?> ResolveAsync(ModFramework framework, CancellationToken token = default)
    {
        if (!CanDownload(framework)) return null;

        if (framework.DirectUrl.Length > 0)
        {
            var name = framework.DirectFileName.Length > 0
                ? framework.DirectFileName
                : FileNameFrom(framework.DirectUrl, framework.Name);
            return new FrameworkFile(framework.DirectUrl, name);
        }

        if (framework.GitHubRepo.Length > 0)
            return await ResolveGitHubAsync(framework, token);

        return await ResolveThunderstoreAsync(framework, token);
    }

    /// <summary>该框架是否支持下载后自动安装到游戏目录。</summary>
    public static bool CanAutoInstall(ModFramework framework) =>
        framework.AutoInstall && CanDownload(framework);

    /// <summary>按专区 Id 找到本机游戏安装目录（Steam / Epic / GOG 扫描结果）。</summary>
    public static string? ResolveGameDir(string zoneId)
    {
        if (string.IsNullOrWhiteSpace(zoneId)) return null;

        var games = InstalledGameScanner.Cached;
        if (games.Count == 0) games = InstalledGameScanner.Scan();

        var match = games.FirstOrDefault(game =>
            string.Equals(game.GameZoneId, zoneId, StringComparison.OrdinalIgnoreCase));
        return string.IsNullOrWhiteSpace(match?.InstallPath) ? null : match.InstallPath;
    }

    /// <summary>检查某个框架是否已经出现在游戏目录里（按登记的标志文件 / 文件夹判断）。</summary>
    public static bool IsInstalled(ModFramework framework, string? gameDir)
    {
        if (string.IsNullOrWhiteSpace(gameDir) || string.IsNullOrWhiteSpace(framework.DetectPath)) return false;

        var relative = framework.DetectPath.Trim().Replace('/', Path.DirectorySeparatorChar);
        var path = Path.Combine(gameDir, relative);
        return File.Exists(path) || Directory.Exists(path);
    }

    /// <summary>
    /// 该专区的前置是否已经装好：没有可检测的前置时视为就绪，有可检测项时任一项命中即视为就绪。
    /// </summary>
    public static bool ArePrerequisitesReady(string zoneId, string? gameDir = null)
    {
        gameDir ??= ResolveGameDir(zoneId);
        if (string.IsNullOrWhiteSpace(gameDir)) return false;

        var detectable = ModRegistry.FrameworksFor(zoneId).Where(f => f.DetectPath.Length > 0).ToList();
        if (detectable.Count == 0) return true;

        return detectable.Any(f => IsInstalled(f, gameDir));
    }

    /// <summary>下载并自动解压安装到识别到的游戏目录，返回安装结果。</summary>
    public static async Task<FrameworkInstallResult> DownloadAndInstallAsync(ModFramework framework, string zoneId,
        IProgress<DownloadInfo>? progress = null, CancellationToken token = default)
    {
        var file = await ResolveAsync(framework, token);
        if (file == null) throw new IOException("没有找到可用的官方直链，请前往官网下载。");
        if (!file.IsArchive)
            throw new IOException("该框架是 7z / exe 安装包，暂不支持自动安装，请用「下载」后手动安装。");

        var gameDir = ResolveGameDir(zoneId)
            ?? throw new IOException("未在本机识别到该游戏的安装目录，请确认游戏已安装，或先用「下载」手动安装。");

        Directory.CreateDirectory(TargetDir);
        var path = Path.Combine(TargetDir, SafeFileName(file.FileName));
        await Downloader.DownloadAsync(file.Url, path, progress, token, requireZip: true);

        // 安装程序型框架（如 SMAPI）：解压安装包并启动官方安装程序，由安装程序写入游戏目录
        if (framework.InstallerFile.Length > 0)
        {
            var extractDir = Path.Combine(TargetDir, "installer", SafeFileName(Path.GetFileNameWithoutExtension(file.FileName)));
            if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true);
            await Task.Run(() => ModInstallService.Install(path, extractDir), token);

            var installer = FindInstaller(extractDir, framework.InstallerFile)
                ?? throw new IOException($"安装包里没有找到官方安装程序（{framework.InstallerFile}）。");
            Process.Start(new ProcessStartInfo
            {
                FileName = installer,
                WorkingDirectory = Path.GetDirectoryName(installer)!,
                UseShellExecute = true
            });
            return new FrameworkInstallResult(path, Path.GetDirectoryName(installer)!, 0, true);
        }

        var targetDir = string.IsNullOrWhiteSpace(framework.InstallSubDir)
            ? gameDir
            : Path.Combine(gameDir, framework.InstallSubDir);
        var count = await Task.Run(() => ModInstallService.Install(path, targetDir), token);
        return new FrameworkInstallResult(path, Path.GetFullPath(targetDir), count);
    }

    /// <summary>在解压出的安装包里找到官方安装程序：优先精确文件名，其次任意 install 开头的 bat / cmd / exe。</summary>
    private static string? FindInstaller(string dir, string preferred)
    {
        var files = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).ToList();
        var exact = files.FirstOrDefault(file =>
            string.Equals(Path.GetFileName(file), preferred, StringComparison.OrdinalIgnoreCase));
        if (exact != null) return exact;

        foreach (var ext in new[] { ".bat", ".cmd", ".exe" })
        {
            var hit = files.FirstOrDefault(file =>
                file.EndsWith(ext, StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(file).Contains("install", StringComparison.OrdinalIgnoreCase));
            if (hit != null) return hit;
        }

        return null;
    }

    /// <summary>解析并下载到本地，返回保存路径。</summary>
    public static async Task<string> DownloadAsync(ModFramework framework, IProgress<DownloadInfo>? progress = null,
        CancellationToken token = default)
    {
        var file = await ResolveAsync(framework, token);
        if (file == null) throw new IOException("没有找到可用的官方直链，请前往官网下载。");

        Directory.CreateDirectory(TargetDir);
        var target = Path.Combine(TargetDir, SafeFileName(file.FileName));
        await Downloader.DownloadAsync(file.Url, target, progress, token, requireZip: file.IsArchive);
        return target;
    }

    private static async Task<FrameworkFile?> ResolveGitHubAsync(ModFramework framework, CancellationToken token)
    {
        var repo = framework.GitHubRepo;
        var slash = repo.IndexOf('/');
        if (slash <= 0 || slash >= repo.Length - 1) return null;

        var tool = new ToolDefinition
        {
            Id = "fw-" + repo.ToLowerInvariant(),
            Name = framework.Name,
            Description = framework.Note,
            Category = "MOD",
            ZoneId = ZoneRegistry.Mods,
            Owner = repo[..slash],
            Repo = repo[(slash + 1)..]
        };

        // 前置框架的资产可能是 exe / 7z，不只是 zip，所以接受任意资产
        var releases = await GitHubClient.GetReleasesAsync(tool, 1, forceRefresh: true, token: token,
            anyAsset: true, preferAsset: framework.GitHubAsset);
        var release = releases.FirstOrDefault();
        if (release == null || !release.HasAsset) return null;

        var name = release.AssetName.Length > 0 ? release.AssetName : framework.Name + FileNameFrom(release.AssetUrl, "");
        return new FrameworkFile(release.AssetUrl, name);
    }

    private static async Task<FrameworkFile?> ResolveThunderstoreAsync(ModFramework framework, CancellationToken token)
    {
        var package = framework.ThunderstorePackage;
        var slash = package.IndexOf('/');
        if (slash <= 0 || slash >= package.Length - 1) return null;

        var json = await NetClient.TryGetStringAsync(ThunderstoreApi + package + "/", token);
        if (string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("latest", out var latest)) return null;

            var url = ReadString(latest, "download_url");
            if (url.Length == 0) return null;

            var version = ReadString(latest, "version_number");
            var name = package[(slash + 1)..];
            var fileName = url.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                ? FileNameFrom(url, name)
                : $"{name}-{version}.zip";
            return new FrameworkFile(url, fileName);
        }
        catch (Exception ex)
        {
            Logger.Info($"解析 Thunderstore 框架 {package} 失败：{ex.Message}");
            return null;
        }
    }

    private static string ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static string FileNameFrom(string url, string fallback)
    {
        try
        {
            var path = new Uri(url).AbsolutePath;
            var name = Path.GetFileName(path);
            if (name.Length > 0) return name;
        }
        catch
        {
            // 忽略无效地址，用备用名
        }

        return (fallback.Length > 0 ? fallback : "framework") + ".zip";
    }

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
        return string.IsNullOrWhiteSpace(safe) ? "framework.zip" : safe;
    }
}
