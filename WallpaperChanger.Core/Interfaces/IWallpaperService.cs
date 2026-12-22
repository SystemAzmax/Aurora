namespace WallpaperChanger.Core.Interfaces;

/// <summary>
/// モニター単位で壁紙を取得・設定する低レベルサービス（IDesktopWallpaper のラッパー）。
/// </summary>
public interface IWallpaperService
{
    /// <summary>指定モニターの壁紙を設定する。</summary>
    Task SetWallpaperAsync(string monitorId, string imagePath, CancellationToken cancellationToken = default);

    /// <summary>指定モニターに現在設定されている壁紙のパスを取得する。未設定の場合は null。</summary>
    Task<string?> GetWallpaperAsync(string monitorId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Windows の「調整方法」（全モニター共通）を取得する。
    /// 「並べて表示」と「スパン」はモニターごとの画像では表せないため、<see cref="Models.ImageFit.Fill"/> として返す。
    /// </summary>
    Task<Models.ImageFit> GetWindowsFitAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 壁紙の画像を表示するかを切り替える。表示しない間、デスクトップは Windows の背景色だけになる。
    /// </summary>
    Task SetWallpaperEnabledAsync(bool enabled, CancellationToken cancellationToken = default);
}
