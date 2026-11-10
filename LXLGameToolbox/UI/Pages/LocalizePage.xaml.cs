using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LXLGameToolbox.Core;

namespace LXLGameToolbox.UI.Pages;

/// <summary>
/// MOD 汉化页：结构对齐「MOD 下载」专区——首页是游戏卡片，点进游戏后识别已安装 MOD，
/// 对每个 MOD 做文本提取 → 机翻 → 就地写回（自动备份，可还原）。
/// </summary>
public partial class LocalizePage : UserControl
{
    private GameModZone? _zone;
    private string _modDir = "";
    private readonly Dictionary<string, CancellationTokenSource> _running = new();
    private readonly Dictionary<string, (TextBlock Status, ProgressBar Bar)> _modViews = new();
    private bool _batchRunning;

    public LocalizePage()
    {
        InitializeComponent();
        Loaded += (_, _) => ShowHome();
    }

    // ---------- 首页：游戏专区卡片 ----------

    private void ShowHome()
    {
        _zone = null;
        BackButton.Visibility = Visibility.Collapsed;
        HintTextBlock.Text = "选择游戏专区，自动识别已安装的 MOD，提取文本并机翻为中文（写回前自动备份，可一键还原）";
        CardHost.Children.Clear();
        _modViews.Clear();

        List<InstalledGame> installed = new();
        try { installed = InstalledGameScanner.Scan(); } catch { /* 扫描失败仅影响数量徽标 */ }

        foreach (var zone in ModRegistry.Games)
            CardHost.Children.Add(BuildGameCard(zone, installed));

        // 兜底入口：手动选择本地 MOD（zip / 文件夹）
        CardHost.Children.Add(BuildPickCard());
    }

    private Border BuildGameCard(GameModZone zone, List<InstalledGame> installed)
    {
        var game = installed.FirstOrDefault(g => g.GameZoneId == zone.Id);
        var modDir = ResolveModDir(zone, game, false);
        var modCount = 0;
        if (modDir.Length > 0 && Directory.Exists(modDir))
        {
            try { modCount = EnumerateMods(modDir).Count; } catch { /* 计数失败不阻塞卡片 */ }
        }

        var card = CardShell();
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(96) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var cover = new Border { CornerRadius = new CornerRadius(10, 10, 0, 0), ClipToBounds = true };
        var brush = ModAssets.CreateBrush(zone.CoverAsset);
        if (brush != null) cover.Background = brush;
        grid.Children.Add(cover);

        var nameBlock = new TextBlock
        {
            Text = zone.Name,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(12, 10, 12, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetRow(nameBlock, 1);
        grid.Children.Add(nameBlock);

        var statusText = game == null
            ? "未检测到此游戏 · 可选手动目录"
            : modDir.Length == 0 || !Directory.Exists(modDir)
                ? "已安装 · 需手动选择 MOD 目录"
                : $"已安装 · 检测到 {modCount} 个 MOD";
        var status = new TextBlock
        {
            Text = statusText,
            Style = FindResource("HintText") as Style,
            Margin = new Thickness(12, 4, 12, 12),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetRow(status, 2);
        grid.Children.Add(status);

        card.Child = grid;
        card.Cursor = Cursors.Hand;
        card.MouseLeftButtonUp += (_, _) => ShowGame(zone);
        return card;
    }

    private Border BuildPickCard()
    {
        var card = CardShell();
        var panel = new StackPanel { Margin = new Thickness(14), VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(new TextBlock
        {
            Text = "选择本地 MOD",
            FontSize = 14,
            FontWeight = FontWeights.SemiBold
        });
        panel.Children.Add(new TextBlock
        {
            Text = "直接挑选一个 MOD 文件夹或 zip 压缩包进行汉化，适用于未识别出的游戏",
            Style = FindResource("HintText") as Style,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0)
        });
        card.Child = panel;
        card.Cursor = Cursors.Hand;
        card.MouseLeftButtonUp += (_, _) =>
        {
            var path = PickModPath();
            if (path.Length > 0) AddLooseModCard(path);
        };
        return card;
    }

    // ---------- 专区页：该游戏已安装的 MOD 列表 ----------

    private void ShowGame(GameModZone zone)
    {
        _zone = zone;
        BackButton.Visibility = Visibility.Visible;
        CardHost.Children.Clear();
        _modViews.Clear();

        List<InstalledGame> installed = new();
        try { installed = InstalledGameScanner.Scan(); } catch { /* 忽略 */ }

        var game = installed.FirstOrDefault(g => g.GameZoneId == zone.Id);
        _modDir = ResolveModDir(zone, game, true);

        if (game == null)
            HintTextBlock.Text = $"{zone.Name}：未检测到游戏安装，可手动选择 MOD 目录或直接用本地 MOD";
        else if (_modDir.Length == 0)
            HintTextBlock.Text = $"{zone.Name}：已检测到游戏，但未定位 MOD 目录，请手动选择";

        if (_modDir.Length == 0)
        {
            CardHost.Children.Add(BuildDirPickCard(zone));
            CardHost.Children.Add(BuildPickCard());
            return;
        }

        HintTextBlock.Text = $"{zone.Name} · MOD 目录：{_modDir}";
        CardHost.Children.Add(BuildDirPickCard(zone));

        var mods = new List<string>();
        try
        {
            mods = EnumerateMods(_modDir);
        }
        catch (Exception ex)
        {
            Logger.Info("枚举 MOD 目录失败：" + ex.Message);
        }

        if (mods.Count == 0)
            CardHost.Children.Add(BuildHintCard(
                "此目录下还没有发现 MOD。把 MOD 解压为该目录下的子文件夹，或直接放入 zip / dll / pak 文件后回到上一页重新进入即可识别。"));
        else
            CardHost.Children.Add(BuildBatchCard(mods));

        foreach (var mod in mods.OrderBy(Path.GetFileName))
            CardHost.Children.Add(BuildModCard(mod));
    }

    /// <summary>
    /// 识别 MOD 目录下的 MOD：每个子文件夹算一个 MOD；zip 压缩包、单文件 MOD（dll / pak / jar）也列入。
    /// </summary>
    private static List<string> EnumerateMods(string modDir)
    {
        var mods = new List<string>();
        mods.AddRange(Directory.EnumerateDirectories(modDir));
        foreach (var pattern in new[] { "*.zip", "*.dll", "*.pak", "*.jar" })
            mods.AddRange(Directory.EnumerateFiles(modDir, pattern));
        return mods;
    }

    // ---------- 一键汉化 ----------

    private CancellationTokenSource? _batchCts;

    private Border BuildBatchCard(List<string> mods)
    {
        var card = WideCardShell();
        var grid = new Grid { Margin = new Thickness(14) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel();
        left.Children.Add(new TextBlock { Text = "一键汉化", FontSize = 14, FontWeight = FontWeights.SemiBold });
        var status = new TextBlock
        {
            Text = $"逐个汉化本专区识别到的 {mods.Count} 个 MOD（每个写回前都会单独备份，可随时取消）",
            Style = FindResource("HintText") as Style,
            Margin = new Thickness(0, 4, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        left.Children.Add(status);
        var bar = new ProgressBar
        {
            Style = FindResource("PclProgressBar") as Style,
            Height = 6,
            Margin = new Thickness(0, 8, 0, 0),
            Visibility = Visibility.Collapsed,
            Minimum = 0,
            Maximum = 100
        };
        left.Children.Add(bar);
        grid.Children.Add(left);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var startButton = new Button
        {
            Content = "一键汉化全部",
            Style = FindResource("AccentButton") as Style,
            Padding = new Thickness(14, 6, 14, 6)
        };
        var cancelButton = new Button
        {
            Content = "取消",
            Style = FindResource("GhostButton") as Style,
            Padding = new Thickness(14, 6, 14, 6),
            Margin = new Thickness(8, 0, 0, 0),
            Visibility = Visibility.Collapsed
        };
        actions.Children.Add(startButton);
        actions.Children.Add(cancelButton);
        Grid.SetColumn(actions, 1);
        grid.Children.Add(actions);

        startButton.Click += async (_, _) =>
            await RunBatchAsync(mods, status, bar, startButton, cancelButton);
        cancelButton.Click += (_, _) => _batchCts?.Cancel();

        card.Child = grid;
        return card;
    }

    /// <summary>批量：先扫描全部 MOD 汇总条目数，一次确认后逐个汉化；每个 MOD 仍单独备份，失败不影响后续。</summary>
    private async Task RunBatchAsync(List<string> mods, TextBlock status, ProgressBar bar,
        Button startButton, Button cancelButton)
    {
        if (_batchRunning) return;
        _batchRunning = true;
        _batchCts = new CancellationTokenSource();
        var token = _batchCts.Token;
        startButton.IsEnabled = false;
        cancelButton.Visibility = Visibility.Visible;
        bar.Visibility = Visibility.Visible;
        bar.Value = 0;

        try
        {
            // 1. 扫描汇总
            var scans = new List<(string Path, ModLocalizeScan Scan)>();
            var scanned = 0;
            foreach (var mod in mods)
            {
                token.ThrowIfCancellationRequested();
                var name = Path.GetFileName(mod.TrimEnd(Path.DirectorySeparatorChar));
                status.Text = $"正在扫描 {++scanned}/{mods.Count} · {name}";
                try
                {
                    var scan = await Task.Run(() => ModLocalizer.Scan(mod), token);
                    if (scan.TotalEntries > 0) scans.Add((mod, scan));
                    else if (_modViews.TryGetValue(mod, out var view))
                        view.Status.Text = "没有需要翻译的文本，已跳过";
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    Logger.Info($"扫描 {name} 失败：{ex.Message}");
                }
            }

            if (scans.Count == 0)
            {
                status.Text = "所有 MOD 都没有可汉化的文本";
                return;
            }

            var totalEntries = scans.Sum(s => s.Scan.TotalEntries);
            var confirm = MessageBox.Show(
                $"将对 {scans.Count} 个 MOD 共约 {totalEntries} 条文本执行一键汉化。\n" +
                "每个 MOD 写回前都会单独备份，可随时还原。\n\n开始？",
                "一键汉化", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes)
            {
                status.Text = "已取消";
                return;
            }

            // 2. 逐个汉化
            var done = 0;
            var okCount = 0;
            var translatedTotal = 0;
            foreach (var (path, scan) in scans)
            {
                token.ThrowIfCancellationRequested();
                var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar));
                status.Text = $"汉化中 {done + 1}/{scans.Count} · {name}";

                var progress = new Progress<LocalizeProgress>(p =>
                {
                    var percent = scan.TotalEntries > 0 ? p.DoneEntries * 100.0 / scan.TotalEntries : 0;
                    if (_modViews.TryGetValue(path, out var view))
                    {
                        view.Bar.Visibility = Visibility.Visible;
                        view.Bar.Value = percent;
                        view.Status.Text = $"汉化中 {p.FileIndex}/{p.FileTotal} · {p.FileName}（{p.DoneEntries}/{p.TotalEntries} 条）";
                    }
                });

                try
                {
                    var result = await ModLocalizer.LocalizeAsync(scan, progress, token);
                    okCount++;
                    translatedTotal += result.TranslatedEntries;
                    if (_modViews.TryGetValue(path, out var view))
                    {
                        view.Bar.Value = 100;
                        view.Status.Text = $"完成：翻译 {result.TranslatedEntries} 条，写入 {result.FilesWritten} 个文件（已备份，可还原）";
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    Logger.Error($"一键汉化 {name} 失败：{ex.Message}");
                    if (_modViews.TryGetValue(path, out var view))
                        view.Status.Text = "汉化失败：" + ex.Message;
                }

                done++;
                bar.Value = done * 100.0 / scans.Count;
            }

            status.Text = $"一键汉化完成：{okCount}/{scans.Count} 个 MOD，共翻译 {translatedTotal} 条（均已备份）";
            AppState.SetStatus($"一键汉化完成：{okCount} 个 MOD，{translatedTotal} 条文本");
        }
        catch (OperationCanceledException)
        {
            status.Text = "已取消（已完成的 MOD 不受影响，均可还原）";
        }
        finally
        {
            _batchRunning = false;
            _batchCts?.Dispose();
            _batchCts = null;
            startButton.IsEnabled = true;
            cancelButton.Visibility = Visibility.Collapsed;
        }
    }

    private Border BuildDirPickCard(GameModZone zone)
    {
        var card = WideCardShell();
        var panel = new StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(new TextBlock { Text = "MOD 目录", FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock
        {
            Text = _modDir.Length > 0 ? _modDir : "未设置，点击选择该游戏的 MOD 目录",
            Style = FindResource("HintText") as Style,
            Margin = new Thickness(0, 4, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        card.Child = panel;
        card.Cursor = Cursors.Hand;
        card.MouseLeftButtonUp += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "选择 " + zone.Name + " 的 MOD 目录" };
            if (dialog.ShowDialog() != true) return;
            ConfigStore.Current.GameModDirs[zone.Id] = dialog.FolderName;
            ConfigStore.Save();
            ShowGame(zone);
        };
        return card;
    }

    private Border BuildModCard(string modPath)
    {
        var name = Path.GetFileName(modPath.TrimEnd(Path.DirectorySeparatorChar));
        var info = Directory.Exists(modPath) ? ModInfoReader.Read(modPath) : null;
        if (info != null && info.Name.Length > 0) name = info.Name;

        // 单文件二进制 MOD（dll / pak / jar）：能列出展示，但没有可提取的文本，不提供汉化
        var isLooseBinary = File.Exists(modPath) &&
            !modPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

        var card = WideCardShell();
        var grid = new Grid { Margin = new Thickness(14) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel();
        left.Children.Add(new TextBlock
        {
            Text = name,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        var detail = info != null && info.Version.Length > 0 ? "版本 " + info.Version + " · " : "";
        if (isLooseBinary) detail += "单文件 MOD（二进制，无可汉化文本）· ";
        var statusBlock = new TextBlock
        {
            Text = detail + Path.GetFileName(modPath),
            Style = FindResource("HintText") as Style,
            Margin = new Thickness(0, 4, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        left.Children.Add(statusBlock);

        var bar = new ProgressBar
        {
            Style = FindResource("PclProgressBar") as Style,
            Height = 6,
            Margin = new Thickness(0, 8, 0, 0),
            Visibility = Visibility.Collapsed,
            Minimum = 0,
            Maximum = 100
        };
        left.Children.Add(bar);
        _modViews[modPath] = (statusBlock, bar);
        grid.Children.Add(left);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var runButton = new Button
        {
            Content = "汉化",
            Style = FindResource("AccentButton") as Style,
            Padding = new Thickness(14, 6, 14, 6),
            IsEnabled = !isLooseBinary,
            ToolTip = isLooseBinary ? "单文件二进制 MOD 没有可提取的文本，无法汉化" : null
        };
        var restoreButton = new Button
        {
            Content = "还原",
            Style = FindResource("OutlineButton") as Style,
            Padding = new Thickness(14, 6, 14, 6),
            Margin = new Thickness(8, 0, 0, 0)
        };
        var openButton = new Button
        {
            Content = "打开",
            Style = FindResource("GhostButton") as Style,
            Padding = new Thickness(14, 6, 14, 6),
            Margin = new Thickness(8, 0, 0, 0)
        };
        actions.Children.Add(runButton);
        actions.Children.Add(restoreButton);
        actions.Children.Add(openButton);
        Grid.SetColumn(actions, 1);
        grid.Children.Add(actions);

        runButton.Click += async (_, _) => await RunLocalizeAsync(modPath, name, statusBlock, bar, runButton);
        restoreButton.Click += (_, _) => RestoreLatest(modPath, statusBlock);
        openButton.Click += (_, _) => OpenPath(Directory.Exists(modPath) ? modPath : Path.GetDirectoryName(modPath) ?? _modDir);

        card.Child = grid;
        return card;
    }

    /// <summary>首页「选择本地 MOD」入口挑选后，直接以单卡形式操作。</summary>
    private void AddLooseModCard(string path)
    {
        CardHost.Children.Clear();
        BackButton.Visibility = Visibility.Visible;
        HintTextBlock.Text = "本地 MOD：" + path;
        CardHost.Children.Add(BuildModCard(path));
    }

    // ---------- 汉化执行 ----------

    private async Task RunLocalizeAsync(string modPath, string name, TextBlock status, ProgressBar bar, Button button)
    {
        if (_batchRunning || _running.ContainsKey(modPath)) return;
        using var cts = new CancellationTokenSource();
        _running[modPath] = cts;
        button.IsEnabled = false;
        bar.Visibility = Visibility.Visible;
        bar.Value = 0;

        try
        {
            status.Text = "正在扫描文本文件…";
            var scan = await Task.Run(() => ModLocalizer.Scan(modPath), cts.Token);

            if (scan.TotalEntries == 0)
            {
                status.Text = scan.Unsupported.Count > 0
                    ? $"没有可汉化的文本文件；含 {scan.Unsupported.Count} 个不支持的二进制文件（{Path.GetFileName(scan.Unsupported[0])} 等）"
                    : "没有发现需要翻译的文本";
                return;
            }

            var confirm = MessageBox.Show(
                $"「{name}」扫描到 {scan.Files.Count} 个可汉化文本文件，共约 {scan.TotalEntries} 条文本。" +
                (scan.Unsupported.Count > 0 ? $"\n另有 {scan.Unsupported.Count} 个二进制文件不支持汉化（不会改动）。" : "") +
                "\n\n写回前会自动备份整个 MOD，可一键还原。开始汉化？",
                "开始汉化", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes)
            {
                status.Text = "已取消";
                return;
            }

            var progress = new Progress<LocalizeProgress>(p =>
            {
                bar.Value = scan.TotalEntries > 0 ? p.DoneEntries * 100.0 / scan.TotalEntries : 0;
                status.Text = $"汉化中 {p.FileIndex}/{p.FileTotal} · {p.FileName}（{p.DoneEntries}/{p.TotalEntries} 条）";
            });

            var result = await ModLocalizer.LocalizeAsync(scan, progress, cts.Token);
            bar.Value = 100;
            status.Text = $"完成：翻译 {result.TranslatedEntries} 条，写入 {result.FilesWritten} 个文件" +
                          (result.SkippedEntries > 0 ? $"，跳过 {result.SkippedEntries} 条" : "") + "（已备份，可还原）";
            AppState.SetStatus($"汉化完成：{name}（{result.TranslatedEntries} 条）");
            Logger.Info($"MOD 汉化完成：{modPath}，翻译 {result.TranslatedEntries} 条");
        }
        catch (OperationCanceledException)
        {
            status.Text = "已取消";
        }
        catch (Exception ex)
        {
            Logger.Error("MOD 汉化失败：" + ex.Message);
            status.Text = "汉化失败：" + ex.Message;
        }
        finally
        {
            _running.Remove(modPath);
            button.IsEnabled = true;
        }
    }

    /// <summary>还原该 MOD 最近一次备份。</summary>
    private void RestoreLatest(string modPath, TextBlock status)
    {
        var backup = ModLocalizer.ListBackups()
            .FirstOrDefault(b => string.Equals(b.ModPath, modPath, StringComparison.OrdinalIgnoreCase));
        if (backup == null)
        {
            status.Text = "没有找到此 MOD 的汉化备份";
            return;
        }

        var confirm = MessageBox.Show(
            $"用 {backup.Time} 的备份还原「{Path.GetFileName(modPath)}」？\n当前内容将被备份时的原文覆盖。",
            "还原备份", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        status.Text = ModLocalizer.Restore(backup) ? "已还原为汉化前的原文" : "还原失败，详见日志";
    }

    // ---------- 工具 ----------

    private string ResolveModDir(GameModZone zone, InstalledGame? game, bool allowPrompt)
    {
        if (ConfigStore.Current.GameModDirs.TryGetValue(zone.Id, out var configured) &&
            !string.IsNullOrWhiteSpace(configured))
            return configured;

        var suggested = game?.SuggestedModsPath ?? "";
        if (suggested.Length > 0 && Directory.Exists(suggested)) return suggested;

        if (allowPrompt && game != null && !string.IsNullOrWhiteSpace(game.InstallPath))
        {
            var fallback = Path.Combine(game.InstallPath, "Mods");
            if (Directory.Exists(fallback)) return fallback;
        }
        return "";
    }

    private static string PickModPath()
    {
        var fileDialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择 MOD 压缩包（或点「取消」改选文件夹）",
            Filter = "MOD 压缩包 (*.zip)|*.zip"
        };
        if (fileDialog.ShowDialog() == true) return fileDialog.FileName;

        var folderDialog = new Microsoft.Win32.OpenFolderDialog { Title = "选择 MOD 文件夹" };
        return folderDialog.ShowDialog() == true ? folderDialog.FolderName : "";
    }

    private static void OpenPath(string path)
    {
        try
        {
            if (Directory.Exists(path)) Process.Start("explorer.exe", path);
        }
        catch (Exception ex)
        {
            Logger.Info("打开目录失败：" + ex.Message);
        }
    }

    private void Back_Click(object sender, RoutedEventArgs e) => ShowHome();

    private Border CardShell() => new()
    {
        Style = FindResource("Card") as Style,
        Width = 216,
        Margin = new Thickness(0, 0, 12, 12)
    };

    private Border WideCardShell() => new()
    {
        Style = FindResource("FlatCard") as Style,
        Margin = new Thickness(0, 0, 12, 12),
        Padding = new Thickness(0)
    };

    private Border BuildHintCard(string text)
    {
        var card = WideCardShell();
        card.Child = new TextBlock
        {
            Text = text,
            Style = FindResource("HintText") as Style,
            Margin = new Thickness(14, 12, 14, 12)
        };
        return card;
    }
}
