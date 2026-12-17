using WallpaperChanger.Core.Services;

namespace WallpaperChanger.UI.Services;

/// <summary>
/// テーマ（外観）の反映と、表示の言語を切り替えるためのアプリの再起動。
/// </summary>
public interface IAppearanceService
{
    /// <summary>テーマを、開いているすべてのウィンドウにすぐ反映する。UI スレッドから呼ぶ。</summary>
    void ApplyTheme(AppTheme theme);

    /// <summary>
    /// アプリを起動し直す。新しいプロセスを起動してから、このプロセスを終了する。
    /// </summary>
    /// <returns>起動し直せなかったときは、その理由。起動し直せたときは null。</returns>
    string? Restart();
}
