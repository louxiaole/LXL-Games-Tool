using System.IO;
using System.Text.Json;

namespace LXLGameToolbox.Core;

public sealed class AppConfig
{
    /// <summary>启动时自动检查工具版本。</summary>
    public bool CheckUpdateOnStart { get; set; } = true;

    /// <summary>下载源：auto（直连 + 镜像）、github（仅直连）、proxy（仅镜像）。</summary>
    public string DownloadMode { get; set; } = "auto";

    /// <summary>手动指定的本地程序路径（工具 Id → exe 路径）。</summary>
    public Dictionary<string, string> ManualPaths { get; set; } = new();

    /// <summary>上次启动时记录的版本号，用于版本变化后弹出更新说明。</summary>
    public string LastSeenVersion { get; set; } = "";

    /// <summary>每次打开工具时是否弹窗显示当前版本的更新日志（可在弹窗内勾选「不再提示」关闭）。</summary>
    public bool ShowChangelogOnStart { get; set; } = true;

    /// <summary>上次安装自制工具时选择的目录，作为下次选择安装位置的默认值。</summary>
    public string LastInstallDir { get; set; } = "";

    /// <summary>默认下载目录；留空时使用程序根目录下的「下载」文件夹。</summary>
    public string DefaultDownloadDir { get; set; } = "";

    /// <summary>下载前是否先询问保存位置（勾选「设为默认」后自动关闭）。</summary>
    public bool AskDownloadPath { get; set; } = true;

    /// <summary>上一次手动选择的下载目录，仅用于下次弹窗的初始位置。</summary>
    public string LastDownloadDir { get; set; } = "";

    /// <summary>每个游戏手动设置的 MOD 目录（游戏 Id → 目录）。</summary>
    public Dictionary<string, string> GameModDirs { get; set; } = new();

    /// <summary>Nexus Mods 的个人 API Key，用于在工具内直连下载 Nexus 的 MOD。</summary>
    public string NexusApiKey { get; set; } = "";

    /// <summary>CurseForge 的个人 API Key，用于分页列出全部 MOD 并直接下载。</summary>
    public string CurseForgeApiKey { get; set; } = "";

    /// <summary>MOD 列表与简介是否优先显示中文（机器翻译）；关闭后显示来源站原文。</summary>
    public bool ModShowChinese { get; set; } = true;

    // ---------- 机翻引擎 ----------

    /// <summary>机翻引擎：auto（免费引擎链）、baidu、deepl、youdao（有道智云）。填了对应 Key 才生效。</summary>
    public string TranslateEngine { get; set; } = "auto";

    /// <summary>百度翻译开放平台的 APP ID。</summary>
    public string BaiduTranslateAppId { get; set; } = "";

    /// <summary>百度翻译开放平台的密钥。</summary>
    public string BaiduTranslateKey { get; set; } = "";

    /// <summary>DeepL API Key（免费版 auth_key）。</summary>
    public string DeepLKey { get; set; } = "";

    /// <summary>有道智云应用 ID。</summary>
    public string YoudaoTranslateAppId { get; set; } = "";

    /// <summary>有道智云应用密钥。</summary>
    public string YoudaoTranslateKey { get; set; } = "";

    // ---------- 外观 ----------

    /// <summary>当前主题预设 Id（手动调整后为 custom）。</summary>
    public string ThemePreset { get; set; } = "default";

    /// <summary>外观模式：light / dark。</summary>
    public string ThemeMode { get; set; } = "light";

    /// <summary>主题色（十六进制）。</summary>
    public string AccentHex { get; set; } = "#2E7CF6";

    /// <summary>背景 Id：none、内置壁纸 Id，或 custom。</summary>
    public string BackgroundId { get; set; } = "none";

    /// <summary>自定义背景图片的本地路径。</summary>
    public string BackgroundPath { get; set; } = "";

    /// <summary>字体 / 界面缩放：0.95 小、1 标准、1.15 大、1.3 特大。</summary>
    public double FontScale { get; set; } = 1.0;
}

public static class ConfigStore
{
    private static AppConfig? _current;

    public static AppConfig Current => _current ??= Load();

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(AppState.ConfigPath))
            {
                var config = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(AppState.ConfigPath));
                if (config != null)
                {
                    config.ManualPaths ??= new Dictionary<string, string>();
                    config.GameModDirs ??= new Dictionary<string, string>();
                    return config;
                }
            }
        }
        catch (Exception ex)
        {
            Logger.Info("读取配置失败：" + ex.Message);
        }
        return new AppConfig();
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(AppState.DataDir);
            var json = JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(AppState.ConfigPath, json);
        }
        catch (Exception ex)
        {
            Logger.Info("保存配置失败：" + ex.Message);
        }
    }

    public static void SetManualPath(string toolId, string path)
    {
        if (string.IsNullOrWhiteSpace(path)) Current.ManualPaths.Remove(toolId);
        else Current.ManualPaths[toolId] = path;
        Save();
    }

    /// <summary>当前的默认下载目录（用户未设置时为程序根目录下的「下载」）。</summary>
    public static string DownloadDir =>
        string.IsNullOrWhiteSpace(Current.DefaultDownloadDir)
            ? AppState.DownloadDir
            : Current.DefaultDownloadDir;

    public static void SetGameModDir(string gameId, string path)
    {
        if (string.IsNullOrWhiteSpace(path)) Current.GameModDirs.Remove(gameId);
        else Current.GameModDirs[gameId] = path;
        Save();
    }
}
