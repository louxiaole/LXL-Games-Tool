using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LXLGameToolbox.Core;
using LXLGameToolbox.UI.Windows;

namespace LXLGameToolbox.UI.Pages;

/// <summary>左侧导航「MOD 下载」：按游戏分类的 MOD 专区、站点与我自己发布的插件。</summary>
public partial class ModsPage : UserControl
{
    private const string ModFolderName = "mods";

    private readonly Dictionary<string, IReadOnlyList<ReleaseInfo>> _releasesByRepo = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TextBlock> _versionLabels = new();
    private readonly Dictionary<string, StackPanel> _versionPanels = new();
    private readonly Dictionary<string, Button> _versionButtons = new();
    private readonly Dictionary<string, TextBlock> _statusTexts = new();
    private readonly HashSet<string> _coverZoneIds = new(StringComparer.OrdinalIgnoreCase);
    private List<GameCardItem> _gameItems = new();
    private bool _loaded;

    // 「只看已安装的游戏」筛选：本机识别的游戏 → 对应的专区 Id
    private HashSet<string>? _installedZoneIds;
    private int _installedGameCount;
    private bool _installedScanning;

    // 游戏专区内的搜索控件
    private GameModZone? _currentGame;
    private bool _prerequisitesReady;
    private TextBox? _searchInput;
    private ComboBox? _sourceCombo;
    private ComboBox? _typeCombo;
    private ComboBox? _categoryCombo;
    private ComboBox? _loaderCombo;
    private ComboBox? _versionCombo;
    private StackPanel? _searchResults;
    private StackPanel? _downloadedPanel;
    private TextBlock? _searchStatus;
    private TextBlock? _languageHint;
    private CancellationTokenSource? _searchCts;

    /// <summary>MOD 列表与简介优先显示中文（机器翻译）；关闭时显示来源站原文。</summary>
    private bool _showChinese;

    // 功能分类胶囊（除我的世界外，各专区都在搜索卡片里用胶囊筛选）
    private WrapPanel? _categoryChips;
    private CategoryFilter? _activeCategory;
    private bool _chipsBuilding;

    private enum ResultMode { None, Modrinth, Catalog, Factorio, Source }

    private ResultMode _mode = ResultMode.None;
    private readonly List<ModHit> _hits = new();
    private readonly List<CatalogMod> _catalogHits = new();
    private readonly List<FactorioModInfo> _factorioHits = new();
    private readonly List<CatalogMod> _sourceHits = new();

    // 分页状态
    private int _page = 1;
    private int _pageSize = 20;
    private int _total;
    private bool _hasMore;
    private StackPanel? _pageBar;
    private ComboBox? _pageSizeCombo;
    private ResultMode _detailBackMode = ResultMode.Catalog;

    public ModsPage()
    {
        InitializeComponent();
        _showChinese = ConfigStore.Current.ModShowChinese;
        BuildMyMods();
        _gameItems = ModRegistry.AllGames.Select(game => new GameCardItem(game)).ToList();
        GameList.ItemsSource = _gameItems;
        SiteList.ItemsSource = ModRegistry.Sites;
        RefreshKeyStatus();
        Loaded += OnLoaded;
    }

    /// <summary>按游戏名称、副标题或标签过滤「游戏 MOD 专区」卡片。</summary>
    private void GameSearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyGameFilter();

    /// <summary>切换「只看已安装的游戏」：首次打开时扫描本机游戏，再按对应专区过滤。</summary>
    private async void InstalledOnly_Changed(object sender, RoutedEventArgs e)
    {
        // 每次打开筛选都重新换算一次：在「我的游戏」页重新扫描后，这里立即同步
        if (InstalledOnlyToggle.IsChecked == true && !_installedScanning)
        {
            _installedScanning = true;
            ApplyGameFilter();
            AppState.SetStatus("正在读取本机已安装的游戏 ...");
            try
            {
                var games = InstalledGameScanner.Cached;
                if (games.Count == 0)
                {
                    AppState.SetStatus("正在扫描本机已安装的游戏 ...");
                    games = await Task.Run(InstalledGameScanner.Scan);
                }
                _installedGameCount = games.Count;
                _installedZoneIds = InstalledZoneIds(games);
                AppState.SetStatus(_installedZoneIds.Count > 0
                    ? $"本机已安装的游戏中有 {_installedZoneIds.Count} 款可以在工具箱里下载 MOD"
                    : "本机识别的游戏暂时没有对应 MOD 专区");
            }
            catch (Exception ex)
            {
                Logger.Info("筛选已安装游戏失败：" + ex.Message);
                _installedZoneIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
            finally
            {
                _installedScanning = false;
            }
        }

        ApplyGameFilter();
    }

    /// <summary>把本机已安装的游戏换算成 MOD 专区 Id（名称、Steam appId 两条路径）。</summary>
    private static HashSet<string> InstalledZoneIds(IReadOnlyList<InstalledGame> games)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var game in games)
        {
            if (!string.IsNullOrEmpty(game.GameZoneId)) ids.Add(game.GameZoneId);

            var byName = InstalledGameScanner.ZoneFor(game.Name);
            if (byName.Length > 0) ids.Add(byName);

            var byAppId = ModRegistry.FindGameByAppId(game.AppId);
            if (byAppId != null) ids.Add(byAppId.Id);
        }

        return ids;
    }

    private void ApplyGameFilter()
    {
        if (GameSearchPlaceholder == null) return;

        var query = GameSearchBox.Text.Trim();
        GameSearchPlaceholder.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        IEnumerable<GameCardItem> shown = _gameItems;
        var onlyInstalled = InstalledOnlyToggle.IsChecked == true;
        if (onlyInstalled)
            shown = shown.Where(item => _installedZoneIds?.Contains(item.Id) == true);
        if (query.Length > 0)
            shown = shown.Where(item => MatchesGame(item, query));

        var list = shown.ToList();
        GameList.ItemsSource = list;
        GameSearchEmpty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        GameSearchEmpty.Text = onlyInstalled
            ? "本机已安装的游戏里暂时没有可下载 MOD 的专区，点右侧「只看已安装的游戏」取消筛选可以看到全部专区。"
            : "没有找到匹配的游戏专区，换个关键词试试；也可以在下面的「常用 MOD 网站」里搜索。";

        if (!onlyInstalled)
        {
            GameListHint.Visibility = Visibility.Collapsed;
            return;
        }

        GameListHint.Visibility = Visibility.Visible;
        GameListHint.Text = _installedScanning
            ? "正在识别本机已安装的游戏 ..."
            : _installedGameCount == 0
                ? "没有识别到已安装的游戏，可以到「我的游戏」页点「重新扫描」；本机游戏装在其它启动器时可能识别不到。"
                : $"只看已安装：本机识别到 {_installedGameCount} 款游戏，其中 {_installedZoneIds?.Count ?? 0} 款在工具箱里有 MOD 专区。";
    }

    private static bool MatchesGame(GameCardItem item, string query) =>
        item.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        item.Id.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        item.Subtitle.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        item.Tags.Any(tag => tag.Contains(query, StringComparison.OrdinalIgnoreCase));

    /// <summary>刷新 MOD 板块里的 Key 状态提示。</summary>
    private void RefreshKeyStatus()
    {
        var cf = CurseForgeClient.IsConfigured ? "CurseForge 已配置" : "CurseForge 未配置";
        var nx = NexusClient.IsConfigured ? "Nexus 已配置" : "Nexus 未配置（仍可匿名浏览全部 MOD）";
        ModsKeyStatus.Text = $"当前状态：{cf}，{nx}。";
    }

    private void OpenApiKeyWindow_Click(object sender, RoutedEventArgs e) => OpenApiKeyDialog();

    /// <summary>打开独立的 API Key 配置弹窗，保存后按新 Key 重新查询当前列表。</summary>
    private void OpenApiKeyDialog()
    {
        var owner = Window.GetWindow(this);
        var dialog = new ApiKeyWindow { Owner = owner };
        dialog.ShowDialog();

        RefreshKeyStatus();
        _activeCategory = null;
        if (_currentGame != null && _categoryChips != null) _ = FillCategoryChipsAsync(_currentGame);
        if (_mode == ResultMode.Source)
            _ = RunSourceSearchAsync(_searchInput?.Text?.Trim() ?? "");
        else if (_mode == ResultMode.Modrinth)
            _ = RunModrinthSearchAsync(1);
    }

    private static string ModDownloadDir => Path.Combine(ConfigStore.DownloadDir, ModFolderName);

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_loaded) return;
        _loaded = true;

        foreach (var group in ModRegistry.MyMods.GroupBy(mod => mod.Owner + "/" + mod.Repo))
        {
            var sample = group.First();
            await LoadRepoReleasesAsync(sample.Owner, sample.Repo);
        }

        await SyncCurseForgeGamesAsync();
        _ = LoadZoneCoversAsync();
    }

    /// <summary>给没有随包封面的游戏补 Steam 官方封面：后台解析 appId、下载并缓存，卡片逐张替换。</summary>
    private async Task LoadZoneCoversAsync()
    {
        // 用完整列表而不是当前筛选结果，避免搜索时被过滤掉的游戏漏掉封面
        var items = _gameItems;
        var pending = new List<GameCardItem>();
        foreach (var item in items)
        {
            if (item.Cover != null) continue;
            if (!_coverZoneIds.Add(item.Id)) continue;
            pending.Add(item);
        }
        if (pending.Count == 0) return;

        var tasks = pending.Select(async item =>
        {
            try
            {
                var brush = await ModCoverLoader.LoadAsync(item.Game);
                if (brush == null) return;
                await Dispatcher.InvokeAsync(() => item.SetCover(brush));
            }
            catch (Exception ex)
            {
                Logger.Info($"补全封面失败（{item.Name}）：{ex.Message}");
            }
        });

        await Task.WhenAll(tasks);
    }

    /// <summary>配置了 CurseForge Key 时，把平台上的游戏自动补进专区列表；失败静默。</summary>
    private async Task SyncCurseForgeGamesAsync()
    {
        try
        {
            var games = await CurseForgeClient.GetGamesAsync(100);
            if (games.Count == 0) return;

            var known = ModRegistry.Games
                .Where(game => game.CurseForgeName.Length > 0)
                .Select(game => game.CurseForgeName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var added = 0;
            foreach (var game in games)
            {
                if (added >= 60) break;
                if (known.Contains(game.Name)) continue;
                if (!ModRegistry.AddSyncedGame(ModRegistry.CreateSyncedGame(game.Id, game.Name, game.Slug)))
                    continue;
                added++;
            }

            if (added == 0) return;

            _gameItems = ModRegistry.AllGames.Select(game => new GameCardItem(game)).ToList();
            ApplyGameFilter();
            Logger.Info($"CurseForge 自动补充 {added} 个游戏专区");
        }
        catch (Exception ex)
        {
            Logger.Info("CurseForge 游戏同步失败：" + ex.Message);
        }
    }

    // ---------- 我的 MOD（首页按游戏分组） ----------

    private void BuildMyMods()
    {
        MyModPanel.Children.Clear();

        foreach (var game in ModRegistry.Games)
        {
            var mods = ModRegistry.MyMods.Where(mod => mod.GameId == game.Id).ToList();
            if (mods.Count == 0) continue;
            MyModPanel.Children.Add(CreateGroupCard(game, mods));
        }
    }

    private Border CreateGroupCard(GameModZone game, IReadOnlyList<MyMod> mods)
    {
        var card = new Border
        {
            Style = (Style)FindResource("Card"),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 0, 0, 12)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = CreateIcon(game.ColorHex, game.Glyph, 48, 13);
        grid.Children.Add(icon);

        var body = new StackPanel { Margin = new Thickness(14, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(body, 1);

        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(new TextBlock { Text = game.Name, Style = (Style)FindResource("SectionTitleText") });
        var badge = CreateBadge($"收录 {mods.Count} 个");
        badge.Margin = new Thickness(8, 0, 0, 0);
        title.Children.Add(badge);

        var names = new TextBlock
        {
            Text = string.Join(" · ", mods.Select(mod => mod.Name)),
            Style = (Style)FindResource("CaptionText"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 7, 0, 0)
        };
        var hint = new TextBlock
        {
            Text = $"功能、指令与下载都在「{game.Name}」专区里，一个插件一张卡片。",
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(0, 4, 0, 0)
        };

        body.Children.Add(title);
        body.Children.Add(names);
        body.Children.Add(hint);

        var enter = new Button
        {
            Style = (Style)FindResource("SoftButton"),
            Content = "进入专区查看",
            Padding = new Thickness(14, 6, 14, 6),
            VerticalAlignment = VerticalAlignment.Center,
            Tag = game.Id
        };
        AutomationProperties.SetName(enter, "进入 " + game.Name + " 专区");
        enter.Click += GameCard_Click;
        Grid.SetColumn(enter, 2);
        grid.Children.Add(enter);

        grid.Children.Add(body);
        card.Child = grid;
        return card;
    }

    // ---------- 版本读取 ----------

    private static string RepoKey(string owner, string repo) => owner + "/" + repo;

    private async Task LoadRepoReleasesAsync(string owner, string repo)
    {
        var tool = new ToolDefinition
        {
            Id = "mod-" + repo.ToLowerInvariant(),
            Name = repo + " 插件",
            Description = "我自己制作的插件",
            Category = "MOD",
            ZoneId = ZoneRegistry.Mods,
            Owner = owner,
            Repo = repo
        };

        IReadOnlyList<ReleaseInfo> releases;
        try
        {
            releases = await GitHubClient.GetReleasesAsync(tool, 20, anyAsset: true);
        }
        catch (Exception ex)
        {
            Logger.Info($"读取 {repo} 版本失败：{ex.Message}");
            releases = Array.Empty<ReleaseInfo>();
        }

        _releasesByRepo[RepoKey(owner, repo)] = releases;

        foreach (var mod in ModRegistry.MyMods.Where(mod => mod.Owner == owner && mod.Repo == repo))
        {
            if (_versionLabels.TryGetValue(mod.Id, out var label)) label.Text = VersionText(releases, mod);
            if (_versionPanels.TryGetValue(mod.Id, out var panel) && panel.Visibility == Visibility.Visible)
                BuildVersionRows(mod, releases.Where(release => Matches(mod, release)).ToList());
        }
    }

    private string VersionTextFor(MyMod mod)
    {
        if (!_releasesByRepo.TryGetValue(RepoKey(mod.Owner, mod.Repo), out var releases))
            return "正在读取版本 ...";
        return VersionText(releases, mod);
    }

    private string VersionText(IReadOnlyList<ReleaseInfo> releases, MyMod mod)
    {
        var release = FindLatest(releases, mod);
        return release != null ? "最新 " + release.DisplayVersion : "未获取到版本";
    }

    private static bool Matches(MyMod mod, ReleaseInfo release)
    {
        if (mod.AssetPrefix.Length == 0) return true;
        return release.AssetName.Contains(mod.AssetPrefix, StringComparison.OrdinalIgnoreCase)
               || release.ReleaseName.Contains(mod.AssetPrefix, StringComparison.OrdinalIgnoreCase)
               || release.Tag.Contains(mod.AssetPrefix, StringComparison.OrdinalIgnoreCase);
    }

    private static ReleaseInfo? FindLatest(IReadOnlyList<ReleaseInfo> releases, MyMod mod)
    {
        foreach (var release in releases)
            if (Matches(mod, release)) return release;
        return null;
    }

    private IReadOnlyList<ReleaseInfo> Matching(MyMod mod)
    {
        if (!_releasesByRepo.TryGetValue(RepoKey(mod.Owner, mod.Repo), out var releases))
            return Array.Empty<ReleaseInfo>();
        return releases.Where(release => Matches(mod, release)).ToList();
    }

    // ---------- 游戏专区 ----------

    private void GameCard_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not string id) return;
        OpenGame(id);
    }

    /// <summary>供「我的游戏」页跳转：直接打开某个游戏的 MOD 专区。</summary>
    public void OpenGame(string id)
    {
        var game = ModRegistry.FindGame(id);
        if (game == null) return;
        ShowGame(game);
    }

    private void ShowGame(GameModZone game)
    {
        GamePanel.Children.Clear();

        var back = new Button
        {
            Style = (Style)FindResource("OutlineButton"),
            Content = "‹ 返回 MOD 专区",
            Padding = new Thickness(12, 6, 14, 6),
            FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        AutomationProperties.SetName(back, "返回 MOD 专区");
        back.Click += (_, _) => ShowHome();
        GamePanel.Children.Add(back);

        GamePanel.Children.Add(BuildBanner(game));

        var desc = new TextBlock
        {
            Text = game.Description,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13,
            LineHeight = 22,
            Margin = new Thickness(2, 14, 0, 0)
        };
        desc.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        GamePanel.Children.Add(desc);

        GamePanel.Children.Add(CreateCollapsibleSection("使用提示", BuildTipCard(game), 20));

        // 前置框架装好之后，下方 MOD 卡片才会多出「下载安装」按钮
        _prerequisitesReady = FrameworkDownloader.ArePrerequisitesReady(game.Id);

        var frameworks = ModRegistry.FrameworksFor(game.Id);
        if (frameworks.Count > 0)
        {
            GamePanel.Children.Add(CreateCollapsibleSection("前置框架 · 装 MOD 前先装",
                BuildFrameworkCard(game, frameworks), 20));
        }

        _currentGame = game;
        _searchCts?.Cancel();
        GamePanel.Children.Add(CreateSectionTitle("搜索 MOD", 26));
        GamePanel.Children.Add(BuildSearchCard(game));

        var myMods = ModRegistry.MyMods.Where(mod => mod.GameId == game.Id).ToList();
        if (myMods.Count > 0)
        {
            GamePanel.Children.Add(CreateSectionTitle("工具箱收录的 MOD", 26));
            GamePanel.Children.Add(CreateHint($"共 {myMods.Count} 个插件，每个插件一张卡片：上面写了功能和全部指令，可直接下载最新版本。"));
            foreach (var mod in myMods)
                GamePanel.Children.Add(BuildGameMyModCard(mod));
        }

        GamePanel.Children.Add(CreateSectionTitle("去哪里下载 MOD", 26));
        GamePanel.Children.Add(CreateHint("优先用官方或社区主站下载：页面里通常会写明支持的版本、前置依赖与安装方式。"));

        var sites = new ItemsControl
        {
            ItemTemplate = (DataTemplate)FindResource("SiteTemplate"),
            ItemsSource = game.Sites,
            Margin = new Thickness(0, 10, 0, 0)
        };
        GamePanel.Children.Add(sites);

        HomeScroll.Visibility = Visibility.Collapsed;
        GameScroll.Visibility = Visibility.Visible;
        GameScroll.ScrollToTop();
        AppState.SetStatus($"已进入 {game.Name} MOD 专区");
        Logger.Info($"进入 MOD 专区：{game.Name}");
    }

    private Border BuildBanner(GameModZone game)
    {
        var banner = new Border
        {
            Height = 200,
            CornerRadius = new CornerRadius(14),
            Margin = new Thickness(0, 12, 0, 0)
        };

        var brush = ModAssets.CreateBrush(game.CoverAsset);
        banner.Background = (Brush?)brush ?? new SolidColorBrush((Color)ColorConverter.ConvertFromString(game.ColorHex));

        var grid = new Grid();
        grid.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(14),
            Background = CreateScrim()
        });

        var text = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(22, 0, 22, 20)
        };

        var title = new TextBlock
        {
            Text = game.Name,
            FontSize = 26,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White
        };
        var subtitle = new TextBlock
        {
            Text = game.Subtitle,
            FontSize = 12,
            Margin = new Thickness(0, 6, 0, 0),
            Foreground = new SolidColorBrush(Color.FromArgb(0xE6, 255, 255, 255))
        };
        var myCount = ModRegistry.MyMods.Count(mod => mod.GameId == game.Id);
        var count = new TextBlock
        {
            Text = $"收录 {game.Sites.Count} 个 MOD 下载站点" + (myCount > 0 ? $" · 精选 {myCount} 个插件" : ""),
            FontSize = 11,
            Margin = new Thickness(0, 8, 0, 0),
            Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 255, 255, 255))
        };

        text.Children.Add(title);
        text.Children.Add(subtitle);
        text.Children.Add(count);
        grid.Children.Add(text);

        banner.Child = grid;
        return banner;
    }

    private static LinearGradientBrush CreateScrim()
    {
        var scrim = new LinearGradientBrush
        {
            StartPoint = new Point(0.5, 0),
            EndPoint = new Point(0.5, 1)
        };
        scrim.GradientStops.Add(new GradientStop(Color.FromArgb(0x10, 0, 0, 0), 0));
        scrim.GradientStops.Add(new GradientStop(Color.FromArgb(0xC8, 0, 0, 0), 1));
        return scrim;
    }

    private Border BuildTipCard(GameModZone game)
    {
        var label = new TextBlock { Text = "安装前请注意", FontSize = 12, FontWeight = FontWeights.SemiBold };
        label.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");

        var text = new TextBlock
        {
            Text = game.Tip,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20,
            FontSize = 12,
            Margin = new Thickness(0, 6, 0, 0)
        };
        text.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");

        var stack = new StackPanel();
        stack.Children.Add(label);
        stack.Children.Add(text);

        var card = new Border
        {
            Style = (Style)FindResource("FlatCard"),
            Padding = new Thickness(14),
            Margin = new Thickness(0, 10, 0, 0),
            Child = stack
        };
        return card;
    }

    /// <summary>前置框架置顶卡：装 MOD 之前必须先装的框架 / 工具，附下载入口。</summary>
    private Border BuildFrameworkCard(GameModZone game, IReadOnlyList<ModFramework> frameworks)
    {
        var label = new TextBlock
        {
            Text = "以下框架是安装 MOD 的前提",
            FontSize = 12,
            FontWeight = FontWeights.SemiBold
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");

        var hint = new TextBlock
        {
            Text = "缺少前置框架时，依赖它的 MOD 会无法加载或直接崩溃。「下载」只保存文件，「下载安装」会按识别到的游戏目录自动解压安装；没有直链的框架会打开官方下载页。",
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20,
            FontSize = 12,
            Margin = new Thickness(0, 6, 0, 0)
        };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");

        var stack = new StackPanel();
        stack.Children.Add(label);
        stack.Children.Add(hint);

        var gameDir = FrameworkDownloader.ResolveGameDir(game.Id);
        if (frameworks.Any(FrameworkDownloader.CanAutoInstall))
        {
            var dirHint = new TextBlock
            {
                Text = gameDir != null
                    ? "自动安装目标：" + gameDir
                    : "未在本机识别到该游戏安装目录，「下载安装」需要先安装游戏。",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11,
                Margin = new Thickness(0, 6, 0, 0)
            };
            dirHint.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            stack.Children.Add(dirHint);
        }

        if (gameDir != null && !_prerequisitesReady)
        {
            var readyHint = new TextBlock
            {
                Text = "装好上面的前置框架后，下方 MOD 卡片的「下载安装」会从置灰变为可点击。",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11,
                Margin = new Thickness(0, 6, 0, 0)
            };
            readyHint.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            stack.Children.Add(readyHint);
        }

        foreach (var framework in frameworks)
        {
            var row = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var info = new StackPanel();
            info.Children.Add(new TextBlock
            {
                Text = framework.Name,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold
            });
            var note = new TextBlock
            {
                Text = framework.Note,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11,
                Margin = new Thickness(0, 4, 0, 0)
            };
            note.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            info.Children.Add(note);

            // 能按标志文件检测的框架，直接显示「已安装 / 未安装」
            var state = new TextBlock
            {
                FontSize = 11,
                Margin = new Thickness(0, 4, 0, 0),
                Visibility = framework.DetectPath.Length > 0 && gameDir != null
                    ? Visibility.Visible
                    : Visibility.Collapsed
            };
            var installed = framework.DetectPath.Length > 0 && FrameworkDownloader.IsInstalled(framework, gameDir);
            state.Text = installed ? "已安装" : "未安装";
            state.SetResourceReference(TextBlock.ForegroundProperty, installed ? "SuccessBrush" : "TextSecondaryBrush");
            info.Children.Add(state);

            var status = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11,
                Margin = new Thickness(0, 4, 0, 0),
                Visibility = Visibility.Collapsed
            };
            status.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            info.Children.Add(status);

            row.Children.Add(info);

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };

            if (FrameworkDownloader.CanDownload(framework))
            {
                var download = new Button
                {
                    Style = (Style)FindResource("SoftButton"),
                    Content = "下载",
                    Padding = new Thickness(14, 5, 14, 5),
                    Margin = new Thickness(0, 0, 8, 0)
                };
                AutomationProperties.SetName(download, "下载 " + framework.Name);
                download.Click += async (_, _) => await DownloadFrameworkAsync(framework, download, null, status, install: false, game.Id);
                actions.Children.Add(download);

                var install = new Button
                {
                    Style = (Style)FindResource("PrimaryButton"),
                    Content = "下载安装",
                    Padding = new Thickness(14, 5, 14, 5),
                    IsEnabled = FrameworkDownloader.CanAutoInstall(framework)
                };
                AutomationProperties.SetName(install, "下载安装 " + framework.Name);
                if (FrameworkDownloader.CanAutoInstall(framework))
                {
                    install.Click += async (_, _) => await DownloadFrameworkAsync(framework, download, install, status, install: true, game.Id,
                        () =>
                        {
                            state.Visibility = Visibility.Visible;
                            state.Text = "已安装";
                            state.SetResourceReference(TextBlock.ForegroundProperty, "SuccessBrush");
                            _prerequisitesReady = true;
                            RenderResults();
                        });
                }
                else
                {
                    install.ToolTip = "该框架需要运行官方安装程序或不是 zip 包，请用「下载」后手动安装。";
                    ToolTipService.SetShowOnDisabled(install, true);
                }
                actions.Children.Add(install);
            }
            else
            {
                var open = new Button
                {
                    Style = (Style)FindResource("SoftButton"),
                    Content = "前往官网",
                    Padding = new Thickness(14, 5, 14, 5)
                };
                AutomationProperties.SetName(open, "前往 " + framework.Name);
                open.Click += (_, _) => OpenUrl(framework.Url, framework.Name);
                actions.Children.Add(open);
            }

            Grid.SetColumn(actions, 1);
            row.Children.Add(actions);

            stack.Children.Add(row);
        }

        var card = new Border
        {
            Style = (Style)FindResource("FlatCard"),
            Padding = new Thickness(14),
            Margin = new Thickness(0, 10, 0, 0),
            Child = stack
        };
        return card;
    }

    /// <summary>可折叠分区：点标题行即可收起 / 展开下面的内容。</summary>
    private StackPanel CreateCollapsibleSection(string title, UIElement content, double topMargin)
    {
        var section = new StackPanel();

        var header = new Grid
        {
            Margin = new Thickness(0, topMargin, 0, 0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand
        };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleText = new TextBlock
        {
            Text = title,
            Style = (Style)FindResource("SectionTitleText"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(titleText);

        var toggleText = new TextBlock
        {
            Text = "收起",
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 2, 0)
        };
        toggleText.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiaryBrush");
        Grid.SetColumn(toggleText, 1);
        header.Children.Add(toggleText);

        var body = new StackPanel();
        body.Children.Add(content);

        header.MouseLeftButtonDown += (_, _) =>
        {
            var expand = body.Visibility == Visibility.Collapsed;
            body.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
            toggleText.Text = expand ? "收起" : "展开";
        };

        section.Children.Add(header);
        section.Children.Add(body);
        return section;
    }

    /// <summary>在工具箱内下载前置框架；install 为 true 时下载后自动解压到游戏目录。</summary>
    private async Task DownloadFrameworkAsync(ModFramework framework, Button downloadButton, Button? installButton,
        TextBlock status, bool install, string zoneId, Action? onInstalled = null)
    {
        downloadButton.IsEnabled = false;
        if (installButton != null) installButton.IsEnabled = false;
        status.Visibility = Visibility.Visible;
        status.Text = install ? "正在获取最新版本并准备安装 ..." : "正在获取最新版本 ...";

        var progress = new Progress<DownloadInfo>(info =>
        {
            status.Text = info.Total > 0
                ? $"下载中 {info.Percent:F0}% · {info.SpeedText}"
                : $"下载中 {VersionUtil.FormatSize(info.Received)} · {info.SpeedText}";
        });

        try
        {
            if (install)
            {
                var result = await FrameworkDownloader.DownloadAndInstallAsync(framework, zoneId, progress);
                if (result.InstallerStarted)
                {
                    status.Text = "已启动官方安装程序，请按提示选择游戏目录完成安装 ...";
                    status.ToolTip = result.TargetDir;
                    AppState.SetStatus($"{framework.Name} 已启动官方安装程序");
                    Logger.Info($"前置框架安装程序已启动：{framework.Name} -> {result.TargetDir}");

                    var detected = await WaitForInstalledAsync(framework, zoneId);
                    status.Text = detected
                        ? "已检测到前置安装完成，下方 MOD 可直接「下载安装」。"
                        : "安装程序已启动；装完后重新进入专区会自动检测。";
                    if (detected) onInstalled?.Invoke();
                }
                else
                {
                    status.Text = $"已安装 {result.FileCount} 个文件到 {result.TargetDir}";
                    status.ToolTip = result.TargetDir;
                    AppState.SetStatus($"{framework.Name} 已安装到 {result.TargetDir}");
                    Logger.Info($"前置框架已安装：{framework.Name} -> {result.TargetDir}（{result.FileCount} 个文件）");
                    onInstalled?.Invoke();
                }
            }
            else
            {
                var path = await FrameworkDownloader.DownloadAsync(framework, progress);
                status.Text = $"已下载：{Path.GetFileName(path)}（保存在 {Path.GetDirectoryName(path)}）";
                status.ToolTip = path;
                AppState.SetStatus($"{framework.Name} 已下载到 {path}");
                Logger.Info($"前置框架下载完成：{path}");
            }
        }
        catch (Exception ex)
        {
            status.Text = (install ? "安装失败：" : "下载失败：") + ex.Message;
            status.ToolTip = ex.Message;
            AppState.SetStatus($"{framework.Name} {(install ? "安装" : "下载")}失败：{ex.Message}");
            Logger.Error($"前置框架{(install ? "安装" : "下载")}失败（{framework.Name}）：{ex.Message}");
        }
        finally
        {
            downloadButton.IsEnabled = true;
            if (installButton != null)
                installButton.IsEnabled = FrameworkDownloader.CanAutoInstall(framework);
        }
    }

    /// <summary>启动官方安装程序后，最多等 3 分钟检测前置是否已写入游戏目录。</summary>
    private static async Task<bool> WaitForInstalledAsync(ModFramework framework, string zoneId)
    {
        var gameDir = FrameworkDownloader.ResolveGameDir(zoneId);
        if (gameDir == null || framework.DetectPath.Length == 0) return false;

        for (var i = 0; i < 60; i++)
        {
            await Task.Delay(3000);
            if (FrameworkDownloader.IsInstalled(framework, gameDir)) return true;
        }

        return false;
    }

    /// <summary>单个插件卡片：图标、功能标签、全部指令、下载与版本。</summary>
    private Border BuildGameMyModCard(MyMod mod)
    {
        var card = new Border
        {
            Style = (Style)FindResource("Card"),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 10, 0, 0)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        grid.Children.Add(CreateIcon(mod.ColorHex, mod.Glyph, 52, 14));

        var body = new StackPanel { Margin = new Thickness(16, 0, 0, 0) };
        Grid.SetColumn(body, 1);

        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(new TextBlock { Text = mod.Name, Style = (Style)FindResource("SectionTitleText") });

        var mine = CreateBadge("工具箱收录");
        mine.Margin = new Thickness(8, 0, 0, 0);
        title.Children.Add(mine);

        var version = CreateBadge(VersionTextFor(mod));
        version.Margin = new Thickness(6, 0, 0, 0);
        version.VerticalAlignment = VerticalAlignment.Center;
        _versionLabels[mod.Id] = (TextBlock)version.Child;
        title.Children.Add(version);

        var desc = new TextBlock
        {
            Text = mod.Description,
            Style = (Style)FindResource("CaptionText"),
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 19,
            Margin = new Thickness(0, 8, 0, 0)
        };

        var features = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        foreach (var feature in mod.Features)
        {
            var chip = CreateBadge(feature);
            chip.Margin = new Thickness(0, 0, 6, 6);
            features.Children.Add(chip);
        }

        var commands = BuildCommandsBlock(mod);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        var download = new Button
        {
            Style = (Style)FindResource("SoftButton"),
            Content = "下载最新版本",
            Padding = new Thickness(14, 6, 14, 6),
            Tag = mod
        };
        AutomationProperties.SetName(download, "下载 " + mod.Name + " 最新版本");
        download.Click += DownloadLatest_Click;
        actions.Children.Add(download);

        var versionsButton = new Button
        {
            Style = (Style)FindResource("OutlineButton"),
            Content = "全部版本",
            Padding = new Thickness(14, 6, 14, 6),
            Margin = new Thickness(8, 0, 0, 0),
            Tag = mod
        };
        AutomationProperties.SetName(versionsButton, "查看 " + mod.Name + " 全部版本");
        versionsButton.Click += ToggleVersions_Click;
        _versionButtons[mod.Id] = versionsButton;
        actions.Children.Add(versionsButton);

        var repoButton = new Button
        {
            Style = (Style)FindResource("GhostButton"),
            Content = "GitHub 仓库",
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(4, 0, 0, 0)
        };
        AutomationProperties.SetName(repoButton, "打开 " + mod.Name + " 仓库");
        repoButton.Click += (_, _) => OpenUrl($"https://github.com/{mod.Owner}/{mod.Repo}", mod.Name + " 仓库");
        actions.Children.Add(repoButton);

        var status = new TextBlock
        {
            Style = (Style)FindResource("HintText"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 300
        };
        _statusTexts[mod.Id] = status;
        actions.Children.Add(status);

        var versions = new StackPanel { Margin = new Thickness(0, 2, 0, 0), Visibility = Visibility.Collapsed };
        _versionPanels[mod.Id] = versions;

        body.Children.Add(title);
        body.Children.Add(desc);
        if (mod.Features.Length > 0) body.Children.Add(features);
        if (mod.Commands.Length > 0) body.Children.Add(commands);
        body.Children.Add(actions);
        body.Children.Add(versions);

        grid.Children.Add(body);
        card.Child = grid;
        return card;
    }

    private Border BuildCommandsBlock(MyMod mod)
    {
        var stack = new StackPanel();

        var label = new TextBlock
        {
            Text = "游戏内 / 控制台指令",
            FontSize = 11,
            FontWeight = FontWeights.SemiBold
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiaryBrush");
        stack.Children.Add(label);

        foreach (var raw in mod.Commands)
        {
            var split = raw.IndexOf('|');
            var command = split >= 0 ? raw[..split] : raw;
            var detail = split >= 0 ? raw[(split + 1)..] : "";

            var line = new TextBlock { Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap };
            var cmdRun = new Run(command)
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold
            };
            cmdRun.SetResourceReference(TextElement.ForegroundProperty, "AccentTextBrush");
            line.Inlines.Add(cmdRun);

            if (detail.Length > 0)
            {
                var descRun = new Run("  " + detail) { FontSize = 11 };
                descRun.SetResourceReference(TextElement.ForegroundProperty, "TextSecondaryBrush");
                line.Inlines.Add(descRun);
            }

            stack.Children.Add(line);
        }

        var card = new Border
        {
            Style = (Style)FindResource("FlatCard"),
            Padding = new Thickness(12, 10, 12, 11),
            Margin = new Thickness(0, 10, 0, 0),
            Child = stack
        };
        card.SetResourceReference(Border.BackgroundProperty, "OpaqueBackgroundBrush");
        return card;
    }

    private void ToggleVersions_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not MyMod mod) return;
        var panel = _versionPanels[mod.Id];

        if (panel.Visibility == Visibility.Visible)
        {
            panel.Visibility = Visibility.Collapsed;
            if (_versionButtons.TryGetValue(mod.Id, out var button)) button.Content = "全部版本";
            return;
        }

        if (panel.Children.Count == 0) BuildVersionRows(mod, Matching(mod));
        panel.Visibility = Visibility.Visible;
        if (_versionButtons.TryGetValue(mod.Id, out var btn)) btn.Content = "收起版本";
    }

    private void BuildVersionRows(MyMod mod, IReadOnlyList<ReleaseInfo> releases)
    {
        var panel = _versionPanels[mod.Id];
        panel.Children.Clear();

        if (releases.Count == 0)
        {
            panel.Children.Add(CreateHint("暂时没有读取到该插件的 Release，可打开 GitHub 仓库手动下载。"));
            return;
        }

        foreach (var release in releases)
            panel.Children.Add(CreateReleaseRow(release));
    }

    private Border CreateReleaseRow(ReleaseInfo release)
    {
        var card = new Border
        {
            Style = (Style)FindResource("FlatCard"),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 6, 0, 0)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var version = CreateBadge(release.DisplayVersion);
        version.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(version);

        var info = new StackPanel
        {
            Margin = new Thickness(10, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(info, 1);

        var nameText = release.AssetName.Length > 0
            ? release.AssetName
            : release.ReleaseName.Length > 0
                ? release.ReleaseName
                : release.DisplayVersion;
        var name = new TextBlock { Text = nameText, FontSize = 12, FontWeight = FontWeights.SemiBold };
        name.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");

        var meta = new TextBlock
        {
            Text = release.PublishedAt +
                   (release.AssetSize > 0 ? $" · {VersionUtil.FormatSize(release.AssetSize)}" : ""),
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(0, 3, 0, 0)
        };
        info.Children.Add(name);
        info.Children.Add(meta);
        grid.Children.Add(info);

        var actions = new StackPanel
        {
            Orientation = Orientation.Vertical,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(actions, 2);

        var button = new Button
        {
            Style = (Style)FindResource("SoftButton"),
            Content = release.HasAsset ? "下载" : "打开页面",
            Padding = new Thickness(14, 5, 14, 5),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        AutomationProperties.SetName(button,
            (release.HasAsset ? "下载 " : "打开 ") + (release.AssetName.Length > 0 ? release.AssetName : release.DisplayVersion));

        var state = new TextBlock
        {
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(0, 4, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 260
        };

        button.Click += async (_, _) =>
        {
            if (!button.IsEnabled) return;
            if (!release.HasAsset)
            {
                OpenUrl(release.PageUrl, release.ReleaseName);
                return;
            }

            var fileName = release.AssetName.Length > 0
                ? release.AssetName
                : $"mod-{release.DisplayVersion}.zip";
            await DownloadReleaseAsync(release, fileName, button, state);
        };

        actions.Children.Add(button);
        actions.Children.Add(state);
        grid.Children.Add(actions);

        card.Child = grid;
        return card;
    }

    private async void DownloadLatest_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not MyMod mod) return;
        var button = (Button)sender;
        var status = _statusTexts[mod.Id];

        if (!_releasesByRepo.TryGetValue(RepoKey(mod.Owner, mod.Repo), out var releases))
        {
            status.Text = "正在读取版本，请稍后再试";
            return;
        }

        var release = FindLatest(releases, mod);
        if (release == null)
        {
            status.Text = "未找到该插件的发布记录";
            return;
        }

        if (!release.HasAsset)
        {
            OpenUrl(release.PageUrl, mod.Name);
            return;
        }

        var fileName = release.AssetName.Length > 0 ? release.AssetName : mod.AssetPrefix + ".cs";
        await DownloadReleaseAsync(release, fileName, button, status);
    }

    private async Task DownloadReleaseAsync(ReleaseInfo release, string fileName, Button button, TextBlock status)
    {
        var dir = DownloadPathService.Pick(Window.GetWindow(this));
        if (dir == null) return;
        var target = Path.Combine(dir, fileName);

        button.IsEnabled = false;
        status.Text = "正在连接下载源 ...";

        var progress = new Progress<DownloadInfo>(info =>
        {
            status.Text = info.Total > 0
                ? $"下载中 {info.Percent:F0}% · {info.SpeedText}"
                : $"下载中 {VersionUtil.FormatSize(info.Received)} · {info.SpeedText}";
        });

        try
        {
            Directory.CreateDirectory(dir);
            await Downloader.DownloadAsync(release.AssetUrl, target, progress, default,
                fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
            status.Text = "已下载";
            status.ToolTip = target;
            AppState.SetStatus($"MOD 已下载到 {target}");
            Logger.Info($"MOD 下载完成：{target}");
        }
        catch (Exception ex)
        {
            status.Text = "下载失败";
            status.ToolTip = ex.Message;
            AppState.SetStatus("MOD 下载失败：" + ex.Message);
            Logger.Error($"MOD 下载失败（{fileName}）：{ex.Message}");
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private void ShowHome()
    {
        GameScroll.Visibility = Visibility.Collapsed;
        HomeScroll.Visibility = Visibility.Visible;
        GameScroll.ScrollToTop();
        AppState.SetStatus("已返回 MOD 专区");
    }

    // ---------- 搜索 MOD ----------

    private Border BuildSearchCard(GameModZone game)
    {
        var minecraft = game.Id == "minecraft";
        var factorio = game.Id == "factorio";
        var stack = new StackPanel();
        var fields = new WrapPanel();

        _searchInput = new TextBox
        {
            Style = (Style)FindResource("PclTextBox"),
            Width = 250,
            ToolTip = "输入 MOD 名称或关键词，留空则列出热门 MOD"
        };
        _searchInput.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) RunSearch();
        };
        fields.Children.Add(Field("名称", _searchInput));

        _sourceCombo = CreateCombo(170, SourceItems(game));
        fields.Children.Add(Field("来源", _sourceCombo));

        if (minecraft)
        {
            _typeCombo = CreateCombo(120, new[] { "全部类型", "模组", "资源包", "光影", "整合包" });
            _categoryCombo = CreateTagCombo(160);
            _loaderCombo = CreateCombo(140, new[] { "全部加载器", "Fabric", "Forge", "NeoForge", "Quilt" });
            _versionCombo = CreateCombo(150, new[] { "全部版本" });
            fields.Children.Add(Field("类型", _typeCombo));
            fields.Children.Add(Field("分类", _categoryCombo));
            fields.Children.Add(Field("加载器", _loaderCombo));
            fields.Children.Add(Field("版本", _versionCombo));
            _categoryChips = null;
        }
        else
        {
            _typeCombo = null;
            _categoryCombo = null;
            _loaderCombo = null;
            _versionCombo = null;
            _categoryChips = new WrapPanel
            {
                Margin = new Thickness(0, 0, 0, 10),
                Visibility = Visibility.Collapsed
            };
        }

        _activeCategory = null;
        _chipsBuilding = false;

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };
        var search = new Button
        {
            Style = (Style)FindResource("SoftButton"),
            Content = "搜索",
            Padding = new Thickness(18, 6, 18, 6)
        };
        AutomationProperties.SetName(search, "执行搜索");
        search.Click += (_, _) => RunSearch();
        actions.Children.Add(search);

        if (!minecraft)
        {
            var siteSearch = new Button
            {
                Style = (Style)FindResource("OutlineButton"),
                Content = "打开站内搜索",
                Padding = new Thickness(14, 6, 14, 6),
                Margin = new Thickness(8, 0, 0, 0)
            };
            AutomationProperties.SetName(siteSearch, "打开所选站点搜索");
            siteSearch.Click += (_, _) => OpenSiteSearch();
            actions.Children.Add(siteSearch);
        }

        var reset = new Button
        {
            Style = (Style)FindResource("OutlineButton"),
            Content = "重置条件",
            Padding = new Thickness(16, 6, 16, 6),
            Margin = new Thickness(8, 0, 0, 0)
        };
        reset.Click += (_, _) => ResetSearch();
        actions.Children.Add(reset);

        // 显示语言：名称与简介在中文 / 来源站原文之间切换，选择会记住
        var language = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(14, 0, 0, 0)
        };
        language.Children.Add(new TextBlock
        {
            Text = "显示语言",
            Style = (Style)FindResource("HintText"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0)
        });

        var languageGroup = "mod-language-" + Guid.NewGuid().ToString("N");
        var chineseChip = new RadioButton
        {
            Style = (Style)FindResource("FilterChip"),
            Content = "中文",
            GroupName = languageGroup,
            Margin = new Thickness(0, 0, 4, 0),
            IsChecked = _showChinese,
            ToolTip = "名称与简介显示为中文（在线机器翻译，可能存在偏差）"
        };
        AutomationProperties.SetName(chineseChip, "MOD 显示中文");
        var originalChip = new RadioButton
        {
            Style = (Style)FindResource("FilterChip"),
            Content = "原文",
            GroupName = languageGroup,
            IsChecked = !_showChinese,
            ToolTip = "名称与简介显示来源站的原始语言"
        };
        AutomationProperties.SetName(originalChip, "MOD 显示原文");
        chineseChip.Checked += (_, _) => SetChineseDisplay(true);
        originalChip.Checked += (_, _) => SetChineseDisplay(false);
        language.Children.Add(chineseChip);
        language.Children.Add(originalChip);
        actions.Children.Add(language);

        _languageHint = CreateHint("");
        _languageHint.Margin = new Thickness(1, 8, 0, 0);
        UpdateLanguageHint();

        _searchStatus = CreateHint(InitialStatus(game));
        _searchStatus.Margin = new Thickness(1, 8, 0, 0);

        _searchResults = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        _pageBar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 8, 0, 0),
            Visibility = Visibility.Collapsed
        };
        _page = 1;
        _total = 0;
        _hasMore = false;
        _sourceHits.Clear();

        stack.Children.Add(fields);
        if (_categoryChips != null) stack.Children.Add(_categoryChips);
        stack.Children.Add(actions);
        stack.Children.Add(_languageHint);
        stack.Children.Add(_searchStatus);
        stack.Children.Add(_searchResults);
        stack.Children.Add(_pageBar);

        if (minecraft) AddDownloadedSection(stack);

        var card = new Border
        {
            Style = (Style)FindResource("FlatCard"),
            Padding = new Thickness(14),
            Margin = new Thickness(0, 10, 0, 0),
            Child = stack
        };

        if (minecraft)
        {
            _ = FillGameVersionsAsync(_versionCombo);
            _ = FillCategoriesAsync(_categoryCombo);
            RenderDownloadedRecords(null);
        }
        else
        {
            _ = FillCategoryChipsAsync(game);
        }

        _ = LoadInitialAsync(game, factorio);
        return card;
    }

    /// <summary>切换 MOD 列表的中文 / 原文显示，记住选择并立即重绘当前列表。</summary>
    private void SetChineseDisplay(bool chinese)
    {
        if (_showChinese == chinese) return;

        _showChinese = chinese;
        ConfigStore.Current.ModShowChinese = chinese;
        ConfigStore.Save();

        UpdateLanguageHint();
        RenderResults();
        AppState.SetStatus(chinese ? "已切换为中文显示（机器翻译）" : "已切换为原文显示");
    }

    private void UpdateLanguageHint()
    {
        if (_languageHint == null) return;

        _languageHint.Text = _showChinese
            ? "名称与简介默认显示中文：由在线翻译自动生成，可能不够准确；鼠标悬停可查看原文，切到「原文」可回到来源站原版，详情页也能对照完整原文。"
            : "当前显示来源站原文：切回「中文」会自动翻译名称与简介；点卡片进入详情后也能随时对照完整原文。";
    }

    private static IEnumerable<string> SourceItems(GameModZone game)
    {
        if (game.Id == "minecraft")
            return new[] { "全部", "Modrinth", "CurseForge（网页）", "MC 百科（网页）" };

        return ModSources.SourceNames(game.Id);
    }

    private static string InitialStatus(GameModZone game) => game.Id switch
    {
        "minecraft" => "正在按下载量加载热门 MOD ...",
        "factorio" => "正在读取 Factorio 官方模组门户 ...",
        _ => "正在列出全部 MOD ..."
    };

    private async Task LoadInitialAsync(GameModZone game, bool factorio)
    {
        try
        {
            if (game.Id == "minecraft") await RunModrinthSearchAsync(1);
            else await RunSourceSearchAsync("");
        }
        catch (Exception ex)
        {
            if (_searchStatus != null) _searchStatus.Text = "加载失败：" + ex.Message;
        }
    }

    private void AddDownloadedSection(StackPanel stack)
    {
        stack.Children.Add(new Border
        {
            Height = 1,
            Background = (Brush)FindResource("BorderBrush"),
            Margin = new Thickness(0, 10, 0, 0)
        });

        var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        header.Children.Add(new TextBlock
        {
            Text = "已下载的 MOD",
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        });

        var check = new Button
        {
            Style = (Style)FindResource("OutlineButton"),
            Content = "检查更新",
            Padding = new Thickness(12, 4, 12, 4),
            Margin = new Thickness(10, 0, 0, 0)
        };
        AutomationProperties.SetName(check, "检查已下载 MOD 更新");
        check.Click += async (_, _) => await CheckUpdatesAsync();
        header.Children.Add(check);

        stack.Children.Add(header);
        _downloadedPanel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        stack.Children.Add(_downloadedPanel);
    }

    private static ComboBox CreateTagCombo(double width)
    {
        var combo = new ComboBox { Style = (Style)Application.Current.FindResource("PclComboBox"), Width = width };
        combo.Items.Add(new ComboBoxItem { Content = "全部分类", Tag = "" });
        combo.SelectedIndex = 0;
        return combo;
    }

    private static async Task FillCategoriesAsync(ComboBox? combo)
    {
        if (combo == null) return;
        try
        {
            var categories = await ModrinthClient.GetCategoriesAsync();
            if (combo.Items.Count > 1) return;

            combo.Items.Clear();
            combo.Items.Add(new ComboBoxItem { Content = "全部分类", Tag = "" });
            foreach (var group in categories.GroupBy(category => category.Header))
            {
                combo.Items.Add(new ComboBoxItem
                {
                    Content = group.Key,
                    IsEnabled = false,
                    FontSize = 11
                });
                foreach (var category in group)
                {
                    var item = new ComboBoxItem
                    {
                        Content = "　" + category.Name,
                        Tag = category.Slug
                    };
                    combo.Items.Add(item);
                }
            }
            combo.SelectedIndex = 0;
        }
        catch
        {
            // 分类接口不可用时保留「全部分类」
        }
    }

    // ---------- 功能分类胶囊 ----------

    /// <summary>按游戏生成功能分类胶囊：手工精选优先，其余游戏用内置精选标签 + CurseForge 大类。</summary>
    private async Task FillCategoryChipsAsync(GameModZone game)
    {
        if (_categoryChips == null) return;

        var categories = ModCategories.For(game.Id);
        IReadOnlyList<CurseForgeCategory> cfCategories = Array.Empty<CurseForgeCategory>();
        try
        {
            if (CurseForgeClient.Knows(game.Id) && CurseForgeClient.IsConfigured)
            {
                var cfGameId = await CurseForgeClient.ResolveGameIdAsync(game.Id);
                if (cfGameId > 0) cfCategories = await CurseForgeClient.GetCategoriesAsync(cfGameId);
            }
        }
        catch (Exception ex)
        {
            Logger.Info("读取 MOD 功能分类失败：" + ex.Message);
        }

        // 用户可能已经切到别的专区，旧请求的分类表就不再生效
        if (_currentGame?.Id != game.Id) return;

        var filters = new List<CategoryFilter>();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedIds = new HashSet<int>();

        foreach (var category in categories)
        {
            var cf = ModCategories.FindCurseForgeCategory(category, cfCategories);
            if (cf != null) usedIds.Add(cf.Id);
            filters.Add(new CategoryFilter(category.Name, cf?.Id ?? 0, cf?.IsClass ?? false, category));
            usedNames.Add(category.Name);
        }

        // 补上 CurseForge 的大类，方便按平台本身的分类浏览（「Mods」这类根分类跳过）
        foreach (var cf in cfCategories.Where(item => item.IsClass))
        {
            if (usedIds.Contains(cf.Id)) continue;
            var label = ModCategories.Label(cf.Name);
            if (label.Length == 0 || label == "模组" || usedNames.Contains(label)) continue;
            filters.Add(new CategoryFilter(label, cf.Id, true, new ModFunctionCategory(label, new[] { cf.Name })));
            usedNames.Add(label);
        }

        BuildCategoryChips(game, filters);
    }

    private void BuildCategoryChips(GameModZone game, IReadOnlyList<CategoryFilter> filters)
    {
        if (_categoryChips == null) return;

        _chipsBuilding = true;
        _categoryChips.Children.Clear();
        if (filters.Count == 0)
        {
            _categoryChips.Visibility = Visibility.Collapsed;
            _chipsBuilding = false;
            return;
        }

        var group = "modcat-" + game.Id;

        var title = new TextBlock
        {
            Text = "功能分类",
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(1, 0, 10, 8)
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiaryBrush");
        _categoryChips.Children.Add(title);

        var all = new RadioButton
        {
            Style = (Style)FindResource("FilterChip"),
            Content = "全部",
            GroupName = group,
            IsChecked = true,
            Margin = new Thickness(0, 0, 8, 8)
        };
        AutomationProperties.SetName(all, game.Name + " 全部分类");
        all.Checked += (_, _) => OnCategoryChipChecked(null, game);
        _categoryChips.Children.Add(all);

        foreach (var filter in filters)
        {
            var chip = new RadioButton
            {
                Style = (Style)FindResource("FilterChip"),
                Content = filter.Name,
                GroupName = group,
                Tag = filter,
                Margin = new Thickness(0, 0, 8, 8)
            };
            AutomationProperties.SetName(chip, game.Name + " 分类 " + filter.Name);
            chip.Checked += (sender, _) =>
                OnCategoryChipChecked((sender as RadioButton)?.Tag as CategoryFilter, game);
            _categoryChips.Children.Add(chip);
        }

        _chipsBuilding = false;
        _categoryChips.Visibility = Visibility.Visible;
    }

    private void ResetCategoryChips()
    {
        if (_categoryChips == null || _categoryChips.Children.Count == 0) return;

        _chipsBuilding = true;
        if (_categoryChips.Children[1] is RadioButton first) first.IsChecked = true;
        _chipsBuilding = false;
    }

    private void OnCategoryChipChecked(CategoryFilter? filter, GameModZone game)
    {
        if (_chipsBuilding || _currentGame?.Id != game.Id) return;

        _activeCategory = filter;
        _page = 1;
        _total = 0;
        _hasMore = false;
        _ = RunSourceSearchAsync(_searchInput?.Text?.Trim() ?? "");
    }

    private static StackPanel Field(string label, FrameworkElement control)
    {
        var box = new StackPanel { Margin = new Thickness(0, 0, 10, 8) };
        var text = new TextBlock
        {
            Text = label,
            FontSize = 11,
            Margin = new Thickness(1, 0, 0, 4)
        };
        text.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiaryBrush");
        box.Children.Add(text);
        box.Children.Add(control);
        return box;
    }

    private static ComboBox CreateCombo(double width, IEnumerable<string> items)
    {
        var combo = new ComboBox { Style = (Style)Application.Current.FindResource("PclComboBox"), Width = width };
        foreach (var item in items) combo.Items.Add(item);
        combo.SelectedIndex = 0;
        return combo;
    }

    private static async Task FillGameVersionsAsync(ComboBox? combo)
    {
        if (combo == null) return;
        try
        {
            var versions = await ModrinthClient.GetGameVersionsAsync();
            if (combo.Items.Count > 1) return;
            foreach (var version in versions) combo.Items.Add(version);
        }
        catch
        {
            // 网络不可用时保留「全部版本」即可
        }
    }

    private void RunSearch()
    {
        if (_currentGame == null) return;
        var game = _currentGame;
        var query = _searchInput?.Text?.Trim() ?? "";

        if (game.Id == "minecraft")
        {
            if (_sourceCombo != null && _sourceCombo.SelectedIndex >= 2)
            {
                OpenSiteSearch();
                return;
            }

            _ = RunModrinthSearchAsync(1);
            return;
        }

        _page = 1;
        _ = RunSourceSearchAsync(query);
    }

    private void OpenSiteSearch()
    {
        if (_currentGame == null || _sourceCombo == null) return;

        var name = _sourceCombo.SelectedItem as string ?? "全部";
        var site = _currentGame.Sites.FirstOrDefault(item => item.Name == name)
                   ?? _currentGame.Sites.FirstOrDefault();
        if (site == null) return;

        var query = _searchInput?.Text?.Trim() ?? "";
        OpenUrl(site.SearchUrl(query), site.Name + " 搜索");
        if (_searchStatus != null) _searchStatus.Text = $"已在浏览器打开 {site.Name} 的搜索结果页。";
    }

    private async Task RunModrinthSearchAsync(int page)
    {
        if (_searchResults == null || _searchStatus == null || _currentGame == null) return;

        _searchCts?.Cancel();
        var cts = new CancellationTokenSource();
        _searchCts = cts;

        _page = Math.Max(1, page);
        var query = _searchInput?.Text?.Trim() ?? "";
        var type = TypeValue(_typeCombo);
        var category = CategoryValue(_categoryCombo);
        var loader = LoaderValue(_loaderCombo);
        var version = VersionValue(_versionCombo);
        var index = query.Length == 0 ? "downloads" : "relevance";

        _searchResults.Children.Clear();
        _searchStatus.Text = query.Length == 0 ? "正在按下载量加载热门 MOD ..." : "正在搜索 Modrinth ...";

        try
        {
            var json = await ModrinthClient.SearchAsync(query, type, version, loader, category,
                _pageSize, index, (_page - 1) * _pageSize, cts.Token);
            if (cts.IsCancellationRequested) return;

            var (hits, total) = ModrinthClient.ParseSearch(json);
            _hits.Clear();
            _hits.AddRange(hits);
            _total = total;
            _hasMore = _page * _pageSize < total;
            _mode = ResultMode.Modrinth;
            RenderResults();
            RebuildPageBar();

            _searchStatus.Text = hits.Count == 0
                ? "没有找到符合条件的 MOD，换个关键词或放宽筛选条件试试。"
                : $"第 {_page} 页 · 共 {total} 个结果" +
                  (query.Length == 0 ? "，按下载量排序" : $"，关键词：{query}") +
                  "；点卡片查看详情与全部版本。";
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _searchResults.Children.Clear();
            _searchStatus.Text = "搜索失败：" + ex.Message;
            Logger.Info("Modrinth 搜索失败：" + ex.Message);
        }
    }

    private void RenderResults()
    {
        if (_searchResults == null) return;
        _searchResults.Children.Clear();

        switch (_mode)
        {
            case ResultMode.Modrinth:
                if (_hits.Count == 0)
                    _searchResults.Children.Add(CreateHint("没有符合条件的 MOD。"));
                else
                    foreach (var hit in _hits) _searchResults.Children.Add(CreateModHitCard(hit));
                break;

            case ResultMode.Catalog:
                if (_catalogHits.Count == 0)
                    _searchResults.Children.Add(CreateHint("没有符合条件的精选 MOD，可换关键词或选择「全部」来源。"));
                else
                {
                    PrewarmTitles(_catalogHits.Select(m => m.Name));
                    foreach (var mod in _catalogHits) _searchResults.Children.Add(CreateCatalogCard(mod));
                }
                break;

            case ResultMode.Factorio:
                if (_factorioHits.Count == 0)
                    _searchResults.Children.Add(CreateHint("没有读取到模组，可点「打开站内搜索」去官方门户查看。"));
                else
                    foreach (var mod in _factorioHits) _searchResults.Children.Add(CreateFactorioCard(mod));
                break;

            case ResultMode.Source:
                if (_sourceHits.Count == 0)
                    _searchResults.Children.Add(CreateHint(
                        "没有找到 MOD，可换关键词；在「设置」里填入 CurseForge / Nexus 的免费 API Key 可收录全部 MOD。"));
                else
                {
                    PrewarmTitles(_sourceHits.Select(m => m.Name));
                    foreach (var mod in _sourceHits) _searchResults.Children.Add(CreateCatalogCard(mod));
                }
                break;
        }
    }

    // ---------- 标题批量预热 ----------

    private int _prewarmRun;
    private bool _batchPrewarming;

    /// <summary>
    /// 列表渲染前批量预热标题翻译：未命中缓存的名称合并成一次请求翻译，
    /// 完成后重绘列表显示中文，替代逐卡片逐个请求。
    /// </summary>
    private void PrewarmTitles(IEnumerable<string> names)
    {
        if (!_showChinese) return;
        var pending = names
            .Where(n => ModTranslator.NeedsTranslation(n) && ModTranslator.Cached(n).Length == 0)
            .Distinct()
            .Take(40)
            .ToList();
        if (pending.Count == 0) return;

        var run = ++_prewarmRun;
        _batchPrewarming = true;
        _ = Task.Run(async () =>
        {
            try
            {
                var translated = await ModTranslator.TranslateManyAsync(pending);
                if (!translated.Any(t => t.Length > 0)) return;
                await Dispatcher.InvokeAsync(() =>
                {
                    if (run == _prewarmRun) RenderResults();
                });
            }
            catch (Exception ex)
            {
                Logger.Info("批量预热翻译失败：" + ex.Message);
            }
            finally
            {
                _batchPrewarming = false;
            }
        });
    }

    private async Task RunSourceSearchAsync(string query)
    {
        if (_searchResults == null || _searchStatus == null || _currentGame == null) return;

        _searchCts?.Cancel();
        var cts = new CancellationTokenSource();
        _searchCts = cts;

        var game = _currentGame;
        var sourceName = _sourceCombo?.SelectedItem as string ?? "全部";

        _searchResults.Children.Clear();
        _mode = ResultMode.Source;
        RebuildPageBar();
        _searchStatus.Text = "正在读取第 " + _page + " 页 MOD ...";

        try
        {
            var result = await ModSources.QueryAsync(game, sourceName, query, _page, _pageSize,
                _activeCategory, cts.Token);
            if (cts.IsCancellationRequested) return;

            _sourceHits.Clear();
            _sourceHits.AddRange(result.Items);
            _total = result.Total;
            _hasMore = result.HasMore;
            // 有的来源固定每页条数（如 Thunderstore 固定 20 条），按来源实际分页数计算，避免翻页错位
            _pageSize = result.PageSize;
            _mode = ResultMode.Source;
            RenderResults();
            if (result.Provider == "内置精选" && HasMissingKey(game))
                _searchResults.Children.Insert(0, CreateKeyPromptCard(game));
            RebuildPageBar();

            var parts = new List<string>();
            if (result.Provider.Length > 0) parts.Add(result.Provider);
            parts.Add("第 " + _page + " 页");
            parts.Add(_total > 0 ? $"共 {_total} 个" : $"本页 {result.Items.Count} 个");
            if (_activeCategory != null) parts.Add("分类：" + _activeCategory.Name);
            if (query.Length > 0) parts.Add("关键词：" + query);
            _searchStatus.Text = string.Join(" · ", parts) + "；点卡片查看详情与版本。";
            if (result.Note.Length > 0) _searchStatus.Text += "\n" + result.Note;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _searchResults.Children.Clear();
            _searchStatus.Text = "读取失败：" + ex.Message;
            Logger.Info("MOD 列表读取失败：" + ex.Message);
        }
    }

    /// <summary>该游戏是否还有站点没填 Key（填了之后才能收录全部 MOD）。</summary>
    private static bool HasMissingKey(GameModZone game) =>
        (CurseForgeClient.Knows(game.Id) && !CurseForgeClient.IsConfigured)
        || (ModSources.NexusDomainFor(game.Id).Length > 0 && !NexusClient.IsConfigured);

    /// <summary>当前只有内置精选、且还有站点没填 Key 时，插入一张引导卡：填 Key 后可分页列出全部 MOD。</summary>
    private Border CreateKeyPromptCard(GameModZone game)
    {
        var missing = new List<string>();
        if (CurseForgeClient.Knows(game.Id) && !CurseForgeClient.IsConfigured) missing.Add("CurseForge");
        if (ModSources.NexusDomainFor(game.Id).Length > 0 && !NexusClient.IsConfigured) missing.Add("Nexus Mods");

        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = "想看到全部 MOD 并直接下载？",
            Style = (Style)FindResource("CardTitleText")
        });
        stack.Children.Add(new TextBlock
        {
            Text = "现在显示的是内置精选。" + string.Join(" 或 ", missing) +
                   " 的免费 API Key 填好后，这里会按页列出该游戏的全部 MOD，大部分可以直接在工具内下载安装。",
            Style = (Style)FindResource("HintText"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0)
        });

        var button = new Button
        {
            Style = (Style)FindResource("SoftButton"),
            Content = "填写 API Key",
            Padding = new Thickness(14, 6, 14, 6),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 10, 0, 0)
        };
        button.Click += (_, _) => OpenApiKeyDialog();
        stack.Children.Add(button);

        var card = new Border
        {
            Style = (Style)FindResource("FlatCard"),
            Padding = new Thickness(14),
            Margin = new Thickness(0, 10, 0, 0),
            Child = stack
        };
        card.SetResourceReference(Border.BackgroundProperty, "OpaqueBackgroundBrush");
        return card;
    }

    /// <summary>重建底部分页条：上一页 / 页码 / 下一页 / 每页条数。</summary>
    private void RebuildPageBar()
    {
        if (_pageBar == null) return;
        _pageBar.Children.Clear();

        if (_mode != ResultMode.Source && _mode != ResultMode.Modrinth)
        {
            _pageBar.Visibility = Visibility.Collapsed;
            return;
        }

        _pageBar.Visibility = Visibility.Visible;
        var count = _mode == ResultMode.Source ? _sourceHits.Count : _hits.Count;

        var prev = new Button
        {
            Style = (Style)FindResource("OutlineButton"),
            Content = "‹ 上一页",
            Padding = new Thickness(12, 4, 12, 4),
            IsEnabled = _page > 1
        };
        prev.Click += (_, _) => GoPage(_page - 1);
        _pageBar.Children.Add(prev);

        var pages = _total > 0 ? Math.Max(1, (int)Math.Ceiling(_total / (double)_pageSize)) : 0;
        var info = new TextBlock
        {
            Text = _total > 0
                ? $"第 {_page} 页 / 共 {pages} 页 · {_total} 个"
                : $"第 {_page} 页 · 本页 {count} 个",
            Style = (Style)FindResource("HintText"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 12, 0)
        };
        _pageBar.Children.Add(info);

        var next = new Button
        {
            Style = (Style)FindResource("OutlineButton"),
            Content = "下一页 ›",
            Padding = new Thickness(12, 4, 12, 4),
            IsEnabled = _hasMore
        };
        next.Click += (_, _) => GoPage(_page + 1);
        _pageBar.Children.Add(next);

        _pageBar.Children.Add(new TextBlock
        {
            Text = "每页",
            Style = (Style)FindResource("HintText"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(18, 0, 6, 0)
        });

        _pageSizeCombo = new ComboBox
        {
            Style = (Style)Application.Current.FindResource("PclComboBox"),
            Width = 76
        };
        foreach (var size in new[] { 20, 50, 100 }) _pageSizeCombo.Items.Add(size.ToString());
        _pageSizeCombo.SelectedIndex = _pageSize switch { 50 => 1, 100 => 2, _ => 0 };
        _pageSizeCombo.SelectionChanged += (_, _) =>
        {
            _pageSize = _pageSizeCombo.SelectedIndex switch { 1 => 50, 2 => 100, _ => 20 };
            GoPage(1);
        };
        _pageBar.Children.Add(_pageSizeCombo);
    }

    private void GoPage(int page)
    {
        _page = Math.Max(1, page);
        if (_currentGame == null) return;
        if (_mode == ResultMode.Modrinth) _ = RunModrinthSearchAsync(_page);
        else _ = RunSourceSearchAsync(_searchInput?.Text?.Trim() ?? "");
    }

    private async Task RunFactorioHotAsync()
    {
        if (_searchResults == null || _searchStatus == null) return;

        _searchCts?.Cancel();
        var cts = new CancellationTokenSource();
        _searchCts = cts;

        _mode = ResultMode.Factorio;
        _factorioHits.Clear();
        _searchResults.Children.Clear();
        _searchStatus.Text = "正在读取 Factorio 官方模组门户 ...";

        try
        {
            var list = await FactorioClient.GetPopularAsync(cts.Token);
            if (cts.IsCancellationRequested) return;

            _factorioHits.AddRange(list);
            RenderResults();
            _searchStatus.Text = list.Count == 0
                ? "没有读取到模组，可点「打开站内搜索」去官方门户查看。"
                : $"已列出 {list.Count} 个热门模组（官方门户数据）；点卡片查看版本与更新时间。";
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _searchResults.Children.Clear();
            _searchStatus.Text = "读取失败：" + ex.Message;
            Logger.Info("Factorio 模组读取失败：" + ex.Message);
        }
    }

    private async Task RunFactorioSearchAsync(string query)
    {
        if (query.Length == 0)
        {
            await RunFactorioHotAsync();
            return;
        }

        if (_searchResults == null || _searchStatus == null) return;

        _searchCts?.Cancel();
        var cts = new CancellationTokenSource();
        _searchCts = cts;

        _mode = ResultMode.Factorio;
        _factorioHits.Clear();
        _searchResults.Children.Clear();
        _searchStatus.Text = "正在搜索 Factorio 官方门户 ...";

        try
        {
            var list = await FactorioClient.SearchAsync(query, cts.Token);
            if (cts.IsCancellationRequested) return;

            _factorioHits.AddRange(list);
            RenderResults();
            _searchStatus.Text = list.Count == 0
                ? "没有找到符合条件的模组。"
                : $"找到 {list.Count} 个结果；点卡片查看版本与更新时间。";
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _searchResults.Children.Clear();
            _searchStatus.Text = "搜索失败：" + ex.Message;
            Logger.Info("Factorio 搜索失败：" + ex.Message);
        }
    }

    /// <summary>
    /// 列表标题：中文名在左、英文原名在右。英文名先查内置词典与本地缓存，
    /// 没有时异步在线翻译，翻译失败仍显示英文，不影响其它内容。
    /// </summary>
    private TextBlock CreateModTitle(WrapPanel row, string name, string englishName = "",
        string styleKey = "CardTitleText", double englishSize = 12)
    {
        var english = englishName.Length > 0 ? englishName : name;

        // 「原文」模式直接显示来源站原名，不再发翻译请求
        if (!_showChinese)
        {
            var originalTitle = new TextBlock
            {
                Text = english,
                Style = (Style)FindResource(styleKey),
                ToolTip = "当前为原文显示；切回「中文」可查看机器翻译"
            };
            row.Children.Add(originalTitle);
            return originalTitle;
        }

        var hasChinese = !ModTranslator.NeedsTranslation(name);
        var cached = hasChinese ? "" : ModTranslator.Cached(name);
        var showTranslated = cached.Length > 0;

        var title = new TextBlock
        {
            Text = hasChinese ? name : (showTranslated ? cached : name),
            Style = (Style)FindResource(styleKey)
        };
        if (showTranslated) title.ToolTip = "中文名 · 原文：" + english;
        row.Children.Add(title);

        TextBlock? englishLabel = null;
        var needsEnglish = hasChinese
            ? english.Length > 0 && !string.Equals(english, name, StringComparison.OrdinalIgnoreCase)
            : true;
        if (needsEnglish)
        {
            englishLabel = new TextBlock
            {
                Text = " | " + english,
                FontSize = englishSize,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(2, 0, 0, 0),
                Visibility = hasChinese || showTranslated ? Visibility.Visible : Visibility.Collapsed
            };
            englishLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            row.Children.Add(englishLabel);
        }

        if (!hasChinese && !showTranslated && !_batchPrewarming)
            _ = TranslateModTitleAsync(title, englishLabel, english);

        return title;
    }

    private async Task TranslateModTitleAsync(TextBlock title, TextBlock? englishLabel, string english)
    {
        try
        {
            var chinese = await ModTranslator.TranslateAsync(english);
            if (chinese.Length == 0 || string.Equals(chinese, english, StringComparison.OrdinalIgnoreCase))
                return;

            title.Text = chinese;
            title.ToolTip = "机器翻译 · 原文：" + english;
            if (englishLabel != null)
            {
                englishLabel.Text = " | " + english;
                englishLabel.Visibility = Visibility.Visible;
            }
        }
        catch (Exception ex)
        {
            Logger.Info("MOD 标题翻译失败：" + ex.Message);
        }
    }

    /// <summary>
    /// 卡片简介：中文模式下异步翻译成中文（鼠标悬停可看原文），
    /// 原文模式直接显示来源站原版，不发起翻译请求。
    /// </summary>
    private void ApplyDescription(TextBlock target, string text)
    {
        var original = (text ?? "").Trim();
        if (original.Length == 0) return;

        target.Text = original;
        target.ToolTip = "原文：" + original;
        if (!_showChinese || !ModTranslator.NeedsTranslation(original)) return;

        _ = TranslateDescriptionAsync(target, original);
    }

    private static async Task TranslateDescriptionAsync(TextBlock target, string original)
    {
        try
        {
            var chinese = await ModTranslator.TranslateSummaryAsync(original);
            if (chinese.Length == 0 || string.Equals(chinese, original, StringComparison.OrdinalIgnoreCase))
                return;

            target.Text = chinese;
            target.ToolTip = "机器翻译 · 原文：" + original;
        }
        catch (Exception ex)
        {
            Logger.Info("MOD 简介翻译失败：" + ex.Message);
        }
    }

    private Border CreateModHitCard(ModHit hit)
    {
        var card = new Border
        {
            Style = (Style)FindResource("Card"),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 8)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = CreateRemoteIcon(hit.IconUrl, ColorFor(hit.Slug), LetterOf(hit.Slug, hit.Title), 46, 12);
        icon.VerticalAlignment = VerticalAlignment.Top;
        grid.Children.Add(icon);

        var body = new StackPanel { Margin = new Thickness(12, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(body, 1);

        var titleRow = new WrapPanel();
        var chinese = ModrinthClient.ChineseName(hit);
        if (string.Equals(chinese, hit.Title, StringComparison.OrdinalIgnoreCase)) chinese = "";
        CreateModTitle(titleRow, chinese.Length > 0 ? chinese : hit.Title, hit.Title);

        var tags = CreateTagChips(TagsFor(hit));
        var desc = new TextBlock
        {
            Text = hit.Description,
            Style = (Style)FindResource("CaptionText"),
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 38,
            Margin = new Thickness(0, 4, 0, 0)
        };
        ApplyDescription(desc, hit.Description);

        var meta = new TextBlock
        {
            Text = $"{JoinLoaders(hit)} · {JoinVersions(hit)} · 下载 {ModrinthClient.FormatCount(hit.Downloads)}" +
                   $" · 更新 {ModrinthClient.FormatAgo(hit.Updated)} · Modrinth",
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(0, 4, 0, 0)
        };

        body.Children.Add(titleRow);
        body.Children.Add(tags);
        body.Children.Add(desc);
        body.Children.Add(meta);
        grid.Children.Add(body);

        var actions = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var detail = new Button
        {
            Style = (Style)FindResource("SoftButton"),
            Content = "详情",
            Padding = new Thickness(14, 5, 14, 5),
            MinWidth = 88
        };
        AutomationProperties.SetName(detail, "查看 " + hit.Title + " 详情");
        detail.Click += (_, _) => _ = ShowModrinthDetailAsync(hit);

        var open = new Button
        {
            Style = (Style)FindResource("GhostButton"),
            Content = "打开页面",
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 6, 0, 0)
        };
        AutomationProperties.SetName(open, "打开 " + hit.Title + " 页面");
        open.Click += (_, _) => OpenModPage(hit);

        actions.Children.Add(detail);
        actions.Children.Add(open);
        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);

        card.Child = grid;
        return card;
    }

    private FrameworkElement CreateCatalogCard(CatalogMod mod)
    {
        // 外层不透明底板：展开后的完整介绍与版本列表都放在它里面，避免壁纸透出看不清
        var shell = new Border
        {
            Style = (Style)FindResource("Card"),
            Padding = new Thickness(0),
            Margin = new Thickness(0, 0, 0, 8)
        };
        shell.SetResourceReference(Border.BackgroundProperty, "OpaqueBackgroundBrush");

        var card = new Border
        {
            Background = Brushes.Transparent,
            Padding = new Thickness(12)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = CreateRemoteIcon(mod.IconUrl, ColorFor(mod.Name + mod.Source),
            LetterOf(mod.EnglishName.Length > 0 ? mod.EnglishName : mod.Name, mod.Name), 46, 12);
        grid.Children.Add(icon);

        var body = new StackPanel { Margin = new Thickness(12, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(body, 1);

        var titleRow = new WrapPanel();
        CreateModTitle(titleRow, mod.Name, mod.EnglishName);

        var tags = CreateTagChips(mod.Tags);
        var desc = new TextBlock
        {
            Text = mod.Description,
            Style = (Style)FindResource("CaptionText"),
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 38,
            Margin = new Thickness(0, 4, 0, 0)
        };
        ApplyDescription(desc, mod.Description);

        var hasInfo = mod.Version.Length > 0 || mod.UpdatedAt != null;
        var meta = new TextBlock
        {
            Text = CatalogMetaText(mod, null, loading: !hasInfo),
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(0, 4, 0, 0)
        };
        if (!hasInfo && mod.CanDownload) RefreshCatalogMeta(mod, meta);

        body.Children.Add(titleRow);
        body.Children.Add(tags);
        body.Children.Add(desc);
        body.Children.Add(meta);
        grid.Children.Add(body);

        var actions = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var detail = new Button
        {
            Style = (Style)FindResource("SoftButton"),
            Content = "详情",
            Padding = new Thickness(14, 5, 14, 5),
            MinWidth = 88
        };
        AutomationProperties.SetName(detail, "查看 " + mod.Name + " 详情");
        detail.Click += (_, _) => ShowCatalogDetail(mod);

        var open = new Button
        {
            Style = (Style)FindResource("GhostButton"),
            Content = mod.CanDownload ? "下载"
                : mod.Source == "Nexus Mods" ? "去 Nexus 下载" : "前往下载",
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 6, 0, 0)
        };
        AutomationProperties.SetName(open, mod.CanDownload ? "下载 " + mod.Name : "打开 " + mod.Name + " 来源页面");
        if (!mod.CanDownload && mod.Source == "Nexus Mods")
        {
            open.ToolTip = "Nexus 免费账号拿不到下载直链：点这里打开网页手动下载。"
                         + "开通 Premium 会员后，可在 MOD 板块填写 Nexus API Key 在工具内直下。";
        }

        if (mod.CanDownload)
        {
            open.Click += async (_, _) =>
            {
                await DownloadCatalogModAsync(mod, false,
                    text => open.Content = text,
                    enabled => open.IsEnabled = enabled);
                open.Content = "下载";
            };
        }
        else
        {
            open.Click += (_, _) => OpenUrl(mod.Url, mod.Name);
        }

        actions.Children.Add(detail);
        actions.Children.Add(open);

        // 固定显示「下载」与「下载安装」：检测到前置框架后才可点「下载安装」
        if (mod.CanDownload)
        {
            var install = new Button
            {
                Style = (Style)FindResource("PrimaryButton"),
                Content = "下载安装",
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(0, 6, 0, 0),
                IsEnabled = _prerequisitesReady
            };
            AutomationProperties.SetName(install, "下载安装 " + mod.Name);
            if (!_prerequisitesReady)
            {
                install.ToolTip = "请先在上方「前置框架」里装好该游戏的 MOD 框架，装好后这里会自动变为可点击。";
                ToolTipService.SetShowOnDisabled(install, true);
            }
            install.Click += async (_, _) =>
            {
                await DownloadCatalogModAsync(mod, true,
                    text => install.Content = text,
                    enabled =>
                    {
                        install.IsEnabled = enabled;
                        open.IsEnabled = enabled;
                        detail.IsEnabled = enabled;
                    });
                install.Content = "下载安装";
            };
            actions.Children.Add(install);
        }

        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);

        card.Margin = new Thickness(0);
        card.Cursor = Cursors.Hand;
        card.Child = grid;

        // 点卡片本体直接展开：完整介绍 + 可用版本 + 每个版本的下载入口
        var expansion = new StackPanel
        {
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(14, 8, 14, 2)
        };
        card.MouseLeftButtonUp += async (_, _) =>
        {
            var show = expansion.Visibility != Visibility.Visible;
            expansion.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show && expansion.Children.Count == 0)
                await FillCatalogExpansionAsync(mod, expansion);
        };

        var host = new StackPanel();
        host.Children.Add(card);
        host.Children.Add(expansion);
        shell.Child = host;
        return shell;
    }

    /// <summary>卡片展开后的内容：下载入口、完整介绍与全部可下载版本。</summary>
    private async Task FillCatalogExpansionAsync(CatalogMod mod, StackPanel host)
    {
        host.Children.Clear();

        var row = new WrapPanel();
        if (mod.CanDownload)
        {
            var toFile = new Button
            {
                Style = (Style)FindResource("SoftButton"),
                Content = "下载到默认文件夹",
                Padding = new Thickness(12, 5, 12, 5)
            };
            var toGame = new Button
            {
                Style = (Style)FindResource("SoftButton"),
                Content = "直接安装到游戏",
                Padding = new Thickness(12, 5, 12, 5),
                Margin = new Thickness(8, 0, 0, 0)
            };
            var status = new TextBlock
            {
                Style = (Style)FindResource("HintText"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 6, 0, 0)
            };

            async void Run(bool install)
            {
                await DownloadCatalogModAsync(mod, install,
                    text => status.Text = text,
                    enabled =>
                    {
                        toFile.IsEnabled = enabled;
                        toGame.IsEnabled = enabled;
                    });
            }

            toFile.Click += (_, _) => Run(false);
            toGame.Click += (_, _) => Run(true);
            row.Children.Add(toFile);
            row.Children.Add(toGame);
            host.Children.Add(row);
            host.Children.Add(status);
        }

        var local = new Button
        {
            Style = (Style)FindResource("GhostButton"),
            Content = "安装本地 MOD 文件",
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(mod.CanDownload ? 8 : 0, 0, 0, 0)
        };
        AutomationProperties.SetName(local, "安装本地的 " + mod.Name + " 文件");
        local.Click += async (_, _) => await InstallLocalModAsync(mod);
        row.Children.Add(local);

        host.Children.Add(CreateModDescriptionBlock(mod.Description,
            () => ModDescriptionService.GetFullTextAsync(mod)));

        host.Children.Add(CreateSectionTitle("可下载版本", 10));
        var versions = await ModVersionService.GetVersionsAsync(mod);
        if (versions.Count == 0)
        {
            var reason = mod.Source switch
            {
                "Nexus Mods" => "Nexus 需要在设置里填入自己的 API Key，并且只有 Premium 会员才能拿到直连地址；其余情况请用「安装本地 MOD 文件」。",
                "Steam 创意工坊" => "创意工坊的模组只能通过 Steam 客户端订阅下载，工具无法直接获取文件；可先用 Steam 订阅，再用「安装本地 MOD 文件」安装其它来源的压缩包。",
                "Factorio Mod Portal" => "Factorio 模组文件需要登录官方账号：请点右上角的来源按钮去官方门户下载，或在游戏内「模组」界面直接安装。",
                _ => "暂时读取不到可下载的版本，可以点右上角的来源按钮去官方页面查看。"
            };
            host.Children.Add(CreateHint(reason));
            return;
        }

        foreach (var entry in versions)
            host.Children.Add(CreateVersionRow(mod, entry));
    }

    /// <summary>一行版本记录：版本号 + 更新日期 + 下载 / 直接安装。</summary>
    private Border CreateVersionRow(CatalogMod mod, ModVersionEntry entry)
    {
        var border = new Border
        {
            Background = (Brush)FindResource("HoverBrush"),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(2, 4, 2, 0)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var body = new StackPanel();
        var title = new WrapPanel();
        title.Children.Add(new TextBlock
        {
            Text = entry.Version.Length > 0 ? "v" + entry.Version.TrimStart('v', 'V') : "版本未知",
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold
        });
        if (entry.Date != null)
        {
            var date = new TextBlock
            {
                Text = entry.Date.Value.ToString("yyyy-MM-dd"),
                Style = (Style)FindResource("HintText"),
                Margin = new Thickness(8, 2, 0, 0)
            };
            title.Children.Add(date);
        }
        body.Children.Add(title);

        if (entry.FileName.Length > 0)
        {
            body.Children.Add(new TextBlock
            {
                Text = entry.FileName,
                Style = (Style)FindResource("HintText"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0)
            });
        }
        grid.Children.Add(body);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var status = new TextBlock
        {
            Style = (Style)FindResource("HintText"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        };

        var download = new Button
        {
            Style = (Style)FindResource("GhostButton"),
            Content = "下载",
            Padding = new Thickness(9, 4, 9, 4)
        };
        var install = new Button
        {
            Style = (Style)FindResource("GhostButton"),
            Content = "直接安装",
            Padding = new Thickness(9, 4, 9, 4),
            Margin = new Thickness(6, 0, 0, 0)
        };

        async void Run(bool installMode)
        {
            download.IsEnabled = false;
            install.IsEnabled = false;
            try
            {
                status.Text = "解析地址 ...";
                var url = await ModVersionService.ResolveVersionUrlAsync(mod, entry);
                if (string.IsNullOrWhiteSpace(url))
                {
                    status.Text = "没有直链";
                    MessageBox.Show(
                        "这个版本没有解析到直链下载地址。\nNexus 只对 Premium 会员提供接口直连；可以点卡片右上角的来源按钮在浏览器下载，再用「安装本地 MOD 文件」。",
                        "无法直接下载", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                status.Text = "";
                await DownloadCatalogModAsync(mod, installMode,
                    text => status.Text = text,
                    enabled => { },
                    url);
            }
            finally
            {
                status.Text = "";
                download.IsEnabled = true;
                install.IsEnabled = true;
            }
        }

        download.Click += (_, _) => Run(false);
        install.Click += (_, _) => Run(true);
        buttons.Children.Add(status);
        buttons.Children.Add(download);
        buttons.Children.Add(install);
        Grid.SetColumn(buttons, 1);
        grid.Children.Add(buttons);

        border.Child = grid;
        return border;
    }

    private Border CreateFactorioCard(FactorioModInfo mod)
    {
        var card = new Border
        {
            Style = (Style)FindResource("Card"),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 8)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = CreateRemoteIcon(mod.ThumbnailUrl, ColorFor(mod.Name), LetterOf(mod.Name, mod.Title), 46, 12);
        grid.Children.Add(icon);

        var body = new StackPanel { Margin = new Thickness(12, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(body, 1);

        var titleRow = new WrapPanel();
        CreateModTitle(titleRow, mod.Title, mod.Title);
        body.Children.Add(titleRow);
        var category = FactorioCategoryName(mod.Category);
        if (category.Length > 0) body.Children.Add(CreateTagChips(new[] { category }));
        var summary = new TextBlock
        {
            Text = mod.Summary,
            Style = (Style)FindResource("CaptionText"),
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 38,
            Margin = new Thickness(0, 4, 0, 0)
        };
        ApplyDescription(summary, mod.Summary);
        body.Children.Add(summary);

        var latest = mod.Latest;
        var meta = new TextBlock
        {
            Text = $"下载 {ModrinthClient.FormatCount(mod.Downloads)}" +
                   (latest != null ? $" · 最新 v{latest.Version} · {ModrinthClient.FormatAgo(latest.ReleasedAt)}" : "") +
                   " · Factorio Mod Portal",
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(0, 4, 0, 0)
        };
        body.Children.Add(meta);
        grid.Children.Add(body);

        var actions = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var detail = new Button
        {
            Style = (Style)FindResource("SoftButton"),
            Content = "详情",
            Padding = new Thickness(14, 5, 14, 5),
            MinWidth = 88
        };
        AutomationProperties.SetName(detail, "查看 " + mod.Title + " 详情");
        detail.Click += (_, _) => _ = ShowFactorioDetailAsync(mod);

        var open = new Button
        {
            Style = (Style)FindResource("GhostButton"),
            Content = "打开页面",
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 6, 0, 0)
        };
        AutomationProperties.SetName(open, "打开 " + mod.Title + " 页面");
        open.Click += (_, _) => OpenUrl(mod.PageUrl, mod.Title);

        actions.Children.Add(detail);
        actions.Children.Add(open);
        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);

        card.Child = grid;
        return card;
    }

    /// <summary>点进 MOD 后的详情页：信息、来源与全部版本。</summary>
    private async Task ShowModrinthDetailAsync(ModHit hit)
    {
        if (_searchResults == null) return;

        _searchResults.Children.Clear();
        _searchResults.Children.Add(CreateBackButton(() =>
        {
            _mode = ResultMode.Modrinth;
            RenderResults();
        }));

        var header = new Border
        {
            Style = (Style)FindResource("Card"),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 0, 0, 4)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = CreateRemoteIcon(hit.IconUrl, ColorFor(hit.Slug), LetterOf(hit.Slug, hit.Title), 58, 14);
        grid.Children.Add(icon);

        var body = new StackPanel { Margin = new Thickness(14, 0, 12, 0) };
        Grid.SetColumn(body, 1);

        var titleRow = new WrapPanel();
        var chinese = ModrinthClient.ChineseName(hit);
        if (string.Equals(chinese, hit.Title, StringComparison.OrdinalIgnoreCase)) chinese = "";
        CreateModTitle(titleRow, chinese.Length > 0 ? chinese : hit.Title, hit.Title, "SectionTitleText", 13);
        body.Children.Add(titleRow);
        body.Children.Add(new TextBlock
        {
            Text = hit.Slug + " · 作者 " + (hit.Author.Length > 0 ? hit.Author : "未知"),
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(0, 3, 0, 0)
        });
        body.Children.Add(CreateTagChips(TagsFor(hit)));
        body.Children.Add(new TextBlock
        {
            Text = $"{JoinLoaders(hit)} · 支持 {JoinVersions(hit)} · 下载 {ModrinthClient.FormatCount(hit.Downloads)}" +
                   $" · 更新 {ModrinthClient.FormatAgo(hit.Updated)}（{hit.Updated:yyyy-MM-dd}）",
            Style = (Style)FindResource("HintText"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0)
        });
        grid.Children.Add(body);

        var actions = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var open = new Button
        {
            Style = (Style)FindResource("SoftButton"),
            Content = "打开 Modrinth",
            Padding = new Thickness(12, 5, 12, 5)
        };
        AutomationProperties.SetName(open, "打开 " + hit.Title + " 的 Modrinth 页面");
        open.Click += (_, _) => OpenModPage(hit);

        var copy = new Button
        {
            Style = (Style)FindResource("GhostButton"),
            Content = "复制名称",
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 6, 0, 0)
        };
        copy.Click += (_, _) => CopyText(hit.Title);

        actions.Children.Add(open);
        actions.Children.Add(copy);
        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);

        header.Child = grid;
        _searchResults.Children.Add(header);
        _searchResults.Children.Add(CreateModDescriptionBlock(hit.Description,
            () => ModDescriptionService.GetFullTextAsync(hit)));

        _searchResults.Children.Add(CreateSectionTitle("可用版本", 14));
        var panel = new StackPanel();
        _searchResults.Children.Add(panel);
        panel.Children.Add(CreateHint("正在读取版本 ..."));

        try
        {
            var versions = await ModrinthClient.GetVersionsAsync(hit.Id);
            var loader = LoaderValue(_loaderCombo);
            var gameVersion = VersionValue(_versionCombo);

            var filtered = versions
                .Where(version => loader.Length == 0
                                  || version.Loaders.Contains(loader, StringComparer.OrdinalIgnoreCase))
                .Where(version => gameVersion.Length == 0
                                  || version.GameVersions.Contains(gameVersion, StringComparer.OrdinalIgnoreCase))
                .OrderByDescending(version => version.Published)
                .ToList();

            if (filtered.Count == 0)
                filtered = versions.OrderByDescending(version => version.Published).Take(10).ToList();

            if (filtered.Count == 0)
            {
                panel.Children.Clear();
                panel.Children.Add(CreateHint("这个 MOD 暂时没有可用文件，请打开项目页面查看。"));
                return;
            }

            var shown = filtered.Take(10).ToList();
            IReadOnlyDictionary<string, string> titles = new Dictionary<string, string>();
            try
            {
                titles = await ModrinthClient.GetProjectTitlesAsync(
                    shown.SelectMany(version => version.Dependencies)
                         .Select(dependency => dependency.ProjectId)
                         .Where(id => id.Length > 0));
            }
            catch
            {
                // 读不到前置名称时退化为显示项目 ID / 文件名
            }

            panel.Children.Clear();
            for (var i = 0; i < shown.Count; i++)
                panel.Children.Add(CreateModVersionRow(hit, shown[i], titles, i == 0));
            if (filtered.Count > 10)
                panel.Children.Add(CreateHint($"共 {filtered.Count} 个版本，这里只列出前 10 个，其余请打开项目页面。"));
            AppState.SetStatus($"查看 {hit.Title} 的 {filtered.Count} 个版本");
        }
        catch (Exception ex)
        {
            panel.Children.Clear();
            panel.Children.Add(CreateHint("读取版本失败：" + ex.Message));
        }
    }

    private void ShowCatalogDetail(CatalogMod mod)
    {
        if (_searchResults == null) return;

        _detailBackMode = _mode == ResultMode.None ? ResultMode.Catalog : _mode;
        _searchResults.Children.Clear();
        _searchResults.Children.Add(CreateBackButton(() =>
        {
            _mode = _detailBackMode;
            RenderResults();
            RebuildPageBar();
        }));

        var header = new Border
        {
            Style = (Style)FindResource("Card"),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 0, 0, 4)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = CreateRemoteIcon(mod.IconUrl, ColorFor(mod.Name + mod.Source),
            LetterOf(mod.EnglishName.Length > 0 ? mod.EnglishName : mod.Name, mod.Name), 58, 14);
        grid.Children.Add(icon);

        var body = new StackPanel { Margin = new Thickness(14, 0, 12, 0) };
        Grid.SetColumn(body, 1);

        var titleRow = new WrapPanel();
        CreateModTitle(titleRow, mod.Name, mod.EnglishName, "SectionTitleText", 13);
        body.Children.Add(titleRow);
        body.Children.Add(new TextBlock
        {
            Text = "来源：" + mod.Source,
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(0, 4, 0, 0)
        });
        var versionText = new TextBlock
        {
            Text = mod.CanDownload ? "正在读取版本与更新时间 ..." : "版本号与更新时间以来源页为准",
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(0, 4, 0, 0)
        };
        body.Children.Add(versionText);
        if (mod.CanDownload) _ = RefreshVersionTextAsync(mod, versionText);
        body.Children.Add(CreateTagChips(mod.Tags));
        grid.Children.Add(body);

        var actions = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var open = new Button
        {
            Style = (Style)FindResource("SoftButton"),
            Content = "打开来源页",
            Padding = new Thickness(12, 5, 12, 5)
        };
        AutomationProperties.SetName(open, "打开 " + mod.Name + " 来源页");
        open.Click += (_, _) => OpenUrl(mod.Url, mod.Name);

        var copy = new Button
        {
            Style = (Style)FindResource("GhostButton"),
            Content = "复制名称",
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 6, 0, 0)
        };
        copy.Click += (_, _) => CopyText(mod.SearchTerm);

        actions.Children.Add(open);
        actions.Children.Add(copy);
        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);

        header.Child = grid;
        _searchResults.Children.Add(header);
        _searchResults.Children.Add(CreateModDescriptionBlock(mod.Description,
            () => ModDescriptionService.GetFullTextAsync(mod)));

        var status = new TextBlock
        {
            Style = (Style)FindResource("HintText"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 8, 0, 0)
        };

        var download = new Button
        {
            Style = (Style)FindResource("SoftButton"),
            Content = "下载 MOD 文件",
            Padding = new Thickness(14, 6, 14, 6)
        };
        AutomationProperties.SetName(download, "下载 " + mod.Name + " 文件");

        var install = new Button
        {
            Style = (Style)FindResource("GhostButton"),
            Content = "下载并直接安装",
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(8, 0, 0, 0)
        };
        AutomationProperties.SetName(install, "下载并直接安装 " + mod.Name);

        var openSource = new Button
        {
            Style = (Style)FindResource("SoftButton"),
            Content = "前往来源页下载",
            Padding = new Thickness(14, 6, 14, 6)
        };
        AutomationProperties.SetName(openSource, "打开 " + mod.Name + " 来源页下载");
        openSource.Click += (_, _) => OpenUrl(mod.Url, mod.Name);

        var local = new Button
        {
            Style = (Style)FindResource("GhostButton"),
            Content = "安装本地 MOD 文件",
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(8, 0, 0, 0)
        };
        AutomationProperties.SetName(local, "安装本地的 " + mod.Name + " 文件");
        local.Click += async (_, _) => await InstallLocalModAsync(mod,
            text => status.Text = text,
            enabled => local.IsEnabled = enabled);

        async void Run(bool installMode)
        {
            await DownloadCatalogModAsync(mod, installMode,
                text => status.Text = text,
                enabled =>
                {
                    download.IsEnabled = enabled;
                    install.IsEnabled = enabled;
                    local.IsEnabled = enabled;
                });
        }

        download.Click += (_, _) => Run(false);
        install.Click += (_, _) => Run(true);

        var row = new WrapPanel { Margin = new Thickness(2, 10, 0, 0) };
        if (mod.CanDownload)
        {
            row.Children.Add(download);
            row.Children.Add(install);
        }
        else
        {
            row.Children.Add(openSource);
        }
        row.Children.Add(local);
        _searchResults.Children.Add(row);
        _searchResults.Children.Add(status);

        if (mod.CanDownload)
        {
            var target = ModInstallService.GetInstallDir(mod.GameId);
            _searchResults.Children.Add(CreateHint(
                "下载时会询问保存位置，默认目录可在「设置」里修改。" +
                "直接安装会把压缩包解压到游戏的 MOD 目录" +
                (target != null ? $"（当前识别为 {target}）" : "（未识别到已安装游戏时会让你手动选择）") +
                "，同名文件会被覆盖。"));
        }
        else
        {
            _searchResults.Children.Add(CreateHint(
                (mod.Source == "Nexus Mods"
                    ? "Nexus 官方只对 Premium 会员开放下载直链：免费账号即使填了 API Key 也只能在网页手动下载；" +
                      "已有 Premium 可在 MOD 板块填写 Nexus API Key 后直连；否则点「去 Nexus 下载」在浏览器里打开模组页，"
                    : "该模组所在的来源站需要登录后才能下载：点「前往来源页下载」在浏览器里下载，") +
                "然后用「安装本地 MOD 文件」选择刚下载的压缩包，就会自动解压安装到游戏的 MOD 目录。" +
                "下载时会询问保存位置，默认目录可在「设置」里修改。"));
        }

        _searchResults.Children.Add(CreateHint(
            "版本号、支持的游戏版本与更新日期由来源站提供，点「打开来源页」后可在页面上查看最新版本。"));
    }

    /// <summary>卡片上的一行信息：来源、下载量，以及接口带回来的版本与更新时间。</summary>
    private static string CatalogMetaText(CatalogMod mod, ModVersionInfo? info, bool loading)
    {
        var parts = new List<string> { mod.Source };
        if (mod.Downloads > 0) parts.Add("下载 " + ModrinthClient.FormatCount(mod.Downloads));

        var version = info?.Version ?? mod.Version;
        var updated = info?.UpdatedAt ?? mod.UpdatedAt;
        if (version.Length > 0) parts.Add("v" + version.TrimStart('v', 'V'));
        if (updated != null) parts.Add("更新于 " + updated.Value.ToString("yyyy-MM-dd"));

        if (version.Length == 0 && updated == null)
        {
            if (loading && mod.CanDownload) parts.Add("正在读取版本 ...");
            else if (!mod.CanDownload && mod.Source == "Nexus Mods")
                parts.Add("Nexus 免费账号不提供下载直链，需在网页手动下载");
            else if (!mod.CanDownload) parts.Add("此条目无公开直链，需在来源页手动下载");
            else parts.Add("可直接下载");
        }

        return string.Join(" · ", parts);
    }

    private async void RefreshCatalogMeta(CatalogMod mod, TextBlock target)
    {
        if (!mod.CanDownload) return;
        try
        {
            var info = await ModVersionService.GetAsync(mod);
            target.Text = CatalogMetaText(mod, info, loading: false);
        }
        catch (Exception ex)
        {
            Logger.Info($"读取 {mod.Name} 版本失败：{ex.Message}");
        }
    }

    private async Task RefreshVersionTextAsync(CatalogMod mod, TextBlock target)
    {
        try
        {
            var info = await ModVersionService.GetAsync(mod);
            target.Text = VersionSummary(mod, info);
        }
        catch (Exception ex)
        {
            Logger.Info($"读取 {mod.Name} 版本失败：{ex.Message}");
        }
    }

    private static string VersionSummary(CatalogMod mod, ModVersionInfo? info)
    {
        if (info == null) return "暂时读取不到版本信息，点「前往来源页下载」可查看最新版本";
        var parts = new List<string>();
        if (info.Version.Length > 0) parts.Add("最新版本 v" + info.Version);
        if (info.UpdatedAt != null) parts.Add("更新于 " + info.UpdatedAt.Value.ToString("yyyy-MM-dd"));
        if (info.DownloadUrl.Length > 0) parts.Add("支持直接下载");
        return parts.Count == 0 ? "版本号与更新时间以来源页为准" : string.Join(" · ", parts);
    }

    /// <summary>选择本地已下载的 MOD 文件，自动解压安装到该游戏的 MOD 目录。</summary>
    private async Task InstallLocalModAsync(CatalogMod mod,
        Action<string>? report = null, Action<bool>? setEnabled = null)
    {
        setEnabled?.Invoke(false);
        try
        {
            var initialDir = Directory.Exists(ConfigStore.DownloadDir)
                ? ConfigStore.DownloadDir
                : AppState.DataDir;

            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "选择已下载的 " + mod.Name + " 文件",
                Filter = "MOD 压缩包 (*.zip)|*.zip|MOD 文件 (*.dll;*.pak;*.exe)|*.dll;*.pak;*.exe|所有文件 (*.*)|*.*",
                InitialDirectory = initialDir
            };
            if (dialog.ShowDialog() != true)
            {
                report?.Invoke("");
                return;
            }

            var installDir = ModInstallService.GetInstallDir(mod.GameId);
            if (string.IsNullOrWhiteSpace(installDir) || !Directory.Exists(installDir))
            {
                var pick = new Microsoft.Win32.OpenFolderDialog
                {
                    Title = "选择 " + mod.Name + " 要安装到的 MOD 目录",
                    InitialDirectory = initialDir
                };
                if (pick.ShowDialog() != true)
                {
                    report?.Invoke("");
                    return;
                }

                installDir = pick.FolderName;
            }

            var confirm = MessageBox.Show(
                "把下面这个文件安装到：\n" + installDir +
                "\n\n文件：" + Path.GetFileName(dialog.FileName) +
                "\n\n压缩包会自动解压，同名文件会被覆盖。继续吗？",
                "安装本地 MOD", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.OK)
            {
                report?.Invoke("");
                return;
            }

            report?.Invoke("正在安装 ...");
            ConfigStore.SetGameModDir(mod.GameId, installDir);
            var count = await Task.Run(() => ModInstallService.Install(dialog.FileName, installDir));
            report?.Invoke($"已安装 {count} 个文件");
            AppState.SetStatus($"{mod.Name} 已安装到 {installDir}");
            Logger.Info($"本地 MOD 安装：{dialog.FileName} → {installDir}（{count} 个文件）");
            MessageBox.Show("安装完成，共写入 " + count + " 个文件。\n\n" + installDir,
                "安装完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            report?.Invoke("安装失败");
            AppState.SetStatus("本地 MOD 安装失败：" + ex.Message);
            Logger.Error($"本地 MOD 安装失败（{mod.Name}）：{ex.Message}");
            MessageBox.Show("安装失败：" + ex.Message, "安装失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            setEnabled?.Invoke(true);
        }
    }

    /// <summary>下载 MOD 文件；install 为 true 时解压安装到游戏 MOD 目录。</summary>
    private async Task DownloadCatalogModAsync(CatalogMod mod, bool install,
        Action<string> report, Action<bool> setEnabled, string? urlOverride = null)
    {
        if (!mod.CanDownload && string.IsNullOrWhiteSpace(urlOverride))
        {
            var hint = mod.Source == "Nexus Mods"
                ? "Nexus 免费账号不提供下载直链，只能在网页手动下载（Premium 会员才可直连）。"
                : "这个模组的来源站需要登录后才能下载文件。";
            var open = MessageBox.Show(
                hint + "\n\n是否现在打开来源页手动下载？",
                "无法直接下载", MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (open == MessageBoxResult.Yes) OpenUrl(mod.Url, mod.Name);
            return;
        }

        setEnabled(false);
        try
        {
            report("正在解析下载地址 ...");
            var url = urlOverride ?? await ModInstallService.ResolveUrlAsync(mod);
            if (string.IsNullOrWhiteSpace(url))
            {
                report("没有解析到公开下载地址");
                var hint = mod.Source == "Nexus Mods"
                    ? "Nexus 免费账号拿不到下载直链（官方只对 Premium 会员开放），即使填了 Nexus API Key 也只能在网页手动下载。"
                    : "没有从来源解析到公开下载地址，可能是站点调整了接口。";
                var open = MessageBox.Show(
                    hint + "\n\n是否打开来源页手动下载？",
                    "无法直接下载", MessageBoxButton.YesNo, MessageBoxImage.Information);
                if (open == MessageBoxResult.Yes) OpenUrl(mod.Url, mod.Name);
                return;
            }

            var fileName = ModInstallService.FileNameFor(url, mod);
            // 下载安装直接装进游戏 MOD 目录，不询问保存位置；普通下载才按设置询问
            var defaultDir = install
                ? ConfigStore.DownloadDir
                : DownloadPathService.Pick(Window.GetWindow(this));
            if (string.IsNullOrWhiteSpace(defaultDir))
            {
                report("");
                return;
            }

            Directory.CreateDirectory(defaultDir);

            var savePath = Path.Combine(defaultDir, fileName);
            if (File.Exists(savePath))
            {
                var stem = Path.GetFileNameWithoutExtension(fileName);
                var ext = Path.GetExtension(fileName);
                savePath = Path.Combine(defaultDir, stem + "_" + DateTime.Now.ToString("yyyyMMddHHmmss") + ext);
            }

            string? installDir = null;
            if (install)
            {
                installDir = ModInstallService.GetInstallDir(mod.GameId);
                if (string.IsNullOrWhiteSpace(installDir) || !Directory.Exists(installDir))
                {
                    var pick = new Microsoft.Win32.OpenFolderDialog
                    {
                        Title = "选择要安装到的 MOD 目录",
                        InitialDirectory = defaultDir
                    };
                    if (pick.ShowDialog() != true)
                    {
                        report("");
                        return;
                    }

                    installDir = pick.FolderName;
                }

                ConfigStore.SetGameModDir(mod.GameId, installDir);
            }

            var progress = new Progress<DownloadInfo>(info =>
                report(info.Total > 0
                    ? $"下载中 {info.Percent:F0}% · {info.SpeedText}"
                    : $"下载中 {VersionUtil.FormatSize(info.Received)} · {info.SpeedText}"));

            AppState.SetStatus($"正在下载 {mod.Name} ...");
            await Downloader.DownloadAsync(url, savePath, progress, default, requireZip: false);

            if (install && installDir != null)
            {
                var count = await Task.Run(() => ModInstallService.Install(savePath, installDir));
                report($"已安装 {count} 个文件");
                AppState.SetStatus($"{mod.Name} 已安装到 {installDir}");
                Logger.Info($"MOD 直接安装：{mod.Name} → {installDir}（{count} 个文件）");
                MessageBox.Show("安装完成，共写入 " + count + " 个文件。\n\n" + installDir,
                    "安装完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                report("已保存");
                AppState.SetStatus($"{mod.Name} 已保存到 {savePath}");
                Logger.Info($"MOD 下载完成：{mod.Name} → {savePath}");
                MessageBox.Show("文件已下载到：\n" + savePath,
                    "下载完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            report("下载失败");
            AppState.SetStatus("MOD 下载失败：" + ex.Message);
            Logger.Error($"MOD 下载失败（{mod.Name}）：{ex.Message}");
            MessageBox.Show("下载失败：" + ex.Message, "下载失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            setEnabled(true);
        }
    }

    private async Task ShowFactorioDetailAsync(FactorioModInfo mod)
    {
        if (_searchResults == null) return;

        _searchResults.Children.Clear();
        _searchResults.Children.Add(CreateBackButton(() =>
        {
            _mode = ResultMode.Factorio;
            RenderResults();
        }));

        var header = new Border
        {
            Style = (Style)FindResource("Card"),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 0, 0, 4)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = CreateRemoteIcon(mod.ThumbnailUrl, ColorFor(mod.Name), LetterOf(mod.Name, mod.Title), 58, 14);
        grid.Children.Add(icon);

        var body = new StackPanel { Margin = new Thickness(14, 0, 12, 0) };
        Grid.SetColumn(body, 1);

        var factorioTitleRow = new WrapPanel();
        CreateModTitle(factorioTitleRow, mod.Title, mod.Title, "SectionTitleText", 13);
        body.Children.Add(factorioTitleRow);
        body.Children.Add(new TextBlock
        {
            Text = $"{mod.Name} · 作者 {mod.Owner} · 来源 Factorio Mod Portal",
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(0, 4, 0, 0)
        });
        var category = FactorioCategoryName(mod.Category);
        if (category.Length > 0) body.Children.Add(CreateTagChips(new[] { category }));
        body.Children.Add(new TextBlock
        {
            Text = $"下载 {ModrinthClient.FormatCount(mod.Downloads)}" +
                   (mod.UpdatedAt > DateTime.MinValue ? $" · 更新 {ModrinthClient.FormatAgo(mod.UpdatedAt)}（{mod.UpdatedAt:yyyy-MM-dd}）" : ""),
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(0, 6, 0, 0)
        });
        grid.Children.Add(body);

        var open = new Button
        {
            Style = (Style)FindResource("SoftButton"),
            Content = "打开页面",
            Padding = new Thickness(12, 5, 12, 5),
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(open, "打开 " + mod.Title + " 官方页面");
        open.Click += (_, _) => OpenUrl(mod.PageUrl, mod.Title);
        Grid.SetColumn(open, 2);
        grid.Children.Add(open);

        header.Child = grid;
        _searchResults.Children.Add(header);
        _searchResults.Children.Add(CreateModDescriptionBlock(mod.Summary,
            () => ModDescriptionService.GetFullTextAsync(mod)));

        _searchResults.Children.Add(CreateSectionTitle("全部版本", 14));
        var panel = new StackPanel();
        _searchResults.Children.Add(panel);
        panel.Children.Add(CreateHint("正在读取版本 ..."));

        var full = mod;
        if (mod.Releases.Count <= 1)
        {
            var loaded = await FactorioClient.GetFullAsync(mod.Name);
            if (loaded != null) full = loaded;
        }

        panel.Children.Clear();
        var releases = full.Releases.OrderByDescending(release => release.ReleasedAt).Take(10).ToList();
        if (releases.Count == 0)
        {
            panel.Children.Add(CreateHint("暂时没有读取到版本信息，请打开官方页面查看。"));
        }
        else
        {
            foreach (var release in releases)
                panel.Children.Add(CreateFactorioReleaseRow(full, release));
            if (full.Releases.Count > 10)
                panel.Children.Add(CreateHint($"共 {full.Releases.Count} 个版本，这里只列出前 10 个。"));
        }

        panel.Children.Add(CreateHint("模组文件需要登录 Factorio 账号下载：点每行的「打开页面」在官方门户下载，或在游戏内「模组」界面直接安装。"));
    }

    private static string FactorioCategoryName(string category) => category.ToLowerInvariant() switch
    {
        "content" => "内容模组",
        "overhaul" => "大型改版",
        "utility" => "工具 / 辅助",
        "utilities" => "工具 / 辅助",
        "tweaks" => "玩法调整",
        "scenarios" => "场景",
        "modpacks" => "整合包",
        "internal" => "内置",
        "no-category" => "综合",
        _ => category
    };

    private Border CreateFactorioReleaseRow(FactorioModInfo mod, FactorioReleaseInfo release)
    {
        var card = new Border
        {
            Style = (Style)FindResource("FlatCard"),
            Padding = new Thickness(10),
            Margin = new Thickness(0, 0, 0, 6)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var badge = CreateBadge(release.Version);
        badge.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(badge);

        var info = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(info, 1);
        info.Children.Add(new TextBlock
        {
            Text = $"更新于 {DateText(release.ReleasedAt)}" +
                   (release.GameVersion.Length > 0 ? $" · 游戏版本 {release.GameVersion}" : ""),
            Style = (Style)FindResource("HintText"),
            TextWrapping = TextWrapping.Wrap
        });
        if (release.FileName.Length > 0)
            info.Children.Add(new TextBlock
            {
                Text = release.FileName,
                Style = (Style)FindResource("HintText"),
                Margin = new Thickness(0, 3, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        grid.Children.Add(info);

        var open = new Button
        {
            Style = (Style)FindResource("SoftButton"),
            Content = "打开页面",
            Padding = new Thickness(14, 4, 14, 4),
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(open, "打开 " + mod.Title + " " + release.Version + " 页面");
        open.Click += (_, _) => OpenUrl(mod.PageUrl, mod.Title);
        Grid.SetColumn(open, 2);
        grid.Children.Add(open);

        card.Child = grid;
        return card;
    }

    private Button CreateBackButton(Action onBack)
    {
        var back = new Button
        {
            Style = (Style)FindResource("GhostButton"),
            Content = "‹ 返回列表",
            Padding = new Thickness(2, 6, 12, 6),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 6)
        };
        AutomationProperties.SetName(back, "返回 MOD 列表");
        back.Click += (_, _) => onBack();
        return back;
    }

    private static string[] TagsFor(ModHit hit)
    {
        var loaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "fabric", "forge", "neoforge", "quilt", "client", "server"
        };

        return hit.Categories
            .Where(category => !loaders.Contains(category))
            .Select(ModrinthClient.CategoryName)
            .Where(name => name.Length > 0)
            .Distinct()
            .Take(6)
            .ToArray();
    }

    private WrapPanel CreateTagChips(IEnumerable<string> tags)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var tag in tags)
        {
            var chip = CreateBadge(tag);
            chip.Margin = new Thickness(0, 0, 6, 4);
            row.Children.Add(chip);
        }
        return row;
    }

    private static string LetterOf(string name, string fallback)
    {
        var text = name.Length > 0 ? name : fallback;
        return text.Length > 0 ? text[..1].ToUpperInvariant() : "M";
    }

    private static string DateText(DateTime date) =>
        date == DateTime.MinValue
            ? "时间未知"
            : $"{date:yyyy-MM-dd}（{ModrinthClient.FormatAgo(date)}）";

    private static void CopyText(string text)
    {
        try
        {
            Clipboard.SetText(text);
            AppState.SetStatus($"已复制：{text}");
        }
        catch (Exception ex)
        {
            Logger.Error("复制失败：" + ex.Message);
        }
    }

    private Border CreateModVersionRow(ModHit hit, ModVersion version,
        IReadOnlyDictionary<string, string> dependencyTitles, bool isLatest)
    {
        var file = version.Primary;

        var card = new Border
        {
            Style = (Style)FindResource("FlatCard"),
            Padding = new Thickness(10),
            Margin = new Thickness(0, 0, 0, 6)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var number = CreateBadge(version.Number);
        var badges = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        badges.Children.Add(number);
        if (isLatest)
        {
            var latest = CreateBadge("最新");
            latest.Margin = new Thickness(0, 4, 0, 0);
            latest.HorizontalAlignment = HorizontalAlignment.Center;
            badges.Children.Add(latest);
        }
        grid.Children.Add(badges);

        var info = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(info, 1);

        var meta = new TextBlock
        {
            Text = $"{(version.Loaders.Length > 0 ? string.Join(" / ", version.Loaders) : "通用")} · " +
                   $"{JoinVersionList(version.GameVersions)} · 更新于 {DateText(version.Published)}",
            Style = (Style)FindResource("HintText"),
            TextWrapping = TextWrapping.Wrap
        };
        info.Children.Add(meta);

        if (file != null)
        {
            info.Children.Add(new TextBlock
            {
                Text = $"{file.FileName} · {VersionUtil.FormatSize(file.Size)}",
                Style = (Style)FindResource("HintText"),
                Margin = new Thickness(0, 3, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }

        var dependencies = BuildDependencyText(version, dependencyTitles);
        var dependencyLine = new TextBlock
        {
            Text = dependencies,
            FontSize = 11,
            Margin = new Thickness(0, 3, 0, 0),
            TextWrapping = TextWrapping.Wrap,
            ToolTip = dependencies
        };
        dependencyLine.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        info.Children.Add(dependencyLine);

        grid.Children.Add(info);

        var actions = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(actions, 2);

        var button = new Button
        {
            Style = (Style)FindResource("SoftButton"),
            Content = file != null ? "下载" : "打开页面",
            Padding = new Thickness(14, 4, 14, 4),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        AutomationProperties.SetName(button, (file != null ? "下载 " : "打开 ") + hit.Title + " " + version.Number);

        var state = new TextBlock
        {
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(0, 3, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 180
        };

        button.Click += async (_, _) =>
        {
            if (!button.IsEnabled) return;
            if (file == null)
            {
                OpenModPage(hit);
                return;
            }

            await DownloadModFileAsync(hit, version, file, button, state);
        };

        actions.Children.Add(button);
        actions.Children.Add(state);
        grid.Children.Add(actions);

        card.Child = grid;
        return card;
    }

    private async Task DownloadModFileAsync(ModHit hit, ModVersion version, ModFile file, Button button, TextBlock status)
    {
        var dir = DownloadPathService.Pick(Window.GetWindow(this));
        if (dir == null) return;
        var target = Path.Combine(dir, file.FileName);

        button.IsEnabled = false;
        status.Text = "下载中 ...";

        var progress = new Progress<DownloadInfo>(info =>
        {
            status.Text = info.Total > 0
                ? $"{info.Percent:F0}% · {info.SpeedText}"
                : $"{VersionUtil.FormatSize(info.Received)} · {info.SpeedText}";
        });

        try
        {
            Directory.CreateDirectory(dir);
            await Downloader.DownloadAsync(file.Url, target, progress, default, false);
            status.Text = "已下载";
            status.ToolTip = target;
            AppState.SetStatus($"MOD 已下载到 {target}");
            Logger.Info($"MOD 下载完成：{target}");

            ModDownloadStore.Upsert(new ModDownloadRecord
            {
                ProjectId = hit.Id,
                Slug = hit.Slug,
                Title = hit.Title,
                VersionNumber = version.Number,
                FileName = file.FileName,
                DownloadTime = DateTime.Now,
                GameVersions = version.GameVersions,
                Loaders = version.Loaders
            });
            RenderDownloadedRecords(null);
        }
        catch (Exception ex)
        {
            status.Text = "失败";
            status.ToolTip = ex.Message;
            AppState.SetStatus("MOD 下载失败：" + ex.Message);
            Logger.Error($"MOD 下载失败（{file.FileName}）：{ex.Message}");
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private static string BuildDependencyText(ModVersion version,
        IReadOnlyDictionary<string, string> dependencyTitles)
    {
        if (version.Dependencies.Count == 0) return "前置：无";

        var parts = new List<string>();
        foreach (var dependency in version.Dependencies)
        {
            var name = dependency.ProjectId.Length > 0 && dependencyTitles.TryGetValue(dependency.ProjectId, out var title)
                ? title
                : dependency.FileName.Length > 0
                    ? dependency.FileName
                    : dependency.ProjectId.Length > 0 ? "项目 " + dependency.ProjectId : "未知前置";
            var label = dependency.Type switch
            {
                "required" => "必需",
                "optional" => "可选",
                "incompatible" => "不兼容",
                "embedded" => "已内置",
                _ => ""
            };
            parts.Add(label.Length > 0 ? $"{name}（{label}）" : name);
        }

        return "前置：" + string.Join("、", parts);
    }

    private void RenderDownloadedRecords(IReadOnlyDictionary<string, ModVersion?>? latestVersions)
    {
        if (_downloadedPanel == null) return;
        _downloadedPanel.Children.Clear();

        var records = ModDownloadStore.Load()
            .OrderByDescending(record => record.DownloadTime)
            .ToList();

        if (records.Count == 0)
        {
            _downloadedPanel.Children.Add(CreateHint("还没有通过工具箱下载过 MOD，下载后会出现在这里。"));
            return;
        }

        foreach (var record in records)
        {
            var card = new Border
            {
                Style = (Style)FindResource("FlatCard"),
                Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 0, 6)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock
            {
                Text = record.Title,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold
            });
            titleRow.Children.Add(new TextBlock
            {
                Text = "v" + record.VersionNumber,
                Style = (Style)FindResource("HintText"),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Bottom
            });
            info.Children.Add(titleRow);

            var detail = new TextBlock
            {
                Text = $"{record.FileName} · {record.DownloadTime:yyyy-MM-dd HH:mm}",
                Style = (Style)FindResource("HintText"),
                Margin = new Thickness(0, 3, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            info.Children.Add(detail);
            grid.Children.Add(info);

            var actions = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(actions, 1);

            if (latestVersions != null)
            {
                var state = new TextBlock
                {
                    Style = (Style)FindResource("HintText"),
                    HorizontalAlignment = HorizontalAlignment.Right
                };
                actions.Children.Add(state);

                if (latestVersions.TryGetValue(record.ProjectId, out var latest) && latest != null)
                {
                    if (latest.Number == record.VersionNumber)
                    {
                        state.Text = "已是最新版本";
                        state.SetResourceReference(TextBlock.ForegroundProperty, "SuccessBrush");
                    }
                    else
                    {
                        state.Text = "可更新到 v" + latest.Number;
                        state.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");

                        var update = new Button
                        {
                            Style = (Style)FindResource("SoftButton"),
                            Content = "下载新版本",
                            Padding = new Thickness(12, 4, 12, 4),
                            Margin = new Thickness(0, 4, 0, 0),
                            HorizontalAlignment = HorizontalAlignment.Right
                        };
                        var latestPrimary = latest.Primary;
                        if (latestPrimary != null)
                        {
                            update.Click += async (_, _) =>
                            {
                                if (!update.IsEnabled) return;
                                await DownloadModFileAsync(
                                    new ModHit
                                    {
                                        Id = record.ProjectId,
                                        Slug = record.Slug,
                                        Title = record.Title,
                                        Description = ""
                                    },
                                    latest, latestPrimary, update, state);
                            };
                            actions.Children.Add(update);
                        }
                    }
                }
                else
                {
                    state.Text = "读取版本失败";
                    state.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
                }
            }

            grid.Children.Add(actions);
            card.Child = grid;
            _downloadedPanel.Children.Add(card);
        }
    }

    private async Task CheckUpdatesAsync()
    {
        if (_downloadedPanel == null) return;

        var records = ModDownloadStore.Load();
        if (records.Count == 0)
        {
            RenderDownloadedRecords(null);
            return;
        }

        AppState.SetStatus("正在检查已下载 MOD 的更新...");

        var latest = new Dictionary<string, ModVersion?>();
        foreach (var record in records)
        {
            try
            {
                var versions = await ModrinthClient.GetVersionsAsync(record.ProjectId);
                var match = versions
                    .Where(version => record.GameVersions.Length == 0
                                      || version.GameVersions.Intersect(record.GameVersions, StringComparer.OrdinalIgnoreCase).Any())
                    .Where(version => record.Loaders.Length == 0
                                      || version.Loaders.Intersect(record.Loaders, StringComparer.OrdinalIgnoreCase).Any())
                    .OrderByDescending(version => version.Published)
                    .FirstOrDefault()
                    ?? versions.OrderByDescending(version => version.Published).FirstOrDefault();
                latest[record.ProjectId] = match;
            }
            catch
            {
                latest[record.ProjectId] = null;
            }
        }

        RenderDownloadedRecords(latest);

        var updatable = records.Count(record =>
            latest.TryGetValue(record.ProjectId, out var match) && match != null && match.Number != record.VersionNumber);
        AppState.SetStatus($"检查完成：{records.Count} 个已下载 MOD，{updatable} 个可更新");
    }

    private static string JoinLoaders(ModHit hit)
    {
        var loaders = hit.Categories
            .Where(category => category is "fabric" or "forge" or "neoforge" or "quilt")
            .Select(category => category == "neoforge" ? "NeoForge"
                : category == "fabric" ? "Fabric"
                : category == "quilt" ? "Quilt" : "Forge")
            .Distinct()
            .ToArray();
        return loaders.Length > 0 ? string.Join(" / ", loaders) : "通用";
    }

    private static string JoinVersions(ModHit hit)
    {
        if (hit.Versions.Length == 0) return "版本未知";
        if (hit.Versions.Length == 1) return hit.Versions[0];
        return $"{hit.Versions[0]} ~ {hit.Versions[^1]}";
    }

    private static string JoinVersionList(string[] versions)
    {
        if (versions.Length == 0) return "版本未知";
        if (versions.Length <= 3) return string.Join(" / ", versions);
        return string.Join(" / ", versions.Take(3)) + " 等";
    }

    private static string TypeValue(ComboBox? combo) => combo?.SelectedIndex switch
    {
        1 => "mod",
        2 => "resourcepack",
        3 => "shader",
        4 => "modpack",
        _ => ""
    };

    private static string LoaderValue(ComboBox? combo) => combo?.SelectedIndex switch
    {
        1 => "fabric",
        2 => "forge",
        3 => "neoforge",
        4 => "quilt",
        _ => ""
    };

    private static string CategoryValue(ComboBox? combo)
        => combo?.SelectedItem is ComboBoxItem item && item.Tag is string value ? value : "";

    private static string VersionValue(ComboBox? combo)
        => combo == null || combo.SelectedIndex <= 0 ? "" : combo.SelectedItem as string ?? "";

    private static string ColorFor(string text)
    {
        string[] colors = { "#59B34C", "#4A90D9", "#F2994A", "#7C6CFF", "#4FC3D9", "#CE422B", "#C9A227", "#6FBF5A" };
        var hash = 0;
        foreach (var ch in text) hash = (hash * 31 + ch) & 0x7FFFFFFF;
        return colors[hash % colors.Length];
    }

    private void OpenModPage(ModHit hit)
    {
        var type = hit.ProjectType switch
        {
            "resourcepack" => "resourcepack",
            "shader" => "shader",
            "modpack" => "modpack",
            _ => "mod"
        };
        OpenUrl($"https://modrinth.com/{type}/{hit.Slug}", hit.Title);
    }

    private void ResetSearch()
    {
        if (_searchInput != null) _searchInput.Text = "";
        if (_sourceCombo != null) _sourceCombo.SelectedIndex = 0;
        if (_typeCombo != null) _typeCombo.SelectedIndex = 0;
        if (_categoryCombo != null) _categoryCombo.SelectedIndex = 0;
        if (_loaderCombo != null) _loaderCombo.SelectedIndex = 0;
        if (_versionCombo != null) _versionCombo.SelectedIndex = 0;
        if (_searchResults != null) _searchResults.Children.Clear();
        if (_searchStatus != null) _searchStatus.Text = "正在重新加载热门 MOD ...";
        _page = 1;
        _total = 0;
        _hasMore = false;
        _activeCategory = null;
        ResetCategoryChips();
        if (_pageBar != null)
        {
            _pageBar.Children.Clear();
            _pageBar.Visibility = Visibility.Collapsed;
        }

        if (_currentGame != null)
            _ = LoadInitialAsync(_currentGame, _currentGame.Id == "factorio");
    }

    // ---------- 通用 ----------

    private Border CreateIcon(string colorHex, string glyph, double size, double radius)
    {
        var icon = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(radius),
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colorHex)),
            VerticalAlignment = VerticalAlignment.Top
        };
        icon.Child = new TextBlock
        {
            Text = glyph,
            Foreground = Brushes.White,
            FontSize = size >= 48 ? 16 : 14,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        return icon;
    }

    /// <summary>远程图标：有图片地址时异步加载，加载失败或没有地址时回退到字母图标。</summary>
    private FrameworkElement CreateRemoteIcon(string url, string colorHex, string glyph, double size, double radius)
    {
        var grid = new Grid
        {
            Width = size,
            Height = size,
            VerticalAlignment = VerticalAlignment.Top,
            Clip = new RectangleGeometry(new Rect(0, 0, size, size), radius, radius)
        };

        grid.Children.Add(new Border
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colorHex))
        });

        grid.Children.Add(new TextBlock
        {
            Text = glyph,
            Foreground = Brushes.White,
            FontSize = Math.Max(12, size * 0.32),
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        });

        if (!string.IsNullOrWhiteSpace(url))
        {
            try
            {
                var image = new Image
                {
                    Width = size,
                    Height = size,
                    Stretch = Stretch.UniformToFill
                };

                image.ImageFailed += (_, _) => image.Visibility = Visibility.Collapsed;

                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(url, UriKind.Absolute);
                bitmap.DecodePixelWidth = 128;
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bitmap.EndInit();
                image.Source = bitmap;
                grid.Children.Add(image);
            }
            catch
            {
                // 图标加载失败时保留字母底板，不影响卡片显示。
            }
        }

        return grid;
    }

    private TextBlock CreateSectionTitle(string text, double topMargin)
    {
        var title = new TextBlock
        {
            Text = text,
            Style = (Style)FindResource("SectionTitleText"),
            Margin = new Thickness(0, topMargin, 0, 0)
        };
        return title;
    }

    private TextBlock CreateHint(string text)
    {
        var hint = new TextBlock
        {
            Text = text,
            Style = (Style)FindResource("HintText"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 5, 0, 0)
        };
        return hint;
    }

    private Border CreateBadge(string text)
    {
        var label = new TextBlock { Text = text, FontSize = 10 };
        label.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
        return new Border { Style = (Style)FindResource("Badge"), Child = label };
    }

    /// <summary>
    /// MOD 介绍区块：先显示来源站摘要，再异步读取完整原文并翻译成中文，
    /// 顶部可以随时在「中文 / 原文」之间切换。
    /// </summary>
    private FrameworkElement CreateModDescriptionBlock(string fallback, Func<Task<string>> loadOriginal)
    {
        var section = new StackPanel { Margin = new Thickness(2, 10, 0, 0) };

        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        head.Children.Add(new TextBlock
        {
            Text = "MOD 介绍",
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        });

        var tabs = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var group = "moddesc-" + Guid.NewGuid().ToString("N");
        var chineseTab = new RadioButton
        {
            Style = (Style)FindResource("FilterChip"),
            Content = "中文",
            GroupName = group,
            IsChecked = _showChinese,
            Margin = new Thickness(0, 0, 6, 4),
            Visibility = Visibility.Collapsed
        };
        AutomationProperties.SetName(chineseTab, "查看中文介绍");
        var originalTab = new RadioButton
        {
            Style = (Style)FindResource("FilterChip"),
            Content = "原文",
            GroupName = group,
            IsChecked = !_showChinese,
            Margin = new Thickness(0, 0, 0, 4),
            Visibility = Visibility.Collapsed
        };
        AutomationProperties.SetName(originalTab, "查看原文介绍");
        tabs.Children.Add(chineseTab);
        tabs.Children.Add(originalTab);
        Grid.SetColumn(tabs, 1);
        head.Children.Add(tabs);
        section.Children.Add(head);

        var text = new TextBlock
        {
            Text = fallback,
            Style = (Style)FindResource("CaptionText"),
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20,
            Margin = new Thickness(0, 6, 0, 0)
        };
        section.Children.Add(text);

        var hint = new TextBlock
        {
            Style = (Style)FindResource("HintText"),
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed
        };
        section.Children.Add(hint);

        var original = "";
        var chinese = "";
        var showOriginal = !_showChinese;
        var translationRequested = false;

        void Render()
        {
            text.Text = showOriginal || chinese.Length == 0 ? original : chinese;
        }

        async Task TranslateAsync()
        {
            if (translationRequested || original.Length == 0) return;
            translationRequested = true;

            try
            {
                text.Text = "正在把原文翻译成中文 ...";
                chinese = await ModTranslator.TranslateDocumentAsync(original);
                if (chinese.Length == 0)
                {
                    chinese = "";
                    showOriginal = true;
                    originalTab.IsChecked = true;
                    hint.Text = "在线翻译暂时不可用，先显示原文；稍后重新打开这个 MOD 会再试一次。";
                }
                else
                {
                    hint.Text = "中文为机器翻译，点上方「原文」可以对照查看原版说明。";
                }
            }
            catch (Exception ex)
            {
                Logger.Info("翻译 MOD 介绍失败：" + ex.Message);
                chinese = "";
                showOriginal = true;
                originalTab.IsChecked = true;
                hint.Text = "在线翻译暂时不可用，先显示原文；可以点来源按钮去官方页面查看。";
            }

            hint.Visibility = Visibility.Visible;
            Render();
        }

        chineseTab.Checked += async (_, _) =>
        {
            showOriginal = false;
            if (original.Length == 0) return;
            if (chinese.Length == 0 && ModTranslator.NeedsTranslation(original))
            {
                await TranslateAsync();
                return;
            }
            if (chinese.Length == 0) chinese = original;
            Render();
        };
        originalTab.Checked += (_, _) =>
        {
            showOriginal = true;
            if (original.Length > 0) Render();
        };

        _ = LoadAsync();
        return section;

        async Task LoadAsync()
        {
            try
            {
                var loaded = await loadOriginal();
                var trimmedFallback = fallback.Trim();
                var hasDetail = loaded.Length > 0 &&
                                !string.Equals(loaded, trimmedFallback, StringComparison.Ordinal);

                // 详情页没有更完整的介绍时，就把列表摘要当作原文，仍然可以翻译 / 对照
                original = hasDetail ? loaded : trimmedFallback;
                if (original.Length == 0)
                {
                    hint.Text = "来源站没有提供更详细的介绍，上面显示的是列表里的摘要。";
                    hint.Visibility = Visibility.Visible;
                    return;
                }

                if (!ModTranslator.NeedsTranslation(original))
                {
                    chinese = original;
                    hint.Text = hasDetail
                        ? "来源站提供的介绍本身就是中文。"
                        : "来源站没有提供更详细的介绍，上面显示的是列表里的摘要。";
                    hint.Visibility = Visibility.Visible;
                    Render();
                    return;
                }

                chineseTab.Visibility = Visibility.Visible;
                originalTab.Visibility = Visibility.Visible;

                if (_showChinese)
                {
                    await TranslateAsync();
                }
                else
                {
                    showOriginal = true;
                    hint.Text = "当前显示原文；点上方「中文」会在线翻译这段介绍。";
                    hint.Visibility = Visibility.Visible;
                    Render();
                }
            }
            catch (Exception ex)
            {
                Logger.Info("加载 MOD 介绍失败：" + ex.Message);
                if (original.Length > 0) text.Text = original;
                else hint.Text = "读取 MOD 介绍失败，可以点来源按钮去官方页面查看。";
                hint.Visibility = Visibility.Visible;
            }
        }
    }

    private void Site_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not string url || string.IsNullOrEmpty(url)) return;
        OpenUrl(url, url);
    }

    private void OpenDownloadFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(ModDownloadDir);

    private static void OpenUrl(string url, string name)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            AppState.SetStatus($"正在打开 {name}");
            Logger.Info($"打开 {name}：{url}");
        }
        catch (Exception ex)
        {
            Logger.Error($"打开 {name} 失败：{ex.Message}");
        }
    }

    private static void OpenFolder(string path)
    {
        try
        {
            if (!Directory.Exists(path)) Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            AppState.SetStatus("已打开 MOD 下载目录");
        }
        catch (Exception ex)
        {
            Logger.Error($"打开目录失败：{ex.Message}");
        }
    }
}

/// <summary>游戏专区卡片的绑定数据（封面为已解码的图片）。</summary>
public sealed class GameCardItem : INotifyPropertyChanged
{
    private ImageSource? _cover;
    private Brush _coverBrush;

    public GameCardItem(GameModZone game)
    {
        Game = game;
        _cover = ModAssets.Load(game.CoverAsset);
        _coverBrush = (Brush?)ModAssets.CreateBrush(game.CoverAsset)
                      ?? new SolidColorBrush((Color)ColorConverter.ConvertFromString(game.ColorHex));
    }

    public GameModZone Game { get; }
    public ImageSource? Cover => _cover;
    public Brush CoverBrush => _coverBrush;
    public string Id => Game.Id;
    public string Name => Game.Name;
    public string EnterName => "进入 " + Name + " 专区";
    public string Subtitle => Game.Subtitle;
    public string Glyph => Game.Glyph;
    public Visibility GlyphVisibility => _cover == null ? Visibility.Visible : Visibility.Collapsed;
    public IReadOnlyList<string> Tags => Game.Tags;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>后台下载完封面后替换色块，并隐藏字母底板。</summary>
    public void SetCover(ImageBrush brush)
    {
        _cover = brush.ImageSource;
        _coverBrush = brush;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CoverBrush)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GlyphVisibility)));
    }
}
