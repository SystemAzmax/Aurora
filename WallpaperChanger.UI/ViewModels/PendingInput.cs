namespace WallpaperChanger.UI.ViewModels;

/// <summary>
/// 続けて変わる入力（打っている途中の文字や、動かしているスライダー）を、止まってから 1 回だけ反映する。UI スレッドだけで使う。
/// </summary>
/// <remarks>
/// バインディングの Delay で待つと、待っている値があることを ViewModel が知らないため、待っている間に編集の対象が変わると
/// 別の対象に反映し、画面を閉じると失う。ここで待てば、そうなる前にすぐ反映することも、やめることもできる。
/// </remarks>
internal sealed class PendingInput(TimeSpan delay, TimeProvider timeProvider) : IDisposable
{
    private Action? _apply;
    private CancellationTokenSource? _cts;

    /// <summary>まだ反映していない入力があるか。</summary>
    public bool IsPending => _apply is not null;

    /// <summary>入力が止まってから <paramref name="apply"/> を実行する。待っている間に次の入力があれば、前の分は実行せず、待ち直す。</summary>
    public void Schedule(Action apply)
    {
        ArgumentNullException.ThrowIfNull(apply);

        Cancel();
        _apply = apply;
        _cts = new CancellationTokenSource();
        _ = ApplyLaterAsync(_cts.Token);
    }

    /// <summary>待っている入力があれば、止まるのを待たずに反映する。</summary>
    public void Flush()
    {
        Action? apply = _apply;
        Cancel();
        apply?.Invoke();
    }

    /// <summary>待っている入力があれば、反映せずにやめる。</summary>
    public void Cancel()
    {
        _apply = null;
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    public void Dispose() => Cancel();

    private async Task ApplyLaterAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(delay, timeProvider, cancellationToken)
            .ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);

        // 待ち終わってからここに来るまでの間に、次の入力があったり、やめたりしていることもある
        if (!cancellationToken.IsCancellationRequested)
        {
            Flush();
        }
    }
}
