using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.Logging;
using WallpaperChanger.Core.Interfaces;
using WallpaperChanger.Core.Models;

namespace WallpaperChanger.Infrastructure.Imaging;

/// <summary>
/// WPF の画像処理（WIC）で、画像のヘッダーだけを読んで幅と高さを調べる。全体はデコードしない。
/// </summary>
/// <remarks>
/// 切り替えのたびに同じ画像を調べ直さないよう、結果をパスごとに覚えておく。
/// ファイルの更新日時か大きさが変わっていれば、調べ直す。
/// </remarks>
internal sealed partial class WicImageDimensionsReader(ILogger<WicImageDimensionsReader> logger) : IImageDimensionsReader
{
    /// <summary>覚えておく画像の数の上限。超えたら、すべて捨てて覚え直す（フォルダを大きく変えたときなどに増え続けないように）。</summary>
    internal const int MaxCacheEntries = 20_000;

    private readonly ILogger<WicImageDimensionsReader> _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    private readonly ConcurrentDictionary<string, CacheEntry> _cache = new(StringComparer.OrdinalIgnoreCase);

    public Task<ImageDimensions?> ReadAsync(string imagePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);

        // ネットワーク上のフォルダでは時間がかかることがあるため、呼び出し元スレッドを塞がない
        return Task.Run(() => Read(imagePath), cancellationToken);
    }

    private ImageDimensions? Read(string imagePath)
    {
        var file = new FileInfo(imagePath);
        if (!file.Exists)
        {
            return null;
        }

        DateTime lastWrite = file.LastWriteTimeUtc;
        long length = file.Length;
        if (_cache.TryGetValue(imagePath, out CacheEntry? cached) && cached.LastWriteUtc == lastWrite && cached.Length == length)
        {
            return cached.Dimensions;
        }

        ImageDimensions? dimensions = ReadHeader(imagePath);
        if (_cache.Count >= MaxCacheEntries)
        {
            _cache.Clear();
        }

        _cache[imagePath] = new CacheEntry(lastWrite, length, dimensions);
        return dimensions;
    }

    private ImageDimensions? ReadHeader(string imagePath)
    {
        try
        {
            using var stream = new FileStream(imagePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            BitmapFrame frame = BitmapFrame.Create(
                stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            int width = frame.PixelWidth;
            int height = frame.PixelHeight;

            // 縦向きに撮った写真などは、表示するときの縦横で比べる
            return ExifOrientation.SwapsDimensions(ExifOrientation.Read(frame))
                ? new ImageDimensions(height, width)
                : new ImageDimensions(width, height);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException
                                       or COMException or ArgumentException or InvalidOperationException or OverflowException)
        {
            // 読めない画像は条件に合わないものとして扱う（表示しようとしても失敗するため）。
            // 壊れた画像や細工された画像では、WIC が COMException などを投げることがある（ImagePreviewLoader と同じ種類を捕まえる）
            LogUnreadable(ex, imagePath);
            return null;
        }
    }

    private sealed record CacheEntry(DateTime LastWriteUtc, long Length, ImageDimensions? Dimensions);

    [LoggerMessage(Level = LogLevel.Debug, Message = "画像の大きさを読み取れませんでした: {Path}")]
    private partial void LogUnreadable(Exception exception, string path);
}
