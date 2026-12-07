using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace LXLGameToolbox.Core;

/// <summary>本机已安装的一个游戏。</summary>
public sealed class InstalledGame
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>Steam / Epic / GOG。</summary>
    public required string Source { get; init; }
    public string AppId { get; init; } = "";
    public required string InstallPath { get; init; }
    public string CoverUrl { get; init; } = "";
    /// <summary>启动地址（Steam 协议 / Epic 协议 / exe 路径）。</summary>
    public string LaunchTarget { get; init; } = "";
    /// <summary>对应工具箱 MOD 专区的游戏 Id，没有则为空。</summary>
    public string GameZoneId { get; init; } = "";
    /// <summary>自动推测的 MOD 目录。</summary>
    public string SuggestedModsPath { get; init; } = "";
}

/// <summary>扫描本机已安装的游戏（Steam、Epic、GOG）。</summary>
public static class InstalledGameScanner
{
    private static readonly Regex VdfPath = new("\"path\"\\s+\"([^\"]+)\"", RegexOptions.Compiled);
    private static readonly Regex AcfPair = new("\"([^\"]+)\"\\s+\"([^\"]*)\"", RegexOptions.Compiled);

    private static readonly HashSet<string> SkipSteamApps = new(StringComparer.OrdinalIgnoreCase)
    {
        "Steamworks Common Redistributables", "SteamVR", "Steam Linux Runtime",
        "Steam Linux Runtime - Soldier", "Steam Linux Runtime - Sniper",
        "Proton Experimental", "Proton Hotfix"
    };

    /// <summary>最近一次扫描结果，供「我的游戏」以外的页面复用。</summary>
    public static IReadOnlyList<InstalledGame> Cached { get; private set; } = Array.Empty<InstalledGame>();

    public static List<InstalledGame> Scan()
    {
        var games = new List<InstalledGame>();
        try { games.AddRange(ScanSteam()); } catch (Exception ex) { Logger.Info("扫描 Steam 游戏失败：" + ex.Message); }
        try { games.AddRange(ScanEpic()); } catch (Exception ex) { Logger.Info("扫描 Epic 游戏失败：" + ex.Message); }
        try { games.AddRange(ScanGog()); } catch (Exception ex) { Logger.Info("扫描 GOG 游戏失败：" + ex.Message); }

        var result = games
            .Where(game => !string.IsNullOrWhiteSpace(game.InstallPath) && Directory.Exists(game.InstallPath))
            .GroupBy(game => game.InstallPath, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .OrderBy(game => game.Name, StringComparer.CurrentCulture)
            .ToList();

        Cached = result;
        return result;
    }

    // ---------- Steam ----------

    private static IEnumerable<InstalledGame> ScanSteam()
    {
        var steamPath = GetSteamPath();
        if (steamPath == null) yield break;

        var libraries = new List<string> { NormalizePath(steamPath) };
        var foldersFile = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (File.Exists(foldersFile))
        {
            var text = File.ReadAllText(foldersFile);
            foreach (Match match in VdfPath.Matches(text))
            {
                // vdf 里的路径可能是正斜杠，统一成 Windows 路径后再去重
                var path = NormalizePath(match.Groups[1].Value);
                if (Directory.Exists(path) && !libraries.Any(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)))
                    libraries.Add(path);
            }
        }

        foreach (var library in libraries)
        {
            var steamApps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(steamApps)) continue;

            foreach (var manifest in Directory.EnumerateFiles(steamApps, "appmanifest_*.acf"))
            {
                var pairs = ParseAcf(File.ReadAllText(manifest));
                if (!pairs.TryGetValue("name", out var name) ||
                    !pairs.TryGetValue("installdir", out var installDir) ||
                    !pairs.TryGetValue("appid", out var appId)) continue;

                if (string.IsNullOrWhiteSpace(name) || SkipSteamApps.Contains(name)) continue;

                var installPath = Path.Combine(steamApps, "common", installDir);
                if (!Directory.Exists(installPath)) continue;

                var zone = ZoneFor(name);
                // 名称匹配不到时按 Steam appId 与专区里的创意工坊链接对应（新收录的游戏只靠名称容易漏）
                if (string.IsNullOrEmpty(zone)) zone = ModRegistry.FindGameByAppId(appId)?.Id ?? "";
                yield return new InstalledGame
                {
                    Id = "steam-" + appId,
                    Name = name,
                    Source = "Steam",
                    AppId = appId,
                    InstallPath = installPath,
                    CoverUrl = $"https://cdn.steamstatic.com/steam/apps/{appId}/header.jpg",
                    LaunchTarget = "steam://rungameid/" + appId,
                    GameZoneId = zone,
                    SuggestedModsPath = SuggestModsDir(name, installPath)
                };
            }
        }
    }

    private static string? GetSteamPath()
    {
        try
        {
            var value = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
            if (!string.IsNullOrWhiteSpace(value) && Directory.Exists(value)) return value;

            value = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
            if (!string.IsNullOrWhiteSpace(value) && Directory.Exists(value)) return value;

            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            var fallback = Path.Combine(programFiles, "Steam");
            return Directory.Exists(fallback) ? fallback : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>统一路径分隔符：VDF 里常见正斜杠路径，Path.GetFullPath 不会把 / 换成 \，会导致同一库被当成两个。</summary>
    private static string NormalizePath(string path)
    {
        var value = path.Replace("\\\\", "\\").Replace('/', '\\').Trim();
        try { value = Path.GetFullPath(value); }
        catch { }
        return value;
    }

    private static Dictionary<string, string> ParseAcf(string text)
    {
        var pairs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in AcfPair.Matches(text))
            pairs[match.Groups[1].Value] = match.Groups[2].Value;
        return pairs;
    }

    // ---------- Epic ----------

    private static IEnumerable<InstalledGame> ScanEpic()
    {
        var manifests = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(manifests)) yield break;

        foreach (var file in Directory.EnumerateFiles(manifests, "*.item"))
        {
            InstalledGame? game = null;
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(file));
                var root = document.RootElement;
                var name = GetJson(root, "DisplayName");
                var install = GetJson(root, "InstallLocation");
                var appName = GetJson(root, "AppName");
                var catalogNamespace = GetJson(root, "CatalogNamespace");
                var catalogItemId = GetJson(root, "CatalogItemId");

                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(install) ||
                    !Directory.Exists(install)) continue;

                var launch = "";
                if (!string.IsNullOrWhiteSpace(appName))
                {
                    launch = "com.epicgames.launcher://apps/" +
                             Uri.EscapeDataString($"{catalogNamespace}:{catalogItemId}:{appName}") +
                             "?action=launch&silent=true";
                }

                game = new InstalledGame
                {
                    Id = "epic-" + (string.IsNullOrWhiteSpace(appName) ? Path.GetFileNameWithoutExtension(file) : appName),
                    Name = name,
                    Source = "Epic",
                    AppId = appName,
                    InstallPath = install,
                    LaunchTarget = launch,
                    GameZoneId = ZoneFor(name),
                    SuggestedModsPath = SuggestModsDir(name, install)
                };
            }
            catch (Exception ex)
            {
                Logger.Info($"读取 Epic 清单失败 {file}：{ex.Message}");
            }

            if (game != null) yield return game;
        }
    }

    private static string GetJson(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    // ---------- GOG ----------

    private static IEnumerable<InstalledGame> ScanGog()
    {
        var roots = new[]
        {
            (RegistryHive.LocalMachine, RegistryView.Registry64),
            (RegistryHive.LocalMachine, RegistryView.Registry32)
        };

        foreach (var (hive, view) in roots)
        {
            RegistryKey? baseKey = null;
            try
            {
                baseKey = RegistryKey.OpenBaseKey(hive, view).OpenSubKey(@"SOFTWARE\GOG.com\Games");
                if (baseKey == null) continue;

                foreach (var subName in baseKey.GetSubKeyNames())
                {
                    InstalledGame? game = null;
                    try
                    {
                        using var sub = baseKey.OpenSubKey(subName);
                        if (sub == null) continue;

                        var name = sub.GetValue("gameName") as string ?? "";
                        var install = sub.GetValue("path") as string ?? "";
                        var exe = sub.GetValue("exe") as string ?? "";
                        var gameId = sub.GetValue("gameID") as string ?? subName;

                        if (string.IsNullOrWhiteSpace(install) && !string.IsNullOrWhiteSpace(exe))
                            install = Path.GetDirectoryName(exe) ?? "";
                        if (string.IsNullOrWhiteSpace(name) || !Directory.Exists(install)) continue;

                        var launch = !string.IsNullOrWhiteSpace(exe) && File.Exists(exe)
                            ? exe
                            : "";

                        game = new InstalledGame
                        {
                            Id = "gog-" + gameId,
                            Name = name,
                            Source = "GOG",
                            AppId = gameId,
                            InstallPath = install,
                            LaunchTarget = launch,
                            GameZoneId = ZoneFor(name),
                            SuggestedModsPath = SuggestModsDir(name, install)
                        };
                    }
                    catch (Exception ex)
                    {
                        Logger.Info($"读取 GOG 游戏失败 {subName}：{ex.Message}");
                    }

                    if (game != null) yield return game;
                }
            }
            finally
            {
                baseKey?.Dispose();
            }
        }
    }

    // ---------- MOD 目录推测 ----------

    private static string SuggestModsDir(string name, string installPath)
    {
        var lower = name.ToLowerInvariant();
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        string? candidate = lower switch
        {
            var n when n.Contains("sims 4") => Path.Combine(documents, "Electronic Arts", "The Sims 4", "Mods"),
            var n when n.Contains("baldur's gate 3") => Path.Combine(localAppData, "Larian Studios", "Baldur's Gate 3", "Mods"),
            var n when n.Contains("factorio") => Path.Combine(appData, "Factorio", "mods"),
            var n when n.Contains("skyrim") || n.Contains("fallout 4") || n.Contains("fallout: new vegas")
                        || n.Contains("fallout 76") || n.Contains("starfield") => Path.Combine(installPath, "Data"),
            var n when n.Contains("stardew") => Path.Combine(installPath, "Mods"),
            var n when n.Contains("terraria") || n.Contains("tmodloader")
                => Directory.Exists(Path.Combine(installPath, "tModLoader"))
                    ? Path.Combine(installPath, "tModLoader", "Mods")
                    : Path.Combine(installPath, "Mods"),
            var n when n.Contains("cyberpunk") => Path.Combine(installPath, "archive", "pc", "mod"),
            var n when n == "rust" => Path.Combine(installPath, "oxide", "plugins"),
            var n when n == "raft" => Path.Combine(installPath, "mods"),
            var n when n.Contains("cities: skylines") || n.Contains("cities skylines") => Path.Combine(installPath, "Mods"),
            var n when n.Contains("lethal company") || n.Contains("risk of rain 2") || n.Contains("valheim")
                        || n.Contains("content warning") || n.Contains("sons of the forest")
                        || n.Contains("risk of rain returns") || n.Contains("nuclear option")
                        || n.Contains("schedule i") || n == "peak" || n.Contains("r.e.p.o")
                        || n.Contains("ultrakill") || n.Contains("among us")
                => Path.Combine(installPath, "BepInEx", "plugins"),
            var n when n.Contains("palworld")
                => Directory.Exists(Path.Combine(installPath, "Pal", "Binaries", "Win64", "BepInEx", "plugins"))
                    ? Path.Combine(installPath, "Pal", "Binaries", "Win64", "BepInEx", "plugins")
                    : Path.Combine(installPath, "Pal", "Content", "Paks", "~mods"),
            var n when n.Contains("elden ring") => Path.Combine(installPath, "mod"),
            var n when n.Contains("witcher 3") => Path.Combine(installPath, "mods"),
            var n when n.Contains("mount & blade") => Path.Combine(installPath, "Modules"),
            var n when n.Contains("red dead redemption 2") => Path.Combine(installPath, "lml"),
            var n when n.Contains("monster hunter") => Path.Combine(installPath, "nativePC"),
            var n when n.Contains("hogwarts") => Path.Combine(installPath, "Phoenix", "Content", "Paks", "~mods"),
            var n when n.Contains("grand theft auto") || n == "gta v" => Path.Combine(installPath, "scripts"),
            var n when n.Contains("garry's mod") || n.Contains("garrys mod") || n.Contains("gmod")
                => Path.Combine(installPath, "garrysmod", "addons"),
            var n when n.Contains("barotrauma") => Path.Combine(installPath, "LocalMods"),
            var n when n.Contains("my summer car") => Path.Combine(installPath, "Mods"),
            var n when n.Contains("binding of isaac") => Path.Combine(installPath, "mods"),
            var n when n == "scum" => Path.Combine(installPath, "SCUM", "Binaries", "Win64", "ue4ss", "Mods"),
            var n when n.Contains("ark: survival evolved") || n == "ark" => Path.Combine(installPath, "ShooterGame", "Content", "Mods"),
            var n when n.Contains("7 days to die") => Path.Combine(installPath, "Mods"),
            var n when n.Contains("kenshi") => Path.Combine(installPath, "mods"),
            var n when n.Contains("project zomboid") => Path.Combine(documents, "Zomboid", "mods"),
            var n when n.Contains("stellaris") => Path.Combine(documents, "Paradox Interactive", "Stellaris", "mod"),
            var n when n.Contains("hearts of iron iv") => Path.Combine(documents, "Paradox Interactive", "Hearts of Iron IV", "mod"),
            var n when n.Contains("europa universalis iv") => Path.Combine(documents, "Paradox Interactive", "Europa Universalis IV", "mod"),
            var n when n.Contains("crusader kings iii") => Path.Combine(documents, "Paradox Interactive", "Crusader Kings III", "mod"),
            var n when n.Contains("victoria 3") => Path.Combine(documents, "Paradox Interactive", "Victoria 3", "mod"),
            var n when n.Contains("xcom 2") => Path.Combine(installPath, "XComGame", "Mods"),
            var n when n.Contains("satisfactory") => Path.Combine(installPath, "FactoryGame", "Mods"),
            var n when n.Contains("timberborn") => Path.Combine(installPath, "Mods"),
            var n when n.Contains("beamng") => Path.Combine(installPath, "mods"),
            var n when n.Contains("euro truck simulator 2") => Path.Combine(documents, "Euro Truck Simulator 2", "mod"),
            var n when n.Contains("american truck simulator") => Path.Combine(documents, "American Truck Simulator", "mod"),
            var n when n.Contains("farming simulator 25") => Path.Combine(documents, "My Games", "FarmingSimulator2025", "mods"),
            var n when n.Contains("farming simulator 22") => Path.Combine(documents, "My Games", "FarmingSimulator2022", "mods"),
            var n when n.Contains("stalker 2") => Path.Combine(installPath, "Stalker2", "Content", "Paks", "~mods"),
            var n when n.Contains("deep rock galactic") => Path.Combine(installPath, "FSD", "Binaries", "Win64", "BepInEx", "plugins"),
            var n when n.Contains("dyson sphere") || n.Contains("v rising") || n.Contains("enshrouded")
                        || n.Contains("green hell") || n.Contains("subnautica") => Path.Combine(installPath, "BepInEx", "plugins"),
            var n when n.Contains("oxygen not included") => Path.Combine(installPath, "mods"),
            var n when n.Contains("conan exiles") => Path.Combine(installPath, "ConanSandbox", "Mods"),
            _ => null
        };

        if (candidate != null) return candidate;

        // 没收录的游戏：优先用现成的框架插件目录，其次才是通用的 Mods 文件夹；
        // 绝不能把游戏根目录当成 MOD 目录，否则会把游戏本体的 dll/exe 当成 MOD。
        // 有些游戏把框架放在二级目录（如 Palworld\Pal\Binaries\Win64\BepInEx\plugins），先往下找几层
        var bepInEx = FindNestedDir(installPath, "BepInEx", 3);
        if (bepInEx != null)
        {
            var plugins = Path.Combine(bepInEx, "plugins");
            if (Directory.Exists(plugins)) return plugins;
        }

        // UE 系游戏的 pak 模组统一放在 Content\Paks\~mods
        var paks = FindNestedDir(installPath, "Paks", 4);
        if (paks != null)
        {
            var ueMods = Path.Combine(paks, "~mods");
            if (Directory.Exists(ueMods)) return ueMods;
        }

        foreach (var folder in new[] { Path.Combine("BepInEx", "plugins"), "Mods", "mods" })
        {
            var path = Path.Combine(installPath, folder);
            if (Directory.Exists(path)) return path;
        }

        return Path.Combine(installPath, "Mods");
    }

    /// <summary>在安装目录的前几层里找指定名字的子目录，避免对大游戏做全盘递归。</summary>
    private static string? FindNestedDir(string root, string name, int maxDepth)
    {
        if (maxDepth <= 0) return null;
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(root))
            {
                if (Path.GetFileName(dir).Equals(name, StringComparison.OrdinalIgnoreCase)) return dir;
                var nested = FindNestedDir(dir, name, maxDepth - 1);
                if (nested != null) return nested;
            }
        }
        catch
        {
            // 权限不足或路径过长时跳过这一层
        }
        return null;
    }

    public static string ZoneFor(string name)
    {
        var lower = name.ToLowerInvariant();
        return lower switch
        {
            var n when n.Contains("skyrim") => "skyrim",
            var n when n == "raft" => "raft",
            var n when n.Contains("planet crafter") => "planetcrafter",
            var n when n.Contains("green hell") => "greenhell",
            var n when n.Contains("the long dark") => "thelongdark",
            var n when n.Contains("cities: skylines ii") || n.Contains("cities skylines ii") => "cities2",
            var n when n.Contains("ghost of tsushima") => "ghosts",
            var n when n.Contains("final fantasy xvi") || n.Contains("final fantasy 16") => "ff16",
            var n when n.Contains("wo long") => "wolong",
            var n when n.Contains("god of war ragnar") => "godofwarragnarok",
            var n when n.Contains("the last of us part") => "lastofus",
            var n when n.Contains("forza horizon 5") => "forzah5",
            var n when n.Contains("manor lords") || n.Contains("manorlords") => "manorlords",
            var n when n.Contains("against the storm") => "againstthestorm",
            var n when n.Contains("stardew") => "stardew",
            var n when n.Contains("sims 4") => "sims4",
            var n when n.Contains("grand theft auto") || n == "gta v" => "gta5",
            var n when n.Contains("cyberpunk") => "cyberpunk",
            var n when n.Contains("terraria") || n.Contains("tmodloader") => "terraria",
            var n when n.Contains("factorio") => "factorio",
            var n when n.Contains("cities: skylines") || n.Contains("cities skylines") => "cities",
            var n when n.Contains("baldur's gate 3") => "bg3",
            var n when n == "rust" => "rust",
            var n when n == "raft" => "raft",
            var n when n.Contains("fallout 4") => "fallout4",
            var n when n.Contains("fallout: new vegas") => "newvegas",
            var n when n.Contains("starfield") => "starfield",
            var n when n.Contains("elden ring nightreign") || n.Contains("nightreign") => "eldenringnightreign",
            var n when n.Contains("elden ring") => "eldenring",
            var n when n.Contains("witcher 3") => "witcher3",
            var n when n.Contains("red dead redemption 2") => "rdr2",
            var n when n.Contains("hogwarts") => "hogwarts",
            var n when n.Contains("mount & blade") => "bannerlord",
            var n when n.Contains("dyson sphere") => "dyson",
            var n when n.Contains("v rising") || n.Contains("v-rising") => "vrising",
            var n when n.Contains("monster hunter rise") => "mhrise",
            var n when n.Contains("monster hunter wilds") => "mhwilds",
            var n when n.Contains("monster hunter") => "monsterhunter",
            var n when n.Contains("resident evil 4") || n.Contains("biohazard re:4") => "re4",
            var n when n.Contains("stellaris") => "stellaris",
            var n when n.Contains("hearts of iron") => "hoi4",
            var n when n.Contains("resident evil village") || n.Contains("resident evil 8")
                        || n.Contains("biohazard village") => "residentevilvillage",
            var n when n.Contains("resident evil 2") && !n.Contains("1998")
                        || n.Contains("biohazard re:2") => "re2remake",
            var n when n.Contains("metro exodus") => "metroexodus",
            var n when n.Contains("dying light 2") => "dyinglight2",
            var n when n.Contains("dying light") => "dyinglight",
            var n when n.Contains("titanfall") => "titanfall2",
            var n when n.Contains("jedi survivor") => "jedisurvivor",
            var n when n.Contains("fallen order") => "jedifallenorder",
            var n when n.Contains("atomic heart") => "atomicheart",
            var n when n.Contains("lies of p") => "liesofp",
            var n when n.Contains("medieval ii") || n.Contains("medieval 2") => "medieval2",
            var n when n.Contains("shogun 2") => "shogun2",
            var n when n.Contains("rome ii") || n.Contains("rome 2") => "rome2",
            var n when n.Contains("attila") => "attila",
            var n when n.Contains("warhammer iii") || n.Contains("warhammer 3") => "twwh3",
            var n when n.Contains("warhammer ii") || n.Contains("warhammer 2") => "twwh2",
            var n when n.Contains("three kingdoms") => "tw3k",
            var n when n.Contains("civilization vii") || n.Contains("civilization 7") => "civ7",
            var n when n.Contains("transport fever") => "transportfever2",
            var n when n.Contains("my summer car") => "mysummercar",
            var n when n.Contains("scrap mechanic") => "scrapmechanic",
            var n when n.Contains("garry's mod") || n.Contains("garrys mod") || n.Contains("gmod") => "garrysmod",
            var n when n.Contains("state of decay 2") => "stateofdecay2",
            var n when n.Contains("far cry 5") => "farcry5",
            var n when n.Contains("dark souls iii") || n.Contains("dark souls 3") => "dark3",
            var n when n.Contains("dark souls remastered") => "darkremaster",
            var n when n.Contains("dark souls ii") || n.Contains("dark souls 2") => "dark2sotfs",
            var n when n.Contains("binding of isaac") => "isaac",
            var n when n.Contains("barotrauma") => "barotrauma",
            var n when n.Contains("fallout 76") => "fallout76",
            var n when n.Contains("7 days to die") => "sevenDays",
            var n when n.Contains("total war") => "totalwar",
            var n when n.Contains("palworld") => "palworld",
            var n when n.Contains("lethal company") => "lethalcompany",
            var n when n.Contains("risk of rain 2") => "ror2",
            var n when n.Contains("valheim") => "valheim",
            var n when n.Contains("content warning") => "contentwarning",
            var n when n.Contains("sons of the forest") => "forest2",
            var n when n.Contains("assetto corsa") => "assettocorsa",
            var n when n.Contains("slay the spire") => "slaythespire",
            var n when n.Contains("black myth") => "blackmythwukong",
            var n when n.Contains("helldivers") => "helldivers2",
            var n when n.Contains("silksong") => "silksong",
            var n when n.Contains("hollow knight") => "hollowknight",
            var n when n.Contains("hades ii") || n.Contains("hades 2") => "hades2",
            var n when n.Contains("hades") => "hades",
            var n when n.Contains("space marine 2") => "warhammer40kspacemarine2",
            var n when n.Contains("darktide") => "warhammer40kdarktide",
            var n when n.Contains("rogue trader") => "warhammer40kroguetrader",
            var n when n.Contains("s.t.a.l.k.e.r. 2") || n.Contains("stalker 2") => "stalker2",
            var n when n.Contains("veilguard") => "dragonageveilguard",
            var n when n.Contains("risk of rain returns") => "riskofrainreturns",
            var n when n.Contains("nuclear option") => "nuclearoption",
            var n when n.Contains("schedule i") => "schedulei",
            var n when n == "peak" => "peak",
            var n when n.Contains("r.e.p.o") => "repoz",
            var n when n.Contains("among us") => "amongus",
            var n when n.Contains("ultrakill") => "ultrakill",
            var n when n.Contains("deltarune") => "deltarune",
            _ => ""
        };
    }
}
