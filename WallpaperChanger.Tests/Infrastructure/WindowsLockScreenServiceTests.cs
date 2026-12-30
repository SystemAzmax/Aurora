using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using WallpaperChanger.Infrastructure.Imaging;
using WallpaperChanger.Infrastructure.LockScreen;
using WallpaperChanger.Tests.Fakes;

namespace WallpaperChanger.Tests.Infrastructure;

/// <summary>
/// ロック画面に渡すコピーの作り方と後片付けを確かめる。Windows のロック画面は変えず、設定する処理を差し替える。
/// </summary>
public sealed class WindowsLockScreenServiceTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 23, 9, 0, 0, TimeSpan.Zero));
    private readonly List<string> _applied = [];
    private bool _accept = true;

    public void Dispose() => _temp.Dispose();

    private string OutputDirectory => Path.Combine(_temp.Path, "LockScreen");

    [Fact]
    public async Task 画像を別名でコピーしてから設定する()
    {
        string source = CreateImage("photo.JPG", new JpegBitmapEncoder());

        await CreateSut().SetImageAsync(source, TestContext.Current.CancellationToken);

        string applied = Assert.Single(_applied);
        Assert.Equal(OutputDirectory, Path.GetDirectoryName(applied));
        Assert.StartsWith("lockscreen_", Path.GetFileName(applied), StringComparison.Ordinal);
        Assert.Equal(".jpg", Path.GetExtension(applied));
        Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(applied));
    }

    [Fact]
    public async Task 続けて設定しても毎回違う名前にする()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string source = CreateImage("photo.png", new PngBitmapEncoder());
        WindowsLockScreenService sut = CreateSut();

        // 時刻を進めずに 2 回設定する（同じ名前で設定すると Windows が失敗する）
        await sut.SetImageAsync(source, ct);
        await sut.SetImageAsync(source, ct);

        Assert.Equal(2, _applied.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public async Task JPEGとPNGとBMP以外はJPEGに変換する()
    {
        string source = CreateImage("photo.tif", new TiffBitmapEncoder());

        await CreateSut().SetImageAsync(source, TestContext.Current.CancellationToken);

        string applied = Assert.Single(_applied);
        Assert.Equal(".jpg", Path.GetExtension(applied));
        BitmapDecoder decoder = BitmapDecoder.Create(new Uri(applied), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Assert.IsType<JpegBitmapDecoder>(decoder);
        Assert.Equal(40, decoder.Frames[0].PixelWidth);
    }

    [Fact]
    public async Task JPEGに変換するときは撮影時の向きに従って回転する()
    {
        // 200 × 100 で保存し、「時計回りに 90° 回転して表示する」（Orientation = 6）を付けた TIFF
        string source = CreateOrientedTiff("oriented.tif", orientation: 6);

        await CreateSut().SetImageAsync(source, TestContext.Current.CancellationToken);

        // 変換後は向きの情報を持たないため、画素を回転して縦長にしておく
        BitmapFrame frame = BitmapDecoder.Create(
            new Uri(Assert.Single(_applied)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        Assert.Equal((100, 200), (frame.PixelWidth, frame.PixelHeight));
        Assert.Equal(ExifOrientation.Normal, ExifOrientation.Read(frame));
    }

    [Theory]
    [InlineData("large.jpg")] // そのままコピーする形式
    [InlineData("large.tif")] // JPEG に変換する形式
    public async Task ピクセル数が上限を超える画像は設定しない(string name)
    {
        string source = CreateImage(name, name.EndsWith(".jpg", StringComparison.Ordinal) ? new JpegBitmapEncoder() : new TiffBitmapEncoder());
        WindowsLockScreenService sut = CreateSut(limits: new ImageSourceLimits { MaxPixelCount = (40 * 30) - 1 });

        await Assert.ThrowsAsync<ImageTooLargeException>(() => sut.SetImageAsync(source, TestContext.Current.CancellationToken));

        Assert.Empty(_applied);
        Assert.Empty(Directory.GetFiles(OutputDirectory));
    }

    [Theory]
    [InlineData("large.jpg")]
    [InlineData("large.tif")]
    public async Task ファイルの大きさが上限を超える画像は設定しない(string name)
    {
        string source = CreateImage(name, name.EndsWith(".jpg", StringComparison.Ordinal) ? new JpegBitmapEncoder() : new TiffBitmapEncoder());
        WindowsLockScreenService sut = CreateSut(limits: new ImageSourceLimits { MaxFileBytes = new FileInfo(source).Length - 1 });

        await Assert.ThrowsAsync<ImageTooLargeException>(() => sut.SetImageAsync(source, TestContext.Current.CancellationToken));

        Assert.Empty(_applied);
        Assert.Empty(Directory.GetFiles(OutputDirectory));
    }

    [Theory]
    [InlineData(WindowsLockScreenService.MaxConvertedLongSide * 2, 20, WindowsLockScreenService.MaxConvertedLongSide, 10)]
    [InlineData(20, WindowsLockScreenService.MaxConvertedLongSide * 2, 10, WindowsLockScreenService.MaxConvertedLongSide)]
    public async Task JPEGに変換するときは大きすぎる画像を縮める(int width, int height, int expectedWidth, int expectedHeight)
    {
        string source = CreateImage("huge.tif", new TiffBitmapEncoder(), width, height);

        await CreateSut().SetImageAsync(source, TestContext.Current.CancellationToken);

        BitmapFrame frame = BitmapDecoder.Create(
            new Uri(Assert.Single(_applied)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        Assert.Equal((expectedWidth, expectedHeight), (frame.PixelWidth, frame.PixelHeight));
    }

    [Fact]
    public async Task コピーの名前は地方時ではなくUTCの時刻で付ける()
    {
        // 地方時は UTC + 9 時間（18 時）。夏時間の終わりで時計が戻っても、名前の順が時刻の順のままになるようにする
        _time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("UTC+9", TimeSpan.FromHours(9), "UTC+9", "UTC+9"));
        string source = CreateImage("photo.jpg", new JpegBitmapEncoder());

        await CreateSut().SetImageAsync(source, TestContext.Current.CancellationToken);

        Assert.Equal("lockscreen_20261223-090000-000.jpg", Path.GetFileName(Assert.Single(_applied)));
    }

    [Fact]
    public async Task 古いコピーは新しいものから決まった数だけ残す()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string source = CreateImage("photo.jpg", new JpegBitmapEncoder());
        WindowsLockScreenService sut = CreateSut();

        for (int i = 0; i < WindowsLockScreenService.FilesToKeep + 2; i++)
        {
            await sut.SetImageAsync(source, ct);
            _time.Advance(TimeSpan.FromSeconds(1));
        }

        string[] remaining = [.. Directory.GetFiles(OutputDirectory).Select(Path.GetFileName).Order(StringComparer.Ordinal)!];
        string[] expected = [.. _applied.TakeLast(WindowsLockScreenService.FilesToKeep).Select(Path.GetFileName).Order(StringComparer.Ordinal)!];
        Assert.Equal(expected, remaining);
    }

    [Fact]
    public async Task Windowsが受け付けなければ例外にしてコピーを消す()
    {
        string source = CreateImage("photo.jpg", new JpegBitmapEncoder());
        _accept = false;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateSut().SetImageAsync(source, TestContext.Current.CancellationToken));

        Assert.Empty(Directory.GetFiles(OutputDirectory));
    }

    [Fact]
    public async Task 対応していない環境では設定しない()
    {
        string source = CreateImage("photo.jpg", new JpegBitmapEncoder());
        WindowsLockScreenService sut = CreateSut(isSupported: false);

        Assert.False(sut.IsSupported);
        await Assert.ThrowsAsync<NotSupportedException>(
            () => sut.SetImageAsync(source, TestContext.Current.CancellationToken));
        Assert.Empty(_applied);
    }

    [Fact]
    public void 対応しているかを確かめられなければ対応していないとみなす()
    {
        var sut = new WindowsLockScreenService(
            OutputDirectory,
            () => throw new InvalidOperationException("not available"),
            _ => Task.FromResult(true),
            Options.Create(new ImageSourceLimits()),
            _time,
            NullLogger<WindowsLockScreenService>.Instance);

        Assert.False(sut.IsSupported);
    }

    private WindowsLockScreenService CreateSut(bool isSupported = true, ImageSourceLimits? limits = null) => new(
        OutputDirectory,
        () => isSupported,
        path =>
        {
            _applied.Add(path);
            return Task.FromResult(_accept);
        },
        Options.Create(limits ?? new ImageSourceLimits()),
        _time,
        NullLogger<WindowsLockScreenService>.Instance);

    private string CreateImage(string name, BitmapEncoder encoder, int width = 40, int height = 30)
    {
        byte[] pixels = new byte[width * height * 4];
        BitmapSource bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        string path = Path.Combine(_temp.Path, name);
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }

    /// <summary>200 × 100 の画像を、撮影時の向き（EXIF の Orientation）を付けて TIFF で保存する（ロック画面用には JPEG に変換される形式）。</summary>
    private string CreateOrientedTiff(string name, int orientation)
    {
        const int Width = 200;
        const int Height = 100;
        byte[] pixels = new byte[Width * Height * 4];
        BitmapSource bitmap = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgr32, null, pixels, Width * 4);
        var metadata = new BitmapMetadata("tiff");
        metadata.SetQuery("System.Photo.Orientation", (ushort)orientation);

        var encoder = new TiffBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap, null, metadata, null));
        string path = Path.Combine(_temp.Path, name);
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }
}
