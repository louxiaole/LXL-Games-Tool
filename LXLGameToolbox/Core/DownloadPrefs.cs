using System.IO;

namespace LXLGameToolbox.Core;

/// <summary>
/// 下载目录的运行时选择：用户每次下载前选择的目录只对本次生效，
/// 勾选「设为默认」后写回配置，下次不再询问。
/// </summary>
public static class DownloadPrefs
{
    private static string _sessionDir = "";

    /// <summary>本次下载使用的目录；没有临时选择时使用配置里的默认目录。</summary>
    public static string DownloadDir =>
        !string.IsNullOrWhiteSpace(_sessionDir) && Directory.Exists(_sessionDir)
            ? _sessionDir
            : ConfigStore.DownloadDir;

    /// <summary>弹窗选择后设置本次下载目录。</summary>
    public static void Use(string dir)
    {
        _sessionDir = (dir ?? "").Trim();
        if (_sessionDir.Length > 0)
        {
            Directory.CreateDirectory(_sessionDir);
            ConfigStore.Current.LastDownloadDir = _sessionDir;
            ConfigStore.Save();
        }
    }

    /// <summary>下载结束后清掉临时目录，保证下一轮重新按设置决定是否询问。</summary>
    public static void Reset()
    {
        _sessionDir = "";
    }
}
