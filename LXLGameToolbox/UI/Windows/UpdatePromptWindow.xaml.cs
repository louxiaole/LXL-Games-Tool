using System.Windows;
using System.Windows.Input;
using LXLGameToolbox.Core;

namespace LXLGameToolbox.UI.Windows;

/// <summary>启动时检测到新版本：显示更新内容，由玩家决定立即更新或稍后再说。</summary>
public partial class UpdatePromptWindow : Window
{
    private readonly ReleaseInfo _release;
    private CancellationTokenSource? _cts;
    private bool _downloading;

    public UpdatePromptWindow(ReleaseInfo release, string notes)
    {
        InitializeComponent();
        _release = release;

        var latest = "v" + VersionUtil.Normalize(release.DisplayVersion);
        Title = $"{AppState.AppName} {latest} 可用更新";
        VersionText.Text = latest;
        CurrentText.Text = $"当前版本 v{AppState.VersionText}，可以升级到 {latest}";

        var size = release.AssetSize > 0 ? $"更新包 {VersionUtil.FormatSize(release.AssetSize)}" : "更新包大小未知";
        var date = string.IsNullOrWhiteSpace(release.PublishedAt) ? "" : $" · 发布于 {release.PublishedAt}";
        MetaText.Text = size + date;
        BodyText.Text = string.IsNullOrWhiteSpace(notes) ? "该版本没有填写更新说明。" : notes.Trim();

        Closing += (_, e) =>
        {
            if (_downloading) e.Cancel = true;
        };
        Loaded += (_, _) => ThemeManager.ApplyUiScale(this);
    }

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (_downloading) return;

        _cts = new CancellationTokenSource();
        _downloading = true;
        ProgressPanel.Visibility = Visibility.Visible;
        DownloadBar.Value = 0;
        ProgressTitle.Text = $"正在下载 {_release.DisplayVersion} ...";
        ProgressInfo.Text = "正在连接下载源 ...";
        UpdateButton.IsEnabled = false;
        LaterButton.IsEnabled = false;

        var progress = new Progress<DownloadInfo>(info =>
        {
            DownloadBar.Value = info.Percent;
            ProgressTitle.Text = $"正在下载更新包（{info.Percent:F0}%）";
            ProgressInfo.Text = $"已下载 {VersionUtil.FormatSize(info.Received)}" +
                                (info.Total > 0 ? $" / {VersionUtil.FormatSize(info.Total)}" : "") +
                                $" · {info.SpeedText}" +
                                (info.Total > 0 ? $" · 剩余 {info.EtaText}" : "");
        });

        try
        {
            await UpdateService.ApplyAsync(_release, progress, _cts.Token);
            DownloadBar.Value = 100;
            ProgressTitle.Text = "更新准备完成，工具箱即将重启";
            ProgressInfo.Text = "正在退出并替换文件，更新完成后会自动重新打开工具箱 ...";
            App.Current.Shutdown();
        }
        catch (Exception ex) when (ex is OperationCanceledException)
        {
            _downloading = false;
            ProgressPanel.Visibility = Visibility.Collapsed;
            UpdateButton.IsEnabled = true;
            LaterButton.IsEnabled = true;
            AppState.SetStatus("已取消更新");
        }
        catch (Exception ex)
        {
            _downloading = false;
            Logger.Error("工具箱更新失败：" + ex.Message);
            MessageBox.Show(this, "更新失败：" + ex.Message, "更新工具箱",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            ProgressPanel.Visibility = Visibility.Collapsed;
            UpdateButton.IsEnabled = true;
            LaterButton.IsEnabled = true;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();

    private void Later_Click(object sender, RoutedEventArgs e)
    {
        if (_downloading) return;
        Close();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }
}
