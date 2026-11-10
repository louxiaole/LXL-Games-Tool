using System.Net;
using System.Net.Http;
using Microsoft.Win32;

namespace LXLGameToolbox.Core;

/// <summary>
/// 统一的网络客户端：.NET 的 HttpClient 默认不读 Windows 的 IE 代理设置，
/// 这里手动读取系统代理，并提供直连版本作为兜底（部分 CDN 只有走代理或直连其中一种能连通）。
/// </summary>
public static class NetClient
{
    private static readonly IWebProxy? SystemProxy = ReadSystemProxy();

    /// <summary>带系统代理的客户端（系统未配置代理时等同直连）。</summary>
    public static HttpClient Proxied { get; } = Create(SystemProxy, TimeSpan.FromSeconds(15));

    /// <summary>完全不走代理的客户端。</summary>
    public static HttpClient Direct { get; } = Create(null, TimeSpan.FromSeconds(10));

    /// <summary>需要快速失败的请求（如翻译）：单次最多 5 秒，避免整页卡片长时间等待。</summary>
    public static HttpClient FastProxied { get; } = Create(SystemProxy, TimeSpan.FromSeconds(5));

    public static HttpClient FastDirect { get; } = Create(null, TimeSpan.FromSeconds(5));

    /// <summary>先走代理再直连的快速请求；两次都不通就尽快返回 null。</summary>
    public static async Task<string?> TryGetStringFastAsync(string url, CancellationToken token = default)
    {
        foreach (var client in new[] { FastProxied, FastDirect })
        {
            try
            {
                return await client.GetStringAsync(url, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Info($"快速请求失败（{client.GetHashCode()}）：{url} -> {ex.Message}");
            }
        }

        return null;
    }

    /// <summary>先走代理再直连，返回第一个成功的结果；全部失败时返回 null。</summary>
    public static async Task<byte[]?> TryGetBytesAsync(string url, CancellationToken token = default)
    {
        foreach (var client in new[] { Proxied, Direct })
        {
            try
            {
                return await client.GetByteArrayAsync(url, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Info($"请求失败（{client.GetHashCode()}）：{url} -> {ex.Message}");
            }
        }

        return null;
    }

    /// <summary>先走代理再直连，返回第一个成功的结果；全部失败时返回 null。</summary>
    public static async Task<string?> TryGetStringAsync(string url, CancellationToken token = default)
    {
        foreach (var client in new[] { Proxied, Direct })
        {
            try
            {
                return await client.GetStringAsync(url, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Info($"请求失败（{client.GetHashCode()}）：{url} -> {ex.Message}");
            }
        }

        return null;
    }

    /// <summary>
    /// 需要区分状态码的请求（例如站点限流返回 429）：返回状态码与正文；
    /// 传输层失败时状态码为 0，4xx 直接用代理客户端的结果返回，不再换直连重试。
    /// </summary>
    public static async Task<(int Status, string? Body)> TryGetStringStatusAsync(string url,
        CancellationToken token = default)
    {
        foreach (var client in new[] { Proxied, Direct })
        {
            try
            {
                using var response = await client.GetAsync(url, token);
                var status = (int)response.StatusCode;
                if (!response.IsSuccessStatusCode)
                {
                    if (status >= 400 && status < 500) return (status, null);
                    continue;
                }

                return (status, await response.Content.ReadAsStringAsync(token));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Info($"请求失败（{client.GetHashCode()}）：{url} -> {ex.Message}");
            }
        }

        return (0, null);
    }

    private static HttpClient Create(IWebProxy? proxy, TimeSpan timeout)
    {
        var handler = new HttpClientHandler();
        if (proxy != null)
        {
            handler.Proxy = proxy;
            handler.UseProxy = true;
        }
        else
        {
            handler.UseProxy = false;
        }

        var client = new HttpClient(handler) { Timeout = timeout };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "LXLGameToolbox/" + AppState.VersionText);
        return client;
    }

    private static IWebProxy? ReadSystemProxy()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Internet Settings");
            if (key?.GetValue("ProxyEnable") is not int enable || enable != 1) return null;

            var server = key.GetValue("ProxyServer") as string;
            if (string.IsNullOrWhiteSpace(server)) return null;

            var value = server.Contains("://", StringComparison.Ordinal) ? server : "http://" + server;
            Logger.Info("使用系统代理：" + value);
            return new WebProxy(value);
        }
        catch (Exception ex)
        {
            Logger.Info("读取系统代理失败：" + ex.Message);
            return null;
        }
    }
}
