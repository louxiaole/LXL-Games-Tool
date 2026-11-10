using System.Diagnostics;
using System.IO;
using System.Windows;
using LXLGameToolbox.Core;

namespace LXLGameToolbox.UI;

/// <summary>卸载 / 迁移的交互流程（工具卡片与详情窗口共用）。</summary>
public static class ToolOperations
{
    public static async Task<bool> Uninstall(Window? owner, ToolItem item)
    {
        var local = item.Local;
        if (local == null) return false;

        if (ToolMaintenance.IsRunning(local))
        {
            MessageBox.Show(owner, $"请先关闭正在运行的「{item.Name}」，然后再卸载。", "无法卸载",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        var kind = ToolMaintenance.GetKind(local);
        // 安装目录里没找到卸载程序时，再看看系统的「应用和功能」卸载项
        if (kind == UninstallKind.Manual && ToolMaintenance.FindUninstallEntry(item.Tool, local) != null)
            kind = UninstallKind.External;

        return kind switch
        {
            UninstallKind.Managed => UninstallManaged(owner, item, local),
            UninstallKind.External => await UninstallExternalAsync(owner, item, local),
            _ => UninstallManual(owner, item, local)
        };
    }

    /// <summary>安装前让用户自己选择安装目录，并记住下次的默认位置；取消时返回 null。</summary>
    public static string? ChooseInstallDir(Window? owner, ToolItem item)
    {
        var last = ConfigStore.Current.LastInstallDir;
        var initial = !string.IsNullOrWhiteSpace(last) && Directory.Exists(last)
            ? last
            : Directory.Exists(AppState.ToolsDir) ? AppState.ToolsDir : AppState.BaseDir;

        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = $"选择「{item.Name}」的安装目录",
            InitialDirectory = initial
        };
        if (dialog.ShowDialog(owner) != true) return null;

        var dir = dialog.FolderName?.Trim();
        if (string.IsNullOrWhiteSpace(dir)) return null;

        ConfigStore.Current.LastInstallDir = dir;
        ConfigStore.Save();
        return dir;
    }

    private static bool UninstallManaged(Window? owner, ToolItem item, LocalToolInfo local)
    {
        var result = MessageBox.Show(owner,
            $"将从工具箱安装目录中删除「{item.Name}」：\n{local.InstallDir}\n\n删除后如需使用要重新安装。确定卸载？",
            "卸载 " + item.Name, MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes) return false;

        if (!ToolMaintenance.RemoveManaged(item.Tool, out var error))
        {
            MessageBox.Show(owner, error, "卸载失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        item.Refresh();
        AppState.SetStatus($"{item.Name} 已卸载");
        MessageBox.Show(owner, $"「{item.Name}」已卸载，安装文件已删除。", "卸载完成",
            MessageBoxButton.OK, MessageBoxImage.Information);
        return true;
    }

    private static async Task<bool> UninstallExternalAsync(Window? owner, ToolItem item, LocalToolInfo local)
    {
        var entry = ToolMaintenance.FindUninstallEntry(item.Tool, local);
        var source = entry == null
            ? $"安装目录内的卸载程序：\n{Path.GetFileName(local.UninstallerPath)}"
            : $"系统卸载项「{entry.DisplayName}」（{entry.LocationKind}）\n" +
              (string.IsNullOrEmpty(entry.QuietUninstallString) ? "" : "已提供静默卸载命令\n") +
              (string.IsNullOrEmpty(entry.UninstallString) ? "" : $"卸载命令：{entry.UninstallString}");

        var result = MessageBox.Show(owner,
            $"「{item.Name}」安装在：\n{local.InstallDir}\n\n{source}\n\n" +
            "工具箱会先尝试自动静默卸载（后台完成，不需要点下一步）；若静默卸载没生效，再打开官方卸载向导。\n\n开始卸载？",
            "卸载 " + item.Name, MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return false;

        AppState.SetStatus($"正在自动卸载 {item.Name} ...");
        var removed = false;
        try
        {
            removed = await ToolMaintenance.AutoUninstallAsync(item.Tool, local);
        }
        catch (Exception ex)
        {
            Logger.Error($"{item.Name} 自动卸载失败：{ex.Message}");
        }

        item.Refresh();
        if (removed)
        {
            AppState.SetStatus($"{item.Name} 已自动卸载");
            MessageBox.Show(owner, $"「{item.Name}」已自动卸载完成，安装文件与卸载项均已清理。",
                "卸载完成", MessageBoxButton.OK, MessageBoxImage.Information);
            return true;
        }

        // 静默卸载没成功：退回到官方向导
        var launched = false;
        var error = "";
        if (entry != null) launched = ToolMaintenance.RunUninstallEntry(item.Tool, entry, out error);
        if (!launched && !string.IsNullOrEmpty(local.UninstallerPath) && File.Exists(local.UninstallerPath))
            launched = ToolMaintenance.RunUninstaller(item.Tool, local, out error);

        if (!launched)
        {
            MessageBox.Show(owner,
                "自动卸载没有成功，也没有找到可用的卸载程序。\n\n" +
                (string.IsNullOrEmpty(error) ? "" : error + "\n\n") +
                "可以手动删除这个安装目录，或从系统「应用和功能」里卸载。",
                "卸载失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        AppState.SetStatus($"{item.Name} 已打开官方卸载向导，请按提示完成");
        MessageBox.Show(owner,
            "静默卸载未生效，已为你打开官方卸载向导。\n请在向导里完成后，回到工具箱点击「扫描本地」刷新状态。",
            "请完成官方卸载向导", MessageBoxButton.OK, MessageBoxImage.Information);
        return false;
    }

    private static bool UninstallManual(Window? owner, ToolItem item, LocalToolInfo local)
    {
        var result = MessageBox.Show(owner,
            $"「{item.Name}」安装在本机其他位置：\n{local.InstallDir}\n\n" +
            "「是」= 彻底卸载：删除这个安装目录下的全部文件，并清除工具箱记录。\n" +
            "「否」= 仅从工具箱移除记录，文件保留。\n\n" +
            "彻底卸载不可恢复，确定删除整个安装目录？",
            "卸载 " + item.Name, MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
        if (result == MessageBoxResult.Cancel) return false;

        if (result == MessageBoxResult.No)
        {
            ToolMaintenance.Forget(item.Tool);
            item.Refresh();
            AppState.SetStatus($"{item.Name} 已从工具箱移除，文件未删除");
            return false;
        }

        if (!ToolMaintenance.RemoveInstallDir(item.Tool, local.InstallDir, out var error))
        {
            MessageBox.Show(owner, error, "卸载失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        item.Refresh();
        AppState.SetStatus($"{item.Name} 已彻底卸载");
        MessageBox.Show(owner, $"「{item.Name}」已卸载，安装目录已删除：\n{local.InstallDir}", "卸载完成",
            MessageBoxButton.OK, MessageBoxImage.Information);
        return true;
    }

    public static bool Migrate(Window? owner, ToolItem item)
    {
        var local = item.Local;
        if (local == null) return false;

        if (ToolMaintenance.IsRunning(local))
        {
            MessageBox.Show(owner, $"请先关闭正在运行的「{item.Name}」，然后再迁移。", "无法迁移",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        Directory.CreateDirectory(AppState.AppsDir);
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = $"选择「{item.Name}」的迁移目标文件夹",
            InitialDirectory = AppState.AppsDir
        };
        if (dialog.ShowDialog(owner) != true) return false;

        var targetRoot = dialog.FolderName;
        if (string.IsNullOrWhiteSpace(targetRoot)) return false;

        var destination = Path.Combine(targetRoot, item.Tool.Id);
        var result = MessageBox.Show(owner,
            $"将把「{item.Name}」的全部文件从：\n{local.InstallDir}\n\n移动到：\n{destination}\n\n" +
            "移动后工具箱会记录新位置并从这里启动。部分软件迁移后可能需要重新登录。\n\n继续？",
            "迁移 " + item.Name, MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return false;

        if (!ToolMaintenance.MoveInstall(item.Tool, local, targetRoot, out var newExe, out var error,
                out var sourceKept))
        {
            MessageBox.Show(owner, error, "迁移失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        item.Refresh();
        AppState.SetStatus($"{item.Name} 已迁移到新位置");
        var message = $"「{item.Name}」迁移完成。\n\n新位置：\n{newExe}";
        if (sourceKept)
            message += $"\n\n部分原文件被占用未能删除，可稍后手动清理：\n{local.InstallDir}";
        MessageBox.Show(owner, message, "迁移完成", MessageBoxButton.OK, MessageBoxImage.Information);
        return true;
    }

    private static void OpenFolder(string path)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Logger.Error("打开目录失败：" + ex.Message);
        }
    }
}
