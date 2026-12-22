using WallpaperChanger.Core.Models;

namespace WallpaperChanger.Tests.Core;

public class SupportedImageFormatsTests
{
    [Theory]
    [InlineData(@"C:\w\a.jpg", true)]
    [InlineData(@"C:\w\a.webp", true)]
    [InlineData(@"C:\w\a.heic", true)]
    [InlineData(@"C:\w\a.HEIF", true)]
    [InlineData(@"C:\w\a.avif", true)]
    [InlineData(@"C:\w\a.gif", false)]
    [InlineData(@"C:\w\a.txt", false)]
    public void 対応する形式か(string path, bool expected)
    {
        Assert.Equal(expected, SupportedImageFormats.IsSupported(path));
    }

    [Theory]
    [InlineData(@"C:\w\a.heic", true)]
    [InlineData(@"C:\w\a.Heif", true)]
    [InlineData(@"C:\w\a.avif", true)]
    [InlineData(@"C:\w\a.jpg", false)]
    [InlineData(@"C:\w\a.png", false)]
    [InlineData(@"C:\w\a.webp", false)]
    public void HEICとAVIFだけを変換してから壁紙にする(string path, bool expected)
    {
        Assert.Equal(expected, SupportedImageFormats.RequiresConversion(path));
    }
}
