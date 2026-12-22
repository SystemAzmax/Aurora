using WallpaperChanger.Core.Models;
using WallpaperChanger.Infrastructure.DesktopWallpaper;
using WallpaperChanger.Infrastructure.DesktopWallpaper.Interop;

namespace WallpaperChanger.Tests.Infrastructure;

public class DesktopWallpaperServiceTests
{
    [Theory]
    [InlineData(DesktopWallpaperPosition.Center, ImageFit.Center)]
    [InlineData(DesktopWallpaperPosition.Stretch, ImageFit.Stretch)]
    [InlineData(DesktopWallpaperPosition.Fit, ImageFit.Fit)]
    [InlineData(DesktopWallpaperPosition.Fill, ImageFit.Fill)]
    [InlineData(DesktopWallpaperPosition.Tile, ImageFit.Fill)] // モニターごとの画像では並べて表示できない
    [InlineData(DesktopWallpaperPosition.Span, ImageFit.Fill)]
    internal void Windowsの調整方法を表示方法に置き換える(DesktopWallpaperPosition position, ImageFit expected)
    {
        Assert.Equal(expected, DesktopWallpaperService.ToImageFit(position));
    }
}
