using System.IO;
using System.Text.Json;

namespace LXLGameToolbox.Core;

/// <summary>一条 MOD 下载记录，用于「已下载的 MOD」检查更新。</summary>
public sealed class ModDownloadRecord
{
    public string ProjectId { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Title { get; set; } = "";
    public string VersionNumber { get; set; } = "";
    public string FileName { get; set; } = "";
    public DateTime DownloadTime { get; set; }
    public string[] GameVersions { get; set; } = Array.Empty<string>();
    public string[] Loaders { get; set; } = Array.Empty<string>();
}

/// <summary>把通过工具箱下载的 MOD 记录到 Data\downloads.json（与下载目录无关，换目录不会丢记录）。</summary>
public static class ModDownloadStore
{
    private static string FilePath => Path.Combine(AppState.DataDir, "downloads.json");

    public static List<ModDownloadRecord> Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new List<ModDownloadRecord>();
            var json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<List<ModDownloadRecord>>(json) ?? new List<ModDownloadRecord>();
        }
        catch
        {
            return new List<ModDownloadRecord>();
        }
    }

    public static void Upsert(ModDownloadRecord record)
    {
        try
        {
            var list = Load();
            var index = list.FindIndex(item => item.ProjectId == record.ProjectId);
            if (index >= 0) list[index] = record;
            else list.Add(record);

            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            Logger.Error("保存 MOD 下载记录失败：" + ex.Message);
        }
    }
}
