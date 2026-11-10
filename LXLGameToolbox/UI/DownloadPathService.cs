using System.IO;
using System.Windows;
using LXLGameToolbox.Core;
using LXLGameToolbox.UI.Windows;

namespace LXLGameToolbox.UI;

/// <summary>下载目录选择：按设置弹出窗口，勾选「设为默认」后不再询问。</summary>
public static class DownloadPathService
{
    /// <summary>返回本次下载要用的目录；用户取消时返回 null。</summary>
    public static string? Pick(Window? owner = null)
    {
        var config = ConfigStore.Current;
        if (!config.AskDownloadPath)
        {
            DownloadPrefs.Use(ConfigStore.DownloadDir);
            return ConfigStore.DownloadDir;
        }

        var initial = !string.IsNullOrWhiteSpace(config.LastDownloadDir) &&
                      Directory.Exists(config.LastDownloadDir)
            ? config.LastDownloadDir
            : ConfigStore.DownloadDir;

        var window = new DownloadPathWindow(initial)
        {
            Owner = owner ?? Application.Current?.MainWindow
        };
        if (window.ShowDialog() != true) return null;

        if (window.RememberAsDefault)
        {
            config.DefaultDownloadDir = window.SelectedPath;
            config.AskDownloadPath = false;
        }
        else
        {
            config.LastDownloadDir = window.SelectedPath;
        }

        ConfigStore.Save();
        DownloadPrefs.Use(window.SelectedPath);
        return window.SelectedPath;
    }

    /// <summary>不询问时也要把默认目录准备好。</summary>
    public static string Default()
    {
        DownloadPrefs.Use(ConfigStore.DownloadDir);
        return ConfigStore.DownloadDir;
    }
}
