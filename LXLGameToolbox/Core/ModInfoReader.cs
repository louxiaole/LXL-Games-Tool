using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace LXLGameToolbox.Core;

/// <summary>从 MOD 文件夹里的 manifest / info.json / About.xml / modinfo.lua 读取名称、版本、作者与功能简介。</summary>
public sealed record ModEntryInfo(string Name, string Version, string Author, string Description, string Kind);

public static class ModInfoReader
{
    private static readonly Regex LuaString = new("(\\w+)\\s*=\\s*[\"']([^\"']*)[\"']", RegexOptions.Compiled);

    /// <summary>UE4SS / SCUM 放在 Mods 根目录的加载器配置与代理 DLL，它们不是 MOD。</summary>
    private static readonly HashSet<string> LoaderConfigFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "mods.txt", "mods.json", "mods.cfg", "mods.ini", "load_order.txt",
        "ue4ss.log", "ue4ss.dll", "dwmapi.dll", "doorstop_config.ini", ".doorstop_version"
    };

    /// <summary>UE4SS 自带的框架类目录，没有描述文件，这里补上它们的作用。</summary>
    private static readonly Dictionary<string, (string Name, string Description)> KnownMods =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["BPML_GenericFunctions"] = ("BPModLoader 通用函数库",
                "BPModLoader 的基础函数库，供其他蓝图类 MOD 调用，本身不提供玩法功能，不要删除。"),
            ["BPModLoaderMod"] = ("BPModLoader 加载器",
                "加载 .pak 等蓝图类 MOD 的核心组件，关闭后所有蓝图 MOD 都不会生效。"),
            ["Keybinds"] = ("UE4SS 内置快捷键",
                "UE4SS 自带工具（对象导出、头文件生成等）的默认按键，一般不需要修改。"),
            ["shared"] = ("UE4SS 共享库",
                "UEHelpers 等公共 Lua 函数库，供其他脚本 MOD 引用，不要删除。")
        };

    /// <summary>判断是否为 MOD 目录里的加载器配置文件（mods.txt / mods.json 等），列表里应过滤掉。</summary>
    public static bool IsLoaderConfig(string path) =>
        !Directory.Exists(path) && LoaderConfigFiles.Contains(Path.GetFileName(path));

    public static ModEntryInfo Read(string path)
    {
        var isDir = Directory.Exists(path);
        var fallbackName = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar));

        if (!isDir)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".jar") return ReadJar(path, fallbackName);
            if (ext == ".dll") return ReadPluginDll(path, fallbackName);

            var (kind, description) = ext switch
            {
                ".pak" or ".ucas" or ".utoc" => ("资源包", "游戏资源包 MOD。"),
                ".zip" or ".7z" or ".rar" => ("压缩包", "尚未解压的 MOD 压缩包，可以在下载专区选择直接安装。"),
                ".exe" or ".msi" => ("安装程序", "MOD 安装程序，运行后按向导选择安装选项。"),
                ".esp" or ".esm" or ".esl" => ("Bethesda 插件", "上古卷轴 / 辐射系列的插件文件，需要在 MO2 或 Vortex 里启用。"),
                ".tmod" => ("tModLoader MOD", "泰拉瑞亚 tModLoader 的模组文件。"),
                ".vpk" => ("资源包", "Source 引擎游戏的自定义资源包。"),
                ".mod" => ("MOD 文件", "游戏 MOD 文件。"),
                _ => ("文件", "")
            };
            return new ModEntryInfo(fallbackName, "", "", description, kind);
        }

        // SCUM / UE4SS 的 mod.json：模组作者自己写的名称、版本、作者与玩法说明
        var modJson = Path.Combine(path, "mod.json");
        if (File.Exists(modJson))
        {
            var values = ReadJson(modJson, "mod_name", "mod_version", "mod_description", "mod_author");
            return new ModEntryInfo(
                values[0].Length > 0 ? values[0] : fallbackName,
                values[1], values[3], Short(values[2]), "UE4SS MOD");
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

        // UE4SS 自带的框架目录：没有描述文件，按目录名补上名称与作用
        var lookupName = fallbackName.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)
            ? fallbackName[..^".disabled".Length]
            : fallbackName;
        if (KnownMods.TryGetValue(lookupName, out var known))
            return new ModEntryInfo(known.Name, "", "", known.Description, "框架组件");

        // UE4SS 脚本 MOD（如 SCUM、UE 系游戏）：没有描述文件，靠 scripts/main.lua 识别
        if (File.Exists(Path.Combine(path, "scripts", "main.lua")))
        {
            return new ModEntryInfo(lookupName, "", "",
                "UE4SS 脚本 MOD，需要用 UE4SS 加载。", "UE4SS 脚本");
        }

        // 其它 MOD 文件夹：用 Readme 的第一段作为简介
        var readme = FindReadme(path);
        return new ModEntryInfo(
            fallbackName, "", "",
            readme == null ? "" : ReadmeSummary(readme), "MOD 文件夹");
    }

    /// <summary>读取 Minecraft 类 .jar 里的 fabric.mod.json / mods.toml / mcmod.info，拿到名称与版本。</summary>
    private static ModEntryInfo ReadJar(string path, string fallbackName)
    {
        try
        {
            using var archive = ZipFile.OpenRead(path);

            var fabric = archive.GetEntry("fabric.mod.json");
            if (fabric != null)
            {
                using var stream = fabric.Open();
                using var document = JsonDocument.Parse(stream);
                var root = document.RootElement;
                var name = GetJsonString(root, "name");
                return new ModEntryInfo(
                    name.Length > 0 ? name : fallbackName,
                    GetJsonString(root, "version"),
                    GetJsonString(root, "authors"),
                    Short(GetJsonString(root, "description")), "Minecraft MOD");
            }

            foreach (var tomlName in new[] { "META-INF/neoforge.mods.toml", "META-INF/mods.toml" })
            {
                var toml = archive.GetEntry(tomlName);
                if (toml == null) continue;

                using var reader = new StreamReader(toml.Open());
                var text = reader.ReadToEnd();
                var name = TomlValue(text, "displayName");
                if (name.Length == 0) name = TomlValue(text, "modId");
                return new ModEntryInfo(
                    name.Length > 0 ? name : fallbackName,
                    TomlValue(text, "version"),
                    TomlValue(text, "authors"),
                    Short(TomlValue(text, "description")), "Minecraft MOD");
            }

            var mcmod = archive.GetEntry("mcmod.info");
            if (mcmod != null)
            {
                using var stream = mcmod.Open();
                using var document = JsonDocument.Parse(stream);
                var root = document.RootElement;
                if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0)
                    root = root[0];

                var name = GetJsonString(root, "name");
                return new ModEntryInfo(
                    name.Length > 0 ? name : fallbackName,
                    GetJsonString(root, "version"),
                    GetJsonString(root, "authorList"),
                    Short(GetJsonString(root, "description")), "Minecraft MOD");
            }
        }
        catch (Exception ex)
        {
            Logger.Info("读取 jar 内的 MOD 信息失败：" + ex.Message);
        }

        return new ModEntryInfo(fallbackName, "", "", "", "Minecraft MOD");
    }

    /// <summary>BepInEx / MelonLoader 的插件 dll：读文件属性里的名称、版本与作者。</summary>
    private static ModEntryInfo ReadPluginDll(string path, string fallbackName)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            var name = (info.FileDescription ?? "").Trim();
            return new ModEntryInfo(
                name.Length > 0 ? name : fallbackName,
                (info.FileVersion ?? "").Trim(),
                (info.CompanyName ?? "").Trim(),
                "BepInEx / MelonLoader 等框架的插件文件。", "插件 DLL");
        }
        catch
        {
            return new ModEntryInfo(fallbackName, "", "", "BepInEx / MelonLoader 等框架的插件文件。", "插件 DLL");
        }
    }

    /// <summary>从 mods.toml 里取字段，支持字符串与字符串数组两种写法。</summary>
    private static string TomlValue(string text, string key)
    {
        var quoted = Regex.Match(text,
            "^\\s*" + Regex.Escape(key) + "\\s*=\\s*\"([^\"]*)\"",
            RegexOptions.Multiline);
        if (quoted.Success) return quoted.Groups[1].Value.Trim();

        var list = Regex.Match(text,
            "^\\s*" + Regex.Escape(key) + "\\s*=\\s*\\[([^\\]]*)\\]",
            RegexOptions.Multiline | RegexOptions.Singleline);
        if (list.Success)
        {
            return string.Join(", ", Regex.Matches(list.Groups[1].Value, "\"([^\"]*)\"")
                .Select(match => match.Groups[1].Value.Trim()));
        }

        return "";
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

    /// <summary>取 JSON 字段：字符串直接用，数组拼起来，数字转文本。</summary>
    private static string GetJsonString(JsonElement root, string key)
    {
        if (!root.TryGetProperty(key, out var value)) return "";
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? "",
            JsonValueKind.Number => value.ToString(),
            JsonValueKind.Array => string.Join(", ", value.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.String)
                .Select(item => item.GetString())
                .Where(text => !string.IsNullOrWhiteSpace(text))),
            _ => ""
        };
    }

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
        foreach (var name in new[]
                 {
                     "readme.md", "README.md", "readme.txt", "README.txt", "readme",
                     "使用说明.md", "使用说明.txt", "说明.md"
                 })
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
