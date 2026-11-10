using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace LXLGameToolbox.Core;

/// <summary>从 MOD 文件夹里的 manifest / info.json / About.xml / modinfo.lua 读取名称、版本、作者与功能简介。</summary>
public sealed record ModEntryInfo(string Name, string Version, string Author, string Description, string Kind);

public static class ModInfoReader
{
    private static readonly Regex LuaString = new("(\\w+)\\s*=\\s*[\"']([^\"']*)[\"']", RegexOptions.Compiled);

    public static ModEntryInfo Read(string path)
    {
        var isDir = Directory.Exists(path);
        var fallbackName = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar));

        if (!isDir)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            var (kind, description) = ext switch
            {
                ".dll" => ("插件 DLL", "BepInEx / MelonLoader 等框架的插件文件。"),
                ".pak" or ".ucas" or ".utoc" => ("资源包", "游戏资源包 MOD。"),
                ".zip" or ".7z" or ".rar" => ("压缩包", "尚未解压的 MOD 压缩包，可以在下载专区选择直接安装。"),
                ".exe" or ".msi" => ("安装程序", "MOD 安装程序，运行后按向导选择安装选项。"),
                ".mod" => ("MOD 文件", "游戏 MOD 文件。"),
                _ => ("文件", "")
            };
            return new ModEntryInfo(fallbackName, "", "", description, kind);
        }

        // Thunderstore / BepInEx 的 manifest.json
        var manifest = Path.Combine(path, "manifest.json");
        if (File.Exists(manifest))
        {
            var values = ReadJson(manifest, "name", "version_number", "description", "author");
            return new ModEntryInfo(
                values[0].Length > 0 ? values[0] : fallbackName,
                values[1], values[3], Short(values[2]), "MOD 文件夹");
        }

        // Factorio 的 info.json
        var factorio = Path.Combine(path, "info.json");
        if (File.Exists(factorio))
        {
            var values = ReadJson(factorio, "title", "version", "description", "author");
            return new ModEntryInfo(
                values[0].Length > 0 ? values[0] : fallbackName,
                values[1], values[3], Short(values[2]), "Factorio MOD");
        }

        // RimWorld 的 About\About.xml
        var about = Path.Combine(path, "About", "About.xml");
        if (File.Exists(about))
        {
            var values = ReadXml(about, "name", "version", "description", "author");
            return new ModEntryInfo(
                values[0].Length > 0 ? values[0] : fallbackName,
                values[1], values[3], Short(values[2]), "RimWorld MOD");
        }

        // 七日杀的 ModInfo.xml（值写在 value 属性里）
        var modInfo = Path.Combine(path, "ModInfo.xml");
        if (File.Exists(modInfo))
        {
            var values = ReadXml(modInfo, "name", "version", "description", "author");
            return new ModEntryInfo(
                values[0].Length > 0 ? values[0] : fallbackName,
                values[1], values[3], Short(values[2]), "7 Days to Die MOD");
        }

        // 饥荒的 modinfo.lua
        var lua = Path.Combine(path, "modinfo.lua");
        if (File.Exists(lua))
        {
            var text = SafeRead(lua);
            var name = LuaValue(text, "name");
            return new ModEntryInfo(
                name.Length > 0 ? name : fallbackName,
                LuaValue(text, "version"), LuaValue(text, "author"),
                Short(LuaValue(text, "description")), "饥荒 MOD");
        }

        // descriptor.mod（RimWorld / Paradox 系）
        var descriptor = Path.Combine(path, "descriptor.mod");
        if (File.Exists(descriptor))
        {
            var text = SafeRead(descriptor);
            var name = KeyValueFirst(text, "name");
            return new ModEntryInfo(
                name.Length > 0 ? name : fallbackName,
                KeyValueFirst(text, "version"), KeyValueFirst(text, "author"),
                Short(KeyValueFirst(text, "description")), "MOD 文件夹");
        }

        // 其它 MOD 文件夹：用 Readme 的第一段作为简介
        var readme = FindReadme(path);
        return new ModEntryInfo(
            fallbackName, "", "",
            readme == null ? "" : ReadmeSummary(readme), "MOD 文件夹");
    }

    private static string[] ReadJson(string file, string nameKey, string versionKey, string descriptionKey, string authorKey)
    {
        var result = new[] { "", "", "", "" };
        try
        {
            using var document = JsonDocument.Parse(SafeRead(file));
            var root = document.RootElement;
            result[0] = GetJsonString(root, nameKey);
            result[1] = GetJsonString(root, versionKey);
            result[2] = GetJsonString(root, descriptionKey);
            result[3] = GetJsonString(root, authorKey);
        }
        catch (Exception ex)
        {
            Logger.Info($"读取 MOD 清单失败 {file}：{ex.Message}");
        }
        return result;
    }

    private static string GetJsonString(JsonElement root, string key) =>
        root.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static string[] ReadXml(string file, string nameKey, string versionKey, string descriptionKey, string authorKey)
    {
        var result = new[] { "", "", "", "" };
        try
        {
            var document = XDocument.Parse(SafeRead(file));
            result[0] = XmlValue(document, nameKey);
            result[1] = XmlValue(document, versionKey);
            result[2] = XmlValue(document, descriptionKey);
            result[3] = XmlValue(document, authorKey);
        }
        catch (Exception ex)
        {
            Logger.Info($"读取 MOD 描述文件失败 {file}：{ex.Message}");
        }
        return result;
    }

    /// <summary>读取节点的文本；七日杀那种 &lt;Name value="..." /&gt; 写法再读 value 属性。</summary>
    private static string XmlValue(XDocument document, string key)
    {
        var element = document.Descendants()
            .FirstOrDefault(e => e.Name.LocalName.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (element == null) return "";

        var text = element.Value?.Trim() ?? "";
        if (text.Length > 0) return text;

        var attribute = element.Attributes()
            .FirstOrDefault(a => a.Name.LocalName.Equals("value", StringComparison.OrdinalIgnoreCase));
        return attribute?.Value?.Trim() ?? "";
    }

    private static string LuaValue(string text, string key)
    {
        foreach (Match match in LuaString.Matches(text))
        {
            if (match.Groups[1].Value.Equals(key, StringComparison.OrdinalIgnoreCase))
                return match.Groups[2].Value.Trim();
        }
        return "";
    }

    private static string KeyValueFirst(string text, string key)
    {
        foreach (Match match in LuaString.Matches(text))
        {
            if (match.Groups[1].Value.Equals(key, StringComparison.OrdinalIgnoreCase))
                return match.Groups[2].Value.Trim();
        }
        return "";
    }

    private static string? FindReadme(string folder)
    {
        foreach (var name in new[] { "readme.md", "README.md", "readme.txt", "README.txt", "readme" })
        {
            var path = Path.Combine(folder, name);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    private static string ReadmeSummary(string file)
    {
        try
        {
            var lines = File.ReadLines(file).Take(12)
                .Select(line => line.Trim().TrimStart('#', '-', '*', ' ').Trim())
                .Where(line => line.Length > 0)
                .ToList();
            return Short(string.Join(" ", lines));
        }
        catch
        {
            return "";
        }
    }

    private static string SafeRead(string file)
    {
        try
        {
            return File.ReadAllText(file);
        }
        catch
        {
            return "";
        }
    }

    private static string Short(string text)
    {
        var clean = string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return clean.Length <= 180 ? clean : clean[..177] + "...";
    }
}
