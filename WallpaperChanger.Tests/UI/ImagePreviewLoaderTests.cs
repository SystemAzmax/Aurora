using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using WallpaperChanger.Infrastructure.Imaging;
using WallpaperChanger.Tests.Fakes;
using WallpaperChanger.UI.Services;

namespace WallpaperChanger.Tests.UI;

public sealed class ImagePreviewLoaderTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task 上限内の画像は縮小して読み込む()
    {
        string image = CreatePng("ok.png", 200, 100);
        ImagePreviewLoader sut = CreateSut(new ImageSourceLimits { MaxPixelCount = 200 * 100 });

        ImageSource? result = await sut.LoadAsync(image, 50, TestContext.Current.CancellationToken);

        BitmapSource bitmap = Assert.IsAssignableFrom<BitmapSource>(result);
        Assert.Equal(50, bitmap.PixelWidth);
    }

    [Theory]
    [InlineData(1, 50, 25)] // 横長のまま
    [InlineData(3, 50, 25)] // 180° 回転（縦横は変わらない）
    [InlineData(6, 50, 100)] // 90° 回転して縦長になる。表示の幅を指定どおりにする
    [InlineData(8, 50, 100)]
    public async Task 撮影時の向きに従って回転し指定した幅に縮小する(int orientation, int expectedWidth, int expectedHeight)
    {
        string image = Infrastructure.WicWallpaperComposerTests.CreateQuadrantJpeg(_temp.Path, "photo.jpg", orientation);
        ImagePreviewLoader sut = CreateSut(new ImageSourceLimits());

        ImageSource? result = await sut.LoadAsync(image, 50, TestContext.Current.CancellationToken);

        BitmapSource bitmap = Assert.IsAssignableFrom<BitmapSource>(result);
        Assert.Equal(expectedWidth, bitmap.PixelWidth);
        Assert.Equal(expectedHeight, bitmap.PixelHeight);
        Assert.True(bitmap.IsFrozen);
    }

    [Fact]
    public async Task ピクセル数が上限を超える画像は読み込まない()
    {
        string image = CreatePng("big.png", 200, 100);
        ImagePreviewLoader sut = CreateSut(new ImageSourceLimits { MaxPixelCount = (200 * 100) - 1 });

        Assert.Null(await sut.LoadAsync(image, 50, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ファイルサイズが上限を超える画像は読み込まない()
    {
        string image = CreatePng("big.png", 200, 100);
        ImagePreviewLoader sut = CreateSut(new ImageSourceLimits { MaxFileBytes = new FileInfo(image).Length - 1 });

        Assert.Null(await sut.LoadAsync(image, 50, TestContext.Current.CancellationToken));
    }

    public static TheoryData<string, byte[]> BrokenImages => new()
    {
        { "empty.png", [] },
        { "random.png", [.. Enumerable.Range(0, 256).Select(i => (byte)(i * 37))] },
        { "header-only.png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52] },
        { "header-only.jpg", [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00] },
    };

    [Theory]
    [MemberData(nameof(BrokenImages))]
    public async Task 壊れた画像は例外を出さずにプレビューを出さない(string name, byte[] content)
    {
        string image = Path.Combine(_temp.Path, name);
        await File.WriteAllBytesAsync(image, content, TestContext.Current.CancellationToken);
        ImagePreviewLoader sut = CreateSut(new ImageSourceLimits());

        Assert.Null(await sut.LoadAsync(image, 50, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task 途中で切れた画像は例外を出さない()
    {
        string image = CreatePng("cut.png", 200, 100);
        byte[] bytes = await File.ReadAllBytesAsync(image, TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(image, bytes[..(bytes.Length / 2)], TestContext.Current.CancellationToken);
        ImagePreviewLoader sut = CreateSut(new ImageSourceLimits());

        // 途中までの画像を表示することもあるため、例外を出さないことだけを確かめる
        _ = await sut.LoadAsync(image, 50, TestContext.Current.CancellationToken);
    }

    private static ImagePreviewLoader CreateSut(ImageSourceLimits limits) =>
        new(Options.Create(limits), NullLogger<ImagePreviewLoader>.Instance);

    private string CreatePng(string name, int width, int height)
    {
        byte[] pixels = new byte[width * height * 4];
        BitmapSource bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        string path = Path.Combine(_temp.Path, name);
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }
}
