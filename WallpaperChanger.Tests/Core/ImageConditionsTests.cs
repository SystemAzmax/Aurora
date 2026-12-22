using WallpaperChanger.Core.Models;
using WallpaperChanger.Core.Services;

namespace WallpaperChanger.Tests.Core;

public class ImageConditionsTests
{
    [Theory]
    [InlineData(1920, 1080, 4000, 3000, true)]  // 横長に横長
    [InlineData(1920, 1080, 3000, 4000, false)] // 横長に縦長
    [InlineData(1080, 1920, 3000, 4000, true)]  // 縦長に縦長
    [InlineData(1080, 1920, 4000, 3000, false)] // 縦長に横長
    [InlineData(1920, 1080, 3000, 3000, true)]  // 正方形の画像はどちらにも合う
    [InlineData(1000, 1000, 3000, 4000, true)]  // 正方形の表示先にはどちらも合う
    public void 向きの条件(int targetWidth, int targetHeight, int width, int height, bool expected)
    {
        var sut = new ImageConditions(targetWidth, targetHeight, ImageFit.Fill, MatchOrientation: true, SkipSmallImages: false);

        Assert.Equal(expected, sut.Accepts(new ImageDimensions(width, height)));
    }

    [Theory]
    [InlineData(ImageFit.Fill, 960, 540, true)]    // ちょうど 2 倍
    [InlineData(ImageFit.Fill, 959, 540, false)]   // 2 倍を少し超える
    [InlineData(ImageFit.Fill, 1600, 400, false)]  // 縦を埋めるのに 2.7 倍
    [InlineData(ImageFit.Stretch, 1600, 400, false)]
    [InlineData(ImageFit.Fit, 1600, 400, true)]    // 全体を表示では横に合わせて 1.2 倍
    [InlineData(ImageFit.Center, 1600, 400, true)]
    [InlineData(ImageFit.Fit, 900, 500, false)]    // 全体を表示でも 2.1 倍
    public void 大きさの条件(ImageFit fit, int width, int height, bool expected)
    {
        var sut = new ImageConditions(1920, 1080, fit, MatchOrientation: false, SkipSmallImages: true);

        Assert.Equal(expected, sut.Accepts(new ImageDimensions(width, height)));
    }

    [Fact]
    public void 両方の条件を満たす画像だけを選ぶ()
    {
        var sut = new ImageConditions(1920, 1080, ImageFit.Fill, MatchOrientation: true, SkipSmallImages: true);

        Assert.True(sut.Accepts(new ImageDimensions(1920, 1080)));
        Assert.False(sut.Accepts(new ImageDimensions(1080, 1920)));
        Assert.False(sut.Accepts(new ImageDimensions(640, 360)));
    }

    [Fact]
    public void 大きさが0の画像は選ばない()
    {
        var sut = new ImageConditions(1920, 1080, ImageFit.Fill, MatchOrientation: true, SkipSmallImages: false);

        Assert.False(sut.Accepts(new ImageDimensions(0, 0)));
    }
}
