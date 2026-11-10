using System.IO;
using System.Windows;
using System.Windows.Input;
using LXLGameToolbox.Core;

namespace LXLGameToolbox.UI.Windows;

/// <summary>下载前选择保存目录；可勾选「以后都用这个目录」。</summary>
public partial class DownloadPathWindow : Window
{
    public DownloadPathWindow(string initialDir)
    {
        InitializeComponent();
        PathBox.Text = string.IsNullOrWhiteSpace(initialDir) ? ConfigStore.DownloadDir : initialDir;
        Loaded += (_, _) =>
        {
            ThemeManager.ApplyUiScale(this);
            PathBox.Focus();
            PathBox.SelectAll();
        };
    }

    /// <summary>用户确认后的下载目录。</summary>
    public string SelectedPath { get; private set; } = "";

    /// <summary>是否勾选了「设为默认」。</summary>
    public bool RememberAsDefault { get; private set; }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var current = PathBox.Text.Trim();
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "选择下载位置",
            InitialDirectory = Directory.Exists(current) ? current : AppState.BaseDir
        };
        if (dialog.ShowDialog(this) == true) PathBox.Text = dialog.FolderName;
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        var dir = PathBox.Text.Trim();
        if (dir.Length == 0)
        {
            MessageBox.Show(this, "请先选择一个文件夹。", "选择下载位置",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            Directory.CreateDirectory(dir);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "这个文件夹无法使用：" + ex.Message, "选择下载位置",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SelectedPath = Path.GetFullPath(dir);
        RememberAsDefault = RememberBox.IsChecked == true;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }
}
