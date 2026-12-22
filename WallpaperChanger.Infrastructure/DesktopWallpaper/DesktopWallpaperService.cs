using WallpaperChanger.Core.Interfaces;
using WallpaperChanger.Core.Models;
using WallpaperChanger.Infrastructure.DesktopWallpaper.Interop;
using WallpaperChanger.Infrastructure.Resources;

namespace WallpaperChanger.Infrastructure.DesktopWallpaper;

/// <summary>
/// IDesktopWallpaper COM API でモニター単位の壁紙を取得・設定する。
/// </summary>
internal sealed class DesktopWallpaperService(DesktopWallpaperComHost comHost) : IWallpaperService
{
    private readonly DesktopWallpaperComHost _comHost = comHost ?? throw new ArgumentNullException(nameof(comHost));

    public Task SetWallpaperAsync(string monitorId, string imagePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(monitorId);
        ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);

        string fullPath = Path.GetFullPath(imagePath);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException(Strings.WallpaperFileNotFound, fullPath);
        }

        return _comHost.InvokeStateChangeAsync(
            $"wallpaper:{monitorId}", wallpaper => wallpaper.SetWallpaper(monitorId, fullPath), cancellationToken);
    }

    public async Task<string?> GetWallpaperAsync(string monitorId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(monitorId);

        string path = await _comHost
            .InvokeAsync(wallpaper => wallpaper.GetWallpaper(monitorId), cancellationToken)
            .ConfigureAwait(false);

        // 単色背景の場合は空文字列が返る
        return string.IsNullOrEmpty(path) ? null : path;
    }

    public async Task<ImageFit> GetWindowsFitAsync(CancellationToken cancellationToken = default)
    {
        DesktopWallpaperPosition position = await _comHost
            .InvokeAsync(wallpaper => wallpaper.GetPosition(), cancellationToken)
            .ConfigureAwait(false);
        return ToImageFit(position);
    }

    internal static ImageFit ToImageFit(DesktopWallpaperPosition position) => position switch
    {
        DesktopWallpaperPosition.Center => ImageFit.Center,
        DesktopWallpaperPosition.Stretch => ImageFit.Stretch,
        DesktopWallpaperPosition.Fit => ImageFit.Fit,
        _ => ImageFit.Fill, // ページ幅に合わせる・並べて表示・スパン
    };

    public Task SetWallpaperEnabledAsync(bool enabled, CancellationToken cancellationToken = default) =>
        _comHost.InvokeStateChangeAsync("enabled", wallpaper => wallpaper.Enable(enabled), cancellationToken);
}
