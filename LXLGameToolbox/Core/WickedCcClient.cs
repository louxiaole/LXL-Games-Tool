using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace LXLGameToolbox.Core;

/// <summary>WickedCC 镜像站页面的一个可下载文件。</summary>
public sealed record WickedCcFile(string FileName, string DirectUrl, bool Optional);

/// <summary>
/// WickedCC（邪恶包官方镜像站）客户端：解析模组页面的版本号与下载按钮，
/// 跟随一次性 token 链接的 302 跳转拿到 files.wicked.cc 真实直链。
/// token 链接一次性有效，所以每次读取版本 / 下载前都重新解析页面；
/// 需要同一会话 Cookie，故自带独立 HttpClient，不走 NetClient。
/// </summary>
public static class WickedCcClient
{
    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
            CookieContainer = new CookieContainer()
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36");
        return client;
    }

    public static bool IsWickedCc(string url) =>
        url.Contains("wicked.cc/", StringComparison.OrdinalIgnoreCase);

    /// <summary>读取页面的版本号与全部下载文件（主文件在前，_OPTIONAL 可选文件在后）。</summary>
    public static async Task<(string Version, IReadOnlyList<WickedCcFile> Files)> GetPageAsync(
        string pageUrl, CancellationToken token = default)
    {
        var html = await Client.GetStringAsync(pageUrl, token).ConfigureAwait(false);

        var version = "";
        var versionMatch = Regex.Match(html, @"Version:\s*([A-Za-z0-9][\w.\-]{0,30})");
        if (versionMatch.Success) version = versionMatch.Groups[1].Value;

        var pageBase = pageUrl.TrimEnd('/');
        var links = Regex.Matches(html,
                @"href=""(?<url>" + Regex.Escape(pageBase) + @"/download/[^""]+)""[^>]*class=""download-btn""|" +
                @"class=""download-btn""[^>]*href=""(?<url>[^""]+)""")
            .Cast<Match>()
            .Select(match => match.Groups["url"].Value)
            .Where(link => link.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var files = new List<WickedCcFile>();
        foreach (var link in links)
        {
            var direct = await ResolveDirectAsync(link, pageUrl, token).ConfigureAwait(false);
            if (direct == null) continue;

            var name = Uri.UnescapeDataString(direct[(direct.LastIndexOf('/') + 1)..]);
            files.Add(new WickedCcFile(name, direct,
                name.Contains("_OPTIONAL", StringComparison.OrdinalIgnoreCase)));
        }

        return (version, files.OrderBy(file => file.Optional ? 1 : 0).ToList());
    }

    /// <summary>请求一次性 token 链接，取 302 跳转后的真实文件地址。</summary>
    private static async Task<string?> ResolveDirectAsync(string tokenUrl, string referer,
        CancellationToken token)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, tokenUrl);
            request.Headers.Referrer = new Uri(referer);
            using var response = await Client.SendAsync(request, token).ConfigureAwait(false);
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location != null)
                return response.Headers.Location.ToString();

            Logger.Info($"WickedCC 下载链接未跳转（{(int)response.StatusCode}）：{tokenUrl}");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Info("WickedCC 解析下载地址失败：" + ex.Message);
        }

        return null;
    }
}
