using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WallpaperChanger.Infrastructure.DesktopWallpaper.Interop;
using WallpaperChanger.Infrastructure.Resources;

namespace WallpaperChanger.Infrastructure.DesktopWallpaper;

/// <summary>
/// IDesktopWallpaper を専用の STA スレッド上で生成・呼び出す。
/// 呼び出し元スレッド（UI / スレッドプール）のアパートメントに依存せず、COM オブジェクトのスレッド親和性を保証する。
/// エクスプローラーの再起動で COM オブジェクトが切断された場合は再生成して 1 回だけ再試行する。
/// エクスプローラーが応答せず呼び出しが <see cref="DesktopWallpaperOptions.CallTimeout"/> を超えた場合は、
/// その呼び出しを <see cref="TimeoutException"/> で失敗させ、止まった STA スレッドを見捨てて新しいスレッドで続ける。
/// 見捨てた呼び出しは、エクスプローラーが応答したあとで実際に実行されることがある（止められない）。
/// 壁紙の設定や表示の切り替えが遅れて実行されると、そのあとに設定した新しい状態を古い状態で上書きするため、
/// 状態を変える呼び出しは、最後に成功した内容を覚えておき、見捨てた呼び出しが終わったら新しいスレッドで設定し直す。
/// </summary>
internal sealed partial class DesktopWallpaperComHost : IDisposable
{
    private const int RpcEDisconnected = unchecked((int)0x80010108);
    private const int RpcSServerUnavailable = unchecked((int)0x800706BA);
    private const int CoEObjNotConnected = unchecked((int)0x800401FD);

    private readonly Func<IDesktopWallpaper> _factory;
    private readonly TimeSpan _callTimeout;
    private readonly ILogger<DesktopWallpaperComHost> _logger;
    private readonly Lock _gate = new();
    private StaWorker _worker; // _gate の内側で差し替える
    private int _workerCount;
    private bool _disposed;

    /// <summary>
    /// 状態を変える呼び出しの、状態ごと（モニターの壁紙、壁紙の表示）に最後に成功した内容。成功した順に並べる。_gate の内側で扱う。
    /// キャンセルや失敗で反映されなかった内容を設定し直さないよう、頼まれたときではなく、成功したときに覚える。
    /// </summary>
    private readonly List<(string Key, Action<IDesktopWallpaper> Action)> _latestStates = [];

    public DesktopWallpaperComHost(IOptions<DesktopWallpaperOptions> options, ILogger<DesktopWallpaperComHost> logger)
        : this(() => (IDesktopWallpaper)new DesktopWallpaperCoClass(), options, logger)
    {
    }

    /// <summary>テストで COM オブジェクトを差し替えるためのコンストラクタ。</summary>
    internal DesktopWallpaperComHost(
        Func<IDesktopWallpaper> factory,
        IOptions<DesktopWallpaperOptions> options,
        ILogger<DesktopWallpaperComHost> logger)
    {
        ArgumentNullException.ThrowIfNull(options);

        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        _callTimeout = options.Value.CallTimeout;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _worker = CreateWorker();
    }

    public Task<T> InvokeAsync<T>(Func<IDesktopWallpaper, T> func, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(func);
        return Enqueue(func, stateKey: null, cancellationToken);
    }

    /// <summary>
    /// 状態を変える呼び出し（壁紙の設定など）を実行する。同じ <paramref name="stateKey"/> の呼び出しは、最後に成功したものだけを覚えておき、
    /// タイムアウトで見捨てた呼び出しが遅れて実行されたときに、設定し直す。
    /// </summary>
    /// <param name="stateKey">変える状態の名前（例: モニターごとの壁紙）。同じ状態は、後の呼び出しが前の呼び出しを置き換える。</param>
    public Task InvokeStateChangeAsync(string stateKey, Action<IDesktopWallpaper> action, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateKey);
        ArgumentNullException.ThrowIfNull(action);

        return Enqueue(ToFunc(action), stateKey, cancellationToken);
    }

    public Task InvokeAsync(Action<IDesktopWallpaper> action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        return InvokeAsync(ToFunc(action), cancellationToken);
    }

    private static Func<IDesktopWallpaper, object?> ToFunc(Action<IDesktopWallpaper> action) => wallpaper =>
    {
        action(wallpaper);
        return null;
    };

    private Task<T> Enqueue<T>(Func<IDesktopWallpaper, T> func, string? stateKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var item = new WorkItem<T>(this, func, stateKey, cancellationToken);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _worker.Add(item);
        }

        return item.Task;
    }

    /// <summary>状態を変える呼び出しが成功したときに、その状態の最新の内容として覚える。</summary>
    private void RecordState(string stateKey, Action<IDesktopWallpaper> action)
    {
        lock (_gate)
        {
            _latestStates.RemoveAll(s => s.Key == stateKey);
            _latestStates.Add((stateKey, action));
        }
    }

    public void Dispose()
    {
        StaWorker worker;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            worker = _worker;
        }

        worker.CompleteAdding();
        if (!worker.Join(TimeSpan.FromSeconds(5)))
        {
            LogThreadJoinTimeout();
        }
    }

    private StaWorker CreateWorker() => new(this, ++_workerCount);

    /// <summary>
    /// STA スレッドで実行が始まった呼び出しを見張り、制限時間を超えたら失敗させてスレッドを作り直す。
    /// 呼び出し元のキャンセルとは無関係に見張る（呼び出し元が待つのをやめても、止まったスレッドを放置しないため）。
    /// </summary>
    private async Task WatchAsync(WorkItem item, StaWorker worker)
    {
        try
        {
            await item.Task.WaitAsync(_callTimeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            OnCallTimedOut(item, worker);
        }
        catch (Exception)
        {
            // 呼び出し自体の失敗・キャンセルは呼び出し元の Task で扱う
        }
    }

    private void OnCallTimedOut(WorkItem item, StaWorker worker)
    {
        item.Fail(new TimeoutException(InfrastructureLocalization.Format(
            Strings.DesktopWallpaperCallTimedOut, _callTimeout.TotalSeconds)));

        int pendingCount;
        lock (_gate)
        {
            if (_disposed || !ReferenceEquals(_worker, worker))
            {
                return;
            }

            // 止まったスレッドは戻ってこない可能性があるため見捨て、待っていた呼び出しを新しいスレッドに移す
            List<WorkItem> pending = worker.Abandon();
            _worker = CreateWorker();
            foreach (WorkItem p in pending)
            {
                _worker.Add(p);
            }

            pendingCount = pending.Count;
        }

        LogCallTimedOut(_callTimeout, worker.Id, pendingCount);
    }

    /// <summary>
    /// 見捨てたスレッドで、状態を変える呼び出しが遅れて終わったとき。そのあとに設定した状態を古い状態で上書きした可能性があるため、
    /// 新しいスレッドで設定し直す。
    /// </summary>
    /// <remarks>
    /// 設定し直す内容は、キューに入れたときではなく、実行するときに取り出す。キューの前にある新しい設定は先に実行されて覚えられるため、
    /// それを古い内容で上書きしない。
    /// </remarks>
    private void OnAbandonedStateChangeCompleted(StaWorker worker)
    {
        lock (_gate)
        {
            // 破棄したあとは設定し直せない（呼び出しが ObjectDisposedException になり、不要な警告がログに出る）
            if (_disposed)
            {
                return;
            }
        }

        LogReapplyingStates(worker.Id);
        _ = ReapplyAsync();
    }

    private async Task ReapplyAsync()
    {
        try
        {
            await InvokeAsync(wallpaper =>
            {
                List<Action<IDesktopWallpaper>> actions;
                lock (_gate)
                {
                    actions = [.. _latestStates.Select(s => s.Action)];
                }

                foreach (Action<IDesktopWallpaper> action in actions)
                {
                    try
                    {
                        action(wallpaper);
                    }
                    catch (Exception ex) when (ex is not COMException com || !IsDisconnected(com.HResult))
                    {
                        // 1 つ設定し直せなくても（壁紙の画像が消えたなど）、ほかの状態は設定し直す。次の切り替えで直る。
                        // 切断は投げて、COM オブジェクトを作り直してから全体をやり直す
                        LogReapplyFailed(ex);
                    }
                }
            }).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // 破棄を確かめたあと、ここまでの間に破棄された。終了の途中なので、警告は出さない
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // ここでもタイムアウトしたなど。次の切り替えで直るため、記録だけする
            LogReapplyFailed(ex);
        }
    }

    /// <summary>今のスレッドで実行を待っている呼び出しの数（テストで、呼び出しが積まれたことを待つために使う）。</summary>
    internal int QueuedCount
    {
        get
        {
            lock (_gate)
            {
                return _worker.QueuedCount;
            }
        }
    }

    private static bool IsDisconnected(int hresult) =>
        hresult is RpcEDisconnected or RpcSServerUnavailable or CoEObjNotConnected;

    [LoggerMessage(Level = LogLevel.Warning, Message = "IDesktopWallpaper が切断されたため再接続します (HRESULT: 0x{HResult:X8})")]
    private partial void LogReconnecting(int hresult);

    [LoggerMessage(Level = LogLevel.Warning, Message = "見捨てた STA スレッド #{WorkerId} の呼び出しが遅れて終わったため、最新の状態を設定し直します")]
    private partial void LogReapplyingStates(int workerId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "見捨てた呼び出しのあとで、最新の状態を設定し直せませんでした")]
    private partial void LogReapplyFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "IDesktopWallpaper の STA スレッドが時間内に終了しませんでした")]
    private partial void LogThreadJoinTimeout();

    [LoggerMessage(Level = LogLevel.Error, Message = "IDesktopWallpaper の呼び出しが {Timeout} 以内に完了しないため、STA スレッド #{WorkerId} を破棄して作り直しました（待機中の呼び出し {PendingCount} 件は新しいスレッドで実行します）")]
    private partial void LogCallTimedOut(TimeSpan timeout, int workerId, int pendingCount);

    /// <summary>STA スレッド上で実行する 1 回分の呼び出し。</summary>
    private abstract class WorkItem
    {
        public abstract Task Task { get; }

        public abstract void Execute(StaWorker worker);

        public abstract void Fail(Exception exception);
    }

    private sealed class WorkItem<T>(
        DesktopWallpaperComHost owner, Func<IDesktopWallpaper, T> func, string? stateKey, CancellationToken cancellationToken)
        : WorkItem
    {
        private readonly TaskCompletionSource<T> _tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override Task<T> Task => _tcs.Task;

        public override void Execute(StaWorker worker)
        {
            // キャンセルは実行開始時に判定する。制限時間を超えて既に失敗させた呼び出しは実行しない
            if (cancellationToken.IsCancellationRequested)
            {
                _tcs.TrySetCanceled(cancellationToken);
                return;
            }

            if (_tcs.Task.IsCompleted)
            {
                return;
            }

            _ = owner.WatchAsync(this, worker);
            try
            {
                T result = worker.ExecuteWithReconnect(func);

                // 見捨てたあとで成功したものは覚えない（呼び出し元には失敗として伝えており、そのあとの状態のほうが新しい）。
                // 制限時間の境目ぎりぎりで成功した場合も、ここまでに見捨てていれば覚えず、設定し直す処理で 1 つ前に成功した状態に戻す。
                // 呼び出し元にはタイムアウトとして返しているため、「失敗した」という扱いと合わせる意図した動き（次の切り替えで新しい壁紙になる）
                if (stateKey is not null && !worker.IsAbandoned)
                {
                    owner.RecordState(stateKey, wallpaper => func(wallpaper));
                }

                _tcs.TrySetResult(result);
            }
            catch (Exception ex)
            {
                // 例外は呼び出し元の Task へ伝播させる
                _tcs.TrySetException(ex);
            }

            // 見捨てたあとで終わった場合、例外でも途中まで反映された可能性があるため、設定し直す
            if (stateKey is not null && worker.IsAbandoned)
            {
                owner.OnAbandonedStateChangeCompleted(worker);
            }
        }

        public override void Fail(Exception exception) => _tcs.TrySetException(exception);
    }

    /// <summary>COM オブジェクトを所有する STA スレッドと、その作業キュー。</summary>
    private sealed class StaWorker
    {
        private readonly DesktopWallpaperComHost _owner;
        private readonly BlockingCollection<WorkItem> _queue = [];
        private readonly Thread _thread;
        private IDesktopWallpaper? _instance; // このスレッドからのみアクセスする
        private volatile bool _abandoned;

        public StaWorker(DesktopWallpaperComHost owner, int id)
        {
            _owner = owner;
            Id = id;
            _thread = new Thread(Run)
            {
                IsBackground = true, // 見捨てたスレッドが止まったままでもプロセスは終了できる
                Name = $"DesktopWallpaper STA #{id}",
            };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
        }

        public int Id { get; }

        /// <summary>タイムアウトで見捨てたスレッドか。</summary>
        public bool IsAbandoned => _abandoned;

        public void Add(WorkItem item) => _queue.Add(item);

        public int QueuedCount => _queue.Count;

        public void CompleteAdding() => _queue.CompleteAdding();

        public bool Join(TimeSpan timeout)
        {
            if (!_thread.Join(timeout))
            {
                return false;
            }

            _queue.Dispose();
            return true;
        }

        /// <summary>新しい作業を受け付けないようにし、まだ実行していない作業を取り出す。</summary>
        public List<WorkItem> Abandon()
        {
            _abandoned = true;
            _queue.CompleteAdding();

            var pending = new List<WorkItem>();
            while (_queue.TryTake(out WorkItem? item))
            {
                pending.Add(item);
            }

            return pending;
        }

        public T ExecuteWithReconnect<T>(Func<IDesktopWallpaper, T> func)
        {
            try
            {
                return func(GetInstance());
            }
            catch (COMException ex) when (IsDisconnected(ex.HResult) && !_abandoned)
            {
                // 見捨てたスレッドでは再試行しない（遅れてもう一度呼ぶと、新しいスレッドで設定した状態を上書きする）
                _owner.LogReconnecting(ex.HResult);
                ReleaseInstance();
                return func(GetInstance());
            }
        }

        private IDesktopWallpaper GetInstance() => _instance ??= _owner._factory();

        private void ReleaseInstance()
        {
            if (_instance is not null)
            {
                if (Marshal.IsComObject(_instance))
                {
                    Marshal.FinalReleaseComObject(_instance);
                }

                _instance = null;
            }
        }

        private void Run()
        {
            try
            {
                foreach (WorkItem work in _queue.GetConsumingEnumerable())
                {
                    work.Execute(this);
                }
            }
            finally
            {
                ReleaseInstance();
            }
        }
    }
}
