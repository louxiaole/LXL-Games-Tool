using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using LXLGameToolbox.Core;
using LXLGameToolbox.UI;
using LXLGameToolbox.UI.Pages;
using LXLGameToolbox.UI.Windows;

namespace LXLGameToolbox;

public partial class MainWindow : Window
{
    private readonly Dictionary<string, UserControl> _pages = new();
    private bool _pageOpen = true;
    private bool _navWasActive;
    private string _navPressedTag = "";
    private double _pageWidth = 800;
    private ReleaseInfo? _latestRelease;

    public MainWindow()
    {
        InitializeComponent();
        AppState.StatusChanged += OnStatusChanged;
        ThemeManager.Changed += ApplyAppearance;
        Closed += (_, _) =>
        {
            AppState.StatusChanged -= OnStatusChanged;
            ThemeManager.Changed -= ApplyAppearance;
        };

        foreach (var nav in new[] { NavTools, NavMods, NavLocalize, NavGames, NavDownloads, NavLog, NavSettings, NavAbout, NavSponsor })
        {
            nav.PreviewMouseLeftButtonDown += (sender, _) =>
            {
                var radio = (RadioButton)sender;
                _navWasActive = radio.IsChecked == true;
                _navPressedTag = radio.Tag as string ?? "tools";
            };
        }

        ApplyAppearance();
        NavTools.IsChecked = true;
        AppState.SetStatus("就绪");
        Loaded += async (_, _) => await RunStartupAsync();
    }

    /// <summary>启动时：检查线上新版本并弹窗提示，同时按设置展示当前版本的更新内容。</summary>
    private async Task RunStartupAsync()
    {
        var config = ConfigStore.Current;
        var lastSeen = config.LastSeenVersion;
        Logger.Info($"启动检查：上次版本={lastSeen}，当前版本={AppState.VersionText}，显示更新日志={config.ShowChangelogOnStart}");

        // 更新检查与更新日志弹窗并行：日志弹窗是模态的，若串行放在后面，
        // 用户一直开着弹窗时就看不到新版本提示
        var updateTask = config.CheckUpdateOnStart
            ? CheckForNewVersionAsync()
            : Task.FromResult<ReleaseInfo?>(null);

        // 每次打开工具都弹窗展示当前版本的更新内容，用户可在弹窗内勾选「不再提示」
        if (config.ShowChangelogOnStart)
        {
            var notes = await UpdateService.GetNotesAsync(AppState.VersionText);

            var window = new ChangelogWindow(AppState.VersionText, notes) { Owner = this };
            Logger.Info("准备显示更新内容弹窗");
            window.ShowDialog();
            Logger.Info($"更新内容弹窗已关闭，查看日志={window.OpenLogRequested}，不再提示={window.DontShowAgain}");
            if (window.OpenLogRequested) NavLog.IsChecked = true;
            if (window.DontShowAgain)
            {
                config.ShowChangelogOnStart = false;
                ConfigStore.Save();
            }
        }

        if (lastSeen != AppState.VersionText)
        {
            config.LastSeenVersion = AppState.VersionText;
            ConfigStore.Save();
        }

        ShowUpdatePrompt(await updateTask);
    }

    /// <summary>检查线上新版本；偶发失败时强制刷新重试一次，避免静默漏掉提示。</summary>
    private static async Task<ReleaseInfo?> CheckForNewVersionAsync()
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var release = await UpdateService.CheckNewerAsync(attempt > 0);
            if (release != null) return release;
            if (attempt == 0) await Task.Delay(1500);
        }
        return null;
    }

    /// <summary>识别到新版本后统一弹窗：有更新包直接弹更新窗口，没有更新包也提示并引导到更新日志页。</summary>
    private void ShowUpdatePrompt(ReleaseInfo? release)
    {
        if (release == null || !UpdateService.IsNewer(release)) return;

        _latestRelease = release;
        UpdateBadgeText.Text = "发现新版本 " + release.DisplayVersion;
        UpdateBadgeButton.Visibility = Visibility.Visible;
        AppState.SetStatus($"发现工具箱新版本 {release.DisplayVersion}");

        // 没有 zip 更新包时无法自动更新，但仍然弹窗提示，避免新版本被错过
        if (!release.HasAsset)
        {
            AppState.SetStatus($"发现新版本 {release.DisplayVersion}（无更新包），请在「更新日志」页手动下载");
            var result = MessageBox.Show(this,
                $"发现新版本 {release.DisplayVersion}，但该版本没有提供 zip 更新包，无法自动更新。\n\n是否前往「更新日志」页查看？",
                "发现新版本", MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (result == MessageBoxResult.Yes) NavLog.IsChecked = true;
            return;
        }

        var notes = string.IsNullOrWhiteSpace(release.Body) ? UpdateService.BuiltInNotes : release.Body;
        var prompt = new UpdatePromptWindow(release, notes) { Owner = this };
        prompt.ShowDialog();
    }

    /// <summary>点左上角的「发现新版本」：有更新包时重新打开更新窗口，否则跳到更新日志页。</summary>
    private void UpdateBadge_Click(object sender, RoutedEventArgs e)
    {
        if (_latestRelease == null) return;

        if (!_latestRelease.HasAsset)
        {
            NavLog.IsChecked = true;
            AppState.SetStatus($"新版本 {_latestRelease.DisplayVersion} 没有自动更新包，请在更新日志页手动下载");
            return;
        }

        var notes = string.IsNullOrWhiteSpace(_latestRelease.Body)
            ? UpdateService.BuiltInNotes
            : _latestRelease.Body;
        var prompt = new UpdatePromptWindow(_latestRelease, notes) { Owner = this };
        prompt.ShowDialog();
    }

    /// <summary>按当前配置刷新窗口背景图、遮罩与字体缩放。</summary>
    private void ApplyAppearance()
    {
        ThemeManager.ApplyUiScale(this);
        var config = ConfigStore.Current;
        var image = ThemeManager.LoadBackgroundImage(config.BackgroundId, config.BackgroundPath);
        if (image == null)
        {
            BackgroundImage.Source = null;
            BackgroundImage.Visibility = Visibility.Collapsed;
            BackgroundScrim.Fill = Brushes.Transparent;
            return;
        }

        BackgroundImage.Source = image;
        BackgroundImage.Visibility = Visibility.Visible;
        BackgroundScrim.Fill = ThemeManager.CreateScrim();
    }

    private void OnStatusChanged(string text)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => StatusLeft.Text = text));
            return;
        }
        StatusLeft.Text = text;
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (PageHost == null) return;
        var tag = (sender as FrameworkElement)?.Tag as string ?? "tools";

        if (!_pages.TryGetValue(tag, out var page))
        {
            page = tag switch
            {
                "mods" => new ModsPage(),
                "localize" => new LocalizePage(),
                "games" => new MyGamesPage(),
                "downloads" => new DownloadsPage(),
                "log" => new UpdateLogPage(),
                "settings" => new SettingsPage(),
                "about" => new AboutPage(),
                "sponsor" => new SponsorPage(),
                _ => new ToolsPage()
            };
            _pages[tag] = page;
        }

        PageHost.Content = page;
    }

    /// <summary>从「我的游戏」跳到 MOD 专区首页（没有对应专区时使用）。</summary>
    public void OpenMods()
    {
        if (!_pageOpen) ExpandPage();
        NavMods.IsChecked = true;
    }

    /// <summary>从「我的游戏」跳转到 MOD 专区里的某个游戏。</summary>
    public void OpenGameZone(string gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return;
        NavMods.IsChecked = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_pages.TryGetValue("mods", out var page) && page is ModsPage mods)
                mods.OpenGame(gameId);
        }));
    }

    /// <summary>从 MOD 专区跳到「设置」页，填写 CurseForge / Nexus 的免费 API Key。</summary>
    public void OpenSettings()
    {
        if (!_pageOpen) ExpandPage();
        NavSettings.IsChecked = true;
    }

    /// <summary>再点一次已经打开的导航：把整个页面卡片向左收起，露出后面的背景；再点任意导航展开。</summary>
    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        var tag = (sender as FrameworkElement)?.Tag as string ?? "tools";
        var wasActive = _navWasActive && _navPressedTag == tag;
        _navWasActive = false;

        if (!wasActive)
        {
            if (!_pageOpen) ExpandPage();
            return;
        }

        if (_pageOpen) CollapsePage();
        else ExpandPage();
    }

    private void CollapsePage()
    {
        if (!_pageOpen) return;
        _pageOpen = false;

        _pageWidth = Math.Max(PageHost.ActualWidth, 420);
        var distance = Math.Max(_pageWidth, ActualWidth) + 60;

        var slide = new DoubleAnimation
        {
            To = -distance,
            Duration = TimeSpan.FromMilliseconds(220),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        var fade = new DoubleAnimation
        {
            To = 0,
            Duration = TimeSpan.FromMilliseconds(180)
        };
        fade.Completed += (_, _) =>
        {
            if (_pageOpen) return;
            PageHost.Visibility = Visibility.Collapsed;
            PageSlide.BeginAnimation(TranslateTransform.XProperty, null);
            PageSlide.X = 0;
            PageHost.BeginAnimation(OpacityProperty, null);
            PageHost.Opacity = 1;
        };

        PageSlide.BeginAnimation(TranslateTransform.XProperty, slide);
        PageHost.BeginAnimation(OpacityProperty, fade);
        AppState.SetStatus("页面已向左收起，再点一次左侧导航即可展开");
    }

    private void ExpandPage()
    {
        if (_pageOpen) return;
        _pageOpen = true;

        var distance = Math.Max(_pageWidth, ActualWidth) + 60;
        PageHost.Visibility = Visibility.Visible;
        PageSlide.X = -distance;
        PageHost.Opacity = 0;

        var slide = new DoubleAnimation
        {
            To = 0,
            Duration = TimeSpan.FromMilliseconds(260),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        var fade = new DoubleAnimation
        {
            To = 1,
            Duration = TimeSpan.FromMilliseconds(220)
        };

        PageSlide.BeginAnimation(TranslateTransform.XProperty, slide);
        PageHost.BeginAnimation(OpacityProperty, fade);
        AppState.SetStatus("已展开页面");
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void MaximizeButton_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void ToggleMaximize()
    {
        if (WindowState == WindowState.Maximized)
        {
            WindowState = WindowState.Normal;
            MaximizeButton.Content = "\uE922";
            MaximizeButton.ToolTip = "最大化";
        }
        else
        {
            WindowState = WindowState.Maximized;
            MaximizeButton.Content = "\uE923";
            MaximizeButton.ToolTip = "还原";
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
