namespace WallpaperChanger.Core.Interfaces;

/// <summary>
/// Windows のロック画面の画像を設定する。
/// </summary>
/// <remarks>
/// 利用者が Windows で設定していたロック画面（Windows スポットライトなど）は置き換わり、アプリからは元に戻せない。
/// </remarks>
public interface ILockScreenService
{
    /// <summary>ロック画面の画像を変えられるか（ストア版で、Windows が対応している場合）。</summary>
    bool IsSupported { get; }

    /// <summary>画像をロック画面に設定する。設定できなかった場合は例外。</summary>
    Task SetImageAsync(string imagePath, CancellationToken cancellationToken = default);
}
