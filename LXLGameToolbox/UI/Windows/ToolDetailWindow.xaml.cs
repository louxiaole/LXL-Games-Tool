using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using LXLGameToolbox.Core;

namespace LXLGameToolbox.UI.Windows;

public partial class ToolDetailWindow : Window
{
    private readonly ToolItem _item;
    private DownloadTask? _task;

    /// <summary>「下载网站」行要打开的地址；空字符串表示没有在线地址。</summary>
    private string _websiteUrl = "";

    /// <summary>本机程序的文件日期与目录大小只算一次，避免每次刷新都扫目录。</summary>
    private string _localInfoPath = "";
    private string _localDateText = "";
    private long _localSizeBytes;

    public ToolDetailWindow(ToolItem item)
    {
        InitializeComponent();
        _item = item;

        Title = $"{item.Name} - 工具详情";
        TitleText.Text = $"{item.Name} · 工具详情";
        GlyphText.Text = item.Glyph;
        GlyphText.Visibility = item.GlyphVisibility;
        IconImage.Source = item.IconImage;
        IconImage.Visibility = item.IconVisibility;
        IconBorder.Background = item.IconBackground;
        NameText.Text = item.Name;
        CategoryText.Text = item.Category;
        ZoneText.Text = item.ZoneName;
        ZoneText.Foreground = item.ZoneBrush;
        ZoneBadge.Background = new SolidColorBrush(Color.FromArgb(0x1A,
            ((SolidColorBrush)item.ZoneBrush).Color.R,
            ((SolidColorBrush)item.ZoneBrush).Color.G,
            ((SolidColorBrush)item.ZoneBrush).Color.B));
        DescriptionText.Text = item.Description;
        RepoText.Text = item.Tool.HasGitHub ? item.Tool.RepoUrl : item.Tool.HomepageUrl;
        RepoText.Visibility = RepoText.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        SetupWebsite(item.Tool);

        Loaded += async (_, _) =>
        {
            ThemeManager.ApplyUiScale(this);
            await LoadInfoAsync();
        };
        Closed += (_, _) =>
        {
            // 关闭详情窗口不取消后台下载，任务会继续并在「下载中心」显示
            UnbindTask();
            _item.PropertyChanged -= OnItemChanged;
        };
        _item.PropertyChanged += OnItemChanged;
        UpdateUi();
    }

    // 进度类属性变化由 OnTaskChanged 单独处理，这里只响应状态类变化，避免每个进度 tick 都整窗刷新
    private void OnItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ToolItem.Progress) or nameof(ToolItem.BusyText)) return;
        UpdateUi();
    }

    // ---------- 版本信息 ----------

    private async Task LoadInfoAsync()
    {
        if (_item.IsThirdParty)
        {
            var isLan = _item.Tool.ZoneId == ZoneRegistry.Lan;
            ChangelogText.Text = isLan
                ? "本专区收录联机用的第三方工具，安装包与版本更新由官方提供。樱花内网穿透的安装包需要登录官网后下载，" +
                  "装好后回到工具箱点击「扫描本地」即可自动接管并一键启动。\n\n" +
                  "使用提示：开启隧道前请确认端口与本地服务已启动，联机时只把端口分享给信任的好友。"
                : _item.Tool.CanDirectInstall
                    ? _item.Tool.DirectInstallIsZip
                        ? "本专区收录第三方软件，安装包与版本更新由官方提供。MTool 这类工具官方只提供免安装压缩包，" +
                          "工具箱会在你选好的目录里直接下载解压，解压完就能启动，无需跑安装向导。\n\n" +
                          "使用提示：修改器与翻译工具请在单机 / 离线模式下使用，避免在联机或反作弊环境开启。"
                        : "本专区收录第三方软件，安装包与版本更新由官方提供。工具箱内可直接下载官方安装包并启动安装向导，" +
                          "安装完成后点击「扫描本地」即可自动接管本机已装版本。\n\n" +
                          "使用提示：修改器请在单机 / 离线模式下使用，避免在联机或反作弊环境开启。"
                    : "本专区收录第三方软件，安装包与版本更新由官方提供，工具箱负责快速跳转与本机已装版本的启动管理。\n\n" +
                      "使用提示：修改器请在单机 / 离线模式下使用，避免在联机或反作弊环境开启。";
            UpdateUi();
            return;
        }

        // 自制但未接入自动更新的工具（如小乐商店百科）：只做本地检测与启动
        if (!_item.Tool.HasGitHub && _item.Tool.IsSelf)
        {
            ChangelogText.Text = "该工具尚未接入在线自动更新，工具箱负责检测本机安装情况并一键启动。\n\n" +
                                 "如果工具箱没有自动检测到程序，可点击「选择本地程序」手动指定主程序路径，之后会一直记住。";
            UpdateUi();
            return;
        }

        if (_item.Release != null)
        {
            UpdateUi();
            return;
        }

        ActionButton.IsEnabled = false;
        AppState.SetStatus($"正在获取 {_item.Name} 最新版本 ...");
        var release = await GitHubClient.GetLatestAsync(_item.Tool, true);
        _item.SetRelease(release);
        _item.Refresh();
        UpdateUi();
        AppState.SetStatus(release == null
            ? $"{_item.Name} 版本信息获取失败"
            : $"{_item.Name} 最新版本 {release.Tag}");
    }

    // ---------- 下载网站与本机程序信息 ----------

    /// <summary>显示该工具对应的下载网站：自制工具用 GitHub Releases，第三方用官网下载页。</summary>
    private void SetupWebsite(ToolDefinition tool)
    {
        _websiteUrl = tool.HasGitHub
            ? tool.ReleasesUrl
            : !string.IsNullOrWhiteSpace(tool.SiteUrl) ? tool.SiteUrl : "";

        if (_websiteUrl.Length == 0)
        {
            WebsiteNoneText.Visibility = Visibility.Visible;
            return;
        }

        WebsiteButton.Content = _websiteUrl
            .Replace("https://", "", StringComparison.OrdinalIgnoreCase)
            .Replace("http://", "", StringComparison.OrdinalIgnoreCase)
            .TrimEnd('/');
        WebsiteButton.Visibility = Visibility.Visible;
    }

    private void Website_Click(object sender, RoutedEventArgs e)
    {
        if (_websiteUrl.Length > 0) OpenUrl(_websiteUrl, "下载网站");
    }

    /// <summary>
    /// 没有在线版本信息时，用本机程序的文件日期与所在目录大小补上「发布时间 / 安装包大小」，
    /// 只读一次并缓存，程序路径变化（重新选择本地程序）后重新读取。
    /// </summary>
    private void FillLocalFileInfo()
    {
        var local = _item.Local;
        if (local == null || string.IsNullOrWhiteSpace(local.ExePath)) return;

        if (!string.Equals(_localInfoPath, local.ExePath, StringComparison.OrdinalIgnoreCase))
        {
            _localInfoPath = local.ExePath;
            _localDateText = "";
            _localSizeBytes = 0;
            try
            {
                if (File.Exists(local.ExePath))
                    _localDateText = File.GetLastWriteTime(local.ExePath).ToString("yyyy-MM-dd");
            }
            catch (Exception ex)
            {
                Logger.Info($"读取程序日期失败：{ex.Message}");
            }

            _localSizeBytes = FolderSize(Path.GetDirectoryName(local.ExePath));
        }

        if (DateText.Text == "—" && _localDateText.Length > 0) DateText.Text = _localDateText;
        if (SizeText.Text == "—" && _localSizeBytes > 0)
            SizeText.Text = VersionUtil.FormatSize(_localSizeBytes);
    }

    /// <summary>统计程序目录的大小；文件很多或没有权限时返回已统计到的部分。</summary>
    private static long FolderSize(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return 0;

        try
        {
            long total = 0;
            var count = 0;
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                try
                {
                    total += new FileInfo(file).Length;
                }
                catch
                {
                    // 个别文件无权限时跳过
                }

                if (++count >= 4000) break;
            }

            return total;
        }
        catch (Exception ex)
        {
            Logger.Info($"统计程序目录大小失败：{ex.Message}");
            return 0;
        }
    }

    private void UpdateUi()
    {
        var release = _item.Release;
        var local = _item.Local;

        SourceText.Text = local == null
            ? _item.Tool.Vendor
            : $"{local.Source} · {_item.Tool.Vendor}";
        LocalVersionText.Text = local == null
            ? "未安装"
            : string.IsNullOrEmpty(local.Version) ? "未知版本" : local.Version;
        PathText.Text = local?.ExePath ?? "—";
        FolderButton.Visibility = local == null ? Visibility.Collapsed : Visibility.Visible;
        UninstallButton.Visibility = local == null ? Visibility.Collapsed : Visibility.Visible;
        MigrateButton.Visibility = _item.MigrateVisibility;
        ChooseButton.IsEnabled = !_item.IsBusy;
        RepoButton.IsEnabled = !_item.IsBusy;

        if (!_item.Tool.HasGitHub && _item.Tool.IsSelf)
        {
            LatestVersionText.Text = local == null ? "未检测到本机安装" : "以本地程序为准";
            SizeText.Text = "—";
            DateText.Text = "—";
            ChangelogTitle.Text = "说明与提示";
            RepoButton.Visibility = Visibility.Collapsed;
            ReinstallButton.Visibility = Visibility.Collapsed;
            UpdateButton.Visibility = Visibility.Collapsed;

            ActionButton.Content = local == null ? "指定程序" : "启动";
            ActionButton.IsEnabled = !_item.IsBusy;
            ActionButton.ToolTip = local == null ? "选择本机已安装的主程序" : null;

            if (_item.IsBusy)
            {
                ActionButton.Content = "处理中 ...";
                ActionButton.IsEnabled = false;
            }
            FillLocalFileInfo();
            return;
        }

        if (_item.IsThirdParty)
        {
            var installerVersion = Installer.ReadInstallerVersion(_item.Tool);
            var official = VersionUtil.IsNewer(installerVersion, _item.OnlineVersion)
                ? installerVersion
                : _item.OnlineVersion;
            LatestVersionText.Text = string.IsNullOrEmpty(official)
                ? "以官网为准（尚未获取到线上版本）"
                : $"{official}（官方最新版本）";
            SizeText.Text = _item.Tool.CanDirectInstall
                ? "官方安装包直链"
                : _item.Tool.ZoneId == ZoneRegistry.Lan ? "官网下载（需登录）" : "官网下载";
            DateText.Text = "—";
            ChangelogTitle.Text = "说明与提示";
            RepoButton.Content = "打开官网";
            ReinstallButton.Visibility = Visibility.Collapsed;

            if (_item.HasUpdate)
                ChangelogText.Text = $"检测到本机安装的是旧版本 {local?.Version}，官方安装包版本为 {official}，" +
                                     "点击下方按钮会重新下载最新官方安装包并启动安装程序。\n\n" +
                                     "使用提示：修改器请在单机 / 离线模式下使用，避免在联机或反作弊环境开启。";

            ActionButton.Content = local == null
                ? (_item.Tool.CanDirectInstall
                    ? _item.Tool.DirectInstallIsZip ? "下载并解压" : "下载并安装"
                    : "前往官网下载")
                : "启动";
            ActionButton.IsEnabled = !_item.IsBusy;
            ActionButton.ToolTip = local == null
                ? _item.Tool.CanDirectInstall
                    ? _item.Tool.DirectInstallIsZip
                        ? "选择目录后在工具内下载官方免安装包并自动解压"
                        : "在工具箱内直接下载官方安装包并启动安装程序"
                    : "在浏览器中打开官方下载页面"
                : null;

            var canUpdate = local != null && _item.HasUpdate && _item.Tool.CanDirectInstall;
            UpdateButton.Visibility = canUpdate ? Visibility.Visible : Visibility.Collapsed;
            UpdateButton.Content = $"更新到 {official}";
            UpdateButton.IsEnabled = canUpdate && !_item.IsBusy;

            if (_item.IsBusy)
            {
                ActionButton.Content = "处理中 ...";
                ActionButton.IsEnabled = false;
                UpdateButton.Visibility = Visibility.Collapsed;
            }

            // 第三方软件没有在线发布时间时，用本机已装程序的文件日期补上
            if (local != null) FillLocalFileInfo();
            return;
        }

        ChangelogTitle.Text = "更新说明";
        RepoButton.Content = "Release 页面";
        LatestVersionText.Text = release == null ? "获取失败" : $"{release.DisplayVersion}（{release.Tag}）";
        SizeText.Text = release == null ? "—" : VersionUtil.FormatSize(release.AssetSize);
        DateText.Text = release == null ? "—" : release.PublishedAt;
        ChangelogText.Text = release == null
            ? "暂时无法获取最新版本信息，请检查网络后重新打开详情页。"
            : string.IsNullOrWhiteSpace(release.Body)
                ? "该版本没有填写更新说明。"
                : release.Body.Trim();

        // 版本信息获取失败时，退回显示本机程序的日期与目录大小
        if (release == null && local != null) FillLocalFileInfo();

        ReinstallButton.Visibility = local != null && !_item.HasUpdate && !_item.IsBusy &&
                                     release?.HasAsset == true
            ? Visibility.Visible
            : Visibility.Collapsed;
        ReinstallButton.IsEnabled = release?.HasAsset == true;

        var hasUpdateButton = local != null && _item.HasUpdate && !_item.IsBusy && release?.HasAsset == true;
        UpdateButton.Visibility = hasUpdateButton ? Visibility.Visible : Visibility.Collapsed;
        UpdateButton.Content = $"更新到 {release?.DisplayVersion}";
        UpdateButton.IsEnabled = hasUpdateButton;

        if (_item.IsBusy)
        {
            ActionButton.Content = "处理中 ...";
            ActionButton.IsEnabled = false;
        }
        else if (local == null)
        {
            ActionButton.Content = "下载并安装";
            ActionButton.IsEnabled = release?.HasAsset == true;
            ActionButton.ToolTip = release == null
                ? "暂时无法获取最新版本信息"
                : release.HasAsset ? null : "该版本没有提供 zip 安装包";
        }
        else
        {
            // 已安装时主按钮固定为「启动」，有新版本则用单独的更新按钮
            ActionButton.Content = "启动";
            ActionButton.IsEnabled = true;
            ActionButton.ToolTip = null;
        }
    }

    // ---------- 操作 ----------

    private void Update_Click(object sender, RoutedEventArgs e)
    {
        if (_item.IsBusy) return;

        if (_item.IsThirdParty)
        {
            if (!_item.Tool.CanDirectInstall)
            {
                OpenUrl(_item.Tool.SiteUrl, "官网下载页");
                return;
            }

            DownloadInstallerAsync();
            return;
        }

        var release = _item.Release;
        if (release == null || !release.HasAsset)
        {
            MessageBox.Show(this, "暂时无法获取最新版本信息，请稍后重试。", _item.Name,
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        InstallAsync(release);
    }

    private void Action_Click(object sender, RoutedEventArgs e)
    {
        if (!_item.Tool.HasGitHub && _item.Tool.IsSelf)
        {
            if (_item.Local == null) Choose_Click(sender, e);
            else Launch();
            return;
        }

        if (_item.IsThirdParty)
        {
            if (_item.Local == null)
            {
                if (_item.Tool.CanDirectInstall)
                {
                    if (_item.Tool.DirectInstallIsZip) StartPortable();
                    else DownloadInstallerAsync();
                }
                else OpenUrl(_item.Tool.SiteUrl, "官网下载页");
                return;
            }
            Launch();
            return;
        }

        if (_item.Local != null)
        {
            Launch();
            return;
        }

        var release = _item.Release;
        if (release == null)
        {
            MessageBox.Show(this, "暂时无法获取最新版本信息，请稍后重试。", _item.Name,
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        InstallAsync(release);
    }

    /// <summary>第三方软件：后台下载官方安装包，完成后自动启动安装向导。</summary>
    private void DownloadInstallerAsync()
    {
        if (_task != null && _task.IsRunning) return;

        var task = DownloadCenter.Find(_item.Tool.Id) ?? DownloadCenter.StartInstaller(_item);
        if (task == null) return;

        BindTask(task, $"正在下载 {_item.Name} 安装包 ...");
    }

    /// <summary>便携压缩包：选好目录后在后台下载解压。</summary>
    private void StartPortable()
    {
        if (_task != null && _task.IsRunning) return;

        var targetDir = ToolOperations.ChooseInstallDir(this, _item);
        if (targetDir == null) return;

        var task = DownloadCenter.Find(_item.Tool.Id) ?? DownloadCenter.StartPortable(_item, targetDir);
        if (task == null) return;

        BindTask(task, $"正在下载 {_item.Name} 官方便携包 ...");
    }

    private void InstallAsync(ReleaseInfo release)
    {
        if (_task != null && _task.IsRunning) return;

        // 首次安装时自己选安装目录；已安装（更新）直接沿用工具箱原安装目录
        string? installDir = _item.Local is { IsToolboxInstalled: true } local ? local.InstallDir : null;
        if (_item.Local == null)
        {
            installDir = ToolOperations.ChooseInstallDir(this, _item);
            if (installDir == null) return;
        }

        var task = DownloadCenter.Find(_item.Tool.Id) ?? DownloadCenter.StartInstall(_item, release, installDir);
        if (task == null) return;

        BindTask(task, $"正在下载 {_item.Name} {release.DisplayVersion} ...");
    }

    /// <summary>把详情页的进度条绑定到后台任务，关闭窗口后任务照常继续。</summary>
    private void BindTask(DownloadTask task, string title)
    {
        UnbindTask();
        _task = task;

        ProgressPanel.Visibility = Visibility.Visible;
        DownloadBar.Value = task.Percent;
        ProgressTitle.Text = title;
        ProgressInfo.Text = task.DetailText;
        CancelButton.IsEnabled = true;
        ActionButton.IsEnabled = false;
        ChooseButton.IsEnabled = false;

        task.PropertyChanged += OnTaskChanged;
        UpdateTaskUi();
    }

    private void UnbindTask()
    {
        if (_task == null) return;
        _task.PropertyChanged -= OnTaskChanged;
        _task = null;
    }

    private void OnTaskChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DownloadTask.State)) UpdateTaskUi();
        else if (e.PropertyName is nameof(DownloadTask.Percent) or nameof(DownloadTask.StageText)
                 or nameof(DownloadTask.DetailText)) UpdateTaskUi();
    }

    private void UpdateTaskUi()
    {
        var task = _task;
        if (task == null) return;

        DownloadBar.Value = task.Percent;
        ProgressTitle.Text = task.IsRunning
            ? $"{task.StageText}（{task.Percent:F0}%）"
            : task.StageText;
        ProgressInfo.Text = task.DetailText;
        CancelButton.IsEnabled = task.IsRunning;

        if (!task.IsFinished) return;

        _item.Refresh();
        UnbindTask();
        CancelButton.IsEnabled = false;

        if (task.State == DownloadState.Failed)
        {
            AppState.SetStatus($"{_item.Name} 下载失败：{task.Message}");
            var result = MessageBox.Show(this,
                $"下载失败：{task.Message}\n\n是否改为打开官网手动下载？",
                _item.Name, MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result == MessageBoxResult.Yes) OpenUrl(_item.Tool.SiteUrl, "官网下载页");
        }
        else
        {
            AppState.SetStatus(task.Message);
        }

        UpdateUi();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (_task == null) return;
        DownloadCenter.Cancel(_task);
        CancelButton.IsEnabled = false;
        ProgressTitle.Text = "正在取消 ...";
    }

    private void Reinstall_Click(object sender, RoutedEventArgs e)
    {
        var release = _item.Release;
        if (release == null || _item.IsThirdParty)
        {
            MessageBox.Show(this, "暂时无法获取最新版本信息，请稍后重试。", _item.Name,
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = MessageBox.Show(this,
            $"将重新下载并覆盖安装 {_item.Name}。\n请先关闭正在运行的程序，否则文件可能被占用。\n\n继续？",
            "重新安装", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        InstallAsync(release);
    }

    private async void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        await ToolOperations.Uninstall(this, _item);
        UpdateUi();
    }

    private void Migrate_Click(object sender, RoutedEventArgs e)
    {
        ToolOperations.Migrate(this, _item);
        UpdateUi();
    }

    private void Launch()
    {
        var local = _item.Local;
        if (local == null) return;

        try
        {
            Process.Start(new ProcessStartInfo(local.ExePath)
            {
                WorkingDirectory = Path.GetDirectoryName(local.ExePath) ?? AppState.BaseDir,
                UseShellExecute = true
            });
            AppState.SetStatus($"已启动 {_item.Name}");
            Logger.Info($"启动 {_item.Name}：{local.ExePath}");
        }
        catch (Exception ex)
        {
            Logger.Error($"启动 {_item.Name} 失败：{ex.Message}");
            MessageBox.Show(this, $"启动失败：{ex.Message}", _item.Name, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Choose_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = $"选择 {_item.Name} 主程序",
            Filter = "可执行文件 (*.exe)|*.exe|所有文件 (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) != true) return;

        ConfigStore.SetManualPath(_item.Tool.Id, dialog.FileName);
        _item.Refresh();
        UpdateUi();
        AppState.SetStatus($"已为 {_item.Name} 指定本地程序");
    }

    private void Folder_Click(object sender, RoutedEventArgs e)
    {
        var local = _item.Local;
        if (local == null) return;
        var directory = Path.GetDirectoryName(local.ExePath);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return;

        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{directory}\"") { UseShellExecute = true });
    }

    private void OpenDownload_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(ConfigStore.DownloadDir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{ConfigStore.DownloadDir}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Logger.Error("打开下载目录失败：" + ex.Message);
        }
    }

    private void Repo_Click(object sender, RoutedEventArgs e)
    {
        OpenUrl(_item.Tool.HasGitHub
            ? _item.Release?.PageUrl ?? _item.Tool.ReleasesUrl
            : _item.Tool.HomepageUrl, "官方网站");
    }

    private static void OpenUrl(string url, string name)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            Logger.Info($"打开 {name}：{url}");
        }
        catch (Exception ex)
        {
            Logger.Error("打开链接失败：" + ex.Message);
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
