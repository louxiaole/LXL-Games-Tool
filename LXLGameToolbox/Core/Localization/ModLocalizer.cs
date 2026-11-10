using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace LXLGameToolbox.Core;

/// <summary>扫描出的一个可汉化文本文件。</summary>
public sealed class LocalizeFile
{
    public required string FullPath { get; init; }
    public required string RelativePath { get; init; }
    public required string Format { get; init; }
    public int EntryCount { get; set; }
}

/// <summary>一个 MOD 的扫描结果：可汉化文本文件与明确不支持的二进制文件。</summary>
public sealed class ModLocalizeScan
{
    public string ModRoot { get; init; } = "";
    public bool IsZip { get; set; }
    public string ZipPath { get; set; } = "";
    public List<LocalizeFile> Files { get; } = new();
    public List<string> Unsupported { get; } = new();
    public int TotalEntries => Files.Sum(f => f.EntryCount);
}

/// <summary>汉化进度回调。</summary>
public sealed record LocalizeProgress(int FileIndex, int FileTotal, string FileName, int DoneEntries, int TotalEntries);

/// <summary>汉化结果统计。</summary>
public sealed class LocalizeResult
{
    public int TranslatedEntries { get; set; }
    public int SkippedEntries { get; set; }
    public int FilesWritten { get; set; }
    public string BackupDir { get; set; } = "";
}

/// <summary>一次备份的记录，用于还原。</summary>
public sealed class LocalizeBackup
{
    public string ModPath { get; set; } = "";
    public string BackupPath { get; set; } = "";
    public string Time { get; set; } = "";
}

/// <summary>
/// MOD 汉化核心：扫描 MOD（文件夹或 zip）里的文本语言文件，按格式只翻译「值」部分并就地写回，
/// 写回前整体备份到 Data\localization-backup，支持一键还原。
/// 二进制格式（esp / package / unity3d 等）只如实列出，不做任何修改。
/// </summary>
public static class ModLocalizer
{
    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".json", ".hjson", ".yaml", ".yml", ".ini", ".cfg", ".csv", ".txt", ".lang", ".po", ".xml", ".sub"
    };

    private static readonly HashSet<string> BinaryExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".esp", ".esm", ".esl", ".bsa", ".ba2", ".package", ".unity3d", ".assets",
        ".dll", ".exe", ".pex", ".lua"
    };

    /// <summary>疑似非文案的 JSON/YAML 键名：值再像英文也不翻（路径、图标、id 等）。</summary>
    private static readonly HashSet<string> SkipKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "id", "uid", "guid", "url", "uri", "link", "icon", "icons", "image", "images", "path", "paths",
        "file", "filename", "texture", "textures", "model", "mesh", "sound", "sounds", "music",
        "version", "author", "homepage", "source", "repo", "repository", "key", "keys", "type",
        "class", "namespace", "assembly", "dll", "modid", "mod_id", "steamid", "appid"
    };

    /// <summary>可能是文案的 XML 节点 / 属性名。</summary>
    private static readonly HashSet<string> XmlTextNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "name", "displayname", "title", "desc", "description", "text", "label", "tooltip",
        "summary", "caption", "hint", "help", "string", "value", "content"
    };

    public static string BackupRoot => Path.Combine(AppState.DataDir, "localization-backup");

    // ---------- 扫描 ----------

    /// <summary>扫描 MOD（文件夹或 zip）：返回可汉化文本文件与明确不支持的二进制文件清单。</summary>
    public static ModLocalizeScan Scan(string path)
    {
        if (File.Exists(path) && path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            var extractDir = Path.Combine(Path.GetTempPath(), "LXLLocalize",
                Path.GetFileNameWithoutExtension(path) + "_" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(extractDir);
            ZipFile.ExtractToDirectory(path, extractDir);
            var scan = ScanFolder(extractDir);
            scan.IsZip = true;
            scan.ZipPath = path;
            return scan;
        }

        if (!Directory.Exists(path))
            throw new DirectoryNotFoundException("MOD 路径不存在：" + path);
        return ScanFolder(path);
    }

    private static ModLocalizeScan ScanFolder(string root)
    {
        var scan = new ModLocalizeScan { ModRoot = root };
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var ext = Path.GetExtension(file);
            var relative = Path.GetRelativePath(root, file);
            if (TextExtensions.Contains(ext))
            {
                var entry = new LocalizeFile
                {
                    FullPath = file,
                    RelativePath = relative,
                    Format = ext.TrimStart('.').ToUpperInvariant()
                };
                try
                {
                    entry.EntryCount = CountEntries(file, ext);
                }
                catch (Exception ex)
                {
                    Logger.Info($"扫描 {relative} 失败：{ex.Message}");
                }

                if (entry.EntryCount > 0) scan.Files.Add(entry);
            }
            else if (BinaryExtensions.Contains(ext))
            {
                scan.Unsupported.Add(relative);
            }
        }

        // 语言文件目录优先展示
        scan.Files.Sort((a, b) => LocaleWeight(b.RelativePath).CompareTo(LocaleWeight(a.RelativePath)));
        return scan;
    }

    private static int LocaleWeight(string relative)
    {
        var dir = Path.GetDirectoryName(relative) ?? "";
        return dir.Contains("i18n", StringComparison.OrdinalIgnoreCase) ||
               dir.Contains("lang", StringComparison.OrdinalIgnoreCase) ||
               dir.Contains("locale", StringComparison.OrdinalIgnoreCase) ||
               dir.Contains("localization", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
    }

    /// <summary>快速统计文件里需要翻译的条目数（扫描阶段用，不做网络请求）。</summary>
    private static int CountEntries(string file, string ext)
    {
        var text = File.ReadAllText(file, DetectEncoding(file));
        return ext.ToLowerInvariant() switch
        {
            ".json" => CollectJson(text).Count,
            ".hjson" => CollectHjson(text).Count,
            ".yaml" or ".yml" => CollectKeyColon(text).Count,
            ".ini" or ".cfg" or ".lang" => CollectKeyEquals(text).Count,
            ".po" => CollectPo(text).Count,
            ".xml" => CollectXml(text).Count,
            ".csv" => CollectCsv(text).Count,
            _ => CollectLines(text).Count
        };
    }

    // ---------- 汉化 ----------

    /// <summary>
    /// 就地汉化整个 MOD：先整体备份，再逐文件翻译写回；zip 会重新打包替换原文件。
    /// </summary>
    public static async Task<LocalizeResult> LocalizeAsync(ModLocalizeScan scan,
        IProgress<LocalizeProgress>? progress = null, CancellationToken token = default)
    {
        var result = new LocalizeResult();
        if (scan.Files.Count == 0) return result;

        result.BackupDir = Backup(scan.IsZip ? scan.ZipPath : scan.ModRoot);

        var doneEntries = 0;
        for (var i = 0; i < scan.Files.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var file = scan.Files[i];
            progress?.Report(new LocalizeProgress(i, scan.Files.Count, file.RelativePath, doneEntries, scan.TotalEntries));

            try
            {
                var written = await LocalizeFileAsync(file, token).ConfigureAwait(false);
                result.TranslatedEntries += written;
                result.SkippedEntries += Math.Max(0, file.EntryCount - written);
                if (written > 0) result.FilesWritten++;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Info($"汉化 {file.RelativePath} 失败：{ex.Message}");
                result.SkippedEntries += file.EntryCount;
            }

            doneEntries += file.EntryCount;
            progress?.Report(new LocalizeProgress(i + 1, scan.Files.Count, file.RelativePath, doneEntries, scan.TotalEntries));
        }

        if (scan.IsZip && result.FilesWritten > 0)
        {
            var tempZip = scan.ZipPath + ".localized.tmp";
            if (File.Exists(tempZip)) File.Delete(tempZip);
            ZipFile.CreateFromDirectory(scan.ModRoot, tempZip);
            File.Copy(tempZip, scan.ZipPath, true);
            File.Delete(tempZip);
        }

        return result;
    }

    /// <summary>翻译单个文件并写回，返回成功翻译的条目数。</summary>
    private static async Task<int> LocalizeFileAsync(LocalizeFile file, CancellationToken token)
    {
        var ext = Path.GetExtension(file.FullPath).ToLowerInvariant();
        var encoding = DetectEncoding(file.FullPath);
        var text = File.ReadAllText(file.FullPath, encoding);

        var entries = ext switch
        {
            ".json" => CollectJson(text),
            ".hjson" => CollectHjson(text),
            ".yaml" or ".yml" => CollectKeyColon(text),
            ".ini" or ".cfg" or ".lang" => CollectKeyEquals(text),
            ".po" => CollectPo(text),
            ".xml" => CollectXml(text),
            ".csv" => CollectCsv(text),
            _ => CollectLines(text)
        };
        if (entries.Count == 0) return 0;

        // 占位符保护后批量翻译
        var masks = entries.Select(e => MaskWithTokens(e.Text, e.Tokens)).ToList();
        var translated = new string[entries.Count];

        var shortIndexes = masks.Select((m, i) => (m, i)).Where(x => x.m.Length <= 80).Select(x => x.i).ToList();
        if (shortIndexes.Count > 0)
        {
            var values = await ModTranslator.TranslateManyAsync(
                shortIndexes.Select(i => masks[i]).ToList(), token).ConfigureAwait(false);
            for (var n = 0; n < shortIndexes.Count; n++) translated[shortIndexes[n]] = values[n];
        }

        for (var i = 0; i < entries.Count; i++)
        {
            if (masks[i].Length <= 80) continue;
            token.ThrowIfCancellationRequested();
            translated[i] = await ModTranslator.TranslateDocumentAsync(masks[i], token).ConfigureAwait(false);
        }

        // 还原占位符；没翻出来的条目保留原文
        var replaced = new Dictionary<string, string>();
        var translatedCount = 0;
        for (var i = 0; i < entries.Count; i++)
        {
            var value = translated[i];
            if (string.IsNullOrEmpty(value) || !ContainsChinese(value)) continue;

            value = Unmask(value, entries[i].Tokens);
            if (value.Length == 0 || value == entries[i].Text) continue;
            replaced[entries[i].Text] = value;
            translatedCount++;
        }

        if (translatedCount == 0) return 0;

        var output = Rewrite(ext, text, entries, replaced);
        File.WriteAllText(file.FullPath, output, encoding);
        return translatedCount;
    }

    private static bool ContainsChinese(string text) => text.Any(ch => ch >= 0x4E00 && ch <= 0x9FFF);

    // ---------- 条目提取（返回原文列表，键位信息供写回使用） ----------

    private sealed class Entry
    {
        public required string Text { get; init; }
        public List<(string Slot, string Token)> Tokens { get; } = new();
    }

    private static List<Entry> CollectJson(string text)
    {
        var list = new List<Entry>();
        try
        {
            var node = JsonNode.Parse(text);
            if (node != null) WalkJson(node, "", list);
        }
        catch
        {
            // 非法 JSON 按行处理
            return CollectLines(text);
        }
        return list;
    }

    private static void WalkJson(JsonNode node, string key, List<Entry> list)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var pair in obj)
                {
                    if (pair.Value == null) continue;
                    if (pair.Value is JsonValue value && value.TryGetValue<string>(out var s))
                    {
                        if (!SkipKeys.Contains(pair.Key) && ModTranslator.NeedsTranslation(s) && s.Length <= 2000)
                            list.Add(new Entry { Text = s });
                    }
                    else
                    {
                        WalkJson(pair.Value, pair.Key, list);
                    }
                }
                break;
            case JsonArray arr:
                foreach (var item in arr)
                {
                    if (item is JsonValue v && v.TryGetValue<string>(out var s))
                    {
                        if (!SkipKeys.Contains(key) && ModTranslator.NeedsTranslation(s) && s.Length <= 2000)
                            list.Add(new Entry { Text = s });
                    }
                    else if (item != null)
                    {
                        WalkJson(item, key, list);
                    }
                }
                break;
        }
    }

    private static readonly Regex HjsonPair = new("\"([^\"\\\\]+)\"\\s*:\\s*\"([^\"\\\\]*)\"",
        RegexOptions.Compiled);

    private static List<Entry> CollectHjson(string text) =>
        HjsonPair.Matches(text).Cast<Match>()
            .Where(m => !SkipKeys.Contains(m.Groups[1].Value) && ModTranslator.NeedsTranslation(m.Groups[2].Value))
            .Select(m => new Entry { Text = m.Groups[2].Value })
            .DistinctBy(e => e.Text)
            .ToList();

    private static readonly Regex KeyColonLine = new(@"^(\s*)([A-Za-z0-9_.\-]+)\s*:\s+(.+?)\s*$",
        RegexOptions.Compiled);

    private static List<Entry> CollectKeyColon(string text) =>
        text.Split('\n').Select(line => KeyColonLine.Match(line))
            .Where(m => m.Success && !SkipKeys.Contains(m.Groups[2].Value))
            .Select(m => m.Groups[3].Value.Trim().Trim('"', '\''))
            .Where(v => ModTranslator.NeedsTranslation(v) && v.Length <= 2000)
            .Distinct()
            .Select(v => new Entry { Text = v })
            .ToList();

    private static readonly Regex KeyEqualsLine = new(@"^\s*([A-Za-z0-9_.\-]+)\s*=\s*(.+?)\s*$",
        RegexOptions.Compiled);

    private static List<Entry> CollectKeyEquals(string text) =>
        text.Split('\n')
            .Where(line => !line.TrimStart().StartsWith('#') && !line.TrimStart().StartsWith(';')
                           && !line.TrimStart().StartsWith("//"))
            .Select(line => KeyEqualsLine.Match(line))
            .Where(m => m.Success && !SkipKeys.Contains(m.Groups[1].Value))
            .Select(m => m.Groups[2].Value.Trim().Trim('"', '\''))
            .Where(v => ModTranslator.NeedsTranslation(v) && v.Length <= 2000)
            .Distinct()
            .Select(v => new Entry { Text = v })
            .ToList();

    private static readonly Regex PoMsgid = new("^msgid\\s+\"(.*)\"\\s*$", RegexOptions.Compiled);

    private static List<Entry> CollectPo(string text)
    {
        var list = new List<Entry>();
        foreach (var line in text.Split('\n'))
        {
            var match = PoMsgid.Match(line);
            if (match.Success && match.Groups[1].Value.Length > 0 &&
                ModTranslator.NeedsTranslation(match.Groups[1].Value))
                list.Add(new Entry { Text = match.Groups[1].Value });
        }
        return list;
    }

    private static List<Entry> CollectXml(string text)
    {
        var list = new List<Entry>();
        try
        {
            var document = XDocument.Parse(text);
            foreach (var element in document.Descendants())
            {
                if (XmlTextNames.Contains(element.Name.LocalName) && !element.HasElements)
                {
                    var value = element.Value.Trim();
                    if (ModTranslator.NeedsTranslation(value) && value.Length <= 2000)
                        list.Add(new Entry { Text = value });
                }
                foreach (var attribute in element.Attributes())
                {
                    if (XmlTextNames.Contains(attribute.Name.LocalName) &&
                        ModTranslator.NeedsTranslation(attribute.Value) && attribute.Value.Length <= 2000)
                        list.Add(new Entry { Text = attribute.Value });
                }
            }
        }
        catch
        {
            return CollectLines(text);
        }
        return list.GroupBy(e => e.Text).Select(g => g.First()).ToList();
    }

    private static List<Entry> CollectCsv(string text) =>
        text.Split('\n')
            .SelectMany(line => line.Split(','))
            .Select(cell => cell.Trim().Trim('"'))
            .Where(cell => ModTranslator.NeedsTranslation(cell) && cell.Length <= 500)
            .Distinct()
            .Select(cell => new Entry { Text = cell })
            .ToList();

    private static List<Entry> CollectLines(string text) =>
        text.Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 1 && ModTranslator.NeedsTranslation(line) && line.Length <= 2000
                           && !line.StartsWith('#') && !line.StartsWith("//") && !line.StartsWith(';'))
            .Distinct()
            .Select(line => new Entry { Text = line })
            .ToList();

    // ---------- 占位符保护 ----------

    private static readonly Regex Placeholder = new(
        @"\{\{[^}]+\}\}|\{\d+(?:,[^}]*)?(?::[^}]*)?\}|%[0-9.]*[sdif]|%\([^)]+\)[sdif]|\$[A-Za-z_][\w.]*|§[0-9A-FK-ORa-fk-or]|<[^>]+>|\[[A-Za-z0-9_:/.\-]+\]",
        RegexOptions.Compiled);

    private static string MaskWithTokens(string text, List<(string Slot, string Token)> tokens)
    {
        return Placeholder.Replace(text, match =>
        {
            var slot = "⟦" + tokens.Count + "⟧";
            tokens.Add((slot, match.Value));
            return slot;
        });
    }

    private static string Unmask(string text, List<(string Slot, string Token)> tokens)
    {
        foreach (var (slot, token) in tokens)
        {
            var number = slot.Trim('⟦', '⟧');
            text = Regex.Replace(text, @"⟦\s*" + number + @"\s*⟧", token);
        }
        return text;
    }

    // ---------- 写回 ----------

    private static string Rewrite(string ext, string original, List<Entry> entries, Dictionary<string, string> replaced)
    {
        // 通用策略：按原文精确替换（长文本优先，避免短串先替换误伤长串内部）
        var output = original;
        foreach (var pair in replaced.OrderByDescending(p => p.Key.Length))
        {
            var from = pair.Key;
            var to = pair.Value;
            if (ext == ".json" || ext == ".hjson")
                output = output.Replace("\"" + from + "\"", "\"" + to.Replace("\"", "\\\"") + "\"");
            else if (ext == ".po")
                output = output.Replace("msgid \"" + from.Replace("\"", "\\\"") + "\"\nmsgstr \"\"",
                    "msgid \"" + from.Replace("\"", "\\\"") + "\"\nmsgstr \"" + to.Replace("\"", "\\\"") + "\"");
            else
                output = output.Replace(from, to);
        }
        return output;
    }

    // ---------- 备份 / 还原 ----------

    /// <summary>把 MOD 整个复制到备份目录，并写入还原记录。</summary>
    private static string Backup(string modPath)
    {
        var name = Path.GetFileName(modPath.TrimEnd(Path.DirectorySeparatorChar));
        var dir = Path.Combine(BackupRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "_" + name);
        Directory.CreateDirectory(dir);

        if (File.Exists(modPath))
        {
            File.Copy(modPath, Path.Combine(dir, name), true);
        }
        else
        {
            CopyFolder(modPath, Path.Combine(dir, name));
        }

        var record = new LocalizeBackup
        {
            ModPath = modPath,
            BackupPath = Path.Combine(dir, name),
            Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
        };
        File.WriteAllText(Path.Combine(dir, "record.json"),
            JsonSerializer.Serialize(record, new JsonSerializerOptions { WriteIndented = true }));
        Logger.Info($"MOD 汉化备份：{modPath} → {dir}");
        return dir;
    }

    /// <summary>列出全部可还原的备份。</summary>
    public static List<LocalizeBackup> ListBackups()
    {
        var list = new List<LocalizeBackup>();
        try
        {
            if (!Directory.Exists(BackupRoot)) return list;
            foreach (var dir in Directory.EnumerateDirectories(BackupRoot))
            {
                var recordFile = Path.Combine(dir, "record.json");
                if (!File.Exists(recordFile)) continue;
                var record = JsonSerializer.Deserialize<LocalizeBackup>(File.ReadAllText(recordFile));
                if (record != null && FileSystemExists(record.BackupPath)) list.Add(record);
            }
        }
        catch (Exception ex)
        {
            Logger.Info("读取汉化备份列表失败：" + ex.Message);
        }
        return list.OrderByDescending(b => b.Time).ToList();
    }

    /// <summary>把备份覆盖回 MOD 原位置；返回是否成功。</summary>
    public static bool Restore(LocalizeBackup backup)
    {
        try
        {
            if (File.Exists(backup.BackupPath))
            {
                File.Copy(backup.BackupPath, backup.ModPath, true);
            }
            else if (Directory.Exists(backup.BackupPath))
            {
                if (Directory.Exists(backup.ModPath)) Directory.Delete(backup.ModPath, true);
                CopyFolder(backup.BackupPath, backup.ModPath);
            }
            else
            {
                return false;
            }
            Logger.Info("已还原汉化备份：" + backup.ModPath);
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error("还原汉化备份失败：" + ex.Message);
            return false;
        }
    }

    private static bool FileSystemExists(string path) => File.Exists(path) || Directory.Exists(path);

    private static void CopyFolder(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source))
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
        foreach (var dir in Directory.EnumerateDirectories(source))
            CopyFolder(dir, Path.Combine(target, Path.GetFileName(dir)));
    }

    private static Encoding DetectEncoding(string file)
    {
        try
        {
            using var stream = File.OpenRead(file);
            if (stream.Length >= 3)
            {
                var head = new byte[3];
                _ = stream.Read(head, 0, 3);
                if (head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF) return new UTF8Encoding(true);
            }
        }
        catch
        {
            // 读取失败按无 BOM UTF-8 处理
        }
        return new UTF8Encoding(false);
    }
}
