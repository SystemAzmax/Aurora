using WallpaperChanger.Core.Models;

namespace WallpaperChanger.Core.Interfaces;

/// <summary>
/// 設定された間隔で壁紙を自動的に切り替える。
/// </summary>
public interface IWallpaperScheduler : IAsyncDisposable
{
    /// <summary>自動切り替えが動作中か。</summary>
    bool IsRunning { get; }

    /// <summary>一時停止中か。</summary>
    bool IsPaused { get; }

    /// <summary>壁紙を隠しているか。隠している間は自動で切り替えない。</summary>
    bool IsWallpaperHidden { get; }

    /// <summary>現在の切り替え間隔。</summary>
    TimeSpan Interval { get; }

    /// <summary>
    /// 自動切り替えの時刻になったが、<see cref="SkipConditions"/> に当てはまるため切り替えを待っている理由。
    /// 待っていなければ <see cref="AutoChangeHold.None"/>。当てはまらなくなったら切り替える。
    /// </summary>
    AutoChangeHold Hold { get; }

    /// <summary>一時停止状態、壁紙を隠しているか、間隔、切り替えを待っている理由が変化したときに発生する。</summary>
    event EventHandler? StateChanged;

    /// <summary>定期実行を開始する。</summary>
    void Start();

    /// <summary>定期実行を停止し、実行中の処理の完了を待つ。</summary>
    Task StopAsync();

    /// <summary>自動切り替えを一時停止する（状態は設定に保存される）。</summary>
    Task PauseAsync(CancellationToken cancellationToken = default);

    /// <summary>自動切り替えを再開する（状態は設定に保存される）。</summary>
    Task ResumeAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 壁紙を隠し、デスクトップを Windows の背景色だけにする。自動切り替えも止める（状態は設定に保存される）。
    /// </summary>
    Task HideWallpaperAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 隠した壁紙を表示に戻し、自動切り替えを再開する（一時停止していなければ）。そこから 1 間隔待って切り替える。
    /// </summary>
    Task ShowWallpaperAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 即時に次の壁紙へ切り替え、次回の自動切り替えまでの待ち時間をリセットする。
    /// 戻り値は <see cref="IWallpaperRotationService.NextAsync"/> の結果。
    /// </summary>
    Task<WallpaperChangeResult> ChangeNowAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 壁紙フォルダを列挙し直して全モニターの壁紙を新しく選び直し、次回の自動切り替えまでの待ち時間をリセットする。
    /// 戻り値は <see cref="IWallpaperRotationService.RefreshAsync"/> の結果。
    /// </summary>
    Task<WallpaperChangeResult> RefreshNowAsync(CancellationToken cancellationToken = default);
}
