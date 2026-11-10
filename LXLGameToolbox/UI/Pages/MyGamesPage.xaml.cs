using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
        GamePanel.Children.Add(CreateSectionTitle("MOD 管理设置", 22));
        GamePanel.Children.Add(BuildModsSettings(game, modsPath));

        GamePanel.Children.Add(CreateSectionTitle("已安装的 MOD", 22));
        var list = new StackPanel();
        _modsList = list;
        _modsCount = new TextBlock
        {
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(2, 6, 0, 0)
        };
        GamePanel.Children.Add(_modsCount);
        GamePanel.Children.Add(list);
        RefreshModsList(game, modsPath);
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
        actions.Children.Add(CreateAction("打开游戏目录", () => OpenFolder(game.InstallPath)));
        if (!string.IsNullOrEmpty(game.GameZoneId))
            actions.Children.Add(CreateAction("进入 MOD 专区", () => JumpToModZone(game)));
        body.Children.Add(actions);

        grid.Children.Add(body);
        card.Child = grid;
        return card;
    }

    private Border BuildModsSettings(InstalledGame game, string modsPath)
    {
        var card = new Border
        {
            Style = (Style)FindResource("FlatCard"),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 10, 0, 0)
        };

        var stack = new StackPanel();

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var info = new StackPanel();
        info.Children.Add(new TextBlock { Text = "MOD 目录", Style = (Style)FindResource("CaptionText") });
        info.Children.Add(new TextBlock
        {
            Text = modsPath,
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0),
            Foreground = (Brush)FindResource("TextSecondaryBrush")
        });
        var exists = Directory.Exists(modsPath);
        info.Children.Add(new TextBlock
        {
            Text = exists ? "目录已存在，安装 MOD 时会默认放到这里。" : "目录还不存在，点「更改目录」或「创建目录」设置。",
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(0, 5, 0, 0)
        });

        var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(actions, 1);
        actions.Children.Add(CreateAction("更改目录", () => ChooseModsDir(game)));
        if (exists)
        {
            actions.Children.Add(CreateAction("打开 MOD 目录", () => OpenFolder(modsPath)));
        }
        else
        {
            actions.Children.Add(CreateAction("创建目录", () =>
            {
                try
                {
                    Directory.CreateDirectory(modsPath);
                    ShowGame(game);
                    AppState.SetStatus("已创建 MOD 目录：" + modsPath);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("创建目录失败：" + ex.Message, "MOD 管理", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }));
        }
        actions.Children.Add(CreateAction("刷新列表", () => RefreshModsList(game, ModsPathFor(game))));

        // 直接跳到工具箱里这款游戏的 MOD 下载板块；还没有专区的游戏跳到 MOD 专区首页
        var hasZone = !string.IsNullOrEmpty(game.GameZoneId) && ModRegistry.FindGame(game.GameZoneId) != null;
        actions.Children.Add(CreateAction(hasZone ? "去 MOD 专区下载" : "打开 MOD 专区",
            () => JumpToModZone(game)));

        row.Children.Add(info);
        row.Children.Add(actions);
        stack.Children.Add(row);

        card.Child = stack;
        return card;
    }

    private void RefreshModsList(InstalledGame game, string modsPath)
    {
        if (_modsList == null) return;
        _modsList.Children.Clear();

        if (!Directory.Exists(modsPath))
        {
            if (_modsCount != null) _modsCount.Text = "MOD 目录不存在。";
            return;
        }

        List<string> entries;
        try
        {
            entries = Directory.EnumerateFileSystemEntries(modsPath)
                .OrderBy(path => Path.GetFileName(path), StringComparer.CurrentCultureIgnoreCase)
                .Take(150)
                .ToList();
        }
        catch (Exception ex)
        {
            Logger.Info("读取 MOD 目录失败：" + ex.Message);
            if (_modsCount != null) _modsCount.Text = "读取 MOD 目录失败：" + ex.Message;
            return;
        }

        if (_modsCount != null)
        {
            var disabled = entries.Count(IsDisabledPath);
            _modsCount.Text = entries.Count == 0
                ? "这个目录里还没有 MOD，下载时点「直接安装」会自动装到这里。"
                : $"共 {entries.Count} 项" + (disabled > 0 ? $"（{disabled} 项已禁用）" : "") +
                  " · 点卡片展开详情、检查版本，也可以单独启用 / 禁用 / 删除。";
        }

        if (entries.Count == 0) return;

        foreach (var entry in entries)
            _modsList.Children.Add(CreateModCard(game, entry));
    }

    private const string DisabledSuffix = ".disabled";

    private static bool IsDisabledPath(string path) =>
        path.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>一张 MOD 卡片：名称、版本、类型、功能简介、作者与修改日期；点击卡片展开详情与版本。</summary>
    private FrameworkElement CreateModCard(InstalledGame game, string path)
    {
        var isDir = Directory.Exists(path);
        var info = ModInfoReader.Read(path);
        var disabled = IsDisabledPath(path);
        var displayPath = disabled ? path[..^DisabledSuffix.Length] : path;
        var displayName = info.Name.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase)
            ? info.Name[..^DisabledSuffix.Length]
            : info.Name;

        // 外层不透明底板：卡片与展开后的说明、检查更新、历史版本都放在它里面，
        // 避免页面透明背景让壁纸透上来，导致文字看不清
        var shell = new Border
        {
            Background = (Brush)FindResource("OpaqueBackgroundBrush"),
            BorderBrush = (Brush)FindResource("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Margin = new Thickness(0, 5, 0, 0)
        };

        var card = new Border
        {
            Background = Brushes.Transparent,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 9, 12, 9),
            Margin = new Thickness(0),
            Cursor = Cursors.Hand
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.Children.Add(new TextBlock
        {
            Text = isDir ? "\uE8B7" : "\uE8A5",
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = 15,
            Opacity = disabled ? 0.35 : 0.6,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 3, 9, 0)
        });

        var body = new StackPanel { Opacity = disabled ? 0.6 : 1 };
        Grid.SetColumn(body, 1);

        var title = new WrapPanel();
        title.Children.Add(new TextBlock
        {
            Text = displayName,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("TextPrimaryBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        });
        if (info.Version.Length > 0)
        {
            var version = CreateBadge("v" + info.Version.TrimStart('v', 'V'));
            version.Margin = new Thickness(8, 0, 0, 0);
            title.Children.Add(version);
        }
        var kind = CreateBadge(info.Kind);
        kind.Margin = new Thickness(6, 0, 0, 0);
        title.Children.Add(kind);
        if (disabled)
        {
            var off = CreateBadge("已禁用");
            off.Margin = new Thickness(6, 0, 0, 0);
            title.Children.Add(off);
        }
        body.Children.Add(title);

        if (info.Description.Length > 0)
        {
            body.Children.Add(new TextBlock
            {
                Text = info.Description,
                Style = (Style)FindResource("HintText"),
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 34,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 4, 0, 0)
            });
        }

        var meta = new List<string>();
        if (info.Author.Length > 0) meta.Add("作者 " + info.Author);
        meta.Add(isDir ? $"{CountFiles(path)} 个文件" : FormatSize(new FileInfo(path).Length));
        meta.Add("修改于 " + (isDir ? Directory.GetLastWriteTime(path) : File.GetLastWriteTime(path)).ToString("yyyy-MM-dd"));
        body.Children.Add(new TextBlock
        {
            Text = string.Join(" · ", meta),
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(0, 3, 0, 0)
        });
        grid.Children.Add(body);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(CreateSmallAction("打开位置", () => OpenFolder(displayPath)));
        actions.Children.Add(CreateSmallAction(disabled ? "启用" : "禁用", () => ToggleMod(game, path)));
        actions.Children.Add(CreateSmallAction("删除", () => DeleteMod(game, path)));
        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);

        card.Child = grid;

        // 点卡片展开：完整说明 + 检查更新 + 可下载的历史版本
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
                await FillInstalledExpansionAsync(game, path, info, expansion);
        };

        var host = new StackPanel();
        host.Children.Add(card);
        host.Children.Add(expansion);
        shell.Child = host;
        return shell;
    }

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

    /// <summary>启用 / 禁用：给文件或文件夹加 .disabled 后缀，BepInEx、SMAPI 等加载器会跳过它。</summary>
    private void ToggleMod(InstalledGame game, string path)
    {
        try
        {
            var disabled = IsDisabledPath(path);
            var target = disabled ? path[..^DisabledSuffix.Length] : path + DisabledSuffix;
            if (!disabled && (File.Exists(target) || Directory.Exists(target)))
            {
                MessageBox.Show("已经存在同名文件，无法禁用。", "MOD 管理",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (disabled && (File.Exists(target) || Directory.Exists(target)))
            {
                MessageBox.Show("同名文件已存在，无法启用。", "MOD 管理",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (Directory.Exists(path)) Directory.Move(path, target);
            else File.Move(path, target);

            RefreshModsList(game, ModsPathFor(game));
            AppState.SetStatus(disabled ? "已启用 MOD" : "已禁用 MOD");
        }
        catch (Exception ex)
        {
            MessageBox.Show("操作失败：" + ex.Message, "MOD 管理",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>删除 MOD：优先移入回收站，可以撤销。</summary>
    private void DeleteMod(InstalledGame game, string path)
    {
        var name = Path.GetFileName(path);
        var confirm = MessageBox.Show(
            $"确定要删除「{name}」吗？\n\n文件会移入回收站，之后可以在回收站里恢复。",
            "删除 MOD", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.OK) return;

        try
        {
            Recycle(path);
            RefreshModsList(game, ModsPathFor(game));
            AppState.SetStatus("已删除 " + name);
        }
        catch (Exception ex)
        {
            Logger.Info("删除 MOD 失败：" + ex.Message);
            MessageBox.Show("删除失败：" + ex.Message, "MOD 管理",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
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

    private static void LaunchGame(InstalledGame game)
    {
        try
        {
            var target = game.LaunchTarget;
            if (string.IsNullOrWhiteSpace(target))
            {
                OpenFolder(game.InstallPath);
                return;
            }

            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            AppState.SetStatus("正在启动 " + game.Name);
        }
        catch (Exception ex)
        {
            MessageBox.Show("启动游戏失败：" + ex.Message, "我的游戏", MessageBoxButton.OK, MessageBoxImage.Warning);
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
