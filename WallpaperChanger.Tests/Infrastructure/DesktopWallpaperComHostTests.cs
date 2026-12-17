using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using WallpaperChanger.Infrastructure.DesktopWallpaper;
using WallpaperChanger.Infrastructure.DesktopWallpaper.Interop;
using WallpaperChanger.Tests.Fakes;

namespace WallpaperChanger.Tests.Infrastructure;

/// <summary>
/// 実機の COM オブジェクトの代わりにフェイクを使い、STA スレッドでの実行とタイムアウト時の作り直しを検証する。
/// </summary>
public sealed class DesktopWallpaperComHostTests : IDisposable
{
    private readonly ManualResetEventSlim _release = new();
    private int _createdCount;

    public void Dispose()
    {
        // 止めた呼び出しを解放し、見捨てた STA スレッドも終了させる
        _release.Set();
        _release.Dispose();
    }

    [Fact]
    public async Task 呼び出しはSTAスレッドで実行される()
    {
        using DesktopWallpaperComHost sut = CreateSut(TimeSpan.FromSeconds(10));

        ApartmentState state = await sut.InvokeAsync(_ => Thread.CurrentThread.GetApartmentState(), TestContext.Current.CancellationToken);

        Assert.Equal(ApartmentState.STA, state);
    }

    [Fact]
    public async Task 応答しない呼び出しはタイムアウトで失敗し待機中の呼び出しは新しいスレッドで実行される()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using DesktopWallpaperComHost sut = CreateSut(TimeSpan.FromMilliseconds(300));
        int hungThreadId = 0;

        Task<int> hung = sut.InvokeAsync(_ =>
        {
            hungThreadId = Environment.CurrentManagedThreadId;
            _release.Wait(); // エクスプローラーが応答しない状態
            return 0;
        }, ct);
        Task<int> queued = sut.InvokeAsync(_ => Environment.CurrentManagedThreadId, ct);

        var ex = await Assert.ThrowsAsync<TimeoutException>(() => hung.WaitAsync(TimeSpan.FromSeconds(10), ct));
        Assert.Contains("エクスプローラー", ex.Message, StringComparison.Ordinal);

        int queuedThreadId = await queued.WaitAsync(TimeSpan.FromSeconds(10), ct);
        Assert.NotEqual(hungThreadId, queuedThreadId);
        Assert.Equal(2, _createdCount); // 新しいスレッドで COM オブジェクトを作り直した

        // 作り直した後の呼び出しも新しいスレッドで実行できる
        Assert.Equal(queuedThreadId, await sut.InvokeAsync(_ => Environment.CurrentManagedThreadId, ct));
    }

    [Fact]
    public async Task 制限時間の計測は実行開始からで待機中の時間は含めない()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using DesktopWallpaperComHost sut = CreateSut(TimeSpan.FromSeconds(1));

        // それぞれ制限時間内に終わるが、2 件目は待ち時間を含めると制限時間を超える
        Task first = sut.InvokeAsync(_ => Thread.Sleep(700), ct);
        Task second = sut.InvokeAsync(_ => Thread.Sleep(700), ct);

        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10), ct);
        Assert.Equal(1, _createdCount);
    }

    [Fact]
    public async Task 切断された場合は作り直して1回だけ再試行する()
    {
        using DesktopWallpaperComHost sut = CreateSut(TimeSpan.FromSeconds(10));
        int calls = 0;

        int result = await sut.InvokeAsync(_ =>
        {
            if (++calls == 1)
            {
                throw CreateComException(unchecked((int)0x80010108)); // RPC_E_DISCONNECTED
            }

            return calls;
        }, TestContext.Current.CancellationToken);

        Assert.Equal(2, result);
        Assert.Equal(2, _createdCount);
    }

    [Fact]
    public async Task 呼び出しの例外は呼び出し元に伝わる()
    {
        using DesktopWallpaperComHost sut = CreateSut(TimeSpan.FromSeconds(10));

        await Assert.ThrowsAsync<COMException>(() => sut.InvokeAsync(
            _ => throw CreateComException(unchecked((int)0x80004005)), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void 破棄後の呼び出しは例外になる()
    {
        DesktopWallpaperComHost sut = CreateSut(TimeSpan.FromSeconds(10));
        sut.Dispose();

        Assert.Throws<ObjectDisposedException>(() => { _ = sut.InvokeAsync(_ => 0, TestContext.Current.CancellationToken); });
    }

#pragma warning disable CA2201 // COM の呼び出しが返す例外を再現するため、ランタイム予約の例外型を直接生成する
    [Fact]
    public async Task 見捨てた状態の変更が遅れて終わったら最新の状態を頼まれた順に設定し直す()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using DesktopWallpaperComHost sut = CreateSut(TimeSpan.FromMilliseconds(300));
        var applied = new System.Collections.Concurrent.ConcurrentQueue<string>();

        Task hung = sut.InvokeStateChangeAsync("wallpaper:A", _ =>
        {
            _release.Wait(); // エクスプローラーが応答しない状態
            applied.Enqueue("A=old");
        }, ct);
        await Assert.ThrowsAsync<TimeoutException>(() => hung.WaitAsync(TimeSpan.FromSeconds(10), ct));

        // 新しいスレッドで、新しい壁紙と表示の状態を設定する
        await sut.InvokeStateChangeAsync("wallpaper:A", _ => applied.Enqueue("A=new"), ct);
        await sut.InvokeStateChangeAsync("enabled", _ => applied.Enqueue("enabled"), ct);
        Assert.Equal(["A=new", "enabled"], applied);

        // 止まっていた呼び出しが遅れて実行され、古い壁紙に戻る
        _release.Set();

        await WaitUntilAsync(() => applied.Count >= 5, ct);
        Assert.Equal(["A=new", "enabled", "A=old", "A=new", "enabled"], applied);
    }

    [Fact]
    public async Task 失敗した状態の変更は覚えず設定し直さない()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using DesktopWallpaperComHost sut = CreateSut(TimeSpan.FromMilliseconds(300));
        var applied = new System.Collections.Concurrent.ConcurrentQueue<string>();
        await sut.InvokeStateChangeAsync("wallpaper:A", _ => applied.Enqueue("A=1"), ct);

        // 画像が消えていたなどで失敗した設定
        await Assert.ThrowsAsync<FileNotFoundException>(() => sut.InvokeStateChangeAsync(
            "wallpaper:A", _ => throw new FileNotFoundException(), ct));

        Task hung = sut.InvokeStateChangeAsync("wallpaper:B", _ =>
        {
            _release.Wait();
            applied.Enqueue("B=late");
        }, ct);
        await Assert.ThrowsAsync<TimeoutException>(() => hung.WaitAsync(TimeSpan.FromSeconds(10), ct));
        _release.Set();

        // 見捨てたあとで成功した B は覚えないため、設定し直すのは成功していた A=1 だけ
        await WaitUntilAsync(() => applied.Count >= 3, ct);
        await sut.InvokeAsync(_ => 0, ct);
        Assert.Equal(["A=1", "B=late", "A=1"], applied);
    }

    [Fact]
    public async Task 設定し直す前にキューにあった新しい設定を古い内容で上書きしない()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using DesktopWallpaperComHost sut = CreateSut(TimeSpan.FromSeconds(1));
        var applied = new System.Collections.Concurrent.ConcurrentQueue<string>();
        await sut.InvokeStateChangeAsync("wallpaper:A", _ => applied.Enqueue("A=old"), ct);

        Task hung = sut.InvokeStateChangeAsync("wallpaper:A", _ =>
        {
            _release.Wait();
            applied.Enqueue("A=hung");
        }, ct);
        await Assert.ThrowsAsync<TimeoutException>(() => hung.WaitAsync(TimeSpan.FromSeconds(10), ct));

        // 新しいスレッドで、ほかの呼び出しが動いている間に、新しい壁紙の設定を待たせる
        using var busy = new ManualResetEventSlim();
        using var blockerStarted = new ManualResetEventSlim();
        Task blocker = sut.InvokeAsync(_ =>
        {
            blockerStarted.Set();
            busy.Wait(TimeSpan.FromSeconds(5));
        }, ct);

        // ほかの呼び出しが取り出されて動き出してから数える（積まれたままだと、下で待つ数に混ざる）
        await WaitUntilAsync(() => blockerStarted.IsSet, ct);
        Task newer = sut.InvokeStateChangeAsync("wallpaper:A", _ => applied.Enqueue("A=new"), ct);

        // 見捨てた呼び出しが終わり、設定し直す処理が、新しい設定のあとに積まれる
        _release.Set();
        await WaitUntilAsync(() => applied.Contains("A=hung"), ct);

        // 新しい設定と、設定し直す処理の 2 つが積まれるまで待つ（時間で待つと、遅い環境で順番が保証されない）
        await WaitUntilAsync(() => sut.QueuedCount >= 2, ct);
        busy.Set();
        await Task.WhenAll(blocker, newer).WaitAsync(TimeSpan.FromSeconds(10), ct);

        await WaitUntilAsync(() => applied.Count >= 4, ct);
        await sut.InvokeAsync(_ => 0, ct);
        Assert.Equal(["A=old", "A=hung", "A=new", "A=new"], applied);
    }

    [Fact]
    public async Task 破棄したあとに見捨てた呼び出しが終わっても設定し直さず警告も出さない()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var logger = new ListLogger<DesktopWallpaperComHost>();
        DesktopWallpaperComHost sut = CreateSut(TimeSpan.FromMilliseconds(300), logger);
        await sut.InvokeStateChangeAsync("wallpaper:A", _ => { }, ct);
        var finished = new TaskCompletionSource();

        Task hung = sut.InvokeStateChangeAsync("wallpaper:A", _ =>
        {
            _release.Wait();
            finished.SetResult();
        }, ct);
        await Assert.ThrowsAsync<TimeoutException>(() => hung.WaitAsync(TimeSpan.FromSeconds(10), ct));
        sut.Dispose();

        _release.Set();
        await finished.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
        await Task.Delay(200, ct);

        Assert.DoesNotContain(logger.Messages, m => m.Contains("設定し直", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 状態を変えない呼び出しが遅れて終わっても設定し直さない()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using DesktopWallpaperComHost sut = CreateSut(TimeSpan.FromMilliseconds(300));
        int applied = 0;
        await sut.InvokeStateChangeAsync("wallpaper:A", _ => Interlocked.Increment(ref applied), ct);

        var finished = new TaskCompletionSource();
        Task<int> hung = sut.InvokeAsync(_ =>
        {
            _release.Wait();
            finished.SetResult();
            return 0;
        }, ct);
        await Assert.ThrowsAsync<TimeoutException>(() => hung.WaitAsync(TimeSpan.FromSeconds(10), ct));

        _release.Set();
        await finished.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);

        // 設定し直す場合は新しいスレッドに積まれるため、そのあとの呼び出しが終わった時点で反映されている
        await sut.InvokeAsync(_ => 0, ct);
        Assert.Equal(1, applied);
    }

    [Fact]
    public async Task 見捨てたスレッドでは切断されても再試行しない()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using DesktopWallpaperComHost sut = CreateSut(TimeSpan.FromMilliseconds(300));
        int calls = 0;
        var finished = new TaskCompletionSource();

        Task<int> hung = sut.InvokeAsync(_ =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                _release.Wait();
                finished.SetResult();
                throw CreateComException(unchecked((int)0x80010108)); // RPC_E_DISCONNECTED
            }

            return 0;
        }, ct);
        await Assert.ThrowsAsync<TimeoutException>(() => hung.WaitAsync(TimeSpan.FromSeconds(10), ct));

        _release.Set();
        await finished.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
        await Task.Delay(200, ct);

        Assert.Equal(1, calls);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (!condition())
        {
            await Task.Delay(20, timeout.Token);
        }
    }

    private static COMException CreateComException(int hresult) => new($"HRESULT 0x{hresult:X8}", hresult);
#pragma warning restore CA2201

    private DesktopWallpaperComHost CreateSut(TimeSpan callTimeout, ILogger<DesktopWallpaperComHost>? logger = null) => new(
        () =>
        {
            Interlocked.Increment(ref _createdCount);
            return Substitute.For<IDesktopWallpaper>();
        },
        Options.Create(new DesktopWallpaperOptions { CallTimeout = callTimeout }),
        logger ?? NullLogger<DesktopWallpaperComHost>.Instance);
}
