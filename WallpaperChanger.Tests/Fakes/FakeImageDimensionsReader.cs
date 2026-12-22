using WallpaperChanger.Core.Interfaces;
using WallpaperChanger.Core.Models;

namespace WallpaperChanger.Tests.Fakes;

/// <summary>
/// 画像のパスごとに決めた大きさを返す。決めていない画像は横長（1920 × 1080）、null を決めた画像は読めない画像として扱う。
/// 例外を決めた画像は、読み取りでその例外を投げる。
/// </summary>
internal sealed class FakeImageDimensionsReader : IImageDimensionsReader
{
    private readonly Dictionary<string, ImageDimensions?> _dimensions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Exception> _exceptions = new(StringComparer.OrdinalIgnoreCase);

    public List<string> ReadPaths { get; } = [];

    public void Set(string imagePath, int width, int height) => _dimensions[imagePath] = new ImageDimensions(width, height);

    public void SetUnreadable(string imagePath) => _dimensions[imagePath] = null;

    public void SetThrows(string imagePath, Exception exception) => _exceptions[imagePath] = exception;

    public Task<ImageDimensions?> ReadAsync(string imagePath, CancellationToken cancellationToken = default)
    {
        ReadPaths.Add(imagePath);
        if (_exceptions.TryGetValue(imagePath, out Exception? exception))
        {
            return Task.FromException<ImageDimensions?>(exception);
        }

        return Task.FromResult(_dimensions.TryGetValue(imagePath, out ImageDimensions? value) ? value : new ImageDimensions(1920, 1080));
    }
}
