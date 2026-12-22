using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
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
            _time,
            NullLogger<WindowsLockScreenService>.Instance);

        Assert.False(sut.IsSupported);
    }

    private WindowsLockScreenService CreateSut(bool isSupported = true) => new(
        OutputDirectory,
        () => isSupported,
        path =>
        {
            _applied.Add(path);
            return Task.FromResult(_accept);
        },
        _time,
        NullLogger<WindowsLockScreenService>.Instance);

    private string CreateImage(string name, BitmapEncoder encoder)
    {
        const int Width = 40;
        const int Height = 30;
        byte[] pixels = new byte[Width * Height * 4];
        BitmapSource bitmap = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgr32, null, pixels, Width * 4);
        string path = Path.Combine(_temp.Path, name);
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }
}
