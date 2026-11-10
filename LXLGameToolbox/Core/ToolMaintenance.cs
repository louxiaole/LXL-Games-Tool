using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace LXLGameToolbox.Core;

public enum UninstallKind
{
    /// <summary>安装在工具箱 tools / apps 目录内，可直接删除。</summary>
    Managed,

    /// <summary>外部安装，但找到了软件自带的卸载程序。</summary>
    External,

    /// <summary>只能在资源管理器里手动处理。</summary>
    Manual
}

/// <summary>系统「应用和功能」里的卸载项。</summary>
public sealed class UninstallEntry
{
    public string DisplayName { get; init; } = "";
    public string UninstallString { get; init; } = "";
    public string QuietUninstallString { get; init; } = "";
    public string InstallLocation { get; init; } = "";
    public string LocationKind { get; init; } = "";
}

/// <summary>工具的卸载与目录迁移。</summary>
public static class ToolMaintenance
{
    public static UninstallKind GetKind(LocalToolInfo local)
    {
        if (local.IsManaged || local.IsToolboxInstalled) return UninstallKind.Managed;
        if (!string.IsNullOrEmpty(local.UninstallerPath) && File.Exists(local.UninstallerPath))
            return UninstallKind.External;
        return UninstallKind.Manual;
    }

    /// <summary>程序的主进程是否正在运行。</summary>
    public static bool IsRunning(LocalToolInfo local)
    {
        try
        {
            var name = Path.GetFileNameWithoutExtension(local.ExePath);
            if (string.IsNullOrEmpty(name)) return false;
            return Process.GetProcessesByName(name).Length > 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>删除工具箱管理目录中的工具，返回是否全部删除成功。</summary>
    public static bool RemoveManaged(ToolDefinition tool, out string error)
    {
        error = "";
        var candidates = new List<string>
        {
            Path.Combine(AppState.ToolsDir, tool.Id),
            Path.Combine(AppState.AppsDir, tool.Id)
        };

        // 安装时用户自选了目录的话，把那个目录也一起删掉
        var installDir = Installer.ReadRecord(tool)?.InstallDir ?? "";
        if (!string.IsNullOrEmpty(installDir) && Directory.Exists(installDir) &&
            !candidates.Any(dir => string.Equals(Path.GetFullPath(dir).TrimEnd('\\'),
                Path.GetFullPath(installDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)))
        {
            candidates.Add(installDir);
        }

        var failed = new List<string>();
        foreach (var dir in candidates)
        {
            if (!Directory.Exists(dir)) continue;
            try
            {
                Directory.Delete(dir, true);
                Logger.Info($"已删除 {tool.Name} 安装目录：{dir}");
            }
            catch (Exception ex)
            {
                Logger.Error($"删除 {dir} 失败：{ex.Message}");
                failed.Add(dir);
            }
        }

        ConfigStore.SetManualPath(tool.Id, "");
        LocalScanner.Invalidate();
        if (failed.Count > 0)
        {
            error = "以下目录正被占用，请先关闭程序后重试：\n" + string.Join("\n", failed);
            return false;
        }

        return true;
    }

    /// <summary>彻底卸载外部目录：删除整个安装目录并清除工具箱记录。</summary>
    public static bool RemoveInstallDir(ToolDefinition tool, string dir, out string error)
    {
        error = "";
        var target = dir?.Trim().TrimEnd('\\', '/') ?? "";
        if (string.IsNullOrEmpty(target) || !Directory.Exists(target))
        {
            error = "安装目录不存在：" + dir;
            return false;
        }

        try
        {
            target = Path.GetFullPath(target);
        }
        catch (Exception ex)
        {
            error = "安装目录路径无效：" + ex.Message;
            return false;
        }

        // 安全护栏：不允许删除磁盘根目录、系统目录、工具箱自身目录
        var unsafeReason = "";
        if (Path.GetPathRoot(target)!.TrimEnd('\\').Length == target.Length)
            unsafeReason = "这是磁盘根目录";
        else if (IsUnder(target, Environment.GetFolderPath(Environment.SpecialFolder.Windows)))
            unsafeReason = "这是系统目录";
        else if (IsUnder(target, AppState.BaseDir))
            unsafeReason = "这是工具箱自己的目录";
        else if (target.Length <= 3)
            unsafeReason = "路径过短";

        if (!string.IsNullOrEmpty(unsafeReason))
        {
            error = $"为了安全，工具箱不会删除「{target}」：{unsafeReason}。";
            return false;
        }

        try
        {
            Directory.Delete(target, true);
            Logger.Info($"已彻底删除 {tool.Name} 安装目录：{target}");
        }
        catch (Exception ex)
        {
            Logger.Error($"删除 {target} 失败：{ex.Message}");
            error = $"删除失败，可能有文件正在被占用：\n{target}\n\n{ex.Message}\n请关闭相关程序后重试。";
            return false;
        }

        ConfigStore.SetManualPath(tool.Id, "");
        LocalScanner.Invalidate();
        return true;
    }

    private static bool IsUnder(string path, string root)
    {
        if (string.IsNullOrEmpty(root)) return false;
        var prefix = Path.GetFullPath(root).TrimEnd('\\') + "\\";
        return string.Equals(Path.GetFullPath(path).TrimEnd('\\'), prefix.TrimEnd('\\'),
                   StringComparison.OrdinalIgnoreCase) ||
               Path.GetFullPath(path).StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>IsUnder 的安全版：路径非法时返回 false 而不是抛异常。</summary>
    private static bool TryIsUnder(string path, string root)
    {
        try
        {
            return IsUnder(path, root);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>在系统「应用和功能」的注册表里找对应卸载项（按安装位置 / 显示名匹配）。</summary>
    public static UninstallEntry? FindUninstallEntry(ToolDefinition tool, LocalToolInfo local)
    {
        var installDir = (local.InstallDir ?? "").TrimEnd('\\');
        var best = new List<(int Score, UninstallEntry Entry)>();

        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using var root = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                    if (root == null) continue;

                    foreach (var name in root.GetSubKeyNames())
                    {
                        using var key = root.OpenSubKey(name);
                        if (key == null) continue;

                        var display = (key.GetValue("DisplayName") as string ?? "").Trim();
                        var uninstall = (key.GetValue("UninstallString") as string ?? "").Trim();
                        var quiet = (key.GetValue("QuietUninstallString") as string ?? "").Trim();
                        var location = (key.GetValue("InstallLocation") as string ?? "").Trim().Trim('"').TrimEnd('\\');
                        if (uninstall.Length == 0 && quiet.Length == 0) continue;

                        // 卸载程序的位置：优先用它来判断是不是「这个安装目录」的卸载项
                        var command = uninstall.Length > 0 ? uninstall : quiet;
                        var uninstallFile = SplitCommand(command)?.File ?? "";
                        var uninstallInDir = installDir.Length > 0 && uninstallFile.Length > 0 &&
                                             TryIsUnder(uninstallFile, installDir);

                        var score = 0;
                        if (location.Length > 0 && installDir.Length > 0 &&
                            location.Equals(installDir, StringComparison.OrdinalIgnoreCase))
                        {
                            score = 100;
                        }
                        else if (uninstallInDir)
                        {
                            score = 80;
                        }
                        else if (location.Length > 0 && installDir.Length > 0 && TryIsUnder(location, installDir))
                        {
                            score = 70;
                        }
                        else if (installDir.Length == 0 && display.Length > 0 &&
                                 (display.Contains(tool.Name) || tool.Name.Contains(display)))
                        {
                            // 只有连安装目录都没有时，才只按名字匹配，避免误卸另一个版本
                            score = 30;
                        }

                        if (score == 0) continue;
                        if (quiet.Length > 0) score += 5;

                        best.Add((score, new UninstallEntry
                        {
                            DisplayName = display.Length > 0 ? display : name,
                            UninstallString = uninstall,
                            QuietUninstallString = quiet,
                            InstallLocation = location,
                            LocationKind = hive.ToString().Replace("LocalMachine", "HKLM").Replace("CurrentUser", "HKCU")
                                           + (view == RegistryView.Registry32 ? " (32 位)" : "")
                        }));
                    }
                }
                catch (Exception ex)
                {
                    Logger.Info($"读取卸载注册表失败（{hive}/{view}）：{ex.Message}");
                }
            }
        }

        return best.OrderByDescending(x => x.Score).Select(x => x.Entry).FirstOrDefault();
    }

    /// <summary>
    /// 自动静默卸载：优先用系统卸载项的静默命令，其次给自带卸载程序加静默参数，
    /// 每种方式都等待并检查文件是否真的被删除，全部失败返回 false。
    /// </summary>
    public static async Task<bool> AutoUninstallAsync(ToolDefinition tool, LocalToolInfo local,
        CancellationToken token = default)
    {
        var entry = FindUninstallEntry(tool, local);
        var attempts = new List<(string File, string Args)>();

        void Add(string? command, string extra)
        {
            var split = SplitCommand(command);
            if (split == null) return;
            var file = ResolveExe(split.Value.File);
            if (file == null) return;
            var args = split.Value.Args;
            var fullArgs = string.Join(" ", new[] { args, extra }.Where(part => !string.IsNullOrWhiteSpace(part)));
            if (!attempts.Any(a => string.Equals(a.File, file, StringComparison.OrdinalIgnoreCase) &&
                                   string.Equals(a.Args, fullArgs, StringComparison.OrdinalIgnoreCase)))
            {
                attempts.Add((file, fullArgs));
            }
        }

        if (entry != null)
        {
            // 1. 注册表里声明好的静默命令最可靠
            Add(entry.QuietUninstallString, "");

            // 2. MSI 卸载：/I 换成 /X 再加 /qn
            if (entry.UninstallString.Contains("msiexec", StringComparison.OrdinalIgnoreCase))
            {
                var cmd = Regex.Replace(entry.UninstallString, "/I", "/X", RegexOptions.IgnoreCase);
                Add(cmd, "/qn /norestart");
            }
        }

        // 3. 安装目录里自带的卸载程序：依次试 NSIS / Inno 的静默参数
        if (!string.IsNullOrEmpty(local.UninstallerPath) && File.Exists(local.UninstallerPath))
        {
            Add(local.UninstallerPath, "/S");
            Add(local.UninstallerPath, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART");
        }

        // 4. 注册表里的普通卸载命令也试试静默参数
        if (entry != null) Add(entry.UninstallString, "/S");

        if (attempts.Count == 0) return false;

        foreach (var (file, args) in attempts)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                Logger.Info($"尝试静默卸载 {tool.Name}：{file} {args}");
                var psi = new ProcessStartInfo(file)
                {
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(file) ?? ""
                };
                using var process = Process.Start(psi);
                if (process == null) continue;

                await Task.Run(() => process.WaitForExit(180_000), token);
                if (await WaitGoneAsync(local, 15, token))
                {
                    ConfigStore.SetManualPath(tool.Id, "");
                    LocalScanner.Invalidate();
                    Logger.Info($"{tool.Name} 静默卸载成功（{file} {args}）");
                    return true;
                }

                Logger.Info($"静默卸载未生效（{file} {args}），尝试下一种方式");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Info($"静默卸载出错（{file} {args}）：{ex.Message}");
            }
        }

        return false;
    }

    /// <summary>等待主程序 / 安装目录消失，用于判断卸载是否真的完成。</summary>
    private static async Task<bool> WaitGoneAsync(LocalToolInfo local, int seconds, CancellationToken token)
    {
        for (var i = 0; i <= seconds; i++)
        {
            if (!File.Exists(local.ExePath) || !Directory.Exists(local.InstallDir)) return true;
            await Task.Delay(1000, token);
        }

        return false;
    }

    /// <summary>把注册表里的卸载命令拆成「程序 + 参数」，兼容带引号和不带引号两种写法。</summary>
    private static (string File, string Args)? SplitCommand(string? command)
    {
        var text = command?.Trim() ?? "";
        if (text.Length == 0) return null;

        if (text.StartsWith('"'))
        {
            var end = text.IndexOf('"', 1);
            if (end <= 1) return null;
            return (text.Substring(1, end - 1), text[(end + 1)..].Trim());
        }

        var exeIndex = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeIndex >= 0)
        {
            var cut = exeIndex + 4;
            return (text[..cut], text[cut..].Trim());
        }

        // 没有 .exe 的命令（例如 msiexec 缩写）交给系统解析
        var space = text.IndexOf(' ');
        return space < 0
            ? (text, "")
            : (text[..space], text[(space + 1)..].Trim());
    }

    /// <summary>把卸载命令里的程序名解析成绝对路径（支持 MsiExec.exe 这类系统命令）。</summary>
    private static string? ResolveExe(string file)
    {
        if (string.IsNullOrWhiteSpace(file)) return null;
        if (File.Exists(file)) return Path.GetFullPath(file);
        if (Path.IsPathFullyQualified(file)) return null;

        foreach (var dir in new[] { Environment.SystemDirectory,
                     Environment.GetFolderPath(Environment.SpecialFolder.Windows) })
        {
            var candidate = Path.Combine(dir, file);
            if (File.Exists(candidate)) return candidate;
        }

        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            var trimmed = dir.Trim();
            if (trimmed.Length == 0) continue;
            var candidate = Path.Combine(trimmed, file);
            if (File.Exists(candidate)) return candidate;
        }

        return null;
    }

    /// <summary>按注册表里的卸载命令启动官方卸载向导。</summary>
    public static bool RunUninstallEntry(ToolDefinition tool, UninstallEntry entry, out string error)
    {
        error = "";
        var command = entry.UninstallString.Length > 0 ? entry.UninstallString : entry.QuietUninstallString;
        var split = SplitCommand(command);
        if (split == null)
        {
            error = "该系统卸载项没有可用的卸载命令。";
            return false;
        }

        var file = ResolveExe(split.Value.File);
        if (file == null)
        {
            error = "找不到卸载程序：" + split.Value.File;
            return false;
        }

        try
        {
            var psi = new ProcessStartInfo(file, split.Value.Args) { UseShellExecute = true };
            Process.Start(psi);
            ConfigStore.SetManualPath(tool.Id, "");
            LocalScanner.Invalidate();
            Logger.Info($"启动 {tool.Name} 卸载向导：{file} {split.Value.Args}");
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error($"启动 {tool.Name} 卸载向导失败：{ex.Message}");
            error = ex.Message;
            return false;
        }
    }

    /// <summary>启动软件自带的卸载程序。</summary>
    public static bool RunUninstaller(ToolDefinition tool, LocalToolInfo local, out string error)
    {
        error = "";
        try
        {
            Process.Start(new ProcessStartInfo(local.UninstallerPath) { UseShellExecute = true });
            ConfigStore.SetManualPath(tool.Id, "");
            LocalScanner.Invalidate();
            Logger.Info($"启动 {tool.Name} 卸载程序：{local.UninstallerPath}");
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error($"启动 {tool.Name} 卸载程序失败：{ex.Message}");
            error = ex.Message;
            return false;
        }
    }

    /// <summary>仅从工具箱移除记录（不删除任何文件）。</summary>
    public static void Forget(ToolDefinition tool)
    {
        ConfigStore.SetManualPath(tool.Id, "");
        LocalScanner.Invalidate();
    }

    /// <summary>
    /// 把已安装目录整体迁移到目标根目录下的 {folderName} 子目录，并写回手动路径。
    /// </summary>
    public static bool MoveInstall(ToolDefinition tool, LocalToolInfo local, string targetRoot,
        out string newExePath, out string error, out bool sourceKept)
    {
        newExePath = "";
        error = "";
        sourceKept = false;

        var sourceDir = local.InstallDir;
        if (string.IsNullOrEmpty(sourceDir) || !Directory.Exists(sourceDir))
        {
            error = "找不到原安装目录：" + sourceDir;
            return false;
        }

        var destDir = Path.Combine(targetRoot, tool.Id);
        try
        {
            if (string.Equals(Path.GetFullPath(sourceDir).TrimEnd('\\'),
                    Path.GetFullPath(destDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                error = "新目录与原目录相同，无需迁移。";
                return false;
            }
        }
        catch
        {
            // 路径非法时交给后续步骤报错
        }

        if (Directory.Exists(destDir))
        {
            error = "目标目录已存在：" + destDir + "\n请先清空或换一个位置。";
            return false;
        }

        try
        {
            Directory.CreateDirectory(targetRoot);
            Directory.Move(sourceDir, destDir);
            Logger.Info($"{tool.Name} 安装目录已迁移：{sourceDir} → {destDir}");
        }
        catch (Exception ex)
        {
            Logger.Error($"{tool.Name} 目录移动失败，改为复制：{ex.Message}");
            if (!CopyDirectory(sourceDir, destDir, out var copyError))
            {
                error = "迁移失败：" + copyError;
                return false;
            }

            try
            {
                Directory.Delete(sourceDir, true);
            }
            catch (Exception deleteEx)
            {
                Logger.Error($"复制完成但原目录删除失败：{deleteEx.Message}");
                sourceKept = true;
            }
        }

        var fileName = Path.GetFileName(local.ExePath);
        var targetExe = Path.Combine(destDir, fileName);
        if (!File.Exists(targetExe))
        {
            // 可执行文件在子目录时，按相对路径还原
            var relative = local.ExePath.StartsWith(sourceDir, StringComparison.OrdinalIgnoreCase)
                ? local.ExePath[sourceDir.Length..].TrimStart('\\', '/')
                : fileName;
            targetExe = Path.Combine(destDir, relative);
        }

        if (!File.Exists(targetExe))
        {
            error = "迁移后未找到主程序：" + targetExe;
            return false;
        }

        ConfigStore.SetManualPath(tool.Id, targetExe);
        newExePath = targetExe;
        LocalScanner.Invalidate();
        Logger.Info($"{tool.Name} 迁移完成，新程序位置：{targetExe}");
        return true;
    }

    private static bool CopyDirectory(string source, string target, out string error)
    {
        error = "";
        try
        {
            Directory.CreateDirectory(target);
            foreach (var dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(source, dir);
                Directory.CreateDirectory(Path.Combine(target, relative));
            }

            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(source, file);
                File.Copy(file, Path.Combine(target, relative), true);
            }

            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
