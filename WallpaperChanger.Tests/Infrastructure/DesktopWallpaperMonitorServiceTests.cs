using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using WallpaperChanger.Core.Models;
using WallpaperChanger.Infrastructure.DesktopWallpaper;
using WallpaperChanger.Infrastructure.DesktopWallpaper.Interop;
using WallpaperChanger.Tests.Fakes;

namespace WallpaperChanger.Tests.Infrastructure;

/// <summary>
/// 実機の COM オブジェクトの代わりにフェイクを使い、モニターの列挙と、ID が空で返ったときの取り直しを検証する。
/// </summary>
public sealed class DesktopWallpaperMonitorServiceTests : IDisposable
{
    private const string LeftId = @"\\?\DISPLAY#GSM7666#1&0&UID1#{guid}";
    private const string RightId = @"\\?\DISPLAY#DEL4321#1&0&UID2#{guid}";
    private const int EFail = unchecked((int)0x80004005);

    private readonly IDesktopWallpaper _wallpaper = Substitute.For<IDesktopWallpaper>();
    private readonly ListLogger<DesktopWallpaperMonitorService> _logger = new();
    private readonly DesktopWallpaperComHost _comHost;

    public DesktopWallpaperMonitorServiceTests()
    {
        _comHost = new DesktopWallpaperComHost(
            () => _wallpaper, Options.Create(new DesktopWallpaperOptions()), NullLogger<DesktopWallpaperComHost>.Instance);
    }

    public void Dispose() => _comHost.Dispose();

    [Fact]
    public async Task IDが取れていれば取り直さない()
    {
        SetUpMonitors(count: 2);
        _wallpaper.GetMonitorDevicePathAt(0).Returns(LeftId);
        _wallpaper.GetMonitorDevicePathAt(1).Returns(RightId);

        IReadOnlyList<MonitorInfo> monitors = await CreateSut().GetMonitorsAsync(TestContext.Current.CancellationToken);

        Assert.Equal([LeftId, RightId], monitors.Select(m => m.Id));
        _wallpaper.Received(1).GetMonitorDevicePathCount();
        Assert.Empty(_logger.Messages);
    }

    [Fact]
    public async Task IDが一時的に空なら取り直して返す()
    {
        SetUpMonitors(count: 1);
        _wallpaper.GetMonitorDevicePathAt(0).Returns(string.Empty, string.Empty, LeftId);

        IReadOnlyList<MonitorInfo> monitors = await CreateSut().GetMonitorsAsync(TestContext.Current.CancellationToken);

        Assert.Equal([LeftId], monitors.Select(m => m.Id));
        _wallpaper.Received(3).GetMonitorDevicePathCount();
        Assert.Empty(_logger.Messages); // 取り直して取れたなら、知らせることは無い
    }

    [Fact]
    public async Task IDが空のままのモニターは除いてほかのモニターを返す()
    {
        SetUpMonitors(count: 2);
        _wallpaper.GetMonitorDevicePathAt(0).Returns(string.Empty);
        _wallpaper.GetMonitorDevicePathAt(1).Returns(RightId);

        IReadOnlyList<MonitorInfo> monitors = await CreateSut().GetMonitorsAsync(TestContext.Current.CancellationToken);

        Assert.Equal([RightId], monitors.Select(m => m.Id));
        _wallpaper.Received(DesktopWallpaperMonitorService.MaxAttempts).GetMonitorDevicePathCount();
        Assert.Contains("1 台", Assert.Single(_logger.Messages), StringComparison.Ordinal);
    }

    [Fact]
    public async Task すべてのモニターのIDが空のままなら空の一覧を返す()
    {
        SetUpMonitors(count: 1);
        _wallpaper.GetMonitorDevicePathAt(0).Returns(string.Empty);

        Assert.Empty(await CreateSut().GetMonitorsAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task デスクトップに割り当てられていないモニターのIDが空でも取り直さない()
    {
        SetUpMonitors(count: 2);
        _wallpaper.GetMonitorDevicePathAt(0).Returns(LeftId);
        _wallpaper.GetMonitorDevicePathAt(1).Returns(string.Empty);
        _wallpaper.GetMonitorRECT(string.Empty, out Arg.Any<NativeRect>()).Returns(EFail);

        IReadOnlyList<MonitorInfo> monitors = await CreateSut().GetMonitorsAsync(TestContext.Current.CancellationToken);

        Assert.Equal([LeftId], monitors.Select(m => m.Id));
        _wallpaper.Received(1).GetMonitorDevicePathCount();
    }

    [Fact]
    public async Task 取り直しを待つ間にキャンセルできる()
    {
        SetUpMonitors(count: 1);
        _wallpaper.GetMonitorDevicePathAt(0).Returns(string.Empty);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        Task<IReadOnlyList<MonitorInfo>> task = CreateSut(retryDelay: TimeSpan.FromMinutes(10)).GetMonitorsAsync(cts.Token);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    }

    /// <summary>左から順に並んだモニターを、指定した台数だけ接続した状態にする。</summary>
    private void SetUpMonitors(uint count)
    {
        _wallpaper.GetMonitorDevicePathCount().Returns(count);
        _wallpaper.GetMonitorRECT(Arg.Any<string>(), out Arg.Any<NativeRect>()).Returns(call =>
        {
            int left = call.ArgAt<string>(0) == RightId ? 1920 : 0;
            call[1] = new NativeRect { Left = left, Top = 0, Right = left + 1920, Bottom = 1080 };
            return 0;
        });
    }

    private DesktopWallpaperMonitorService CreateSut(TimeSpan retryDelay = default)
    {
        IDisplayDeviceInfoProvider displays = Substitute.For<IDisplayDeviceInfoProvider>();
        displays.GetActiveDisplays().Returns(new Dictionary<string, DisplayDeviceInfo>());
        return new DesktopWallpaperMonitorService(
            _comHost, displays, Options.Create(new DesktopWallpaperOptions { MonitorIdRetryDelay = retryDelay }), _logger);
    }
}
