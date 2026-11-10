using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using LXLGameToolbox.Core;

namespace LXLGameToolbox.UI.Pages;

/// <summary>左侧导航「赞助支持」：微信 / 支付宝收款码与爱发电链接。</summary>
public partial class SponsorPage : UserControl
{
    private const string AfdianUrl = "https://afdian.com/a/LX_Games520";

    public SponsorPage()
    {
        InitializeComponent();
    }

    private void OpenAfdian_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(AfdianUrl) { UseShellExecute = true });
            AppState.SetStatus("正在打开爱发电赞助页");
            Logger.Info($"打开爱发电：{AfdianUrl}");
        }
        catch (Exception ex)
        {
            Logger.Error("打开爱发电失败：" + ex.Message);
            AppState.SetStatus("打开爱发电失败：" + ex.Message);
        }
    }
}
