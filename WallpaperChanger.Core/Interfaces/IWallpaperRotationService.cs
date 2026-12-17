using WallpaperChanger.Core.Models;

namespace WallpaperChanger.Core.Interfaces;

/// <summary>
/// モニターごとの設定と履歴に基づき、次／前の壁紙へ切り替える。
/// </summary>
public interface IWallpaperRotationService
{
    /// <summary>壁紙が変更されたときに発生する。</summary>
    event EventHandler<WallpaperChangedEventArgs>? WallpaperChanged;

    /// <summary>
    /// 切り替えの進み具合が変わったときに発生する（各モニターの処理を始めるときと、すべて終えたとき）。
    /// 自動切り替えを含む、すべての切り替えで発生する。
    /// </summary>
    event EventHandler<WallpaperChangeProgressEventArgs>? ProgressChanged;

    /// <summary>
    /// 次の壁紙へ切り替える。monitorId が null の場合は全モニターが対象。
    /// 戻り値はモニターごとの結果（変更しなかったモニターとその理由）。変更に失敗したモニターがある場合は例外になる。
    /// </summary>
    Task<WallpaperChangeResult> NextAsync(string? monitorId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 壁紙フォルダを列挙し直し（キャッシュを使わない）、新しく選んだ壁紙へ切り替える。
    /// 「前へ」で戻った後でも進む履歴は辿らない。monitorId が null の場合は全モニターが対象。戻り値は <see cref="NextAsync"/> と同じ。
    /// </summary>
    Task<WallpaperChangeResult> RefreshAsync(string? monitorId = null, CancellationToken cancellationToken = default);

    /// <summary>履歴を遡って前の壁紙へ戻す。monitorId が null の場合は全モニターが対象。戻り値は <see cref="NextAsync"/> と同じ。</summary>
    Task<WallpaperChangeResult> PreviousAsync(string? monitorId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 現在の表示を、モニターの今の解像度と設定（1 枚表示の表示方法）で表示し直す（合成画像を作り直す）。
    /// 1 枚表示を Windows の設定のまま表示している場合は、OS が拡大縮小するため何もしない。表示中の組が無ければ次の壁紙を表示する。
    /// </summary>
    Task<WallpaperChangeResult> ReapplyAsync(string monitorId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 表示中の画像のうち、表示しない画像（<see cref="AppSettings.ExcludedImages"/>）に指定されたものを別の画像に差し替える。
    /// 分割表示では、その画像のマスだけを選び直す。全モニターが対象で、該当する画像が無いモニターは何もしない。
    /// 戻り値は <see cref="NextAsync"/> と同じ。
    /// </summary>
    Task<WallpaperChangeResult> ReplaceExcludedImagesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 接続中のモニター（画面配置の順）と、それぞれにこのアプリが表示している画像の組。
    /// 切り替え中に呼んだ場合は、切り替えが終わってから返す。
    /// </summary>
    Task<IReadOnlyList<CurrentWallpaper>> GetCurrentWallpapersAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 壁紙を表示するかを切り替える。
    /// 隠している間（<see cref="AppSettings.IsWallpaperHidden"/>）の切り替えは、画像を選んで履歴に残すが、Windows には設定しない。
    /// 表示に戻すときに、その画像をまとめて設定する。設定の <see cref="AppSettings.IsWallpaperHidden"/> は先に変えておく。
    /// </summary>
    Task SetWallpaperVisibleAsync(bool visible, CancellationToken cancellationToken = default);

    /// <summary>
    /// モニターの ID が変わったとき（接続先のポートを変えたときなど）に、前の ID の履歴を新しい ID に移す。
    /// 新しい ID で既に切り替えていれば、その履歴を残して何もしない。
    /// </summary>
    Task InheritHistoryAsync(string fromMonitorId, string toMonitorId, CancellationToken cancellationToken = default);
}
