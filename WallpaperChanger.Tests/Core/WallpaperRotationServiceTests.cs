using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using WallpaperChanger.Core.Interfaces;
using WallpaperChanger.Core.Models;
using WallpaperChanger.Core.Services;
using WallpaperChanger.Tests.Fakes;

namespace WallpaperChanger.Tests.Core;

public sealed class WallpaperRotationServiceTests : IDisposable
{
    private static readonly MonitorInfo Monitor1 = new("MON1", 0, "Monitor 1", new MonitorBounds(0, 0, 1920, 1080), 1920, 1080);
    private static readonly MonitorInfo Monitor2 = new("MON2", 1, "Monitor 2", new MonitorBounds(1920, 0, 3840, 1080), 1920, 1080);
    private static readonly string[] Images = [@"C:\w\1.jpg", @"C:\w\2.jpg", @"C:\w\3.jpg"];
    private static readonly string[] CommonFolders = [@"C:\w"];
    private static readonly string[] AllMonitorIds = ["MON1", "MON2"];

    private readonly IMonitorService _monitors = Substitute.For<IMonitorService>();
    private readonly IWallpaperService _wallpaper = Substitute.For<IWallpaperService>();
    private readonly IImageProvider _images = Substitute.For<IImageProvider>();
    private readonly IWallpaperComposer _composer = Substitute.For<IWallpaperComposer>();
    private readonly InMemoryWallpaperHistoryStore _historyStore = new();
    private readonly FakeImageDimensionsReader _dimensions = new();
    private readonly ILockScreenService _lockScreen = Substitute.For<ILockScreenService>();
    private readonly InMemorySettingsService _settings;
    private readonly WallpaperRotationService _sut;

    public WallpaperRotationServiceTests()
    {
        _monitors.GetMonitorsAsync(Arg.Any<CancellationToken>()).Returns([Monitor1, Monitor2]);
        _images.GetImagesAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Images);
        _images.Exists(Arg.Any<string>()).Returns(true);
        _composer.ComposeAsync(Arg.Any<WallpaperCompositionRequest>(), Arg.Any<CancellationToken>()).Returns(@"C:\composite\grid.jpg");

        _settings = new InMemorySettingsService(new AppSettings()
            .WithMonitor(MonitorSettings.CreateDefault("MON1").AddFolder(@"C:\w") with { SelectionMode = ImageSelectionMode.Sequential })
            .WithMonitor(MonitorSettings.CreateDefault("MON2").AddFolder(@"C:\w") with { SelectionMode = ImageSelectionMode.Sequential }));

        _sut = CreateSut();
    }

    public void Dispose() => _sut.Dispose();

    // ---- 1 枚表示 ----

    [Fact]
    public async Task 順送りでは現在の壁紙の次の画像を設定する()
    {
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[1], Arg.Any<CancellationToken>());
        await _wallpaper.DidNotReceive().SetWallpaperAsync("MON2", Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // ---- 壁紙を隠す ----

    [Fact]
    public async Task 壁紙を隠している間は設定せず表示に戻すときに設定する()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        _wallpaper.GetWallpaperAsync("MON2", Arg.Any<CancellationToken>()).Returns(Images[2]);
        await _settings.UpdateAsync(s => s with { IsWallpaperHidden = true }, ct);
        await _sut.SetWallpaperVisibleAsync(false, ct);

        await _sut.NextAsync("MON1", ct);

        await _wallpaper.Received(1).SetWallpaperEnabledAsync(false, Arg.Any<CancellationToken>());
        await _wallpaper.DidNotReceive().SetWallpaperAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());

        await _settings.UpdateAsync(s => s with { IsWallpaperHidden = false }, ct);
        await _sut.SetWallpaperVisibleAsync(true, ct);

        // 隠している間に選んだ壁紙と、隠す前の壁紙を設定し直す
        await _wallpaper.Received(1).SetWallpaperEnabledAsync(true, Arg.Any<CancellationToken>());
        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[1], Arg.Any<CancellationToken>());
        await _wallpaper.Received(1).SetWallpaperAsync("MON2", Images[2], Arg.Any<CancellationToken>());
    }

    // ---- ロック画面 ----

    [Fact]
    public async Task ロック画面の設定がオフならロック画面を変えない()
    {
        _lockScreen.IsSupported.Returns(true);

        await _sut.NextAsync(cancellationToken: TestContext.Current.CancellationToken);

        await _lockScreen.DidNotReceive().SetImageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ロック画面の設定がオンならメインモニターの壁紙だけをロック画面にも設定する()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await UseLockScreenAsync();
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        _wallpaper.GetWallpaperAsync("MON2", Arg.Any<CancellationToken>()).Returns(Images[1]);

        await _sut.NextAsync("MON2", ct);
        await _lockScreen.DidNotReceive().SetImageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());

        await _sut.NextAsync("MON1", ct);
        await _lockScreen.Received(1).SetImageAsync(Images[1], Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 分割表示ではメインモニターの合成画像をロック画面に設定する()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await UseLockScreenAsync();
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON1").AddTileFolder(0, @"C:\w") with
        {
            Layout = WallpaperLayout.Grid2x2,
        }), ct);

        await _sut.NextAsync("MON1", ct);

        await _lockScreen.Received(1).SetImageAsync(@"C:\composite\grid.jpg", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ロック画面を変えられない環境ではロック画面を変えない()
    {
        await UseLockScreenAsync();
        _lockScreen.IsSupported.Returns(false);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _lockScreen.DidNotReceive().SetImageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ロック画面を変えられなくても壁紙の切り替えは成功にする()
    {
        await UseLockScreenAsync();
        _lockScreen.SetImageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("rejected"));

        WallpaperChangeResult result = await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        Assert.True(result.AnyChanged);
        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 壁紙を隠している間はロック画面を変えず表示に戻すときに変える()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await UseLockScreenAsync();
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        _wallpaper.GetWallpaperAsync("MON2", Arg.Any<CancellationToken>()).Returns(Images[2]);
        await _settings.UpdateAsync(s => s with { IsWallpaperHidden = true }, ct);
        await _sut.SetWallpaperVisibleAsync(false, ct);

        await _sut.NextAsync(cancellationToken: ct);
        await _lockScreen.DidNotReceive().SetImageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());

        await _settings.UpdateAsync(s => s with { IsWallpaperHidden = false }, ct);
        await _sut.SetWallpaperVisibleAsync(true, ct);

        // 隠している間に選んだメイン モニターの壁紙だけを設定する
        await _lockScreen.Received(1).SetImageAsync(Images[1], Arg.Any<CancellationToken>());
        await _lockScreen.Received(1).SetImageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 壁紙を表示に戻すとき隠している間に切り替えていなければロック画面を変えない()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await UseLockScreenAsync();
        _wallpaper.GetWallpaperAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Images[0]);
        await _settings.UpdateAsync(s => s with { IsWallpaperHidden = true }, ct);
        await _sut.SetWallpaperVisibleAsync(false, ct);
        await _settings.UpdateAsync(s => s with { IsWallpaperHidden = false }, ct);

        await _sut.SetWallpaperVisibleAsync(true, ct);

        await _lockScreen.DidNotReceive().SetImageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task モニター未指定なら全モニターを変更する()
    {
        await _sut.NextAsync(cancellationToken: TestContext.Current.CancellationToken);

        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _wallpaper.Received(1).SetWallpaperAsync("MON2", Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task フォルダ未登録のモニターは変更しない()
    {
        await _settings.UpdateAsync(s => s.WithMonitor(MonitorSettings.CreateDefault("MON2")), TestContext.Current.CancellationToken);

        await _sut.NextAsync(cancellationToken: TestContext.Current.CancellationToken);

        await _wallpaper.DidNotReceive().SetWallpaperAsync("MON2", Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 結果としてモニターごとに変更したかと変更しなかった理由を返す()
    {
        await _settings.UpdateAsync(s => s.WithMonitor(MonitorSettings.CreateDefault("MON2")), TestContext.Current.CancellationToken);

        WallpaperChangeResult result = await _sut.NextAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(
            [("MON1", WallpaperChangeStatus.Changed), ("MON2", WallpaperChangeStatus.NoFolders)],
            result.Monitors.Select(m => (m.Monitor.Id, m.Status)));
        Assert.True(result.AnyChanged);
    }

    [Fact]
    public async Task 画像が無ければ変更せず理由を返す()
    {
        _images.GetImagesAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns([]);

        WallpaperChangeResult result = await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        Assert.Equal(WallpaperChangeStatus.NoImages, Assert.Single(result.Monitors).Status);
        Assert.False(result.AnyChanged);
    }

    [Fact]
    public async Task 戻れる履歴が無ければ理由を返す()
    {
        WallpaperChangeResult result = await _sut.PreviousAsync("MON1", TestContext.Current.CancellationToken);

        Assert.Equal(WallpaperChangeStatus.NoPreviousWallpaper, Assert.Single(result.Monitors).Status);
    }

    [Fact]
    public async Task 切り替えの後に接続されていないモニターの合成画像を後片付けする()
    {
        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        _composer.Received(1).DeleteDisconnectedMonitorFiles(
            Arg.Is<IReadOnlyCollection<string>>(ids => ids.SequenceEqual(AllMonitorIds)));
    }

    [Fact]
    public async Task 対象のモニターが無ければ空の結果を返す()
    {
        WallpaperChangeResult result = await _sut.NextAsync("MISSING", TestContext.Current.CancellationToken);

        Assert.Empty(result.Monitors);
    }

    [Fact]
    public async Task 一枚表示ではマス専用フォルダを使わない()
    {
        await _settings.UpdateAsync(
            s => s.WithMonitor(MonitorSettings.CreateDefault("MON2").AddTileFolder(0, @"C:\a")), TestContext.Current.CancellationToken);

        await _sut.NextAsync(cancellationToken: TestContext.Current.CancellationToken);

        await _wallpaper.DidNotReceive().SetWallpaperAsync("MON2", Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 前へで直前の壁紙に戻り次へで履歴を進める()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);

        await _sut.NextAsync("MON1", ct); // 1 -> 2
        await _sut.NextAsync("MON1", ct); // 2 -> 3
        _wallpaper.ClearReceivedCalls();

        await _sut.PreviousAsync("MON1", ct);
        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[1], Arg.Any<CancellationToken>());

        await _sut.PreviousAsync("MON1", ct);
        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[0], Arg.Any<CancellationToken>());

        _wallpaper.ClearReceivedCalls();
        _images.ClearReceivedCalls();
        await _sut.NextAsync("MON1", ct);
        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[1], Arg.Any<CancellationToken>());
        await _images.DidNotReceive().GetImagesAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 更新はフォルダを列挙し直して全モニターを変更する()
    {
        WallpaperChangeResult result = await _sut.RefreshAsync(cancellationToken: TestContext.Current.CancellationToken);

        _images.Received(1).Invalidate();
        Assert.All(result.Monitors, m => Assert.Equal(WallpaperChangeStatus.Changed, m.Status));
        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _wallpaper.Received(1).SetWallpaperAsync("MON2", Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 更新は前へで戻った後も進む履歴を使わずフォルダから選び直す()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        await _sut.NextAsync("MON1", ct); // 1 -> 2
        await _sut.PreviousAsync("MON1", ct); // 2 -> 1

        // 戻っている間に画像が追加された
        string[] added = [Images[0], @"C:\w\1a.jpg", Images[1], Images[2]];
        _images.GetImagesAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(added);
        _wallpaper.ClearReceivedCalls();

        await _sut.RefreshAsync("MON1", ct);

        await _wallpaper.Received(1).SetWallpaperAsync("MON1", @"C:\w\1a.jpg", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 履歴が無ければ前へは何もしない()
    {
        await _sut.PreviousAsync("MON1", TestContext.Current.CancellationToken);

        await _wallpaper.DidNotReceive().SetWallpaperAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 変更時にWallpaperChangedイベントが発生する()
    {
        var raised = new List<WallpaperChangedEventArgs>();
        _sut.WallpaperChanged += (_, e) => raised.Add(e);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        WallpaperChangedEventArgs args = Assert.Single(raised);
        Assert.Equal("MON1", args.MonitorId);
        Assert.Equal(WallpaperLayout.SingleImage, args.Selection.Layout);
    }

    [Fact]
    public async Task 一部のモニターで失敗しても他のモニターは変更され例外は送出される()
    {
        _wallpaper.SetWallpaperAsync("MON1", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("boom"));

        var ex = await Assert.ThrowsAsync<AggregateException>(
            () => _sut.NextAsync(cancellationToken: TestContext.Current.CancellationToken));

        Assert.IsType<InvalidOperationException>(Assert.Single(ex.InnerExceptions));
        await _wallpaper.Received(1).SetWallpaperAsync("MON2", Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 順送りで表示できない画像があっても次の切り替えではその次の画像に進む()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        _wallpaper.SetWallpaperAsync("MON1", Images[1], Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("読めない画像"));

        await Assert.ThrowsAsync<AggregateException>(() => _sut.NextAsync("MON1", ct));
        await _sut.NextAsync("MON1", ct);

        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[1], Arg.Any<CancellationToken>());
        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[2], Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 表示できなかった画像を飛ばしたあとは表示できた画像の次から選ぶ()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        _wallpaper.SetWallpaperAsync("MON1", Images[1], Arg.Any<CancellationToken>())
            .Returns(_ => throw new InvalidOperationException("読めない画像"), _ => Task.CompletedTask);
        await Assert.ThrowsAsync<AggregateException>(() => _sut.NextAsync("MON1", ct)); // Images[1] は表示できない
        await _sut.NextAsync("MON1", ct); // Images[2]
        _wallpaper.ClearReceivedCalls();

        await _sut.NextAsync("MON1", ct);

        // 表示できた Images[2] の次（先頭に戻って Images[0]）を選ぶ。表示できなかった Images[1] を基準にし続けない
        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[0], Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task スパンで表示できない画像があっても次の切り替えではその次の画像に進む()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await UseSpanAsync(["MON1", "MON2"]);
        _composer.ComposeSpanAsync(Arg.Is<SpanCompositionRequest>(r => r.ImagePath == Images[0]), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("読めない画像"));

        await Assert.ThrowsAsync<AggregateException>(() => _sut.NextAsync(cancellationToken: ct));
        await _sut.NextAsync(cancellationToken: ct);

        Assert.Equal([Images[0], Images[1]], SpanRequests().Select(r => r.ImagePath));
    }

    // ---- 向き・大きさの条件 ----

    [Fact]
    public async Task 条件を使わないときは画像の大きさを調べない()
    {
        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        Assert.Empty(_dimensions.ReadPaths);
    }

    [Fact]
    public async Task 向きの条件では横長のモニターに縦長の画像を選ばない()
    {
        await UseConditionsAsync("MON1", matchOrientation: true);
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        _dimensions.Set(Images[1], 1080, 1920);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[2], Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 向きの条件では縦置きのモニターに縦長の画像を選ぶ()
    {
        var portrait = new MonitorInfo("MON1", 0, "Monitor 1", new MonitorBounds(0, 0, 1080, 1920), 1080, 1920);
        _monitors.GetMonitorsAsync(Arg.Any<CancellationToken>()).Returns([portrait]);
        await UseConditionsAsync("MON1", matchOrientation: true);
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        _dimensions.Set(Images[2], 3000, 4000);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[2], Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 条件に合う画像が無いときは条件を使わずに選ぶ()
    {
        await UseConditionsAsync("MON1", matchOrientation: true);
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        foreach (string image in Images)
        {
            _dimensions.Set(image, 1080, 1920);
        }

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[1], Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 条件を使うときは読めない画像を選ばない()
    {
        await UseConditionsAsync("MON1", matchOrientation: true);
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        _dimensions.SetUnreadable(Images[1]);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[2], Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(800, 450, false)]  // 2.4 倍に拡大する
    [InlineData(1000, 600, true)]  // 1.92 倍
    public async Task 大きさの条件では画面を埋めるのに2倍より大きく拡大する画像を選ばない(int width, int height, bool accepted)
    {
        await UseConditionsAsync("MON1", skipSmallImages: true);
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        _dimensions.Set(Images[1], width, height);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _wallpaper.Received(1).SetWallpaperAsync("MON1", accepted ? Images[1] : Images[2], Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 分割表示ではマスの大きさと比べる()
    {
        string[] images = [@"C:\w\a.jpg", @"C:\w\b.jpg", @"C:\w\c.jpg", @"C:\w\d.jpg", @"C:\w\e.jpg"];
        _images.GetImagesAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(images);
        await UseGridLayoutAsync("MON1");
        await UseConditionsAsync("MON1", skipSmallImages: true);
        _dimensions.Set(images[0], 300, 200); // マス（960 × 540）を埋めるのに 3.2 倍
        foreach (string image in images[1..])
        {
            _dimensions.Set(image, 700, 400); // 1 枚表示なら小さすぎるが、マスには 1.4 倍で収まる
        }

        string[] expected = images[1..];

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _composer.Received(1).ComposeAsync(
            Arg.Is<WallpaperCompositionRequest>(r => r.ImagePaths.SequenceEqual(expected)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 大きさを調べるときに例外が出た画像は読めない画像として扱い順送りを先に進める()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await UseConditionsAsync("MON1", matchOrientation: true);
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        // 読み取りが想定していない例外（壊れた画像で WIC が投げる COMException など）を投げた場合
        _dimensions.SetThrows(Images[1], new InvalidDataException("broken image"));

        // 失敗したモニターがあれば例外になる
        WallpaperChangeResult result = await _sut.NextAsync("MON1", ct);

        Assert.True(result.AnyChanged);
        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[2], Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 分割表示で条件に合う画像が足りなければ合わなかった候補の前のものから補う()
    {
        string[] images = [@"C:\w\a.jpg", @"C:\w\b.jpg", @"C:\w\c.jpg", @"C:\w\d.jpg", @"C:\w\e.jpg", @"C:\w\f.jpg"];
        _images.GetImagesAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(images);
        await UseGridLayoutAsync("MON1");
        await UseConditionsAsync("MON1", skipSmallImages: true);
        foreach (string image in images)
        {
            _dimensions.Set(image, 300, 200); // マス（960 × 540）を埋めるのに 3.2 倍
        }

        _dimensions.Set(images[4], 1920, 1080); // 合うのは e だけ

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        // 合う e と、合わなかった候補の前から 3 枚を、候補の順のまま並べる（条件を使わなければ a〜d になる）
        Assert.Equal([images[0], images[1], images[2], images[4]], ComposedImages());
    }

    [Fact]
    public async Task 分割表示で候補がマスの数より少なければ選んだ画像を繰り返す()
    {
        string[] images = [@"C:\w\a.jpg", @"C:\w\b.jpg"];
        _images.GetImagesAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(images);
        await UseGridLayoutAsync("MON1");
        await UseConditionsAsync("MON1", skipSmallImages: true);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        Assert.Equal([images[0], images[1], images[0], images[1]], ComposedImages());
    }

    [Fact]
    public async Task スパンでは条件を使わない()
    {
        await UseSpanAsync(["MON1", "MON2"]);
        await UseConditionsAsync("MON1", matchOrientation: true, skipSmallImages: true);

        await _sut.NextAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(_dimensions.ReadPaths);
    }

    [Fact]
    public async Task 各モニターの処理を始めるときとすべて終えたときに進み具合を通知する()
    {
        var progress = new List<(int Completed, int Total, string? Current)>();
        _sut.ProgressChanged += (_, e) => progress.Add((e.CompletedCount, e.TotalCount, e.CurrentMonitor?.Id));

        await _sut.NextAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal([(0, 2, "MON1"), (1, 2, "MON2"), (2, 2, null)], progress);
    }

    [Fact]
    public async Task 失敗しても進み具合の通知を終わらせる()
    {
        _wallpaper.SetWallpaperAsync("MON2", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("boom"));
        WallpaperChangeProgressEventArgs? last = null;
        _sut.ProgressChanged += (_, e) => last = e;

        await Assert.ThrowsAsync<AggregateException>(
            () => _sut.NextAsync(cancellationToken: TestContext.Current.CancellationToken));

        Assert.NotNull(last);
        Assert.True(last.IsFinished);
    }

    [Fact]
    public async Task 一枚表示では合成しない()
    {
        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _composer.DidNotReceive().ComposeAsync(Arg.Any<WallpaperCompositionRequest>(), Arg.Any<CancellationToken>());
        await _wallpaper.DidNotReceive().GetWindowsFitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 一枚表示で表示方法を指定するとモニターの解像度に合わせた画像を作って設定する()
    {
        await UseSingleImageFitAsync("MON1", ImageFit.Fit);
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _composer.Received(1).ComposeAsync(
            Arg.Is<WallpaperCompositionRequest>(r =>
                r.MonitorId == "MON1" && r.Columns == 1 && r.Rows == 1 && r.Width == 1920 && r.Height == 1080
                && r.Fit == ImageFit.Fit && r.ImagePaths.SequenceEqual(new[] { Images[1] })),
            Arg.Any<CancellationToken>());
        await _wallpaper.Received(1).SetWallpaperAsync("MON1", @"C:\composite\grid.jpg", Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(@"C:\w\photo.heic")]
    [InlineData(@"C:\w\photo.HEIF")]
    [InlineData(@"C:\w\photo.avif")]
    public async Task HEICとAVIFは一枚表示でもWindowsの調整方法に合わせた画像にして設定する(string image)
    {
        _images.GetImagesAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns([image]);
        _wallpaper.GetWindowsFitAsync(Arg.Any<CancellationToken>()).Returns(ImageFit.Center);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _composer.Received(1).ComposeAsync(
            Arg.Is<WallpaperCompositionRequest>(r =>
                r.MonitorId == "MON1" && r.Columns == 1 && r.Width == 1920 && r.Height == 1080
                && r.Fit == ImageFit.Center && r.ImagePaths.SequenceEqual(new[] { image })),
            Arg.Any<CancellationToken>());
        await _wallpaper.Received(1).SetWallpaperAsync("MON1", @"C:\composite\grid.jpg", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HEICでも表示方法を指定していればその表示方法で合成する()
    {
        await UseSingleImageFitAsync("MON1", ImageFit.Fit);
        _images.GetImagesAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns([@"C:\w\photo.heic"]);
        _wallpaper.GetWindowsFitAsync(Arg.Any<CancellationToken>()).Returns(ImageFit.Center);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _composer.Received(1).ComposeAsync(Arg.Is<WallpaperCompositionRequest>(r => r.Fit == ImageFit.Fit), Arg.Any<CancellationToken>());
        await _wallpaper.DidNotReceive().GetWindowsFitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HEICを表示しているときは解像度が変わると作り直す()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        const string Heic = @"C:\w\photo.heic";
        _images.GetImagesAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns([Heic]);
        await _sut.NextAsync("MON1", ct);

        WallpaperChangeResult result = await _sut.ReapplyAsync("MON1", ct);

        Assert.True(result.AnyChanged);
        await _composer.Received(2).ComposeAsync(
            Arg.Is<WallpaperCompositionRequest>(r => r.ImagePaths.Count == 1 && r.ImagePaths[0] == Heic), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 分割表示は一枚表示の表示方法に関わらずマスを覆うように合成する()
    {
        await UseSingleImageFitAsync("MON1", ImageFit.Center);
        await UseGridLayoutAsync("MON1");

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _composer.Received(1).ComposeAsync(
            Arg.Is<WallpaperCompositionRequest>(r => r.Columns == 2 && r.Fit == ImageFit.Fill), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 分割表示はモニターの設定の収め方と間隔と色で合成する()
    {
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON1") with
        {
            Layout = WallpaperLayout.Grid4x4,
            TileStyle = new TileStyle { Fit = ImageFit.Fit, Gap = 12, GapColor = 0x123456, EmptyColor = 0xABCDEF },
        }), TestContext.Current.CancellationToken);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _composer.Received(1).ComposeAsync(
            Arg.Is<WallpaperCompositionRequest>(r =>
                r.Columns == 4 && r.Fit == ImageFit.Fit && r.Gap == 12 && r.GapColor == 0x123456 && r.EmptyColor == 0xABCDEF),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 一枚表示は分割表示の間隔と色を使わず余白を黒にする()
    {
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON1") with
        {
            SingleImageFit = ImageFit.Fit,
            TileStyle = new TileStyle { Gap = 12, GapColor = 0x123456, EmptyColor = 0xABCDEF },
        }), TestContext.Current.CancellationToken);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _composer.Received(1).ComposeAsync(
            Arg.Is<WallpaperCompositionRequest>(r => r.Columns == 1 && r.Gap == 0 && r.EmptyColor == 0x000000),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 表示し直しは表示方法を指定した一枚表示を同じ画像で作り直す()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await UseSingleImageFitAsync("MON1", ImageFit.Fill);
        var requests = new List<WallpaperCompositionRequest>();
        _composer.ComposeAsync(Arg.Do<WallpaperCompositionRequest>(requests.Add), Arg.Any<CancellationToken>())
            .Returns(@"C:\composite\grid.jpg");
        await _sut.NextAsync("MON1", ct);

        // 表示方法を変えて表示し直す
        await UseSingleImageFitAsync("MON1", ImageFit.Fit);
        WallpaperChangeResult result = await _sut.ReapplyAsync("MON1", ct);

        Assert.True(result.AnyChanged);
        Assert.Equal(2, requests.Count);
        Assert.Equal(requests[0].ImagePaths, requests[1].ImagePaths);
        Assert.Equal(ImageFit.Fit, requests[1].Fit);
    }

    [Fact]
    public async Task 表示方法をWindowsの設定に戻して表示し直すと画像をそのまま設定する()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await UseSingleImageFitAsync("MON1", ImageFit.Fill);
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        await _sut.NextAsync("MON1", ct);

        await UseSingleImageFitAsync("MON1", null);
        await _sut.ReapplyAsync("MON1", ct);

        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[1], Arg.Any<CancellationToken>());
        await _composer.Received(1).ComposeAsync(Arg.Any<WallpaperCompositionRequest>(), Arg.Any<CancellationToken>());

        // 元の画像に戻した後は、解像度が変わっても OS が拡大縮小するため何もしない
        _wallpaper.ClearReceivedCalls();
        WallpaperChangeResult again = await _sut.ReapplyAsync("MON1", ct);

        Assert.Equal(WallpaperChangeStatus.NotRequired, Assert.Single(again.Monitors).Status);
        await _wallpaper.DidNotReceive().SetWallpaperAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 前の壁紙に戻すときも今の表示方法で作る()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        await _sut.NextAsync("MON1", ct);
        await UseSingleImageFitAsync("MON1", ImageFit.Center);

        await _sut.PreviousAsync("MON1", ct);

        await _composer.Received(1).ComposeAsync(
            Arg.Is<WallpaperCompositionRequest>(r => r.Fit == ImageFit.Center && r.ImagePaths.SequenceEqual(new[] { Images[0] })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 選んだ画像が削除されていたら列挙し直して選び直す()
    {
        // キャッシュには 1.jpg が残っているが、実際には削除済み
        string[] stale = [@"C:\w\1.jpg"];
        string[] fresh = [@"C:\w\2.jpg"];
        _images.GetImagesAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(stale, fresh);
        _images.Exists(@"C:\w\1.jpg").Returns(false);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        _images.Received(1).Invalidate();
        await _wallpaper.Received(1).SetWallpaperAsync("MON1", @"C:\w\2.jpg", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 選んだ画像が存在すれば列挙し直さない()
    {
        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        _images.DidNotReceive().Invalidate();
        await _images.Received(1).GetImagesAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    // ---- 4 分割表示 ----

    [Fact]
    public async Task 四分割では4枚を合成した画像を壁紙に設定する()
    {
        await UseGridLayoutAsync("MON1");

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _composer.Received(1).ComposeAsync(
            Arg.Is<WallpaperCompositionRequest>(r =>
                r.MonitorId == "MON1" && r.Columns == 2 && r.Rows == 2 && r.Width == 1920 && r.Height == 1080
                && r.ImagePaths.SequenceEqual(new[] { Images[0], Images[1], Images[2], Images[0] })),
            Arg.Any<CancellationToken>());
        await _wallpaper.Received(1).SetWallpaperAsync("MON1", @"C:\composite\grid.jpg", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 四分割で前へを押すと前の4枚の組を再合成する()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await UseGridLayoutAsync("MON1");
        var composed = new List<IReadOnlyList<string?>>();
        _composer.ComposeAsync(Arg.Do<WallpaperCompositionRequest>(r => composed.Add(r.ImagePaths)), Arg.Any<CancellationToken>())
            .Returns(@"C:\composite\grid.jpg");

        await _sut.NextAsync("MON1", ct);
        await _sut.NextAsync("MON1", ct);
        await _sut.PreviousAsync("MON1", ct);

        Assert.Equal(3, composed.Count);
        Assert.Equal(composed[0], composed[2]);
        Assert.NotEqual(composed[0], composed[1]);
    }

    [Fact]
    public async Task レイアウト変更後の次へは進む履歴を使わず選び直す()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await _sut.NextAsync("MON1", ct);
        await _sut.NextAsync("MON1", ct);
        await _sut.PreviousAsync("MON1", ct);
        await UseGridLayoutAsync("MON1");

        await _sut.NextAsync("MON1", ct);

        await _composer.Received(1).ComposeAsync(Arg.Any<WallpaperCompositionRequest>(), Arg.Any<CancellationToken>());
    }

    // ---- マスごとのフォルダ ----

    [Fact]
    public async Task マスに1つでもフォルダがあれば未設定のマスは黒になる()
    {
        string[] tileA = [@"C:\a\1.jpg", @"C:\a\2.jpg"];
        string[] tileD = [@"C:\d\1.jpg"];
        SetupFolder(@"C:\a", tileA);
        SetupFolder(@"C:\d", tileD);
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON1")
            .AddTileFolder(0, @"C:\a")
            .AddTileFolder(3, @"C:\d") with { Layout = WallpaperLayout.Grid2x2 }), TestContext.Current.CancellationToken);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        // 1 枚表示のフォルダ（C:\w）があっても、未設定の右上・左下は使わずに黒（null）にする
        Assert.Equal([tileA[0], null, null, tileD[0]], ComposedImages());
        await _images.DidNotReceive().GetImagesAsync(
            Arg.Is<IEnumerable<string>>(f => f.SequenceEqual(CommonFolders)), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 全マスが未設定なら1枚表示のフォルダから4枚を選ぶ()
    {
        await UseGridLayoutAsync("MON1");

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        Assert.DoesNotContain(null, ComposedImages());
    }

    [Fact]
    public async Task マスのフォルダに画像が無ければ黒にせず今の表示を残す()
    {
        SetupFolder(@"C:\a", [@"C:\a\1.jpg"]);
        SetupFolder(@"C:\empty", []);
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON1")
            .AddTileFolder(0, @"C:\a")
            .AddTileFolder(1, @"C:\empty") with { Layout = WallpaperLayout.Grid2x2 }), TestContext.Current.CancellationToken);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _composer.DidNotReceive().ComposeAsync(Arg.Any<WallpaperCompositionRequest>(), Arg.Any<CancellationToken>());
        await _wallpaper.DidNotReceive().SetWallpaperAsync("MON1", Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 黒のマスを含む組も前へで戻せる()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        SetupFolder(@"C:\a", [@"C:\a\1.jpg", @"C:\a\2.jpg"]);
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON1").AddTileFolder(0, @"C:\a") with
        {
            Layout = WallpaperLayout.Grid2x2,
            SelectionMode = ImageSelectionMode.Sequential,
        }), ct);
        var composed = new List<IReadOnlyList<string?>>();
        _composer.ComposeAsync(Arg.Do<WallpaperCompositionRequest>(r => composed.Add(r.ImagePaths)), Arg.Any<CancellationToken>())
            .Returns(@"C:\composite\grid.jpg");

        await _sut.NextAsync("MON1", ct);
        await _sut.NextAsync("MON1", ct);
        await _sut.PreviousAsync("MON1", ct);

        Assert.Equal([@"C:\a\1.jpg", null, null, null], composed[2]);
    }

    [Fact]
    public async Task マス専用フォルダも順送りで進む()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string[] tileA = [@"C:\a\1.jpg", @"C:\a\2.jpg", @"C:\a\3.jpg"];
        SetupFolder(@"C:\a", tileA);
        await _settings.UpdateAsync(
            s => s.WithMonitor(s.GetMonitor("MON1").AddTileFolder(0, @"C:\a") with { Layout = WallpaperLayout.Grid2x2 }), ct);

        await _sut.NextAsync("MON1", ct);
        Assert.Equal(tileA[0], ComposedImages()[0]);
        _composer.ClearReceivedCalls();

        await _sut.NextAsync("MON1", ct);
        Assert.Equal(tileA[1], ComposedImages()[0]);
    }

    [Fact]
    public async Task 四分割でマスだけにフォルダがあれば共通フォルダが空でも変更する()
    {
        SetupFolder(@"C:\a", [@"C:\a\1.jpg"]);
        await _settings.UpdateAsync(s => s.WithMonitor(MonitorSettings.CreateDefault("MON1").AddTileFolder(2, @"C:\a") with
        {
            Layout = WallpaperLayout.Grid2x2,
        }), TestContext.Current.CancellationToken);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _wallpaper.Received(1).SetWallpaperAsync("MON1", @"C:\composite\grid.jpg", Arg.Any<CancellationToken>());
    }

    // ---- 表示し直し（解像度変更時） ----

    [Fact]
    public async Task 表示し直しは一枚表示では何もしない()
    {
        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);
        _wallpaper.ClearReceivedCalls();

        await _sut.ReapplyAsync("MON1", TestContext.Current.CancellationToken);

        await _wallpaper.DidNotReceive().SetWallpaperAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 表示し直しは四分割の同じ画像を今の解像度で合成し直す()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await UseGridLayoutAsync("MON1");
        var requests = new List<WallpaperCompositionRequest>();
        _composer.ComposeAsync(Arg.Do<WallpaperCompositionRequest>(requests.Add), Arg.Any<CancellationToken>())
            .Returns(@"C:\composite\grid.jpg");
        await _sut.NextAsync("MON1", ct);

        MonitorInfo resized = Monitor1 with { Width = 3840, Height = 2160, Bounds = new MonitorBounds(0, 0, 3840, 2160) };
        _monitors.GetMonitorsAsync(Arg.Any<CancellationToken>()).Returns([resized, Monitor2]);
        await _sut.ReapplyAsync("MON1", ct);

        Assert.Equal(2, requests.Count);
        Assert.Equal(requests[0].ImagePaths, requests[1].ImagePaths);
        Assert.Equal((3840, 2160), (requests[1].Width, requests[1].Height));
        await _wallpaper.Received(2).SetWallpaperAsync("MON1", @"C:\composite\grid.jpg", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 表示し直しで表示中の組が無ければ次の壁紙を表示する()
    {
        await UseGridLayoutAsync("MON1");

        await _sut.ReapplyAsync("MON1", TestContext.Current.CancellationToken);

        await _composer.Received(1).ComposeAsync(Arg.Any<WallpaperCompositionRequest>(), Arg.Any<CancellationToken>());
    }

    // ---- ランダムの周 ----

    [Fact]
    public async Task ランダムは再起動をはさんでもひと通り表示するまで同じ画像を選ばない()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string[] many = [.. Enumerable.Range(1, 12).Select(i => $@"C:\w\{i}.jpg")];
        SetupFolder(@"C:\w", many);
        await _settings.UpdateAsync(
            s => s.WithMonitor(s.GetMonitor("MON1") with { SelectionMode = ImageSelectionMode.Random }), ct);
        var shown = new List<string>();
        _wallpaper.When(w => w.SetWallpaperAsync("MON1", Arg.Any<string>(), Arg.Any<CancellationToken>()))
            .Do(c => shown.Add(c.ArgAt<string>(1)));

        for (int restart = 0; restart < 4; restart++)
        {
            using WallpaperRotationService sut = CreateSut();
            for (int i = 0; i < 3; i++)
            {
                await sut.NextAsync("MON1", ct);
            }
        }

        Assert.Equal(many.Order(), shown.Order());
    }

    [Fact]
    public async Task ランダムで合う画像が少なくても調べた続きから探して見つける()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string[] many = [.. Enumerable.Range(1, 200).Select(i => $@"C:\w\{i}.jpg")];
        SetupFolder(@"C:\w", many);
        foreach (string path in many)
        {
            _dimensions.Set(path, 1080, 1920);
        }

        _dimensions.Set(many[120], 1920, 1080);
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON1") with
        {
            SelectionMode = ImageSelectionMode.Random,
            MatchOrientation = true,
        }), ct);

        // 1 回に調べるのは 48 枚までなので、200 枚は 5 回で調べ終わる
        for (int i = 0; i < 5; i++)
        {
            await _sut.NextAsync("MON1", ct);
        }

        await _wallpaper.Received().SetWallpaperAsync("MON1", many[120], Arg.Any<CancellationToken>());
    }

    // ---- 16 分割 ----

    [Fact]
    public async Task 十六分割で区画が未設定なら1枚表示のフォルダから16枚を重複なく選び4x4で合成する()
    {
        string[] many = [.. Enumerable.Range(1, 20).Select(i => $@"C:\w\{i}.jpg")];
        SetupFolder(@"C:\w", many);
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON1") with
        {
            Layout = WallpaperLayout.Grid4x4,
            SelectionMode = ImageSelectionMode.Random,
        }), TestContext.Current.CancellationToken);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _composer.Received(1).ComposeAsync(
            Arg.Is<WallpaperCompositionRequest>(r => r.Columns == 4 && r.Rows == 4), Arg.Any<CancellationToken>());
        IReadOnlyList<string?> composed = ComposedImages();
        Assert.Equal(16, composed.Count);
        Assert.Equal(16, composed.Distinct().Count());
        Assert.All(composed, path => Assert.Contains(path, many));
    }

    [Fact]
    public async Task 十六分割では区画のフォルダを区画内の4マスに重複なく使い未設定の区画は黒になる()
    {
        string[] upperLeft = [.. Enumerable.Range(1, 6).Select(i => $@"C:\a\{i}.jpg")];
        string[] lowerRight = [.. Enumerable.Range(1, 4).Select(i => $@"C:\d\{i}.jpg")];
        SetupFolder(@"C:\a", upperLeft);
        SetupFolder(@"C:\d", lowerRight);
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON1")
            .AddTileFolder(0, @"C:\a")
            .AddTileFolder(3, @"C:\d") with
        {
            Layout = WallpaperLayout.Grid4x4,
            SelectionMode = ImageSelectionMode.Random,
        }), TestContext.Current.CancellationToken);

        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        IReadOnlyList<string?> composed = ComposedImages();
        int[] upperLeftTiles = [0, 1, 4, 5];
        int[] lowerRightTiles = [10, 11, 14, 15];
        string?[] fromA = [.. upperLeftTiles.Select(i => composed[i])];
        string?[] fromD = [.. lowerRightTiles.Select(i => composed[i])];
        Assert.All(fromA, path => Assert.Contains(path, upperLeft));
        Assert.Equal(4, fromA.Distinct().Count());
        Assert.Equal(lowerRight.Order(), fromD.Order());
        // 右上・左下の区画は未設定なので、1 枚表示のフォルダ（C:\w）は使わずに黒（null）にする
        Assert.All(Enumerable.Range(0, 16).Except(upperLeftTiles).Except(lowerRightTiles), i => Assert.Null(composed[i]));
    }

    // ---- 表示しない画像 ----

    [Fact]
    public async Task 表示しない画像は選ばない()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        await _settings.UpdateAsync(s => s.AddExcludedImage(Images[1]), ct);

        await _sut.NextAsync("MON1", ct);

        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[2], Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 前へは表示しない画像の組を飛ばす()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        await _sut.NextAsync("MON1", ct); // 1 -> 2
        await _sut.NextAsync("MON1", ct); // 2 -> 3
        await _settings.UpdateAsync(s => s.AddExcludedImage(Images[1]), ct);
        _wallpaper.ClearReceivedCalls();

        await _sut.PreviousAsync("MON1", ct);

        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[0], Arg.Any<CancellationToken>());
        await _wallpaper.DidNotReceive().SetWallpaperAsync("MON1", Images[1], Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 差し替えは表示しない画像のマスだけを選び直す()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string[] many = [.. Enumerable.Range(1, 6).Select(i => $@"C:\w\{i}.jpg")];
        SetupFolder(@"C:\w", many);
        await UseGridLayoutAsync("MON1");
        await _sut.NextAsync("MON1", ct);
        Assert.Equal(many[..4], ComposedImages());
        _composer.ClearReceivedCalls();
        await _settings.UpdateAsync(s => s.AddExcludedImage(many[1]), ct);

        WallpaperChangeResult result = await _sut.ReplaceExcludedImagesAsync(ct);

        // 残るマスと重ならないよう、順送りでは残るマスの続きから選ぶ
        Assert.Equal([many[0], many[4], many[2], many[3]], ComposedImages());
        Assert.Equal(
            [("MON1", WallpaperChangeStatus.Changed), ("MON2", WallpaperChangeStatus.NotRequired)],
            result.Monitors.Select(m => (m.Monitor.Id, m.Status)));
    }

    [Fact]
    public async Task 差し替えは一枚表示なら別の画像にして履歴に記録する()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        await _sut.NextAsync("MON1", ct); // 1 -> 2
        await _settings.UpdateAsync(s => s.AddExcludedImage(Images[1]), ct);
        _wallpaper.ClearReceivedCalls();

        await _sut.ReplaceExcludedImagesAsync(ct);
        await _sut.PreviousAsync("MON1", ct);

        // 前へで戻るのは表示しない画像の組ではなく、その前の壁紙
        Received.InOrder(() =>
        {
            _wallpaper.SetWallpaperAsync("MON1", Images[2], Arg.Any<CancellationToken>());
            _wallpaper.SetWallpaperAsync("MON1", Images[0], Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task 差し替えで選び直せる画像が無ければ今の表示を残す()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        SetupFolder(@"C:\w", [Images[0]]);
        await _sut.NextAsync("MON1", ct);
        await _settings.UpdateAsync(s => s.AddExcludedImage(Images[0]), ct);
        _wallpaper.ClearReceivedCalls();

        WallpaperChangeResult result = await _sut.ReplaceExcludedImagesAsync(ct);

        Assert.Equal(WallpaperChangeStatus.NoImages, result.Monitors.Single(m => m.Monitor.Id == "MON1").Status);
        await _wallpaper.DidNotReceive().SetWallpaperAsync("MON1", Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 表示しない画像を表示していなければ差し替えない()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await _sut.NextAsync(cancellationToken: ct);
        await _settings.UpdateAsync(s => s.AddExcludedImage(Images[2]), ct);
        _wallpaper.ClearReceivedCalls();

        WallpaperChangeResult result = await _sut.ReplaceExcludedImagesAsync(ct);

        Assert.All(result.Monitors, m => Assert.Equal(WallpaperChangeStatus.NotRequired, m.Status));
        await _wallpaper.DidNotReceive().SetWallpaperAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // ---- 表示中の組 ----

    [Fact]
    public async Task 表示中の組を接続中のモニターごとに返す()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await _sut.NextAsync("MON1", ct);

        IReadOnlyList<CurrentWallpaper> current = await _sut.GetCurrentWallpapersAsync(ct);

        Assert.Equal(AllMonitorIds, current.Select(c => c.Monitor.Id));
        Assert.Equal(Images[0], current[0].Selection?.Images[0]);
        Assert.Null(current[1].Selection);
    }

    [Fact]
    public async Task 再起動後も保存した履歴から表示中の組を返す()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await _sut.NextAsync("MON1", ct);

        using WallpaperRotationService restarted = CreateSut();
        IReadOnlyList<CurrentWallpaper> current = await restarted.GetCurrentWallpapersAsync(ct);

        Assert.Equal(Images[0], current[0].Selection?.Images[0]);
    }

    // ---- 履歴の引き継ぎ ----

    [Fact]
    public async Task 履歴を新しいモニターのIDに移して保存する()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        await _sut.NextAsync("MON1", ct); // 1 -> 2

        // 接続先を変えて、モニターの ID が変わった
        _monitors.GetMonitorsAsync(Arg.Any<CancellationToken>()).Returns([Monitor1 with { Id = "MON1-NEW" }, Monitor2]);
        await _settings.UpdateAsync(s => s.MoveMonitor("MON1", "MON1-NEW"), ct);
        await _sut.InheritHistoryAsync("MON1", "MON1-NEW", ct);
        _wallpaper.ClearReceivedCalls();

        await _sut.PreviousAsync("MON1-NEW", ct);

        await _wallpaper.Received(1).SetWallpaperAsync("MON1-NEW", Images[0], Arg.Any<CancellationToken>());
        Assert.Equal("MON1-NEW", Assert.Single(_historyStore.Saved).MonitorId);
    }

    [Fact]
    public async Task 新しいIDで既に切り替えていれば履歴を移さない()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await _sut.NextAsync(cancellationToken: ct);
        int saveCount = _historyStore.SaveCount;

        await _sut.InheritHistoryAsync("MON1", "MON2", ct);

        Assert.Equal(saveCount, _historyStore.SaveCount);
        Assert.Equal(AllMonitorIds, _historyStore.Saved.Select(h => h.MonitorId));
    }

    // ---- 履歴の保存（再起動後） ----

    [Fact]
    public async Task 切り替えた履歴を保存する()
    {
        await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        WallpaperHistorySnapshot saved = Assert.Single(_historyStore.Saved);
        Assert.Equal("MON1", saved.MonitorId);
        Assert.Equal(Images[0], Assert.Single(saved.Items).Images[0]);
        Assert.Equal(0, saved.Position);
    }

    [Fact]
    public async Task 再起動後も前へで保存した履歴の壁紙に戻れる()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);
        await _sut.NextAsync("MON1", ct); // 1 -> 2
        await _sut.NextAsync("MON1", ct); // 2 -> 3

        using WallpaperRotationService restarted = CreateSut();
        _wallpaper.ClearReceivedCalls();

        await restarted.PreviousAsync("MON1", ct);
        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[1], Arg.Any<CancellationToken>());

        await restarted.PreviousAsync("MON1", ct);
        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[0], Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 再起動後の分割表示の順送りは保存した履歴の続きから選ぶ()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await UseGridLayoutAsync("MON1");

        // 起動時の壁紙は合成画像で、候補の一覧に無い
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(@"C:\composite\grid.jpg");
        await _sut.NextAsync("MON1", ct);
        Assert.Equal([Images[0], Images[1], Images[2], Images[0]], ComposedImages());
        _composer.ClearReceivedCalls();

        using WallpaperRotationService restarted = CreateSut();
        await restarted.NextAsync("MON1", ct);

        Assert.Equal([Images[1], Images[2], Images[0], Images[1]], ComposedImages());
    }

    [Fact]
    public async Task 再起動後の表示し直しは保存した組を合成し直す()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await UseGridLayoutAsync("MON1");
        await _sut.NextAsync("MON1", ct);
        await _sut.NextAsync("MON1", ct);
        IReadOnlyList<string?> shown = _composer.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IWallpaperComposer.ComposeAsync))
            .Select(c => ((WallpaperCompositionRequest)c.GetArguments()[0]!).ImagePaths)
            .Last();
        _composer.ClearReceivedCalls();

        using WallpaperRotationService restarted = CreateSut();
        await restarted.ReapplyAsync("MON1", ct);

        Assert.Equal(shown, ComposedImages());
    }

    [Fact]
    public async Task 保存した履歴は最初の切り替えのときに1回だけ読み込む()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;

        await _sut.NextAsync("MON1", ct);
        await _sut.PreviousAsync("MON1", ct);

        Assert.Equal(1, _historyStore.LoadCount);
    }

    [Fact]
    public async Task 履歴が変わらなければ保存しない()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await _sut.NextAsync("MON1", ct);

        await _sut.ReapplyAsync("MON1", ct); // 1 枚表示は何もしない
        await _sut.PreviousAsync("MON1", ct); // 戻れる履歴が無い

        Assert.Equal(1, _historyStore.SaveCount);
    }

    [Fact]
    public async Task 一部のモニターで失敗しても変わった履歴は保存する()
    {
        _wallpaper.SetWallpaperAsync("MON2", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("boom"));

        await Assert.ThrowsAsync<AggregateException>(
            () => _sut.NextAsync(cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal("MON1", Assert.Single(_historyStore.Saved).MonitorId);
    }

    // ---- スパン（複数モニターにまたがる 1 枚表示） ----

    [Fact]
    public async Task スパンでは参加するモニターをまとめて1枚の画像を切り分けて設定する()
    {
        await UseSpanAsync(["MON1", "MON2"], ImageFit.Fit);

        WallpaperChangeResult result = await _sut.NextAsync("MON1", TestContext.Current.CancellationToken);

        await _composer.Received(1).ComposeSpanAsync(
            Arg.Is<SpanCompositionRequest>(r =>
                r.ImagePath == Images[0] && r.Fit == ImageFit.Fit
                && r.Monitors.Select(m => m.MonitorId).SequenceEqual(AllMonitorIds)
                && r.Monitors[1].Bounds == Monitor2.Bounds && r.Monitors[1].Width == 1920),
            Arg.Any<CancellationToken>());
        await _wallpaper.Received(1).SetWallpaperAsync("MON1", @"C:\span\MON1.jpg", Arg.Any<CancellationToken>());
        await _wallpaper.Received(1).SetWallpaperAsync("MON2", @"C:\span\MON2.jpg", Arg.Any<CancellationToken>());
        await _composer.DidNotReceive().ComposeAsync(Arg.Any<WallpaperCompositionRequest>(), Arg.Any<CancellationToken>());

        // 1 台を指定しても、参加するモニターすべての結果を返す
        Assert.Equal(AllMonitorIds, result.Monitors.Select(m => m.Monitor.Id));
        Assert.All(result.Monitors, m => Assert.Equal(WallpaperChangeStatus.Changed, m.Status));
    }

    [Fact]
    public async Task 全モニターの切り替えでもスパンは1回だけ切り替えスパンでないモニターは個別に切り替える()
    {
        await UseSpanAsync(["MON2"]); // MON1 は 1 枚表示のまま
        _wallpaper.GetWallpaperAsync("MON1", Arg.Any<CancellationToken>()).Returns(Images[0]);

        await _sut.NextAsync(cancellationToken: TestContext.Current.CancellationToken);

        await _composer.Received(1).ComposeSpanAsync(
            Arg.Is<SpanCompositionRequest>(r => r.Monitors.Count == 1 && r.Monitors[0].MonitorId == "MON2"),
            Arg.Any<CancellationToken>());
        await _wallpaper.Received(1).SetWallpaperAsync("MON1", Images[1], Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task スパンの順送りと前へはスパン全体の履歴で進む()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await UseSpanAsync(["MON1", "MON2"]);
        await _sut.NextAsync("MON1", ct);
        await _sut.NextAsync("MON2", ct);
        Assert.Equal([Images[0], Images[1]], SpanImages());

        _composer.ClearReceivedCalls();
        await _sut.PreviousAsync("MON2", ct);

        Assert.Equal([Images[0]], SpanImages());
    }

    [Fact]
    public async Task スパンのフォルダが無ければ参加するモニターはどれも変えない()
    {
        await _settings.UpdateAsync(s => s
            .WithMonitor(s.GetMonitor("MON1") with { Layout = WallpaperLayout.Span })
            .WithMonitor(s.GetMonitor("MON2") with { Layout = WallpaperLayout.Span }), TestContext.Current.CancellationToken);

        WallpaperChangeResult result = await _sut.NextAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.All(result.Monitors, m => Assert.Equal(WallpaperChangeStatus.NoFolders, m.Status));
        await _wallpaper.DidNotReceive().SetWallpaperAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 表示し直しはスパンを同じ画像で今の配置に合わせて作り直す()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await UseSpanAsync(["MON1", "MON2"]);
        await _sut.NextAsync("MON1", ct);

        MonitorInfo moved = Monitor2 with { Bounds = new MonitorBounds(-1920, 0, 0, 1080) };
        _monitors.GetMonitorsAsync(Arg.Any<CancellationToken>()).Returns([Monitor1, moved]);
        await _sut.ReapplyAsync("MON1", ct);

        Assert.Equal([Images[0], Images[0]], SpanImages());
        SpanCompositionRequest last = SpanRequests().Last();
        Assert.Equal(moved.Bounds, last.Monitors[1].Bounds);
    }

    [Fact]
    public async Task スパンの表示中の画像はスパンに参加するモニターごとに返す()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await UseSpanAsync(["MON1", "MON2"]);
        await _sut.NextAsync("MON1", ct);

        IReadOnlyList<CurrentWallpaper> current = await _sut.GetCurrentWallpapersAsync(ct);

        Assert.All(current, c => Assert.Equal([Images[0]], c.Selection!.Images));
        Assert.All(current, c => Assert.Equal(WallpaperLayout.Span, c.Selection!.Layout));
    }

    [Fact]
    public async Task 表示しない画像にしたスパンの画像は選び直す()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await UseSpanAsync(["MON1", "MON2"]);
        await _sut.NextAsync("MON1", ct);
        await _settings.UpdateAsync(s => s.AddExcludedImage(Images[0]), ct);

        await _sut.ReplaceExcludedImagesAsync(ct);

        Assert.Equal([Images[0], Images[1]], SpanImages());
    }

    [Fact]
    public async Task 再起動後のスパンの順送りは保存した履歴の続きから選ぶ()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await UseSpanAsync(["MON1", "MON2"]);
        await _sut.NextAsync("MON1", ct);

        using WallpaperRotationService restarted = CreateSut();
        await restarted.NextAsync("MON1", ct);

        Assert.Equal([Images[0], Images[1]], SpanImages());
        Assert.Contains(_historyStore.Saved, s => s.MonitorId == WallpaperRotationService.SpanHistoryKey);
    }

    private async Task UseSpanAsync(string[] monitorIds, ImageFit fit = ImageFit.Fill)
    {
        _composer.ComposeSpanAsync(Arg.Any<SpanCompositionRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyDictionary<string, string>)call.Arg<SpanCompositionRequest>().Monitors
                .ToDictionary(m => m.MonitorId, m => $@"C:\span\{m.MonitorId}.jpg"));
        await _settings.UpdateAsync(
            s => monitorIds.Aggregate(
                s with { Span = new SpanSettings { Folders = CommonFolders, SelectionMode = ImageSelectionMode.Sequential, Fit = fit } },
                (current, id) => current.WithMonitor(current.GetMonitor(id) with { Layout = WallpaperLayout.Span })),
            TestContext.Current.CancellationToken);
    }

    private List<SpanCompositionRequest> SpanRequests() =>
    [
        .. _composer.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IWallpaperComposer.ComposeSpanAsync))
            .Select(c => (SpanCompositionRequest)c.GetArguments()[0]!),
    ];

    private List<string> SpanImages() => [.. SpanRequests().Select(r => r.ImagePath)];

    /// <summary>同じ履歴の保存先を使う新しいインスタンス。2 つ目を作るとアプリの再起動に当たる。</summary>
    private WallpaperRotationService CreateSut() => new(
        _monitors,
        _wallpaper,
        _images,
        _composer,
        _settings,
        _historyStore,
        [new SequentialImageSelector(), new RandomImageSelector()],
        _dimensions,
        _lockScreen,
        NullLogger<WallpaperRotationService>.Instance);

    private void SetupFolder(string folder, string[] images) =>
        _images.GetImagesAsync(
                Arg.Is<IEnumerable<string>>(f => f.SequenceEqual(new[] { folder })), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(images);

    private IReadOnlyList<string?> ComposedImages()
    {
        var call = _composer.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IWallpaperComposer.ComposeAsync));
        return ((WallpaperCompositionRequest)call.GetArguments()[0]!).ImagePaths;
    }

    private Task UseLockScreenAsync()
    {
        _lockScreen.IsSupported.Returns(true);
        return _settings.UpdateAsync(s => s with { UseWallpaperForLockScreen = true });
    }

    private Task UseSingleImageFitAsync(string monitorId, ImageFit? fit) =>
        _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor(monitorId) with { SingleImageFit = fit }));

    private Task UseConditionsAsync(string monitorId, bool matchOrientation = false, bool skipSmallImages = false) =>
        _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor(monitorId) with
        {
            MatchOrientation = matchOrientation,
            SkipSmallImages = skipSmallImages,
        }));

    private Task UseGridLayoutAsync(string monitorId) =>
        _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor(monitorId) with { Layout = WallpaperLayout.Grid2x2 }));
}
