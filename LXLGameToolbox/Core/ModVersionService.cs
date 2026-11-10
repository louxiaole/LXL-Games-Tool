using System.Globalization;
using System.IO;
using System.Text.Json;

namespace LXLGameToolbox.Core;

/// <summary>榜单模组的版本信息：版本号、更新时间与可用的公开直链。</summary>
public sealed record ModVersionInfo(string Version, DateTime? UpdatedAt, string DownloadUrl);

/// <summary>一个可下载的历史版本。</summary>
public sealed record ModVersionEntry(string Version, DateTime? Date, string DownloadUrl, string FileName,
    int NexusFileId = 0, int CurseForgeFileId = 0);

/// <summary>读取 Thunderstore / GitHub 上模组的最新版本、更新时间与下载地址，结果缓存 10 分钟。</summary>
public static class ModVersionService
{
    private static readonly Dictionary<string, (DateTime Time, ModVersionInfo? Info)> Cache =
        new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim Gate = new(4);
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

    public static async Task<ModVersionInfo?> GetAsync(CatalogMod mod, CancellationToken token = default)
    {
        var key = mod.GameId + "|" + mod.Name;
        lock (Cache)
        {
            if (Cache.TryGetValue(key, out var hit) && DateTime.Now - hit.Time < CacheDuration)
                return hit.Info;
        }

        ModVersionInfo? info;
        await Gate.WaitAsync(token);
        try
        {
            info = await ResolveAsync(mod, token);
        }
        finally
        {
            Gate.Release();
        }

        lock (Cache)
        {
            Cache[key] = (DateTime.Now, info);
        }
        return info;
    }

    private static async Task<ModVersionInfo?> ResolveAsync(CatalogMod mod, CancellationToken token)
    {
        // WickedCC 镜像站：抓页面解析版本号与主文件直链
        if (WickedCcClient.IsWickedCc(mod.Url))
        {
            var (version, files) = await WickedCcClient.GetPageAsync(mod.Url, token);
            if (files.Count > 0)
                return new ModVersionInfo(version, null, files[0].DirectUrl);
        }

        if (!string.IsNullOrWhiteSpace(mod.UmodSlug))
        {
            var plugin = await UmodClient.GetPluginAsync(mod.UmodSlug, token);
            if (plugin != null && plugin.Version.Length > 0)
                return new ModVersionInfo(plugin.Version, null, UmodClient.FileUrl(mod.UmodSlug));
        }

        if (!string.IsNullOrWhiteSpace(mod.ThunderstorePackage))
        {
            var info = await ReadThunderstoreAsync(mod.ThunderstorePackage, token);
            if (info != null) return info;
        }

        if (!string.IsNullOrWhiteSpace(mod.GitHubRepo))
        {
            var info = await ReadGitHubAsync(mod, token);
            if (info != null) return info;
        }

        if (mod.HasNexus)
        {
            var modId = await ResolveNexusIdAsync(mod, token);
            if (modId > 0)
            {
                var files = await NexusClient.GetFilesAsync(mod.NexusDomain, modId, token);
                var latest = files.FirstOrDefault();
                if (latest != null)
                    return new ModVersionInfo(latest.Version, latest.Uploaded, "");
            }
        }

        if (mod.HasCurseForge)
        {
            var modId = await ResolveCurseForgeIdAsync(mod, token);
            if (modId > 0)
            {
                var files = await CurseForgeClient.GetFilesAsync(modId, token);
                var latest = files.FirstOrDefault();
                if (latest != null)
                    return new ModVersionInfo(
                        latest.DisplayName.Length > 0 ? latest.DisplayName : latest.FileName,
                        latest.Uploaded, latest.DownloadUrl);
            }
        }

        return string.IsNullOrWhiteSpace(mod.DownloadUrl)
            ? null
            : new ModVersionInfo("", null, mod.DownloadUrl);
    }

    /// <summary>读取一个模组的全部可下载版本（最多 count 个），供卡片展开后展示。</summary>
    public static async Task<IReadOnlyList<ModVersionEntry>> GetVersionsAsync(
        CatalogMod mod, int count = 20, CancellationToken token = default)
    {
        try
        {
            // WickedCC 镜像站：页面上的每个下载文件（主文件 + 可选文件）列为一项
            if (WickedCcClient.IsWickedCc(mod.Url))
            {
                var (version, wickedFiles) = await WickedCcClient.GetPageAsync(mod.Url, token);
                if (wickedFiles.Count > 0)
                {
                    return wickedFiles
                        .Select(file => new ModVersionEntry(version, null, file.DirectUrl,
                            file.FileName + (file.Optional ? "（可选）" : "")))
                        .ToList();
                }
            }

            if (!string.IsNullOrWhiteSpace(mod.UmodSlug))
            {
                // uMod 不保留历史版本，只提供当前版本的 .cs 源文件
                var plugin = await UmodClient.GetPluginAsync(mod.UmodSlug, token);
                return new[]
                {
                    new ModVersionEntry(plugin?.Version ?? "", null,
                        UmodClient.FileUrl(mod.UmodSlug), mod.UmodSlug + ".cs")
                };
            }

            if (!string.IsNullOrWhiteSpace(mod.ThunderstorePackage))
            {
                var list = await ReadThunderstoreVersionsAsync(mod.ThunderstorePackage, count, token);
                if (list.Count > 0) return list;
            }

            if (!string.IsNullOrWhiteSpace(mod.GitHubRepo))
            {
                var list = await ReadGitHubVersionsAsync(mod, count, token);
                if (list.Count > 0) return list;
            }

            if (mod.HasNexus)
            {
                var modId = await ResolveNexusIdAsync(mod, token);
                if (modId > 0)
                {
                    var files = await NexusClient.GetFilesAsync(mod.NexusDomain, modId, token);
                    return files
                        .Where(file => file.Version.Length > 0 || file.Name.Length > 0)
                        .Take(count)
                        .Select(file => new ModVersionEntry(file.Version, file.Uploaded, "", file.Name, file.FileId))
                        .ToList();
                }
            }

            if (mod.HasCurseForge)
            {
                var modId = await ResolveCurseForgeIdAsync(mod, token);
                if (modId > 0)
                {
                    var files = await CurseForgeClient.GetFilesAsync(modId, token);
                    if (files.Count > 0)
                    {
                        return files
                            .Take(count)
                            .Select(file => new ModVersionEntry(
                                file.DisplayName.Length > 0 ? file.DisplayName : file.FileName,
                                file.Uploaded, file.DownloadUrl, file.FileName,
                                CurseForgeFileId: file.FileId))
                            .ToList();
                    }
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info($"读取 {mod.Name} 历史版本失败：{ex.Message}");
        }

        // 只有固定直链时，把它当成唯一可用版本
        if (!string.IsNullOrWhiteSpace(mod.DownloadUrl))
            return new[] { new ModVersionEntry("最新", null, mod.DownloadUrl, "") };

        return Array.Empty<ModVersionEntry>();
    }

    /// <summary>把一条版本记录解析成真正可下载的地址（Nexus 需要临时换取直链）。</summary>
    public static async Task<string?> ResolveVersionUrlAsync(CatalogMod mod, ModVersionEntry entry,
        CancellationToken token = default)
    {
        if (!string.IsNullOrWhiteSpace(entry.DownloadUrl)) return entry.DownloadUrl;
        if (entry.NexusFileId > 0 && mod.HasNexus)
        {
            var modId = await ResolveNexusIdAsync(mod, token);
            if (modId > 0)
                return await NexusClient.GetDownloadUrlAsync(mod.NexusDomain, modId, entry.NexusFileId, token);
        }
        if (entry.CurseForgeFileId > 0 && mod.HasCurseForge)
        {
            var modId = await ResolveCurseForgeIdAsync(mod, token);
            if (modId > 0)
                return await CurseForgeClient.GetDownloadUrlAsync(modId, entry.CurseForgeFileId, token);
        }
        return null;
    }

    private static async Task<int> ResolveNexusIdAsync(CatalogMod mod, CancellationToken token)
    {
        if (mod.NexusModId > 0) return mod.NexusModId;
        return await NexusClient.ResolveModIdAsync(mod.NexusDomain,
            mod.EnglishName.Length > 0 ? mod.EnglishName : mod.Name, token);
    }

    private static async Task<int> ResolveCurseForgeIdAsync(CatalogMod mod, CancellationToken token)
    {
        if (mod.CurseForgeModId > 0) return mod.CurseForgeModId;
        if (!mod.HasCurseForge) return 0;
        return await CurseForgeClient.ResolveModIdAsync(mod.GameId,
            mod.EnglishName.Length > 0 ? mod.EnglishName : mod.Name, token);
    }

    private static async Task<IReadOnlyList<ModVersionEntry>> ReadThunderstoreVersionsAsync(
        string package, int count, CancellationToken token)
    {
        var versions = await ThunderstoreClient.GetVersionsAsync(package, count, token);
        return versions
            .Select(entry => new ModVersionEntry(entry.Version, entry.Created, entry.DownloadUrl, ""))
            .ToList();
    }

    private static async Task<IReadOnlyList<ModVersionEntry>> ReadGitHubVersionsAsync(
        CatalogMod mod, int count, CancellationToken token)
    {
        var slash = mod.GitHubRepo.IndexOf('/');
        if (slash <= 0 || slash >= mod.GitHubRepo.Length - 1) return Array.Empty<ModVersionEntry>();

        var tool = new ToolDefinition
        {
            Id = "catalog-" + mod.GitHubRepo.Replace('/', '-'),
            Name = mod.Name,
            Description = mod.Description,
            Category = "MOD",
            ZoneId = ZoneRegistry.Mods,
            Owner = mod.GitHubRepo[..slash],
            Repo = mod.GitHubRepo[(slash + 1)..]
        };

        var releases = await GitHubClient.GetReleasesAsync(tool, count, anyAsset: true, token: token);
        return releases
            .Where(release => release.HasAsset)
            .Take(count)
            .Select(release => new ModVersionEntry(
                release.DisplayVersion, ParseDate(release.PublishedAt), release.AssetUrl, release.AssetName))
            .ToList();
    }

    private static async Task<ModVersionInfo?> ReadThunderstoreAsync(string package, CancellationToken token)
    {
        try
        {
            var url = "https://thunderstore.io/api/experimental/package/" + package.Trim('/') + "/";
            var json = await NetClient.TryGetStringAsync(url, token);
            if (json == null) return null;

            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("latest", out var latest)) return null;

            var version = latest.TryGetProperty("version_number", out var v) ? v.GetString() ?? "" : "";
            var download = latest.TryGetProperty("download_url", out var u) ? u.GetString() ?? "" : "";
            var date = latest.TryGetProperty("date_created", out var d) ? d.GetString() : null;
            return new ModVersionInfo(version, ParseDate(date), download);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info($"读取 Thunderstore 版本 {package} 失败：{ex.Message}");
            return null;
        }
    }

    private static async Task<ModVersionInfo?> ReadGitHubAsync(CatalogMod mod, CancellationToken token)
    {
        try
        {
            var slash = mod.GitHubRepo.IndexOf('/');
            if (slash <= 0 || slash >= mod.GitHubRepo.Length - 1) return null;

            var tool = new ToolDefinition
            {
                Id = "catalog-" + mod.GitHubRepo.Replace('/', '-'),
                Name = mod.Name,
                Description = mod.Description,
                Category = "MOD",
                ZoneId = ZoneRegistry.Mods,
                Owner = mod.GitHubRepo[..slash],
                Repo = mod.GitHubRepo[(slash + 1)..]
            };

            var releases = await GitHubClient.GetReleasesAsync(tool, 8, anyAsset: true, token: token);
            var match = releases.FirstOrDefault(release => release.HasAsset &&
                    (mod.GitHubAsset.Length == 0 ||
                     release.AssetName.Contains(mod.GitHubAsset, StringComparison.OrdinalIgnoreCase)))
                ?? releases.FirstOrDefault();
            if (match == null) return null;

            return new ModVersionInfo(
                match.DisplayVersion,
                ParseDate(match.PublishedAt),
                match.AssetUrl);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info($"读取 GitHub 版本 {mod.GitHubRepo} 失败：{ex.Message}");
            return null;
        }
    }

    private static DateTime? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return DateTime.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)
            ? parsed.ToLocalTime()
            : null;
    }
}
