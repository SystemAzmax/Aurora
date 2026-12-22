using WallpaperChanger.Core.Models;

namespace WallpaperChanger.Core.Interfaces;

/// <summary>
/// 画像の幅と高さを、画像全体を読み込まずに調べる（候補を表示先の向きや大きさで絞るため）。
/// </summary>
public interface IImageDimensionsReader
{
    /// <summary>
    /// 撮影時の向き（EXIF）を反映した幅と高さを返す。読めない画像（壊れている、コーデックが無いなど）は null。
    /// </summary>
    Task<ImageDimensions?> ReadAsync(string imagePath, CancellationToken cancellationToken = default);
}
