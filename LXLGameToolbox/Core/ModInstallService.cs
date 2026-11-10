using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;

namespace LXLGameToolbox.Core;

/// <summary>
/// MOD 下载与直接安装：解析公开直链、下载文件，并把压缩包解压到游戏的 MOD 目录。
/// 只处理无需登录即可访问的来源（GitHub Release、Thunderstore）；Nexus 等需要登录的站点仍走来源页。
/// </summary>
public static class ModInstallService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    private static readonly string[] ArchiveExtensions = { ".zip", ".7z", ".rar", ".tar.gz", ".dll", ".exe", ".rmod" };

    /// <summary>解析模组的公开下载地址；没有可用直链时返回 null。</summary>
    public static async Task<string?> ResolveUrlAsync(CatalogMod mod, CancellationToken token = default)
    {
        if (!string.IsNullOrWhiteSpace(mod.DownloadUrl)) return mod.DownloadUrl;
        if (!string.IsNullOrWhiteSpace(mod.UmodSlug)) return UmodClient.FileUrl(mod.UmodSlug);
        if (!string.IsNullOrWhiteSpace(mod.ThunderstorePackage))
            return await ResolveThunderstoreAsync(mod.ThunderstorePackage, token);
        if (!string.IsNullOrWhiteSpace(mod.GitHubRepo))
            return await ResolveGitHubAsync(mod, token);
        if (mod.HasNexus)
        {
            var modId = mod.NexusModId > 0
                ? mod.NexusModId
                : await NexusClient.ResolveModIdAsync(mod.NexusDomain,
                    mod.EnglishName.Length > 0 ? mod.EnglishName : mod.Name, token);
            if (modId > 0)
            {
                var files = await NexusClient.GetFilesAsync(mod.NexusDomain, modId, token);
                var latest = files.FirstOrDefault();
                if (latest != null)
                    return await NexusClient.GetDownloadUrlAsync(mod.NexusDomain, modId, latest.FileId, token);
            }
        }
        if (mod.HasCurseForge)
        {
            var files = await CurseForgeClient.GetFilesAsync(mod.CurseForgeModId, token);
            var latest = files.FirstOrDefault();
            if (latest != null)
            {
                if (!string.IsNullOrWhiteSpace(latest.DownloadUrl)) return latest.DownloadUrl;
                var url = await CurseForgeClient.GetDownloadUrlAsync(mod.CurseForgeModId, latest.FileId, token);
                if (!string.IsNullOrWhiteSpace(url)) return url;
            }
        }
        return null;
    }

    /// <summary>Thunderstore 实验性接口返回最新版本的 download_url，体积很小。</summary>
    private static async Task<string?> ResolveThunderstoreAsync(string package, CancellationToken token)
    {
        try
        {
            var url = "https://thunderstore.io/api/experimental/package/" + package.Trim('/') + "/";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("User-Agent", "LXLGameToolbox");
            using var response = await Http.SendAsync(request, token);
            if (!response.IsSuccessStatusCode)
            {
                Logger.Info($"Thunderstore 接口 {package} 返回 {(int)response.StatusCode}");
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(token);
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("latest", out var latest)) return null;
            return latest.TryGetProperty("download_url", out var download)
                ? download.GetString()
                : null;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info($"解析 Thunderstore {package} 失败：{ex.Message}");
            return null;
        }
    }

    /// <summary>读 GitHub 最新 Release，按资产名前缀挑出下载文件。</summary>
    private static async Task<string?> ResolveGitHubAsync(CatalogMod mod, CancellationToken token)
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
            foreach (var release in releases)
            {
                if (!release.HasAsset) continue;
                if (mod.GitHubAsset.Length > 0 &&
                    !release.AssetName.Contains(mod.GitHubAsset, StringComparison.OrdinalIgnoreCase)) continue;
                return release.AssetUrl;
            }

            return null;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info($"解析 GitHub {mod.GitHubRepo} 失败：{ex.Message}");
            return null;
        }
    }

    /// <summary>根据下载地址生成一个安全的文件名；地址没有扩展名时用模组名 + .zip。</summary>
    public static string FileNameFor(string url, CatalogMod mod)
    {
        var name = "";
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            var path = uri.AbsolutePath.TrimEnd('/');
            var slash = path.LastIndexOf('/');
            name = Uri.UnescapeDataString(slash >= 0 ? path[(slash + 1)..] : path);
        }

        if (name.Length > 0 && (ArchiveExtensions.Any(ext => name.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                                || name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
            return Sanitize(name);

        var baseName = mod.EnglishName.Length > 0 ? mod.EnglishName : mod.Name;
        return Sanitize(baseName) + ".zip";
    }

    private static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return clean.Length > 0 ? clean : "mod.zip";
    }

    /// <summary>找到某个游戏专区对应的 MOD 安装目录：手动设置优先，其次自动推测。</summary>
    public static string? GetInstallDir(string gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return null;

        var games = InstalledGameScanner.Cached;
        if (games.Count == 0) games = InstalledGameScanner.Scan();

        var match = games.FirstOrDefault(game =>
            string.Equals(game.GameZoneId, gameId, StringComparison.OrdinalIgnoreCase));

        if (ConfigStore.Current.GameModDirs.TryGetValue(gameId, out var saved) &&
            !string.IsNullOrWhiteSpace(saved))
        {
            // 旧版本可能把游戏根目录当成 MOD 目录保存过，这里自动纠正
            if (match != null && SamePath(saved, match.InstallPath)) saved = "";
            if (!string.IsNullOrWhiteSpace(saved)) return saved;
        }

        if (match == null) return null;
        return string.IsNullOrWhiteSpace(match.SuggestedModsPath) ? null : match.SuggestedModsPath;
    }

    private static bool SamePath(string left, string right)
    {
        try
        {
            return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right),
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>把下载到的文件安装到目标目录：压缩包逐项解压，单文件复制。</summary>
    public static int Install(string sourcePath, string targetDir)
    {
        Directory.CreateDirectory(targetDir);
        var root = Path.GetFullPath(targetDir);

        // .rmod 虽然内部是 ZIP，但 RaftModLoader 只认原样文件，解压后反而无法加载
        if (Path.GetExtension(sourcePath).Equals(".rmod", StringComparison.OrdinalIgnoreCase))
        {
            var destination = Path.Combine(root, Path.GetFileName(sourcePath));
            File.Copy(sourcePath, destination, true);
            return 1;
        }

        if (!Downloader.LooksLikeZip(sourcePath))
        {
            var destination = Path.Combine(root, Path.GetFileName(sourcePath));
            File.Copy(sourcePath, destination, true);
            return 1;
        }

        using var archive = ZipFile.OpenRead(sourcePath);
        var count = 0;
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;

            var destination = Path.GetFullPath(
                Path.Combine(root, entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
            if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, true);
            count++;
        }

        return count;
    }
}
