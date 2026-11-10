using System.Windows.Media;
using System.Windows.Media.Imaging;
using LXLGameToolbox.Core;

namespace LXLGameToolbox.UI;

/// <summary>加载 Assets\mods 下随程序发布的游戏宣传封面（Steam 官方头图等）。</summary>
public static class ModAssets
{
    private static readonly Dictionary<string, BitmapSource?> Cache = new();

    public static BitmapSource? Load(string asset)
    {
        if (string.IsNullOrEmpty(asset)) return null;
        if (Cache.TryGetValue(asset, out var cached)) return cached;

        BitmapSource? image = null;
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri($"pack://application:,,,/Assets/mods/{asset}");
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 1024;
            bitmap.EndInit();
            bitmap.Freeze();
            image = bitmap;
        }
        catch (Exception ex)
        {
            Logger.Info($"加载 MOD 封面 {asset} 失败：{ex.Message}");
        }

        Cache[asset] = image;
        return image;
    }

    /// <summary>生成可直接用于 Border.Background 的画刷（圆角边框会自动裁切）。</summary>
    public static ImageBrush? CreateBrush(string asset, Stretch stretch = Stretch.UniformToFill)
    {
        var image = Load(asset);
        if (image == null) return null;

        var brush = new ImageBrush(image) { Stretch = stretch };
        brush.Freeze();
        return brush;
    }

    /// <summary>从本地缓存文件（Data\covers 下已下载的 Steam 封面）生成画刷。</summary>
    public static ImageBrush? CreateBrushFromFile(string path, Stretch stretch = Stretch.UniformToFill)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(path);
            bitmap.DecodePixelWidth = 640;
            bitmap.EndInit();
            bitmap.Freeze();

            var brush = new ImageBrush(bitmap) { Stretch = stretch };
            brush.Freeze();
            return brush;
        }
        catch (Exception ex)
        {
            Logger.Info($"读取本地封面 {path} 失败：{ex.Message}");
            return null;
        }
    }
}
