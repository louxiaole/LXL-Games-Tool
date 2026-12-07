using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LXLGameToolbox.Core;
using LXLGameToolbox.UI;

namespace LXLGameToolbox.UI.Pages;

/// <summary>左侧导航「我的游戏」：自动识别本机游戏，按游戏管理 MOD 目录与已安装 MOD。</summary>
public partial class MyGamesPage : UserControl
{
    private readonly List<InstalledGame> _games = new();
    private InstalledGame? _current;
    private StackPanel? _modsList;
    private TextBlock? _modsCount;
    private WrapPanel? _cardsHost;
    private TextBox? _gameFilter;
    private ToggleButton? _modOnly;
    private readonly Dictionary<string, Border> _coverLayers = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> _coverJobs = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>游戏 Id → Steam 商店里的中文名。</summary>
    private readonly Dictionary<string, string> _displayNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TextBlock> _nameLabels = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TextBlock> _englishLabels = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TextBlock> _genreLabels = new(StringComparer.OrdinalIgnoreCase);
    private TextBlock? _detailTitle;
    private TextBlock? _detailGenres;
    private TextBlock? _detailEnglish;
    private TextBlock? _introTarget;

    public MyGamesPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_games.Count > 0) return;
        await ScanAsync();
    }

    private async Task ScanAsync()
    {
        GamePanel.Children.Clear();
        GamePanel.Children.Add(new TextBlock
        {
            Text = "正在扫描本机已安装的游戏 ...",
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(2, 10, 0, 0)
        });

        List<InstalledGame> games;
        try
        {
            games = await Task.Run(InstalledGameScanner.Scan);
        }
        catch (Exception ex)
        {
            Logger.Info("扫描已安装游戏失败：" + ex.Message);
            games = new List<InstalledGame>();
        }

        _games.Clear();
        _games.AddRange(games);
        AppState.SetStatus($"已识别 {_games.Count} 个已安装游戏");
        BuildHome();
    }

    private void BuildHome()
    {
        _current = null;
        GamePanel.Children.Clear();

        var header = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var info = new StackPanel();
        var count = new TextBlock
        {
            Text = _games.Count > 0 ? $"已识别 {_games.Count} 个游戏" : "没有识别到已安装的游戏",
            Style = (Style)FindResource("SectionTitleText")
        };
        info.Children.Add(count);
        info.Children.Add(new TextBlock
        {
            Text = _games.Count > 0
                ? "点卡片进入该游戏的 MOD 管理页，可以设置 MOD 目录、查看已安装的 MOD、启动游戏。"
                : "目前支持识别 Steam / Epic / GOG 安装的游戏；如果游戏装在其他位置，可以先在对应游戏的 MOD 专区里使用内置榜单。",
            Style = (Style)FindResource("HintText"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0)
        });

        var scan = new Button
        {
            Style = (Style)FindResource("OutlineButton"),
            Content = "重新扫描",
            Padding = new Thickness(14, 7, 14, 7),
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(scan, "重新扫描已安装游戏");
        scan.Click += async (_, _) => await ScanAsync();
        Grid.SetColumn(scan, 1);

        header.Children.Add(info);
        header.Children.Add(scan);
        GamePanel.Children.Add(header);

        if (_games.Count == 0)
        {
            GamePanel.Children.Add(new Border
            {
                Style = (Style)FindResource("Card"),
                Padding = new Thickness(18),
                Margin = new Thickness(0, 14, 0, 0),
                Child = new TextBlock
                {
                    Text = "没有找到游戏。可能是游戏装在其它启动器（如 Ubisoft / EA / Xbox）里，或 Steam 库目录被移动过。",
                    Style = (Style)FindResource("HintText"),
                    TextWrapping = TextWrapping.Wrap
                }
            });
            return;
        }

        // 游戏数量可能很多，提供一个按名称 / 路径过滤的搜索框，以及只看支持 MOD 的筛选
        var filterRow = new Grid { Margin = new Thickness(0, 14, 0, 2) };
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var filterBox = new StackPanel { Orientation = Orientation.Horizontal };

        _gameFilter = new TextBox
        {
            Style = (Style)FindResource("PclTextBox"),
            Width = 300,
            HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "输入游戏名或安装路径过滤"
        };
        AutomationProperties.SetName(_gameFilter, "搜索已安装游戏");
        _gameFilter.TextChanged += (_, _) => FillGameCards();
        filterBox.Children.Add(_gameFilter);

        _modOnly = new ToggleButton
        {
            Content = "只看支持 MOD 的游戏",
            Style = (Style)FindResource("FilterToggle"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(14, 0, 0, 0),
            Cursor = Cursors.Hand
        };
        AutomationProperties.SetName(_modOnly, "只看支持 MOD 的游戏");
        _modOnly.Checked += (_, _) => FillGameCards();
        _modOnly.Unchecked += (_, _) => FillGameCards();
        filterBox.Children.Add(_modOnly);
        filterRow.Children.Add(filterBox);

        var moddable = _games.Count(IsModdable);
        var filterHint = new TextBlock
        {
            Text = $"其中 {moddable} 个支持 MOD · 点卡片进入该游戏的管理页",
            Style = (Style)FindResource("HintText"),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(12, 0, 0, 0)
        };
        Grid.SetColumn(filterHint, 1);
        filterRow.Children.Add(filterHint);
        GamePanel.Children.Add(filterRow);

        _cardsHost = new WrapPanel();
        GamePanel.Children.Add(_cardsHost);
        FillGameCards();
    }

    private void FillGameCards()
    {
        if (_cardsHost == null) return;
        _cardsHost.Children.Clear();
        _coverLayers.Clear();
        _nameLabels.Clear();
        _englishLabels.Clear();
        _genreLabels.Clear();

        // 先套用已缓存的中文名，这样搜索框输入中文也能命中
        foreach (var game in _games) ApplyCachedDetails(game);

        var key = _gameFilter?.Text?.Trim() ?? "";
        var onlyModdable = _modOnly?.IsChecked == true;

        var games = _games
            .Where(game => !onlyModdable || IsModdable(game))
            .Where(game =>
                key.Length == 0 ||
                DisplayName(game).Contains(key, StringComparison.OrdinalIgnoreCase) ||
                game.Name.Contains(key, StringComparison.OrdinalIgnoreCase) ||
                game.InstallPath.Contains(key, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (games.Count == 0)
        {
            _cardsHost.Children.Add(new TextBlock
            {
                Text = onlyModdable ? "没有匹配的游戏。取消「只看支持 MOD 的游戏」试试。" : "没有匹配的游戏，换个关键词试试。",
                Style = (Style)FindResource("HintText"),
                Margin = new Thickness(2, 10, 0, 0)
            });
            return;
        }

        foreach (var game in games)
            _cardsHost.Children.Add(CreateGameTile(game));

        _ = StartCoverDownloads(games);
        _ = StartSteamDetailsAsync(games);
    }

    private string DisplayName(InstalledGame game)
    {
        if (_displayNames.TryGetValue(game.Id, out var name) && name.Length > 0) return name;

        // 商店读不到中文名时（Epic / GOG 游戏、国区不可见的 Steam 游戏）用内置译名兜底
        var chinese = SteamGameDetails.ChineseNameFor(game.Name);
        return chinese.Length > 0 ? chinese : game.Name;
    }

    private void ApplyCachedDetails(InstalledGame game)
    {
        if (game.Source != "Steam" || string.IsNullOrEmpty(game.AppId)) return;
        var details = SteamGameDetails.Local(game.AppId);
        if (details == null || details.Name.Length == 0) return;
        _displayNames[game.Id] = details.Name;
    }

    /// <summary>批量补齐 Steam 中文名；新拿到中文名的同时顺带下载官方封面，弥补缺失的图标。</summary>
    private async Task StartSteamDetailsAsync(IReadOnlyList<InstalledGame> games)
    {
        var steam = games
            .Where(game => game.Source == "Steam" && !string.IsNullOrEmpty(game.AppId))
            .ToList();
        if (steam.Count == 0) return;

        ApplyDetails(steam);

        var missing = steam
            .Where(game => SteamGameDetails.NeedsRefresh(game.AppId))
            .Select(game => game.AppId)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (missing.Count == 0) return;

        IReadOnlyList<(string AppId, SteamGameInfoEntry Details)> fetched;
        try
        {
            // 每拿到一款游戏的信息就立即刷新对应的卡片，不用等 150 款全部读完
            fetched = await SteamGameDetails.FetchAsync(missing, (appId, details) =>
            {
                var game = steam.FirstOrDefault(item =>
                    string.Equals(item.AppId, appId, StringComparison.OrdinalIgnoreCase));
                if (game == null) return;
                Application.Current.Dispatcher.Invoke(() => ApplyOne(game, details));
            });
        }
        catch (Exception ex)
        {
            Logger.Info("读取 Steam 游戏中文名失败：" + ex.Message);
            return;
        }

        ApplyDetails(steam);
        if (fetched.Count > 0) _ = StartCoverDownloads(games);
    }

    private void ApplyDetails(IReadOnlyList<InstalledGame> games)
    {
        foreach (var game in games)
        {
            var details = SteamGameDetails.Local(game.AppId);
            if (details != null) ApplyOne(game, details);
        }
    }

    private void ApplyOne(InstalledGame game, SteamGameInfoEntry details)
    {
        if (details.Name.Length == 0) return;

        _displayNames[game.Id] = details.Name;
        if (_nameLabels.TryGetValue(game.Id, out var label)) label.Text = details.Name;
        if (_current == game && _detailTitle != null) _detailTitle.Text = details.Name;

        if (_englishLabels.TryGetValue(game.Id, out var cardEnglish))
        {
            var english = game.Name.Trim();
            cardEnglish.Visibility = english.Length > 0 &&
                                     !string.Equals(english, details.Name, StringComparison.OrdinalIgnoreCase)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        // 拿到中文名后，确认英文原名与中文名不同才显示
        if (_current == game && _detailEnglish != null && !SteamGameDetails.HasChinese(game.Name))
        {
            var english = game.Name.Trim();
            _detailEnglish.Visibility = english.Length > 0 &&
                                        !string.Equals(english, details.Name, StringComparison.OrdinalIgnoreCase)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        if (_genreLabels.TryGetValue(game.Id, out var genreLabel))
        {
            genreLabel.Text = details.Genres;
            genreLabel.Visibility = details.Genres.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        if (_current == game && _detailGenres != null)
        {
            _detailGenres.Text = details.Genres;
            _detailGenres.Visibility = details.Genres.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        if (_current == game && _introTarget != null && details.Description.Length > 0)
            _introTarget.Text = details.Description;
    }

    private static string GenreText(InstalledGame game)
    {
        if (game.Source != "Steam" || string.IsNullOrEmpty(game.AppId)) return "";
        return SteamGameDetails.Local(game.AppId)?.Genres ?? "";
    }

    private static string CoverUrlFor(InstalledGame game)
    {
        if (!string.IsNullOrWhiteSpace(game.CoverUrl)) return game.CoverUrl;
        if (game.Source != "Steam" || string.IsNullOrEmpty(game.AppId)) return "";
        return SteamGameDetails.Local(game.AppId)?.HeaderUrl ?? "";
    }

    /// <summary>最多同时下载 6 张封面，下载完成后把卡片封面换成缓存图。</summary>
    private async Task StartCoverDownloads(IReadOnlyList<InstalledGame> games)
    {
        var pending = new List<(InstalledGame Game, string Url)>();
        foreach (var game in games)
        {
            if (string.IsNullOrEmpty(game.AppId)) continue;
            if (GameCoverCache.LocalPath(game.AppId) != null) continue;

            var url = CoverUrlFor(game);
            if (string.IsNullOrEmpty(url)) continue;
            if (!_coverJobs.TryAdd(game.Id, 0)) continue;
            pending.Add((game, url));
        }

        if (pending.Count == 0) return;

        using var gate = new SemaphoreSlim(6);
        var failures = 0;

        var tasks = pending.Select(async item =>
        {
            var game = item.Game;
            // 网络完全访问不到 CDN 时，连续失败几次就停止，避免拖慢界面
            if (Volatile.Read(ref failures) >= 5)
            {
                _coverJobs.TryRemove(game.Id, out _);
                return;
            }

            await gate.WaitAsync();
            try
            {
                var ok = await GameCoverCache.DownloadAsync(game.AppId, item.Url);
                if (!ok)
                {
                    Interlocked.Increment(ref failures);
                    return;
                }

                var path = GameCoverCache.LocalPath(game.AppId);
                if (path == null) return;
                Application.Current.Dispatcher.Invoke(() => ApplyCover(game.Id, path));
            }
            catch (Exception ex)
            {
                Logger.Info($"加载游戏封面失败 {game.Name}：{ex.Message}");
            }
            finally
            {
                gate.Release();
                _coverJobs.TryRemove(game.Id, out _);
            }
        }).ToList();

        await Task.WhenAll(tasks);
    }

    private void ApplyCover(string gameId, string file)
    {
        if (!_coverLayers.TryGetValue(gameId, out var layer)) return;
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(file, UriKind.Absolute);
            bitmap.DecodePixelWidth = 320;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bitmap.EndInit();
            layer.Background = new ImageBrush(bitmap) { Stretch = Stretch.UniformToFill };
            layer.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            Logger.Info($"显示游戏封面失败 {gameId}：{ex.Message}");
        }
    }

    /// <summary>有内置 MOD 专区，或本机已经存在 BepInEx / Mods 目录的游戏都算支持 MOD。</summary>
    private static bool IsModdable(InstalledGame game) =>
        !string.IsNullOrEmpty(game.GameZoneId) ||
        (!string.IsNullOrEmpty(game.SuggestedModsPath) && Directory.Exists(game.SuggestedModsPath));

    /// <summary>与 MOD 专区一致的游戏卡片：封面 + 名称 + 路径 + 标签，整卡点击进入管理页。</summary>
    private Button CreateGameTile(InstalledGame game)
    {
        var name = DisplayName(game);
        var genreText = GenreText(game);
        var card = new Button
        {
            Style = (Style)FindResource("GameCardButton"),
            Width = 238,
            Margin = new Thickness(0, 0, 14, 14),
            Tag = game,
            ToolTip = name + (genreText.Length > 0 ? "\n类型：" + genreText : "") + "\n" + game.InstallPath
        };
        AutomationProperties.SetName(card, "打开 " + name + " MOD 管理");
        card.Click += (_, _) => ShowGame(game);

        var stack = new StackPanel();
        stack.Children.Add(CreateTileCover(game));

        var body = new StackPanel { Margin = new Thickness(13, 11, 13, 13) };
        var nameLabel = new TextBlock
        {
            Text = name,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = (Brush)FindResource("TextPrimaryBrush")
        };
        _nameLabels[game.Id] = nameLabel;
        body.Children.Add(nameLabel);

        // 英文原名（与中文名不同时才显示），方便对照商店与 MOD 网站的叫法
        var englishName = game.Name.Trim();
        var englishLabel = new TextBlock
        {
            Text = englishName,
            FontSize = 11,
            Margin = new Thickness(0, 2, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = (Brush)FindResource("TextSecondaryBrush"),
            Visibility = englishName.Length > 0 &&
                         !string.Equals(englishName, name, StringComparison.OrdinalIgnoreCase)
                ? Visibility.Visible
                : Visibility.Collapsed
        };
        _englishLabels[game.Id] = englishLabel;
        body.Children.Add(englishLabel);

        // 游戏类型（Steam 商店 genres，如「独立 / 角色扮演 / 模拟」）
        var genreLabel = new TextBlock
        {
            Text = genreText,
            FontSize = 11,
            Margin = new Thickness(0, 3, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = (Brush)FindResource("AccentTextBrush"),
            Visibility = genreText.Length > 0 ? Visibility.Visible : Visibility.Collapsed
        };
        _genreLabels[game.Id] = genreLabel;
        body.Children.Add(genreLabel);
        body.Children.Add(new TextBlock
        {
            Text = game.InstallPath,
            FontSize = 11,
            Margin = new Thickness(0, 4, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = (Brush)FindResource("TextTertiaryBrush")
        });

        var tags = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) };
        if (!string.IsNullOrEmpty(game.GameZoneId))
        {
            var zone = CreateBadge("有 MOD 专区");
            zone.Margin = new Thickness(0, 0, 6, 0);
            tags.Children.Add(zone);
        }
        else if (IsModdable(game))
        {
            var framework = CreateBadge("已装 MOD 框架");
            framework.Margin = new Thickness(0, 0, 6, 0);
            tags.Children.Add(framework);
        }
        if (ConfigStore.Current.GameModDirs.TryGetValue(GameKey(game), out var configured) &&
            !string.IsNullOrWhiteSpace(configured))
        {
            var custom = CreateBadge("已设置目录");
            custom.Margin = new Thickness(0, 0, 6, 0);
            tags.Children.Add(custom);
        }
        if (tags.Children.Count > 0) body.Children.Add(tags);

        // 底部：来源 + 直接启动，省得先进管理页再点启动
        var footer = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.Children.Add(new TextBlock
        {
            Text = game.Source,
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)FindResource("TextTertiaryBrush")
        });

        var launch = new Button
        {
            Style = (Style)FindResource("SoftButton"),
            Content = "启动",
            FontSize = 12,
            Padding = new Thickness(12, 3, 12, 3),
            ToolTip = string.Equals(game.Source, "Steam", StringComparison.OrdinalIgnoreCase)
                ? "通过 Steam 启动（steam://rungameid/" + game.AppId + "）"
                : "启动游戏"
        };
        AutomationProperties.SetName(launch, "启动 " + name);
        launch.Click += (_, e) =>
        {
            // Click 是冒泡事件，阻止它继续传到整卡上，避免同时进入管理页
            e.Handled = true;
            LaunchGame(game);
        };

        var launchRow = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        if (TryGetModLaunch(game, out _, out _))
        {
            var modLaunch = new Button
            {
                Style = (Style)FindResource("SoftButton"),
                Content = "MOD 启动",
                FontSize = 12,
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = "以 MOD 模式启动（关闭反作弊并加载脚本 MOD）"
            };
            AutomationProperties.SetName(modLaunch, "以 MOD 模式启动 " + name);
            modLaunch.Click += (_, e) =>
            {
                e.Handled = true;
                LaunchModdedGame(game);
            };
            launchRow.Children.Add(modLaunch);
        }
        launchRow.Children.Add(launch);

        Grid.SetColumn(launchRow, 1);
        footer.Children.Add(launchRow);
        body.Children.Add(footer);

        stack.Children.Add(body);
        card.Content = stack;
        return card;
    }

    /// <summary>卡片顶部封面，使用 Steam 官方宣传图，加载失败时保留字母底板。</summary>
    private FrameworkElement CreateTileCover(InstalledGame game)
    {
        const double height = 104;
        var host = new Grid { Height = height, ClipToBounds = true };

        var letter = DisplayName(game);
        letter = letter.Length > 0 ? letter[..1].ToUpperInvariant() : "G";
        host.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(11, 11, 0, 0),
            Background = new LinearGradientBrush(
                (Color)ColorConverter.ConvertFromString("#3B4B72"),
                (Color)ColorConverter.ConvertFromString("#1E2A42"),
                45),
            Child = new TextBlock
            {
                Text = letter,
                FontSize = 34,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                Opacity = 0.75,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        });

        var imageLayer = new Border
        {
            CornerRadius = new CornerRadius(11, 11, 0, 0),
            Background = Brushes.Transparent,
            Visibility = Visibility.Collapsed
        };
        host.Children.Add(imageLayer);

        // 封面已缓存到本地就直接显示，未缓存则登记到 _coverLayers，后台下载完成后替换。
        var local = GameCoverCache.LocalPath(game.AppId);
        if (local != null)
        {
            _coverLayers[game.Id] = imageLayer;
            ApplyCover(game.Id, local);
        }
        else if (!string.IsNullOrEmpty(game.AppId))
        {
            // 即使用户没有 CoverUrl，后面补齐 Steam 中文名时也会拿 header_image 下载封面
            _coverLayers[game.Id] = imageLayer;
        }

        var source = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(9),
            Padding = new Thickness(7, 2, 7, 2),
            CornerRadius = new CornerRadius(5),
            Background = new SolidColorBrush(Color.FromArgb(0xCC, 0, 0, 0)),
            Child = new TextBlock
            {
                Text = game.Source,
                Foreground = Brushes.White,
                FontSize = 10
            }
        };
        host.Children.Add(source);

        return host;
    }

    private void ShowGame(InstalledGame game)
    {
        _current = game;
        GamePanel.Children.Clear();

        var back = new Button
        {
            Style = (Style)FindResource("GhostButton"),
            Content = "‹ 返回我的游戏",
            Padding = new Thickness(2, 6, 12, 6),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        AutomationProperties.SetName(back, "返回我的游戏");
        back.Click += (_, _) => BuildHome();
        GamePanel.Children.Add(back);

        GamePanel.Children.Add(BuildHeader(game));
        _ = StartSteamDetailsAsync(new List<InstalledGame> { game });

        // 游戏库里只有中文名时，补取一次英文原名显示在标题下方
        if (game.Source == "Steam" && SteamGameDetails.HasChinese(game.Name) &&
            !string.IsNullOrEmpty(game.AppId))
            _ = LoadEnglishNameAsync(game);

        GamePanel.Children.Add(CreateSectionTitle("游戏介绍", 22));
        var introText = new TextBlock
        {
            Text = "正在读取游戏介绍 ...",
            Style = (Style)FindResource("CaptionText"),
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20
        };
        _introTarget = introText;
        var introCard = new Border
        {
            Style = (Style)FindResource("FlatCard"),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 10, 0, 0),
            Child = introText
        };
        GamePanel.Children.Add(introCard);
        _ = LoadGameIntroAsync(game, introText);

        var modsPath = ModsPathFor(game);
        GamePanel.Children.Add(CreateSectionTitle("MOD 管理", 22));
        GamePanel.Children.Add(BuildModManager(game, modsPath));
    }

    /// <summary>游戏库里显示中文名时，补取 Steam 英文商店名显示在标题下方。</summary>
    private async Task LoadEnglishNameAsync(InstalledGame game)
    {
        try
        {
            var english = await SteamGameDetails.EnglishNameAsync(game.AppId);
            if (english.Length == 0 || SteamGameDetails.HasChinese(english)) return;
            if (_current != game || _detailEnglish == null) return;

            Application.Current.Dispatcher.Invoke(() =>
            {
                if (_current != game || _detailEnglish == null) return;
                _detailEnglish.Text = english;
                _detailEnglish.ToolTip = "英文原名：" + english;
                _detailEnglish.Visibility = Visibility.Visible;
            });
        }
        catch (Exception ex)
        {
            Logger.Info("读取 Steam 英文原名失败：" + ex.Message);
        }
    }

    /// <summary>Steam 游戏优先读商店中文简介；失败时退回 MOD 专区的介绍文案。</summary>
    private async Task LoadGameIntroAsync(InstalledGame game, TextBlock target)
    {
        var zone = string.IsNullOrEmpty(game.GameZoneId) ? null : ModRegistry.FindGame(game.GameZoneId);
        var fallback = zone != null && !string.IsNullOrWhiteSpace(zone.Description)
            ? zone.Description
            : "暂时读取不到这款游戏的官方简介，可以点「打开游戏目录」查看游戏文件，或进入对应的 MOD 专区。";

        if (game.Source == "Steam" && !string.IsNullOrEmpty(game.AppId))
        {
            // 之前补齐中文名时已经顺带把商店简介缓存下来了，直接展示，不必再等网络
            var cached = SteamGameDetails.Local(game.AppId);
            if (cached != null && !string.IsNullOrWhiteSpace(cached.Description))
            {
                if (_current == game) target.Text = cached.Description;
                return;
            }

            var text = await SteamGameInfo.GetDescriptionAsync(game.AppId);
            if (_current != game) return;
            if (!string.IsNullOrWhiteSpace(text))
            {
                target.Text = text;
                return;
            }
        }

        if (_current == game) target.Text = fallback;
    }

    private Border BuildHeader(InstalledGame game)
    {
        var card = new Border
        {
            Style = (Style)FindResource("Card"),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 12, 0, 0)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        grid.Children.Add(CreateCover(game, 210, 116, 12));

        var body = new StackPanel
        {
            Margin = new Thickness(16, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(body, 1);

        var titleRow = new WrapPanel();
        var title = new TextBlock { Text = DisplayName(game), Style = (Style)FindResource("SectionTitleText") };
        _detailTitle = title;
        titleRow.Children.Add(title);
        var badge = CreateBadge(game.Source);
        badge.Margin = new Thickness(8, 0, 0, 0);
        titleRow.Children.Add(badge);
        body.Children.Add(titleRow);

        // 中文名下面固定显示英文原名，方便对照商店与 MOD 网站上的叫法
        var englishName = game.Name.Trim();
        var englishText = new TextBlock
        {
            Text = englishName,
            FontSize = 12,
            Margin = new Thickness(0, 4, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = (Brush)FindResource("TextSecondaryBrush"),
            Visibility = englishName.Length > 0 &&
                         !string.Equals(englishName, DisplayName(game), StringComparison.OrdinalIgnoreCase)
                ? Visibility.Visible
                : Visibility.Collapsed
        };
        englishText.ToolTip = "英文原名：" + englishName;
        _detailEnglish = englishText;
        body.Children.Add(englishText);

        var detailGenres = new TextBlock
        {
            Text = GenreText(game),
            Style = (Style)FindResource("HintText"),
            Foreground = (Brush)FindResource("AccentTextBrush"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 5, 0, 0),
            Visibility = GenreText(game).Length > 0 ? Visibility.Visible : Visibility.Collapsed
        };
        _detailGenres = detailGenres;
        body.Children.Add(detailGenres);

        body.Children.Add(new TextBlock
        {
            Text = "游戏目录：" + game.InstallPath,
            Style = (Style)FindResource("HintText"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 7, 0, 0)
        });

        var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        actions.Children.Add(CreateAction("启动游戏", () => LaunchGame(game)));
        if (TryGetModLaunch(game, out _, out _))
            actions.Children.Add(CreateAction("MOD 模式启动", () => LaunchModdedGame(game)));
        actions.Children.Add(CreateAction("打开游戏目录", () => OpenFolder(game.InstallPath)));
        if (!string.IsNullOrEmpty(game.GameZoneId))
            actions.Children.Add(CreateAction("进入 MOD 专区", () => JumpToModZone(game)));
        body.Children.Add(actions);

        grid.Children.Add(body);
        card.Child = grid;
        return card;
    }

    // ---------- MOD 管理（PCL2 风格：搜索 + 工具条 + 筛选胶囊 + 简洁列表 + 选中操作条） ----------

    private TextBox? _modSearch;
    private RadioButton? _chipAll;
    private RadioButton? _chipEnabled;
    private RadioButton? _chipDisabled;
    private Border? _modActionBar;
    private TextBlock? _modSelectionText;
    private string _modFilter = "all";
    private string _modsPath = "";
    private DispatcherTimer? _modSearchTimer;
    private readonly List<ModRowItem> _modItems = new();

    /// <summary>列表里的一行 MOD：展示信息 + 勾选状态。</summary>
    private sealed class ModRowItem
    {
        public required string Path { get; init; }
        public required string DisplayPath { get; init; }
        public required ModEntryInfo Info { get; init; }
        public required string Name { get; init; }
        public required string SearchText { get; init; }
        public bool Disabled { get; init; }
        public bool Selected { get; set; }
        public CheckBox? Check { get; set; }
        public FrameworkElement? Container { get; set; }
    }

    private FrameworkElement BuildModManager(InstalledGame game, string modsPath)
    {
        _modsPath = modsPath;
        _modItems.Clear();
        _modFilter = "all";

        var host = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        host.Children.Add(BuildModGuide(game, modsPath));
        host.Children.Add(BuildModToolbar(game, modsPath));
        host.Children.Add(BuildModActionBar(game));
        host.Children.Add(BuildModListHost(game, modsPath));

        RefreshModsList(game, modsPath);
        return host;
    }

    /// <summary>目录信息 + 这款游戏的 MOD 安装教程。</summary>
    private FrameworkElement BuildModGuide(InstalledGame game, string modsPath)
    {
        var card = new Border
        {
            Style = (Style)FindResource("FlatCard"),
            Padding = new Thickness(16),
            Margin = new Thickness(0)
        };

        var stack = new StackPanel();
        var exists = Directory.Exists(modsPath);

        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var title = new StackPanel();
        title.Children.Add(new TextBlock { Text = "MOD 安装教程", Style = (Style)FindResource("CardTitleText") });
        title.Children.Add(new TextBlock
        {
            Text = "当前目录：" + modsPath,
            Style = (Style)FindResource("HintText"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0)
        });
        head.Children.Add(title);

        var actions = new WrapPanel
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top
        };
        Grid.SetColumn(actions, 1);
        actions.Children.Add(CreateAction("更改目录", () => ChooseModsDir(game)));
        actions.Children.Add(CreateAction(exists ? "打开文件夹" : "创建目录", () =>
        {
            if (!Directory.Exists(modsPath))
            {
                try
                {
                    Directory.CreateDirectory(modsPath);
                    ShowGame(game);
                    AppState.SetStatus("已创建 MOD 目录：" + modsPath);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("创建目录失败：" + ex.Message, "MOD 管理",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                return;
            }
            OpenFolder(modsPath);
        }));
        head.Children.Add(actions);
        stack.Children.Add(head);

        stack.Children.Add(new TextBlock
        {
            Text = exists
                ? "把 MOD 放进这个目录，下面列表会自动刷新；也可以点「从文件安装」直接导入。"
                : "这个目录还不存在，点右上角「创建目录」或「更改目录」设置一个位置。",
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(0, 6, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });

        stack.Children.Add(new Border
        {
            Background = (Brush)FindResource("AccentLighterBrush"),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 10, 0, 0),
            Child = new TextBlock
            {
                Text = ModGuideFor(game),
                Style = (Style)FindResource("CaptionText"),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 21
            }
        });

        var frameworks = string.IsNullOrEmpty(game.GameZoneId)
            ? Array.Empty<ModFramework>()
            : ModRegistry.FrameworksFor(game.GameZoneId);
        if (frameworks.Count > 0) stack.Children.Add(BuildFrameworkPanel(game, frameworks));

        card.Child = stack;
        return card;
    }

    /// <summary>前置框架：已装显示状态，没装可直接在这里下载并安装到游戏目录。</summary>
    private FrameworkElement BuildFrameworkPanel(InstalledGame game, IReadOnlyList<ModFramework> frameworks)
    {
        var host = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        host.Children.Add(new TextBlock
        {
            Text = "前置框架",
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("TextSecondaryBrush"),
            Margin = new Thickness(0, 0, 0, 6)
        });

        foreach (var framework in frameworks)
        {
            var installed = FrameworkDownloader.IsInstalled(framework, game.InstallPath);

            var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var info = new StackPanel();
            var title = new WrapPanel();
            title.Children.Add(new TextBlock
            {
                Text = framework.Name,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            var state = framework.DetectPath.Length > 0 ? (installed ? "已安装" : "未安装") : "";
            if (state.Length > 0)
            {
                var badge = CreateBadge(state);
                badge.Margin = new Thickness(8, 0, 0, 0);
                title.Children.Add(badge);
            }
            info.Children.Add(title);
            info.Children.Add(new TextBlock
            {
                Text = framework.Note,
                Style = (Style)FindResource("HintText"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            });
            row.Children.Add(info);

            var actions = new WrapPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Grid.SetColumn(actions, 1);

            var status = new TextBlock
            {
                Style = (Style)FindResource("HintText"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 8, 8)
            };

            if (framework.AutoInstall && FrameworkDownloader.CanDownload(framework))
            {
                var installButton = CreateAction(installed ? "重新安装" : "一键安装", () => { });
                installButton.Click += async (_, _) =>
                {
                    installButton.IsEnabled = false;
                    status.Text = "正在下载安装 ...";
                    try
                    {
                        var result = await FrameworkDownloader.DownloadAndInstallAsync(
                            framework, game.GameZoneId ?? "");
                        status.Text = result.InstallerStarted
                            ? "已启动官方安装程序"
                            : $"已安装 {result.FileCount} 个文件";
                        AppState.SetStatus($"{framework.Name} 已安装到 {result.TargetDir}");
                        ShowGame(game);
                    }
                    catch (Exception ex)
                    {
                        status.Text = "安装失败";
                        MessageBox.Show("安装前置失败：" + ex.Message, "前置框架",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                    finally
                    {
                        installButton.IsEnabled = true;
                    }
                };
                actions.Children.Add(installButton);
            }

            actions.Children.Add(CreateAction("官网", () =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo(framework.Url) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    MessageBox.Show("打开链接失败：" + ex.Message, "前置框架",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }));
            actions.Children.Add(status);
            row.Children.Add(actions);
            host.Children.Add(row);
        }

        return host;
    }

    /// <summary>各游戏的安装步骤：按 MOD 加载方式区分，没有单独收录的走通用说明。</summary>
    private static string ModGuideFor(InstalledGame game)
    {
        var zone = string.IsNullOrEmpty(game.GameZoneId) ? null : ModRegistry.FindGame(game.GameZoneId);
        var guide = (game.GameZoneId ?? "").ToLowerInvariant() switch
        {
            "stardew" => "1. 下载的 MOD 一般是压缩包，解压后得到一个「模组名」文件夹，里面要有 manifest.json。\n2. 把整个「模组名」文件夹放进上面的 Mods 目录，不要把 manifest.json 单独丢进去。\n3. 用 SMAPI 启动游戏，Steam 里的原版启动项不会加载 MOD。\n4. 需要前置的（Content Patcher、SpaceCore 等）先装前置。",
            "minecraft" => "1. 每个 MOD 是一个 .jar 文件，直接放进上面的 mods 目录。\n2. Forge / Fabric / NeoForge 的版本必须与游戏版本一致，客户端与服务端的 MOD 也要一致。\n3. 多数 MOD 依赖前置库（Fabric API、Architectury 等），先装前置。\n4. 整合包请用启动器导入，不要手动拆开。",
            "skyrim" => "1. 建议用 MO2 或 Vortex 管理，把压缩包拖进管理器安装，不要手动覆盖 Data 目录。\n2. 先装 SKSE64 与 Address Library，再装依赖它们的 MOD。\n3. 用 MO2 启动游戏，SKSE 脚本才会生效。\n4. 装完用 FNIS / Nemesis 更新动画，避免人物摆大字。",
            "fallout4" => "1. 用 MO2 / Vortex 安装，先装 F4SE 与 Address Library。\n2. 依赖 F4SE 的 MOD 必须用 f4se_loader.exe 启动游戏。\n3. 装完用 LOOT 排序，减少冲突。",
            "bg3" => "1. 用 BG3 Mod Manager 导入 zip，再在游戏内「MOD 管理器」里启用。\n2. 依赖脚本扩展的 MOD 要先装 BG3SE / Native Mod Loader。\n3. 联机时所有人的 MOD 列表要一致。",
            "cyberpunk" => "1. 按作者说明解压到游戏根目录，常见位置是 archive/pc/mod、r6/scripts、bin/x64/plugins。\n2. 先装 RED4ext、Cyber Engine Tweaks 等前置。\n3. 游戏更新后，前置通常要一起升级。",
            "sims4" => "1. 解压后直接放进 Mods 目录，脚本模组（.ts4script）不要放太深的子文件夹。\n2. 在「游戏选项 → 其他」里勾选「启用自定义内容与模组」和「允许脚本模组」。\n3. 装完重启游戏，进入时游戏会列出已加载的模组。",
            "valheim" or "palworld" or "lethalcompany" or "enshrouded" =>
                "1. 先装 BepInExPack 框架，再装 MOD。\n2. MOD 文件放进 BepInEx/plugins 目录。\n3. 联机时服务器与客户端的 MOD 版本要一致。",
            "terraria" => "1. MOD 通过 tModLoader 加载：用 tModLoader 启动后在内置浏览器订阅，或把 .tmod 放进 Mods 目录。\n2. 联机双方需要相同的 MOD 与版本。",
            "rimworld" => "1. 每个 MOD 是一个文件夹，里面要有 About/About.xml，整个文件夹放进 Mods 目录。\n2. 在游戏内「模组」列表里启用并调整顺序，前置 MOD 放到后面加载。\n3. 大幅改动模组后通常需要新开存档。",
            "factorio" => "1. MOD 的 zip 直接放进 mods 目录，不要解压。\n2. 有前置依赖的 MOD 要一起放进同一个目录。\n3. 存档与服务器要使用相同版本的 MOD。",
            "gta5" => "1. 单机模组先装 Script Hook V 与 OpenIV，再按说明放脚本与资源。\n2. 只用于故事模式，线上模式不要使用任何模组。",
            "scum" => "1. 脚本类 MOD 要先装 UE4SS（上方「前置框架」一键安装），会解压到 SCUM\\Binaries\\Win64。\n2. MOD 解压出的「模组名」文件夹放进 SCUM\\Binaries\\Win64\\ue4ss\\Mods，这里会列出来并可启停。\n3. 玩 MOD 请点「MOD 模式启动」（等价于 SCUM.exe -nobattleye -fileopenlog）；Steam 正常启动带 BattlEye，脚本 MOD 不生效。\n4. MOD 模式关闭了反作弊，建议只用于单人 / 自建服务器；服务器端模组版本要与客户端一致。",
            _ => "1. 下载的 MOD 一般是压缩包，先解压。\n2. 按作者说明把文件放进上面的 MOD 目录：多数游戏是「模组名」文件夹，少数是单个 dll / pak 文件。\n3. 需要前置框架的（SKSE、SMAPI、BepInEx、tModLoader 等）先装前置。\n4. 装完重启游戏；联机时服务器与客户端的 MOD 版本要一致。"
        };

        if (zone != null && !string.IsNullOrWhiteSpace(zone.Tip)) guide += "\n\n注意：" + zone.Tip;
        return guide;
    }

    /// <summary>搜索、常用操作与筛选胶囊。</summary>
    private FrameworkElement BuildModToolbar(InstalledGame game, string modsPath)
    {
        var card = new Border
        {
            Style = (Style)FindResource("FlatCard"),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 10, 0, 0)
        };

        var stack = new StackPanel();

        var searchBox = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
        searchBox.Children.Add(new TextBlock
        {
            Text = "搜索",
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(0, 0, 0, 4)
        });
        _modSearch = new TextBox
        {
            Style = (Style)FindResource("PclTextBox"),
            Width = 300,
            ToolTip = "搜索 MOD 名称、作者、描述或标签"
        };
        // 输入时短暂延迟再过滤，避免每敲一个字就重建整列
        _modSearch.TextChanged += (_, _) =>
        {
            if (_modSearchTimer == null)
            {
                _modSearchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
                _modSearchTimer.Tick += (_, _) =>
                {
                    _modSearchTimer!.Stop();
                    ApplyModFilter();
                };
            }
            _modSearchTimer.Stop();
            _modSearchTimer.Start();
        };
        searchBox.Children.Add(_modSearch);
        stack.Children.Add(searchBox);

        var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(CreateAction("打开文件夹", () =>
        {
            if (Directory.Exists(modsPath)) OpenFolder(modsPath);
            else MessageBox.Show("MOD 目录还不存在，先创建目录。", "MOD 管理",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }));
        buttons.Children.Add(CreateAction("从文件安装", () => ImportMods(game)));
        buttons.Children.Add(CreateAction("选中项导出", () => ExportMods(game)));
        buttons.Children.Add(CreateAction("全选", () => SelectAllMods(true)));
        buttons.Children.Add(CreateAction("刷新", () => RefreshModsList(game, modsPath)));
        buttons.Children.Add(CreateAction("下载新 MOD", () => JumpToModZone(game)));
        if (TryGetModLaunch(game, out _, out _))
            buttons.Children.Add(CreateAction("MOD 模式启动", () => LaunchModdedGame(game)));
        stack.Children.Add(buttons);

        var chips = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        var group = "mod-filter-" + Guid.NewGuid().ToString("N");
        _chipAll = CreateModChip("全部", "all", group, true);
        _chipEnabled = CreateModChip("已启用", "enabled", group, false);
        _chipDisabled = CreateModChip("已禁用", "disabled", group, false);
        chips.Children.Add(_chipAll);
        chips.Children.Add(_chipEnabled);
        chips.Children.Add(_chipDisabled);
        stack.Children.Add(chips);

        card.Child = stack;
        return card;
    }

    private RadioButton CreateModChip(string text, string filter, string group, bool isChecked)
    {
        var chip = new RadioButton
        {
            Style = (Style)FindResource("FilterChip"),
            Content = text,
            GroupName = group,
            IsChecked = isChecked,
            Margin = new Thickness(0, 0, 8, 4)
        };
        AutomationProperties.SetName(chip, "筛选" + text);
        chip.Checked += (_, _) =>
        {
            _modFilter = filter;
            ApplyModFilter();
        };
        return chip;
    }

    /// <summary>勾选后才出现的批量操作条，和 PCL2 一样在列表上方。</summary>
    private FrameworkElement BuildModActionBar(InstalledGame game)
    {
        var bar = new Border
        {
            Background = (Brush)FindResource("AccentLighterBrush"),
            BorderBrush = (Brush)FindResource("AccentBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 8, 14, 2),
            Margin = new Thickness(0, 10, 0, 0),
            Visibility = Visibility.Collapsed
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _modSelectionText = new TextBlock
        {
            Text = "已选择 0 个 MOD",
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        grid.Children.Add(_modSelectionText);

        var actions = new WrapPanel
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        actions.Children.Add(CreateAction("启用", () => SetSelectedModsEnabled(game, true)));
        actions.Children.Add(CreateAction("禁用", () => SetSelectedModsEnabled(game, false)));
        actions.Children.Add(CreateAction("导出", () => ExportMods(game)));
        actions.Children.Add(CreateAction("删除", () => DeleteSelectedMods(game)));
        actions.Children.Add(CreateAction("取消选择", () => SelectAllMods(false)));
        Grid.SetColumn(actions, 1);
        grid.Children.Add(actions);

        bar.Child = grid;
        _modActionBar = bar;
        return bar;
    }

    private FrameworkElement BuildModListHost(InstalledGame game, string modsPath)
    {
        var card = new Border
        {
            Background = (Brush)FindResource("OpaqueBackgroundBrush"),
            BorderBrush = (Brush)FindResource("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10),
            Margin = new Thickness(0, 10, 0, 0)
        };

        var stack = new StackPanel();
        _modsCount = new TextBlock
        {
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(4, 2, 4, 6),
            TextWrapping = TextWrapping.Wrap
        };
        stack.Children.Add(_modsCount);

        _modsList = new StackPanel();
        stack.Children.Add(_modsList);

        card.Child = stack;
        return card;
    }

    private void RefreshModsList(InstalledGame game, string modsPath)
    {
        _modsPath = modsPath;
        _modItems.Clear();
        if (_modsList == null) return;
        _modsList.Children.Clear();

        if (!Directory.Exists(modsPath))
        {
            if (_modsCount != null)
                _modsCount.Text = "MOD 目录还不存在，点上方「创建目录」后即可安装或导入 MOD。";
            UpdateModChips();
            UpdateSelectionBar();
            return;
        }

        List<string> entries;
        try
        {
            entries = Directory.EnumerateFileSystemEntries(modsPath)
                // mods.txt / mods.json 这类是加载器的配置文件，不是 MOD
                .Where(path => !ModInfoReader.IsLoaderConfig(path))
                .OrderBy(path => Path.GetFileName(path), StringComparer.CurrentCultureIgnoreCase)
                .Take(300)
                .ToList();
        }
        catch (Exception ex)
        {
            Logger.Info("读取 MOD 目录失败：" + ex.Message);
            if (_modsCount != null) _modsCount.Text = "读取 MOD 目录失败：" + ex.Message;
            UpdateModChips();
            UpdateSelectionBar();
            return;
        }

        foreach (var entry in entries)
        {
            // mods.txt、ue4ss.dll 这类是加载器的配置文件，不是 MOD
            if (ModInfoReader.IsLoaderConfig(entry)) continue;

            var disabled = IsDisabledPath(entry);
            var displayPath = disabled ? entry[..^DisabledSuffix.Length] : entry;
            var info = ModInfoReader.Read(entry);
            var name = info.Name.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase)
                ? info.Name[..^DisabledSuffix.Length]
                : info.Name;
            if (name.Length == 0) name = Path.GetFileName(displayPath);

            _modItems.Add(new ModRowItem
            {
                Path = entry,
                DisplayPath = displayPath,
                Info = info,
                Name = name,
                SearchText = string.Join(" ", name, info.Version, info.Author, info.Description,
                    info.Kind, Path.GetFileName(displayPath)),
                Disabled = disabled
            });
        }

        ApplyModFilter();
        UpdateSelectionBar();
    }

    /// <summary>按搜索词与筛选胶囊重建列表，行对象复用选中状态。</summary>
    private void ApplyModFilter()
    {
        if (_modsList == null) return;
        _modsList.Children.Clear();

        var keyword = (_modSearch?.Text ?? "").Trim();
        var visible = _modItems.Where(item => MatchesModFilter(item, keyword)).ToList();

        foreach (var item in visible)
        {
            item.Container = CreateModRow(item);
            _modsList.Children.Add(item.Container);
        }

        if (_modItems.Count == 0)
            _modsList.Children.Add(EmptyModHint("这个目录里还没有 MOD。把 MOD 放进目录，或点上方「从文件安装」导入。"));
        else if (visible.Count == 0)
            _modsList.Children.Add(EmptyModHint("没有匹配的 MOD，换个关键词或切换筛选条件试试。"));

        if (_modsCount != null)
        {
            var disabled = _modItems.Count(item => item.Disabled);
            _modsCount.Text = _modItems.Count == 0
                ? "MOD 目录：" + _modsPath
                : $"共 {_modItems.Count} 个 MOD" + (disabled > 0 ? $"（{disabled} 个已禁用）" : "") +
                  " · 点左侧方框多选后，可批量启用、禁用、导出或删除。";
        }

        UpdateModChips();
    }

    private bool MatchesModFilter(ModRowItem item, string keyword)
    {
        if (_modFilter == "enabled" && item.Disabled) return false;
        if (_modFilter == "disabled" && !item.Disabled) return false;
        if (keyword.Length == 0) return true;
        return item.SearchText.Contains(keyword, StringComparison.CurrentCultureIgnoreCase);
    }

    private void UpdateModChips()
    {
        var all = _modItems.Count;
        var enabled = _modItems.Count(item => !item.Disabled);
        if (_chipAll != null) _chipAll.Content = $"全部 {all}";
        if (_chipEnabled != null) _chipEnabled.Content = $"已启用 {enabled}";
        if (_chipDisabled != null) _chipDisabled.Content = $"已禁用 {all - enabled}";
    }

    private FrameworkElement EmptyModHint(string text) => new TextBlock
    {
        Text = text,
        Style = (Style)FindResource("HintText"),
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(10, 18, 10, 18)
    };

    /// <summary>PCL2 风格的紧凑行：勾选框 + 图标 + 名称 / 版本 / 类型 + 描述，点整行切换选中。</summary>
    private FrameworkElement CreateModRow(ModRowItem item)
    {
        var shell = new Border
        {
            Background = item.Selected ? (Brush)FindResource("AccentLightBrush") : Brushes.Transparent,
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(0, 2, 0, 2)
        };

        var stack = new StackPanel();
        var header = new Border
        {
            Background = Brushes.Transparent,
            Padding = new Thickness(8, 7, 8, 7),
            Cursor = Cursors.Hand
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var check = new CheckBox
        {
            IsChecked = item.Selected,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 9, 0)
        };
        AutomationProperties.SetName(check, "选择 " + item.Name);
        check.Click += (_, _) =>
        {
            item.Selected = check.IsChecked == true;
            ApplyRowSelection(item);
        };
        item.Check = check;
        grid.Children.Add(check);

        var icon = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(8),
            Background = (Brush)FindResource("AccentLightBrush"),
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = item.Name[..1].ToUpperInvariant(),
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("AccentTextBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetColumn(icon, 1);
        grid.Children.Add(icon);

        var body = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = item.Disabled ? 0.6 : 1
        };

        var titleRow = new WrapPanel();
        titleRow.Children.Add(new TextBlock
        {
            Text = item.Name,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 460,
            VerticalAlignment = VerticalAlignment.Center
        });
        if (item.Info.Version.Length > 0)
        {
            var version = CreateBadge("v" + item.Info.Version.TrimStart('v', 'V'));
            version.Margin = new Thickness(8, 0, 0, 0);
            titleRow.Children.Add(version);
        }
        if (item.Info.Kind.Length > 0)
        {
            var kind = CreateBadge(item.Info.Kind);
            kind.Margin = new Thickness(6, 0, 0, 0);
            titleRow.Children.Add(kind);
        }
        if (item.Disabled)
        {
            var off = CreateBadge("已禁用");
            off.Margin = new Thickness(6, 0, 0, 0);
            titleRow.Children.Add(off);
        }
        body.Children.Add(titleRow);

        body.Children.Add(new TextBlock
        {
            Text = item.Info.Description.Length > 0 ? item.Info.Description : BuildModMeta(item),
            Style = (Style)FindResource("HintText"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 3, 0, 0)
        });

        if (item.Info.Description.Length > 0)
        {
            body.Children.Add(new TextBlock
            {
                Text = BuildModMeta(item),
                Style = (Style)FindResource("HintText"),
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0)
            });
        }

        Grid.SetColumn(body, 2);
        grid.Children.Add(body);

        var expandButton = CreateSmallAction("详情", () => { });
        expandButton.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(expandButton, 3);
        grid.Children.Add(expandButton);

        header.Child = grid;
        stack.Children.Add(header);

        var expansion = new StackPanel
        {
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(14, 6, 14, 6)
        };
        stack.Children.Add(expansion);

        expandButton.Click += async (_, _) =>
        {
            var show = expansion.Visibility != Visibility.Visible;
            expansion.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show && expansion.Children.Count == 0 && _current != null)
                await FillInstalledExpansionAsync(_current, item.Path, item.Info, expansion);
        };

        header.MouseLeftButtonUp += (_, e) =>
        {
            if (IsInsideButton(e.OriginalSource as DependencyObject)) return;
            item.Selected = !item.Selected;
            if (item.Check != null) item.Check.IsChecked = item.Selected;
            ApplyRowSelection(item);
        };

        shell.MouseEnter += (_, _) =>
        {
            if (!item.Selected) shell.Background = (Brush)FindResource("HoverBrush");
        };
        shell.MouseLeave += (_, _) =>
        {
            if (!item.Selected) shell.Background = Brushes.Transparent;
        };

        shell.Child = stack;
        return shell;
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is ButtonBase) return true;
            source = VisualTreeHelper.GetParent(source);
        }
        return false;
    }

    private static string BuildModMeta(ModRowItem item)
    {
        var meta = new List<string>();
        if (item.Info.Author.Length > 0) meta.Add("作者 " + item.Info.Author);
        try
        {
            if (Directory.Exists(item.Path)) meta.Add($"{CountFiles(item.Path)} 个文件");
            else if (File.Exists(item.Path)) meta.Add(FormatSize(new FileInfo(item.Path).Length));

            var time = Directory.Exists(item.Path)
                ? Directory.GetLastWriteTime(item.Path)
                : File.GetLastWriteTime(item.Path);
            meta.Add("修改于 " + time.ToString("yyyy-MM-dd"));
        }
        catch
        {
            // 文件被占用或已删除时只显示能读到的信息
        }

        return meta.Count > 0 ? string.Join(" · ", meta) : "—";
    }

    private void ApplyRowSelection(ModRowItem item)
    {
        if (item.Container is Border border)
            border.Background = item.Selected
                ? (Brush)FindResource("AccentLightBrush")
                : Brushes.Transparent;
        UpdateSelectionBar();
    }

    private void SelectAllMods(bool select)
    {
        foreach (var item in _modItems)
        {
            item.Selected = select;
            if (item.Check != null) item.Check.IsChecked = select;
            if (item.Container is Border border)
                border.Background = select
                    ? (Brush)FindResource("AccentLightBrush")
                    : Brushes.Transparent;
        }
        UpdateSelectionBar();
    }

    private void UpdateSelectionBar()
    {
        var count = _modItems.Count(item => item.Selected);
        if (_modActionBar != null)
            _modActionBar.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_modSelectionText != null) _modSelectionText.Text = $"已选择 {count} 个 MOD";
    }

    /// <summary>批量启用 / 禁用选中的 MOD。</summary>
    private void SetSelectedModsEnabled(InstalledGame game, bool enable)
    {
        var selected = _modItems.Where(item => item.Selected).ToList();
        if (selected.Count == 0) return;

        var changed = 0;
        var failed = new List<string>();
        foreach (var item in selected)
        {
            var already = enable ? !item.Disabled : item.Disabled;
            if (already) { changed++; continue; }

            try
            {
                MoveMod(item.Path);
                changed++;
            }
            catch (Exception ex)
            {
                failed.Add(item.Name + "：" + ex.Message);
            }
        }

        RefreshModsList(game, _modsPath);
        AppState.SetStatus(enable ? $"已启用 {changed} 个 MOD" : $"已禁用 {changed} 个 MOD");
        if (failed.Count > 0)
            MessageBox.Show("部分 MOD 操作失败：\n" + string.Join("\n", failed.Take(6)), "MOD 管理",
                MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    /// <summary>批量删除选中的 MOD，统一移入回收站。</summary>
    private void DeleteSelectedMods(InstalledGame game)
    {
        var selected = _modItems.Where(item => item.Selected).ToList();
        if (selected.Count == 0) return;

        var confirm = MessageBox.Show(
            $"确定要删除选中的 {selected.Count} 个 MOD 吗？\n\n文件会移入回收站，之后可以在回收站里恢复。",
            "删除 MOD", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.OK) return;

        var failed = new List<string>();
        foreach (var item in selected)
        {
            try { Recycle(item.Path); }
            catch (Exception ex) { failed.Add(item.Name + "：" + ex.Message); }
        }

        RefreshModsList(game, _modsPath);
        AppState.SetStatus($"已删除 {selected.Count - failed.Count} 个 MOD");
        if (failed.Count > 0)
            MessageBox.Show("部分 MOD 删除失败：\n" + string.Join("\n", failed.Take(6)), "MOD 管理",
                MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    /// <summary>从文件安装：压缩包解压到 MOD 目录，单文件直接复制。</summary>
    private void ImportMods(InstalledGame game)
    {
        var dir = string.IsNullOrWhiteSpace(_modsPath) ? ModsPathFor(game) : _modsPath;
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择要安装的 MOD 文件（可多选）",
            Filter = "MOD 文件|*.zip;*.dll;*.pak;*.jar;*.rmod;*.cs;*.tmod|压缩包 (*.zip)|*.zip|所有文件 (*.*)|*.*",
            Multiselect = true
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            Directory.CreateDirectory(dir);
        }
        catch (Exception ex)
        {
            MessageBox.Show("无法创建 MOD 目录：" + ex.Message, "导入 MOD",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var count = 0;
        var failed = new List<string>();
        foreach (var file in dialog.FileNames)
        {
            try
            {
                ModInstallService.Install(file, dir);
                count++;
            }
            catch (Exception ex)
            {
                failed.Add(Path.GetFileName(file) + "：" + ex.Message);
            }
        }

        RefreshModsList(game, dir);
        AppState.SetStatus($"已导入 {count} 个文件到 MOD 目录");
        MessageBox.Show(
            $"已导入 {count} 个文件到：\n{dir}" +
            (failed.Count > 0 ? "\n\n失败：\n" + string.Join("\n", failed.Take(6)) : ""),
            "导入 MOD", MessageBoxButton.OK,
            failed.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }

    /// <summary>把选中的 MOD（文件夹或单文件）打包成一个 zip，方便备份或分享给别人。</summary>
    private void ExportMods(InstalledGame game)
    {
        var selected = _modItems.Where(item => item.Selected).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show("先在列表里勾选要导出的 MOD，再点「导出」。", "导出 MOD",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var safeName = string.Concat(DisplayName(game)
            .Where(ch => !Path.GetInvalidFileNameChars().Contains(ch))).Trim();
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "导出选中的 MOD",
            Filter = "ZIP 压缩包 (*.zip)|*.zip",
            FileName = (safeName.Length > 0 ? safeName : "MOD") +
                       "-MOD-" + DateTime.Now.ToString("yyyyMMdd") + ".zip"
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            // 覆盖已有文件时先删掉，ZipArchiveMode.Create 不允许目标已存在
            if (File.Exists(dialog.FileName)) File.Delete(dialog.FileName);

            using var archive = ZipFile.Open(dialog.FileName, ZipArchiveMode.Create);
            foreach (var item in selected)
                AddModToArchive(archive, item.Path, Path.GetFileName(item.DisplayPath));

            AppState.SetStatus($"已导出 {selected.Count} 个 MOD");
            MessageBox.Show("已导出到：\n" + dialog.FileName, "导出 MOD",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("导出失败：" + ex.Message, "导出 MOD",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>把文件夹或单文件写进 zip；rootName 用于去掉 .disabled 后缀，保持导出后的原始名字。</summary>
    private static void AddModToArchive(ZipArchive archive, string path, string rootName)
    {
        if (rootName.Length == 0) rootName = Path.GetFileName(path);

        if (Directory.Exists(path))
        {
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                var entryName = rootName + "/" +
                                Path.GetRelativePath(path, file).Replace('\\', '/');
                archive.CreateEntryFromFile(file, entryName, CompressionLevel.Optimal);
            }
            return;
        }

        if (File.Exists(path))
            archive.CreateEntryFromFile(path, rootName, CompressionLevel.Optimal);
    }

    private const string DisabledSuffix = ".disabled";

    private static bool IsDisabledPath(string path) =>
        path.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase);

    private Button CreateSmallAction(string text, Action action)
    {
        var button = new Button
        {
            Style = (Style)FindResource("GhostButton"),
            Content = text,
            Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(5, 0, 0, 0)
        };
        AutomationProperties.SetName(button, text);
        button.Click += (_, _) => action();
        return button;
    }

    /// <summary>启用 / 禁用：给文件或文件夹加、去 .disabled 后缀，BepInEx、SMAPI 等加载器会跳过它。</summary>
    private static void MoveMod(string path)
    {
        var disabled = IsDisabledPath(path);
        var target = disabled ? path[..^DisabledSuffix.Length] : path + DisabledSuffix;
        if (File.Exists(target) || Directory.Exists(target))
            throw new IOException("已存在同名文件：" + Path.GetFileName(target));

        if (Directory.Exists(path)) Directory.Move(path, target);
        else File.Move(path, target);
    }

    private static void Recycle(string path)
    {
        if (Directory.Exists(path))
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(path,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }
        else if (File.Exists(path))
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }
    }

    /// <summary>卡片展开后的内容：完整说明、检查更新与可下载版本。</summary>
    private async Task FillInstalledExpansionAsync(InstalledGame game, string path, ModEntryInfo info, StackPanel host)
    {
        host.Children.Clear();

        host.Children.Add(new TextBlock
        {
            Text = info.Description.Length > 0 ? info.Description : "没有在 MOD 的清单文件里读到功能说明。",
            Style = (Style)FindResource("CaptionText"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 0, 0, 6)
        });
        host.Children.Add(new TextBlock
        {
            Text = "文件位置：" + path,
            Style = (Style)FindResource("HintText"),
            TextWrapping = TextWrapping.Wrap
        });

        var mod = FindCatalogMod(game, info, path);
        var status = new TextBlock
        {
            Style = (Style)FindResource("HintText"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 8, 0, 0)
        };

        var row = new WrapPanel { Margin = new Thickness(2, 8, 0, 0) };
        var check = new Button
        {
            Style = (Style)FindResource("SoftButton"),
            Content = "检查更新",
            Padding = new Thickness(12, 5, 12, 5)
        };
        var download = new Button
        {
            Style = (Style)FindResource("GhostButton"),
            Content = "下载最新版本",
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(8, 0, 0, 0),
            IsEnabled = mod?.CanDownload == true
        };
        var install = new Button
        {
            Style = (Style)FindResource("GhostButton"),
            Content = "直接安装最新版本",
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(8, 0, 0, 0),
            IsEnabled = mod?.CanDownload == true
        };
        row.Children.Add(check);
        row.Children.Add(download);
        row.Children.Add(install);
        host.Children.Add(row);

        check.Click += async (_, _) =>
        {
            if (mod == null)
            {
                status.Text = "内置榜单里没有匹配到这款 MOD，无法检查官方版本。可以打开来源页面查看更新。";
                return;
            }

            check.IsEnabled = false;
            status.Text = "正在检查 ...";
            try
            {
                var latest = await ModVersionService.GetAsync(mod);
                if (latest == null)
                {
                    status.Text = "暂时读取不到最新版本，可能是接口不可用。";
                    return;
                }

                if (info.Version.Length == 0)
                {
                    status.Text = $"最新版本 v{latest.Version.TrimStart('v', 'V')}（本地没有版本号，无法比较）。";
                    return;
                }

                var compare = CompareVersion(info.Version, latest.Version);
                status.Text = compare >= 0
                    ? $"已是最新版本（本地 v{info.Version.TrimStart('v', 'V')}）。"
                    : $"发现新版本 v{latest.Version.TrimStart('v', 'V')}（本地 v{info.Version.TrimStart('v', 'V')}）。";
            }
            finally
            {
                check.IsEnabled = true;
            }
        };

        async void Run(bool installMode)
        {
            if (mod == null) return;
            download.IsEnabled = false;
            install.IsEnabled = false;
            try
            {
                await DownloadCatalogVersionAsync(game, mod, null, installMode, text => status.Text = text);
            }
            finally
            {
                download.IsEnabled = true;
                install.IsEnabled = true;
            }
        }

        download.Click += (_, _) => Run(false);
        install.Click += (_, _) => Run(true);
        host.Children.Add(status);

        if (mod == null) return;

        host.Children.Add(CreateSectionTitle("可下载版本", 10));
        var versions = await ModVersionService.GetVersionsAsync(mod, 8);
        if (versions.Count == 0)
        {
            host.Children.Add(new TextBlock
            {
                Text = mod.Source == "Nexus Mods"
                    ? "Nexus 需要在设置里填 API Key，并且只有 Premium 会员才能拿到直连地址。"
                    : "暂时读取不到可下载的版本。",
                Style = (Style)FindResource("HintText"),
                TextWrapping = TextWrapping.Wrap
            });
            return;
        }

        foreach (var entry in versions)
            host.Children.Add(CreateInstalledVersionRow(game, mod, entry, status));
    }

    private Border CreateInstalledVersionRow(InstalledGame game, CatalogMod mod, ModVersionEntry entry,
        TextBlock status)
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
            title.Children.Add(new TextBlock
            {
                Text = entry.Date.Value.ToString("yyyy-MM-dd"),
                Style = (Style)FindResource("HintText"),
                Margin = new Thickness(8, 2, 0, 0)
            });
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
                await DownloadCatalogVersionAsync(game, mod, entry, installMode, text => status.Text = text);
            }
            finally
            {
                download.IsEnabled = true;
                install.IsEnabled = true;
            }
        }

        download.Click += (_, _) => Run(false);
        install.Click += (_, _) => Run(true);
        buttons.Children.Add(download);
        buttons.Children.Add(install);
        Grid.SetColumn(buttons, 1);
        grid.Children.Add(buttons);

        border.Child = grid;
        return border;
    }

    /// <summary>下载一个榜单 MOD：默认存到默认下载目录，也可以直接解压安装到该游戏的 MOD 目录。</summary>
    private async Task DownloadCatalogVersionAsync(InstalledGame game, CatalogMod mod, ModVersionEntry? entry,
        bool install, Action<string> report)
    {
        try
        {
            report("正在解析下载地址 ...");
            var url = entry == null
                ? await ModInstallService.ResolveUrlAsync(mod)
                : await ModVersionService.ResolveVersionUrlAsync(mod, entry);
            if (string.IsNullOrWhiteSpace(url))
            {
                report("这个版本没有解析到直链");
                var hint = mod.Source == "Nexus Mods"
                    ? "Nexus 需要在设置里填自己的 API Key，并且只有 Premium 会员能拿到直连地址。"
                    : "来源站没有返回公开下载地址，可能调整了接口。";
                var open = MessageBox.Show(hint + "\n\n是否打开来源页手动下载？",
                    "无法直接下载", MessageBoxButton.YesNo, MessageBoxImage.Information);
                if (open == MessageBoxResult.Yes)
                    Process.Start(new ProcessStartInfo(mod.Url) { UseShellExecute = true });
                return;
            }

            var defaultDir = install
                ? ConfigStore.DownloadDir
                : DownloadPathService.Pick(Window.GetWindow(this));
            if (string.IsNullOrWhiteSpace(defaultDir))
            {
                report("");
                return;
            }

            Directory.CreateDirectory(defaultDir);

            var savePath = UniquePath(Path.Combine(defaultDir, ModInstallService.FileNameFor(url, mod)));
            var progress = new Progress<DownloadInfo>(info =>
                report(info.Total > 0
                    ? $"下载中 {info.Percent:F0}% · {info.SpeedText}"
                    : $"下载中 {VersionUtil.FormatSize(info.Received)} · {info.SpeedText}"));

            AppState.SetStatus($"正在下载 {mod.Name} ...");
            await Downloader.DownloadAsync(url, savePath, progress, default, requireZip: false);

            if (!install)
            {
                report("已下载到默认目录");
                AppState.SetStatus($"{mod.Name} 已保存到 {savePath}");
                MessageBox.Show("文件已下载到：\n" + savePath,
                    "下载完成", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var target = ModsPathFor(game);
            if (!Directory.Exists(target)) Directory.CreateDirectory(target);

            var count = await Task.Run(() => ModInstallService.Install(savePath, target));
            report($"已安装 {count} 个文件");
            AppState.SetStatus($"{mod.Name} 已安装到 {target}");
            MessageBox.Show("安装完成，共写入 " + count + " 个文件。\n\n" + target,
                "安装完成", MessageBoxButton.OK, MessageBoxImage.Information);
            RefreshModsList(game, target);
        }
        catch (Exception ex)
        {
            Logger.Info($"下载 MOD 失败 {mod.Name}：{ex.Message}");
            report("下载失败：" + ex.Message);
            MessageBox.Show("下载失败：" + ex.Message, "MOD 下载",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static string UniquePath(string path)
    {
        if (!File.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path) ?? "";
        var name = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        var stamp = DateTime.Now.ToString("yyyyMMddHHmmss");
        return Path.Combine(dir, $"{name}_{stamp}{ext}");
    }

    /// <summary>把已安装 MOD 与内置榜单按名称做一次宽松匹配，用于检查更新。</summary>
    private static CatalogMod? FindCatalogMod(InstalledGame game, ModEntryInfo info, string path)
    {
        if (string.IsNullOrEmpty(game.GameZoneId)) return null;
        var list = ModCatalog.For(game.GameZoneId);
        if (list.Count == 0) return null;

        var localNames = new List<string>();
        if (info.Name.Length > 0) localNames.Add(Normalize(info.Name));
        var file = Path.GetFileName(path);
        if (file.Length > 0) localNames.Add(Normalize(file));

        foreach (var mod in list)
        {
            var candidates = new List<string>();
            var chinese = Normalize(mod.Name);
            if (chinese.Length >= 4) candidates.Add(chinese);
            if (mod.EnglishName.Length > 0)
            {
                var english = Normalize(mod.EnglishName);
                if (english.Length >= 4) candidates.Add(english);
            }

            foreach (var candidate in candidates)
            {
                foreach (var local in localNames)
                {
                    if (local.Length < 4) continue;
                    if (local.Contains(candidate) || candidate.Contains(local)) return mod;
                }
            }
        }
        return null;
    }

    private static string Normalize(string text) =>
        new string(text.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private static int CompareVersion(string local, string latest)
    {
        var left = ParseVersion(local);
        var right = ParseVersion(latest);
        var length = Math.Max(left.Count, right.Count);
        for (var i = 0; i < length; i++)
        {
            var a = i < left.Count ? left[i] : 0;
            var b = i < right.Count ? right[i] : 0;
            if (a != b) return a < b ? -1 : 1;
        }
        return 0;
    }

    private static List<int> ParseVersion(string text) =>
        Regex.Matches(text ?? "", "[0-9]+")
            .Take(4)
            .Select(match => int.TryParse(match.Value, out var number) ? number : 0)
            .ToList();

    private static int CountFiles(string folder)
    {
        try
        {
            return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Take(500).Count();
        }
        catch
        {
            return 0;
        }
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return bytes + " B";
        if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
        if (bytes < 1024L * 1024 * 1024) return (bytes / 1024.0 / 1024.0).ToString("0.0") + " MB";
        return (bytes / 1024.0 / 1024.0 / 1024.0).ToString("0.00") + " GB";
    }

    /// <summary>从「我的游戏」跳到 MOD 专区：有对应专区就直接打开该游戏的下载板块，没有则回到专区首页。</summary>
    private void JumpToModZone(InstalledGame game)
    {
        if (Window.GetWindow(this) is not MainWindow window) return;

        var zoneId = game.GameZoneId;
        if (string.IsNullOrEmpty(zoneId) || ModRegistry.FindGame(zoneId) == null)
        {
            var byName = InstalledGameScanner.ZoneFor(game.Name);
            zoneId = ModRegistry.FindGame(byName) != null
                ? byName
                : ModRegistry.FindGameByAppId(game.AppId)?.Id ?? "";
        }

        if (string.IsNullOrEmpty(zoneId))
        {
            window.OpenMods();
            AppState.SetStatus("已打开 MOD 专区，可以搜索「" + DisplayName(game) + "」");
            return;
        }

        window.OpenGameZone(zoneId);
        var zone = ModRegistry.FindGame(zoneId);
        if (zone != null) AppState.SetStatus("已打开「" + zone.Name + "」的 MOD 下载专区");
    }

    private Button CreateAction(string text, Action action)
    {
        var button = new Button
        {
            Style = (Style)FindResource("SoftButton"),
            Content = text,
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(0, 0, 8, 8)
        };
        AutomationProperties.SetName(button, text);
        button.Click += (_, _) => action();
        return button;
    }

    private void ChooseModsDir(InstalledGame game)
    {
        var current = ModsPathFor(game);
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "选择 " + game.Name + " 的 MOD 目录",
            InitialDirectory = Directory.Exists(current) ? current : game.InstallPath
        };
        if (dialog.ShowDialog() != true) return;

        ConfigStore.SetGameModDir(GameKey(game), dialog.FolderName);
        ShowGame(game);
        AppState.SetStatus("已设置 MOD 目录：" + dialog.FolderName);
    }

    /// <summary>配置里用 MOD 专区的游戏 Id 作为键，MOD 专区下载安装时才能共用同一个目录。</summary>
    private static string GameKey(InstalledGame game) =>
        string.IsNullOrEmpty(game.GameZoneId) ? game.Id : game.GameZoneId;

    private static string ModsPathFor(InstalledGame game)
    {
        if (ConfigStore.Current.GameModDirs.TryGetValue(GameKey(game), out var path) &&
            !string.IsNullOrWhiteSpace(path))
        {
            // 旧版本可能把游戏安装根目录误存成 MOD 目录，这时改用自动推测的目录
            try
            {
                if (!string.Equals(Path.GetFullPath(path), Path.GetFullPath(game.InstallPath),
                        StringComparison.OrdinalIgnoreCase)) return path;
            }
            catch
            {
                return path;
            }
        }
        return game.SuggestedModsPath;
    }

    /// <summary>
    /// 启动游戏：Steam 游戏统一用 steam://rungameid/AppId 交给 Steam 客户端启动，
    /// 这样 DRM 校验、云存档、成就都正常；非 Steam 游戏仍按登记的启动地址打开。
    /// </summary>
    private static void LaunchGame(InstalledGame game)
    {
        var steamUrl = SteamLaunchUrl(game);
        var target = steamUrl.Length > 0 ? steamUrl : game.LaunchTarget;

        try
        {
            if (string.IsNullOrWhiteSpace(target))
            {
                OpenFolder(game.InstallPath);
                return;
            }

            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            AppState.SetStatus(steamUrl.Length > 0
                ? $"已通过 Steam 启动 {game.Name}"
                : $"正在启动 {game.Name}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                (steamUrl.Length > 0 ? "调用 Steam 启动失败：" : "启动游戏失败：") + ex.Message +
                "\n\n请确认 Steam 已安装并处于登录状态，也可以先打开游戏目录手动启动。",
                "我的游戏", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Steam 游戏优先用 steam:// 协议启动；AppId 缺失或不是数字时退回原启动地址。</summary>
    private static string SteamLaunchUrl(InstalledGame game)
    {
        if (!string.IsNullOrWhiteSpace(game.LaunchTarget) &&
            game.LaunchTarget.StartsWith("steam://", StringComparison.OrdinalIgnoreCase))
            return game.LaunchTarget;

        if (!string.Equals(game.Source, "Steam", StringComparison.OrdinalIgnoreCase)) return "";
        if (string.IsNullOrWhiteSpace(game.AppId) || !game.AppId.All(char.IsDigit)) return "";

        return "steam://rungameid/" + game.AppId;
    }

    /// <summary>
    /// 找这款游戏的 MOD 模式启动方式。SCUM 需要直接运行 SCUM.exe -nobattleye -fileopenlog：
    /// Steam 正常启动会带 BattlEye，UE4SS 注入不了，脚本 MOD 也就不生效。
    /// </summary>
    private static bool TryGetModLaunch(InstalledGame game, out string exe, out string args)
    {
        exe = "";
        args = "";
        if (string.IsNullOrEmpty(game.GameZoneId)) return false;

        foreach (var framework in ModRegistry.FrameworksFor(game.GameZoneId))
        {
            if (framework.LaunchExe.Length == 0) continue;
            var path = Path.Combine(game.InstallPath, framework.LaunchExe.Replace('/', '\\'));
            if (!File.Exists(path)) continue;
            exe = path;
            args = framework.LaunchArgs;
            return true;
        }

        return false;
    }

    private static void LaunchModdedGame(InstalledGame game)
    {
        if (!TryGetModLaunch(game, out var exe, out var args))
        {
            MessageBox.Show("没有找到 MOD 模式的启动程序，请确认游戏安装完整。",
                "MOD 模式启动", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            var start = new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(exe) ?? game.InstallPath
            };
            if (args.Length > 0) start.Arguments = args;
            Process.Start(start);
            AppState.SetStatus("已用 MOD 模式启动 " + game.Name);
        }
        catch (Exception ex)
        {
            MessageBox.Show("MOD 模式启动失败：" + ex.Message, "MOD 模式启动",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static void OpenFolder(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show("打开目录失败：" + ex.Message, "我的游戏", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private TextBlock CreateSectionTitle(string text, double topMargin) => new()
    {
        Text = text,
        Style = (Style)FindResource("SectionTitleText"),
        Margin = new Thickness(0, topMargin, 0, 0)
    };

    private static Border CreateBadge(string text)
    {
        var border = new Border
        {
            Background = (Brush)Application.Current.Resources["AccentLighterBrush"],
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 2, 7, 2),
            VerticalAlignment = VerticalAlignment.Center
        };
        border.Child = new TextBlock
        {
            Text = text,
            FontSize = 10,
            Foreground = (Brush)Application.Current.Resources["AccentTextBrush"]
        };
        return border;
    }

    private FrameworkElement CreateCover(InstalledGame game, double width, double height, double radius)
    {
        var grid = new Grid
        {
            Width = width,
            Height = height,
            Clip = new RectangleGeometry(new Rect(0, 0, width, height), radius, radius)
        };

        grid.Children.Add(new Border
        {
            Background = new LinearGradientBrush(
                (Color)ColorConverter.ConvertFromString("#3B4B72"),
                (Color)ColorConverter.ConvertFromString("#1E2A42"),
                45)
        });

        var displayName = DisplayName(game);
        var letter = displayName.Length > 0 ? displayName[..1].ToUpperInvariant() : "G";
        grid.Children.Add(new TextBlock
        {
            Text = letter,
            FontSize = Math.Max(22, height * 0.34),
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White,
            Opacity = 0.75,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });

        var coverFile = GameCoverCache.LocalPath(game.AppId);
        var coverSource = coverFile ?? CoverUrlFor(game);
        if (!string.IsNullOrWhiteSpace(coverSource))
        {
            try
            {
                var image = new Image
                {
                    Width = width,
                    Height = height,
                    Stretch = Stretch.UniformToFill
                };
                image.ImageFailed += (_, _) => image.Visibility = Visibility.Collapsed;

                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(coverSource, UriKind.Absolute);
                bitmap.DecodePixelWidth = 400;
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bitmap.EndInit();
                image.Source = bitmap;
                grid.Children.Add(image);
            }
            catch
            {
                // 封面加载失败时保留字母底板。
            }
        }

        return grid;
    }
}
