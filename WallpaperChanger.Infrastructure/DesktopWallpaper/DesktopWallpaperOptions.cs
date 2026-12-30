namespace WallpaperChanger.Infrastructure.DesktopWallpaper;

/// <summary>
/// IDesktopWallpaper の呼び出しに関する設定。テストでは短い時間に差し替える。
/// </summary>
public sealed class DesktopWallpaperOptions
{
    /// <summary>
    /// 1 回の呼び出しの制限時間（STA スレッドで実行が始まってから）。
    /// エクスプローラーが応答しない場合に、壁紙の切り替えやアプリの終了が止まったままにならないようにする。
    /// 大きな画像の設定には数秒かかることがあるため、余裕を持たせる。
    /// </summary>
    public TimeSpan CallTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Windows がモニターの ID を空で返したときに、取り直すまでの待ち時間。
    /// リモート接続の画面で、アプリの起動直後に空が返ったことがある。一時的なものなら取れるように、少し待って取り直す。
    /// </summary>
    public TimeSpan MonitorIdRetryDelay { get; set; } = TimeSpan.FromMilliseconds(500);
}
