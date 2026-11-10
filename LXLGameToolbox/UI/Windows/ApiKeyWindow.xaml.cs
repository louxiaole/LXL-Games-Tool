using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using LXLGameToolbox.Core;

namespace LXLGameToolbox.UI.Windows;

/// <summary>站点 API Key 配置弹窗：从 MOD 板块打开，填好后保存到本机配置。</summary>
public partial class ApiKeyWindow : Window
{
    public ApiKeyWindow()
    {
        InitializeComponent();
        CurseForgeKeyBox.Password = ConfigStore.Current.CurseForgeApiKey;
        NexusKeyBox.Password = ConfigStore.Current.NexusApiKey;
        Loaded += (_, _) => ThemeManager.ApplyUiScale(this);
        RefreshStatus();
    }

    private void RefreshStatus()
    {
        var cf = CurseForgeClient.IsConfigured ? "CurseForge 已配置" : "CurseForge 未配置";
        var nx = NexusClient.IsConfigured ? "Nexus 已配置" : "Nexus 未配置";
        StatusText.Text = $"当前状态：{cf}，{nx}。保存后回到游戏专区即可按新 Key 重新列出 MOD。";
    }

    private void SaveCurseForge_Click(object sender, RoutedEventArgs e)
    {
        ConfigStore.Current.CurseForgeApiKey = CurseForgeKeyBox.Password.Trim();
        ConfigStore.Save();
        CurseForgeKeyBox.Password = ConfigStore.Current.CurseForgeApiKey;
        RefreshStatus();
        AppState.SetStatus(CurseForgeClient.IsConfigured ? "CurseForge API Key 已保存" : "已清除 CurseForge API Key");
    }

    private void SaveNexus_Click(object sender, RoutedEventArgs e)
    {
        ConfigStore.Current.NexusApiKey = NexusKeyBox.Password.Trim();
        ConfigStore.Save();
        NexusKeyBox.Password = ConfigStore.Current.NexusApiKey;
        RefreshStatus();
        AppState.SetStatus(NexusClient.IsConfigured ? "Nexus API Key 已保存" : "已清除 Nexus API Key");
    }

    // ---- 显示 / 隐藏 Key：PasswordBox 与明文 TextBox 双向同步 ----

    private void CurseForgeKey_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (CurseForgeKeyPlain.IsVisible) CurseForgeKeyPlain.Text = CurseForgeKeyBox.Password;
    }

    private void CurseForgeKeyPlain_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (CurseForgeKeyPlain.IsVisible) CurseForgeKeyBox.Password = CurseForgeKeyPlain.Text;
    }

    private void NexusKey_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (NexusKeyPlain.IsVisible) NexusKeyPlain.Text = NexusKeyBox.Password;
    }

    private void NexusKeyPlain_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (NexusKeyPlain.IsVisible) NexusKeyBox.Password = NexusKeyPlain.Text;
    }

    private void ToggleCurseForgeReveal_Click(object sender, RoutedEventArgs e) =>
        ToggleReveal(CurseForgeKeyBox, CurseForgeKeyPlain, CurseForgeRevealButton);

    private void ToggleNexusReveal_Click(object sender, RoutedEventArgs e) =>
        ToggleReveal(NexusKeyBox, NexusKeyPlain, NexusRevealButton);

    private static void ToggleReveal(System.Windows.Controls.PasswordBox pwd,
        System.Windows.Controls.TextBox plain, System.Windows.Controls.Button toggle)
    {
        var reveal = plain.Visibility != Visibility.Visible;
        if (reveal)
        {
            plain.Text = pwd.Password;
            pwd.Visibility = Visibility.Collapsed;
            plain.Visibility = Visibility.Visible;
            toggle.Content = "隐藏";
            plain.Focus();
            plain.CaretIndex = plain.Text.Length;
        }
        else
        {
            pwd.Password = plain.Text;
            plain.Visibility = Visibility.Collapsed;
            pwd.Visibility = Visibility.Visible;
            toggle.Content = "显示";
            pwd.Focus();
        }
    }

    private async void TestCurseForge_Click(object sender, RoutedEventArgs e)
    {
        await RunKeyTestAsync(CurseForgeKeyBox, CurseForgeTestResult, CurseForgeTestButton,
            text => CurseForgeClient.TestKeyAsync(text));
    }

    private async void TestNexus_Click(object sender, RoutedEventArgs e)
    {
        await RunKeyTestAsync(NexusKeyBox, NexusTestResult, NexusTestButton,
            text => NexusClient.TestKeyAsync(text));
    }

    private static async Task RunKeyTestAsync(System.Windows.Controls.PasswordBox input,
        System.Windows.Controls.TextBlock result, System.Windows.Controls.Button button,
        Func<string, Task<(bool Ok, string Message)>> test)
    {
        var label = button.Content;
        result.Visibility = Visibility.Visible;
        result.Text = "测试中…";
        result.Foreground = (System.Windows.Media.Brush)result.FindResource("TextSecondaryBrush");
        button.IsEnabled = false;
        button.Content = "测试中…";
        try
        {
            var (ok, message) = await test(input.Password);
            result.Text = message;
            result.Foreground = (System.Windows.Media.Brush)result.FindResource(ok ? "SuccessBrush" : "DangerBrush");
            AppState.SetStatus(message);
        }
        finally
        {
            button.Content = label;
            button.IsEnabled = true;
        }
    }

    private void SaveAndClose_Click(object sender, RoutedEventArgs e)
    {
        SaveCurseForge_Click(sender, e);
        SaveNexus_Click(sender, e);
        Close();
    }

    private void ToggleGuide_Click(object sender, RoutedEventArgs e)
    {
        var show = GuidePanel.Visibility != Visibility.Visible;
        GuidePanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        GuideButton.Content = show ? "收起教程" : "查看获取教程";
    }

    private void ToggleNexusGuide_Click(object sender, RoutedEventArgs e)
    {
        var show = NexusGuidePanel.Visibility != Visibility.Visible;
        NexusGuidePanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        NexusGuideButton.Content = show ? "收起 Nexus 教程" : "查看 Nexus 获取教程";
    }

    private void OpenCurseForge_Click(object sender, RoutedEventArgs e) =>
        OpenExternal("https://console.curseforge.com/#/api-keys", "CurseForge 控制台");

    private void OpenNexus_Click(object sender, RoutedEventArgs e) =>
        OpenExternal("https://www.nexusmods.com/users/myaccount?tab=api+access", "Nexus API Key 页面");

    private static void OpenExternal(string url, string name)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"无法打开{name}：{ex.Message}", "打开失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
