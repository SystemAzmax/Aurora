using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.Logging.Abstractions;
using WallpaperChanger.Core.Models;
using WallpaperChanger.Infrastructure.Imaging;
using WallpaperChanger.Tests.Fakes;

namespace WallpaperChanger.Tests.Infrastructure;

/// <summary>
/// 実際に画像ファイルを作り、ヘッダーから幅と高さを読めることを確かめる。
/// </summary>
public sealed class WicImageDimensionsReaderTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly WicImageDimensionsReader _sut = new(NullLogger<WicImageDimensionsReader>.Instance);

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task 画像の幅と高さを読む()
    {
        string path = CreatePng("a.png", 300, 200);

        ImageDimensions? dimensions = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(new ImageDimensions(300, 200), dimensions);
    }

    [Theory]
    [InlineData(1, 200, 100)]
    [InlineData(6, 100, 200)] // 90° 回転する写真は縦横を入れ替える
    [InlineData(8, 100, 200)]
    public async Task 撮影時の向きを反映した縦横を返す(int orientation, int width, int height)
    {
        string path = WicWallpaperComposerTests.CreateQuadrantJpeg(_temp.Path, $"o{orientation}.jpg", orientation);

        ImageDimensions? dimensions = await _sut.ReadAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(new ImageDimensions(width, height), dimensions);
    }

    [Fact]
    public async Task 読めない画像と無いファイルはnullを返す()
    {
        string broken = _temp.CreateFile("broken.jpg");
        File.WriteAllText(broken, "not an image");

        Assert.Null(await _sut.ReadAsync(broken, TestContext.Current.CancellationToken));
        Assert.Null(await _sut.ReadAsync(Path.Combine(_temp.Path, "missing.png"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ファイルが変わったら読み直す()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string path = CreatePng("a.png", 300, 200);
        await _sut.ReadAsync(path, ct);

        CreatePng("a.png", 100, 400);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));

        Assert.Equal(new ImageDimensions(100, 400), await _sut.ReadAsync(path, ct));
    }

    private string CreatePng(string name, int width, int height)
    {
        byte[] pixels = new byte[width * height * 4];
        BitmapSource bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        string path = Path.Combine(_temp.Path, name);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }
}
