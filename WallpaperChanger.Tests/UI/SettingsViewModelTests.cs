using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using WallpaperChanger.Core.Interfaces;
using WallpaperChanger.Core.Models;
using WallpaperChanger.Core.Services;
using WallpaperChanger.Tests.Fakes;
using WallpaperChanger.UI.Resources;
using WallpaperChanger.UI.Services;
using WallpaperChanger.UI.ViewModels;

namespace WallpaperChanger.Tests.UI;

public sealed class SettingsViewModelTests : IDisposable
{
    private static readonly MonitorInfo Left = new("MON-L", 1, "Left", new MonitorBounds(-1920, 0, 0, 1080), 1920, 1080);
    private static readonly MonitorInfo Primary = new("MON-P", 0, "Primary", new MonitorBounds(0, 0, 2560, 1440), 2560, 1440);

    private readonly IMonitorService _monitors = Substitute.For<IMonitorService>();
    private readonly IWallpaperService _wallpaper = Substitute.For<IWallpaperService>();
    private readonly IWallpaperRotationService _rotation = Substitute.For<IWallpaperRotationService>();
    private readonly IWallpaperScheduler _scheduler = Substitute.For<IWallpaperScheduler>();
    private readonly IFolderPickerService _folderPicker = Substitute.For<IFolderPickerService>();
    private readonly IImagePreviewLoader _previewLoader = Substitute.For<IImagePreviewLoader>();
    private readonly IMonitorIdentifierService _identifier = Substitute.For<IMonitorIdentifierService>();
    private readonly IStartupRegistrationService _startup = Substitute.For<IStartupRegistrationService>();
    private readonly IMonitorConfigurationWatcher _watcher = Substitute.For<IMonitorConfigurationWatcher>();
    private readonly ILogDirectoryProvider _logDirectory = Substitute.For<ILogDirectoryProvider>();
    private readonly IFolderLauncher _folderLauncher = Substitute.For<IFolderLauncher>();
    private readonly IMessageDialogService _messageDialog = Substitute.For<IMessageDialogService>();
    private readonly ISettingsFileDialogService _settingsFileDialog = Substitute.For<ISettingsFileDialogService>();
    private readonly IMonitorSettingsInheritor _inheritor = Substitute.For<IMonitorSettingsInheritor>();
    private readonly IAppearanceService _appearance = Substitute.For<IAppearanceService>();
    private readonly ILockScreenService _lockScreen = Substitute.For<ILockScreenService>();
    private readonly FakeTimeProvider _time = new();
    private readonly InMemorySettingsService _settings;
    private readonly SettingsViewModel _sut;

    public SettingsViewModelTests()
    {
        _monitors.GetMonitorsAsync(Arg.Any<CancellationToken>()).Returns([Left, Primary]);
        _scheduler.Interval.Returns(TimeSpan.FromMinutes(120));

        // 既定では、対象のモニターの壁紙を変更できたものとする
        _rotation.NextAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(Changed(Primary));
        _rotation.PreviousAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(Changed(Primary));
        _scheduler.RefreshNowAsync(Arg.Any<CancellationToken>()).Returns(Changed(Left, Primary));

        _settings = new InMemorySettingsService(new AppSettings { IntervalMinutes = 120 }
            .WithMonitor(MonitorSettings.CreateDefault("MON-P").AddFolder(@"C:\Wallpapers") with
            {
                IncludeSubfolders = false,
                SelectionMode = ImageSelectionMode.Sequential,
            }));

        _sut = new SettingsViewModel(
            _monitors, _settings, _wallpaper, _rotation, _scheduler, _folderPicker, _previewLoader, _identifier, _startup, _watcher,
            _logDirectory, _folderLauncher, _messageDialog, _settingsFileDialog, _inheritor, _appearance, _lockScreen,
            new InlineUiDispatcher(), _time, NullLogger<SettingsViewModel>.Instance);
    }

    public void Dispose() => _sut.Dispose();

    // ---- ほかのモニターの設定のコピー ----

    [Fact]
    public async Task コピー元にはフォルダを設定したほかのモニターと接続していないモニターを並べる()
    {
        await _settings.UpdateAsync(
            s => s
                .WithMonitor(MonitorSettings.CreateDefault("MON-OLD").AddFolder(@"C:\Old") with { DisplayName = "Old Monitor" })
                .WithMonitor(MonitorSettings.CreateDefault(@"\\?\DISPLAY#GSM7666#5&1&0&UID1#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}").AddFolder(@"C:\Lg"))
                .WithMonitor(MonitorSettings.CreateDefault("MON-EMPTY")),
            TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);

        _sut.SelectedMonitor = _sut.Monitors.Single(m => m.Id == "MON-L");

        // 名前を記録していないモニターは型番で示す。フォルダの無い設定はコピー元にしない
        Assert.Equal(["2. Primary", "Old Monitor（未接続）", "GSM7666（未接続）"], _sut.CopySources.Select(c => c.Label));
        Assert.False(_sut.CopySettingsCommand.CanExecute(null));
    }

    [Fact]
    public async Task ほかのモニターの設定をコピーしてすぐに表示し直す()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.SelectedMonitor = _sut.Monitors.Single(m => m.Id == "MON-L");
        _sut.SelectedCopySource = _sut.CopySources.Single(c => c.MonitorId == "MON-P");

        await _sut.CopySettingsCommand.ExecuteAsync(null);

        MonitorSettings left = _settings.Current.GetMonitor("MON-L");
        Assert.Equal([@"C:\Wallpapers"], left.Folders);
        Assert.False(left.IncludeSubfolders);
        Assert.Equal(ImageSelectionMode.Sequential, left.SelectionMode);
        Assert.Equal("Left", left.DisplayName);
        Assert.Equal([@"C:\Wallpapers"], _sut.Folders);
        await _rotation.Received(1).NextAsync("MON-L", Arg.Any<CancellationToken>());
        Assert.False(_sut.IsStatusError);
        Assert.Equal("2. Primary の設定を Left にコピーしました。", _sut.StatusMessage);
    }

    [Theory]
    [InlineData(TileStyle.DefaultGap)] // 2 台とも同じ間隔
    [InlineData(12)]
    public async Task マスの間隔を動かしてすぐほかのモニターの設定をコピーするとコピーした間隔になる(int sourceGap)
    {
        int before = await InitializeWithCopySourceAsync(sourceGap);

        _sut.TileGap = 20;
        await _sut.CopySettingsCommand.ExecuteAsync(null);
        Assert.Equal(sourceGap, _sut.TileGap);
        _time.Advance(SettingsViewModel.TileGapInputDelay * 2);

        Assert.Equal(sourceGap, _settings.Current.GetMonitor("MON-P").TileStyle.Gap);
        Assert.Equal(before + 1, _settings.UpdateCount);
    }

    [Fact]
    public async Task 設定のコピーを保存している間に動かしたマスの間隔はコピーのあとに保存する()
    {
        await InitializeWithCopySourceAsync(12);
        var copySave = new TaskCompletionSource();
        var gapSave = new TaskCompletionSource();
        _settings.BeforeUpdate = new Queue<Task>([copySave.Task, gapSave.Task]).Dequeue;

        // コピーの保存が終わるまで、保存されている間隔は前のまま。その値に動かしても、コピーのあとでは変更になる
        Task copying = _sut.CopySettingsCommand.ExecuteAsync(null);
        _sut.TileGap = 20;
        MoveTileGap(TileStyle.DefaultGap);
        copySave.SetResult();
        await copying;
        Assert.Equal(12, _settings.Current.GetMonitor("MON-P").TileStyle.Gap);
        gapSave.SetResult();

        await WaitUntilAsync(() => _settings.Current.GetMonitor("MON-P").TileStyle.Gap == TileStyle.DefaultGap);
        await WaitUntilAsync(() => _sut.TileGap == TileStyle.DefaultGap);
    }

    [Fact]
    public async Task コピー元のマスの間隔の保存が終わる前にコピーしても新しい間隔をコピーする()
    {
        await InitializeWithCopySourceAsync(TileStyle.DefaultGap);
        _sut.SelectedMonitor = _sut.Monitors.Single(m => m.Id == "MON-L");

        await CompleteTwoSavesAsync(firstSaveFails: false, () =>
        {
            // 別のモニターを選ぶと、動かした間隔の保存が始まる
            _sut.TileGap = 20;
            _sut.SelectedMonitor = _sut.Monitors.Single(m => m.Id == "MON-P");
            _sut.SelectedCopySource = _sut.CopySources.Single(c => c.MonitorId == "MON-L");
            _sut.CopySettingsCommand.Execute(null);
        }, () => _sut.StatusMessage == "1. Left の設定を Primary にコピーしました。");

        Assert.Equal(20, _settings.Current.GetMonitor("MON-L").TileStyle.Gap);
        Assert.Equal(20, _settings.Current.GetMonitor("MON-P").TileStyle.Gap);
        Assert.Equal(20, _sut.TileGap);
    }

    [Theory]
    [InlineData("引き継ぎ")]
    [InlineData("読み込み")]
    [InlineData("フォルダの削除")]
    public async Task 前の保存でコピー元の設定が無くなったらコピーせずに知らせる(string previousSave)
    {
        await _settings.UpdateAsync(
            s => s.WithMonitor(MonitorSettings.CreateDefault("MON-OLD").AddFolder(@"C:\Old") with { DisplayName = "Old Monitor" }),
            TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.SelectedCopySource = _sut.CopySources.Single(c => c.MonitorId == "MON-OLD");

        await CompleteTwoSavesAsync(firstSaveFails: false, () =>
        {
            _ = _settings.UpdateAsync(
                s => previousSave switch
                {
                    "引き継ぎ" => s.MoveMonitor("MON-OLD", "MON-NEW"),
                    "読み込み" => new AppSettings().WithMonitor(s.GetMonitor("MON-P")),
                    _ => s.WithMonitor(s.GetMonitor("MON-OLD").RemoveFolder(@"C:\Old")),
                }, TestContext.Current.CancellationToken);
            _sut.CopySettingsCommand.Execute(null);
        }, () => _sut.StatusMessage == "Old Monitor の設定が無くなっていたため、コピーしませんでした。");

        Assert.True(_sut.IsStatusError);
        MonitorSettings target = _settings.Current.GetMonitor("MON-P");
        Assert.Equal([@"C:\Wallpapers"], target.Folders);
        Assert.Equal((false, ImageSelectionMode.Sequential), (target.IncludeSubfolders, target.SelectionMode));
        Assert.Equal([@"C:\Wallpapers"], _sut.Folders);
        Assert.DoesNotContain(_sut.CopySources, c => c.MonitorId == "MON-OLD");
        await _rotation.DidNotReceive().NextAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>());
        await _rotation.DidNotReceive().ReapplyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task スパンに変えた保存が終わる前にコピーしてスパンから外れても残りのスパンのモニターを作り直す()
    {
        _rotation.ReapplyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Changed(Left, Primary));
        await _settings.UpdateAsync(s => s
            .WithMonitor(s.GetMonitor("MON-L") with { Layout = WallpaperLayout.Span })
            .WithMonitor(MonitorSettings.CreateDefault("MON-OLD").AddFolder(@"C:\Old") with { DisplayName = "Old Monitor" }) with
        {
            Span = new SpanSettings().AddFolder(@"D:\Panorama"),
        }, TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.SelectedCopySource = _sut.CopySources.Single(c => c.MonitorId == "MON-OLD");

        await CompleteTwoSavesAsync(firstSaveFails: false, () =>
        {
            _sut.IsSpanLayout = true;
            _sut.CopySettingsCommand.Execute(null);
        }, () => _sut.StatusMessage == "Old Monitor の設定を Primary にコピーしました。");

        Assert.Equal(WallpaperLayout.SingleImage, _settings.Current.GetMonitor("MON-P").Layout);
        await _rotation.Received(1).ReapplyAsync("MON-P", Arg.Any<CancellationToken>()); // スパンに加わったとき
        await _rotation.Received(1).ReapplyAsync("MON-L", Arg.Any<CancellationToken>()); // コピーでスパンから外れたとき
    }

    [Fact]
    public async Task 設定を変えるとモニターの名前も記録する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);

        _sut.IncludeSubfolders = true;

        Assert.Equal("Primary", _settings.Current.GetMonitor("MON-P").DisplayName);
    }

    [Fact]
    public async Task 接続先を変えたモニターに設定を引き継いだら伝える()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        MonitorInfo added = new("MON-R", 2, "Right", new MonitorBounds(2560, 0, 4480, 1080), 1920, 1080);
        _monitors.GetMonitorsAsync(Arg.Any<CancellationToken>()).Returns([Left, Primary, added]);

        _watcher.ConfigurationChanged += Raise.EventWith(_watcher,
            new MonitorConfigurationChangedEventArgs([added], [], [], [Left, Primary, added], [added]));
        await WaitUntilAsync(() => _sut.Monitors.Count == 3);

        Assert.Contains("前の設定を引き継ぎ: Right", _sut.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task モニターが1台も取れなくてもエラーにせず再検出で選べる()
    {
        // Windows がモニターの ID を返さない間は、一覧が空になる
        _monitors.GetMonitorsAsync(Arg.Any<CancellationToken>()).Returns([]);
        await _sut.InitializeCommand.ExecuteAsync(null);

        Assert.Empty(_sut.Monitors);
        Assert.Null(_sut.SelectedMonitor);
        Assert.False(_sut.IsStatusError);

        _monitors.GetMonitorsAsync(Arg.Any<CancellationToken>()).Returns([Left, Primary]);
        await _sut.RefreshMonitorsCommand.ExecuteAsync(null);

        Assert.Equal("MON-P", _sut.SelectedMonitor?.Id);
        Assert.Equal([@"C:\Wallpapers"], _sut.Folders);
        Assert.False(_sut.IsStatusError);
    }

    // ---- 表示しない画像 ----

    [Fact]
    public async Task 表示しない画像を一覧に表示し表示に戻せる()
    {
        await _settings.UpdateAsync(s => s.AddExcludedImage(@"C:\w\a.jpg").AddExcludedImage(@"C:\w\b.jpg"), TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);
        Assert.Equal([@"C:\w\a.jpg", @"C:\w\b.jpg"], _sut.ExcludedImages);
        Assert.False(_sut.RestoreExcludedImageCommand.CanExecute(null));

        _sut.SelectedExcludedImage = @"C:\w\a.jpg";
        await _sut.RestoreExcludedImageCommand.ExecuteAsync(null);

        Assert.Equal([@"C:\w\b.jpg"], _settings.Current.ExcludedImages);
        Assert.Equal([@"C:\w\b.jpg"], _sut.ExcludedImages);
        Assert.Null(_sut.SelectedExcludedImage);
        Assert.Equal("a.jpg を再び表示するようにしました。", _sut.StatusMessage);
    }

    [Fact]
    public async Task トレイから表示しない画像を加えると一覧に反映し選択は保つ()
    {
        await _settings.UpdateAsync(s => s.AddExcludedImage(@"C:\w\a.jpg"), TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.SelectedExcludedImage = @"C:\w\a.jpg";

        await _settings.UpdateAsync(s => s.AddExcludedImage(@"C:\w\b.jpg"), TestContext.Current.CancellationToken);

        Assert.Equal([@"C:\w\a.jpg", @"C:\w\b.jpg"], _sut.ExcludedImages);
        Assert.Equal(@"C:\w\a.jpg", _sut.SelectedExcludedImage);
    }

    [Fact]
    public async Task 表示しない画像の場所を開く()
    {
        await _settings.UpdateAsync(s => s.AddExcludedImage(@"C:\w\a.jpg"), TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.SelectedExcludedImage = @"C:\w\a.jpg";

        await _sut.ShowExcludedImageInFolderCommand.ExecuteAsync(null);

        _folderLauncher.Received(1).ShowFileInFolder(@"C:\w\a.jpg");
    }

    // ---- 切り替え結果の表示 ----

    [Fact]
    public async Task 全壁紙を更新はフォルダを読み込み直して全モニターを変更し成功を表示する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);

        await _sut.RefreshAllWallpapersCommand.ExecuteAsync(null);

        await _scheduler.Received(1).RefreshNowAsync(Arg.Any<CancellationToken>());
        await _scheduler.DidNotReceive().ChangeNowAsync(Arg.Any<CancellationToken>());
        Assert.False(_sut.IsStatusError);
        Assert.Equal("壁紙フォルダを読み込み直して、全モニターの壁紙を更新しました。", _sut.StatusMessage);
    }

    [Fact]
    public async Task 選択中のモニターを変更できれば成功を表示する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);

        await _sut.ChangeSelectedMonitorNowCommand.ExecuteAsync(null);
        Assert.Equal("Primary の壁紙を変更しました。", _sut.StatusMessage);

        await _sut.PreviousSelectedMonitorCommand.ExecuteAsync(null);
        Assert.Equal("Primary の壁紙を前の壁紙に戻しました。", _sut.StatusMessage);
        Assert.False(_sut.IsStatusError);
    }

    [Fact]
    public async Task 切り替え中は進み具合を表示し切り替えのボタンを押せない()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);

        _rotation.ProgressChanged += Raise.EventWith(new WallpaperChangeProgressEventArgs(0, 2, Left));

        Assert.True(_sut.IsChangingWallpaper);
        Assert.Equal("壁紙を切り替えています…（2 台中 1 台目: Left）", _sut.ChangeProgressText);
        Assert.False(_sut.RefreshAllWallpapersCommand.CanExecute(null));
        Assert.False(_sut.ChangeSelectedMonitorNowCommand.CanExecute(null));
        Assert.False(_sut.PreviousSelectedMonitorCommand.CanExecute(null));

        _rotation.ProgressChanged += Raise.EventWith(new WallpaperChangeProgressEventArgs(2, 2, null));

        Assert.False(_sut.IsChangingWallpaper);
        Assert.Null(_sut.ChangeProgressText);
        Assert.True(_sut.RefreshAllWallpapersCommand.CanExecute(null));
        Assert.True(_sut.ChangeSelectedMonitorNowCommand.CanExecute(null));
        Assert.True(_sut.PreviousSelectedMonitorCommand.CanExecute(null));
    }

    [Fact]
    public async Task 一台だけの切り替えはモニター名で進み具合を表示する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);

        _rotation.ProgressChanged += Raise.EventWith(new WallpaperChangeProgressEventArgs(0, 1, Primary));

        Assert.Equal("Primary の壁紙を切り替えています…", _sut.ChangeProgressText);
    }

    [Fact]
    public async Task 画像が無く変更されなかったモニターがあれば成功ではなく理由を表示する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _scheduler.RefreshNowAsync(Arg.Any<CancellationToken>()).Returns(new WallpaperChangeResult(
            [new(Left, WallpaperChangeStatus.Changed), new(Primary, WallpaperChangeStatus.NoImages)]));

        await _sut.RefreshAllWallpapersCommand.ExecuteAsync(null);

        Assert.True(_sut.IsStatusError);
        Assert.Contains("一部のモニターの壁紙は変更されませんでした", _sut.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("対応する画像がありません（Primary）", _sut.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task フォルダ未登録のモニターは他のモニターが変わっていれば伝えない()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _scheduler.RefreshNowAsync(Arg.Any<CancellationToken>()).Returns(new WallpaperChangeResult(
            [new(Left, WallpaperChangeStatus.NoFolders), new(Primary, WallpaperChangeStatus.Changed)]));

        await _sut.RefreshAllWallpapersCommand.ExecuteAsync(null);

        Assert.False(_sut.IsStatusError);
        Assert.Equal("壁紙フォルダを読み込み直して、全モニターの壁紙を更新しました。", _sut.StatusMessage);
    }

    [Fact]
    public async Task どのモニターも変わらなければフォルダ未登録も理由として表示する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _scheduler.RefreshNowAsync(Arg.Any<CancellationToken>()).Returns(Result(WallpaperChangeStatus.NoFolders, Left, Primary));

        await _sut.RefreshAllWallpapersCommand.ExecuteAsync(null);

        Assert.True(_sut.IsStatusError);
        Assert.Equal("壁紙は変更されませんでした。壁紙フォルダが登録されていません（Left、Primary）", _sut.StatusMessage);
    }

    [Fact]
    public async Task 前の壁紙が無ければ理由を表示する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _rotation.PreviousAsync("MON-P", Arg.Any<CancellationToken>()).Returns(Result(WallpaperChangeStatus.NoPreviousWallpaper, Primary));

        await _sut.PreviousSelectedMonitorCommand.ExecuteAsync(null);

        Assert.True(_sut.IsStatusError);
        Assert.Contains("これ以上前の壁紙はありません", _sut.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 追加したフォルダに画像が無ければ追加の結果に続けて理由を表示する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.SelectedMonitor = _sut.Monitors[0]; // フォルダ未登録の Left
        _folderPicker.PickFolders(Arg.Any<string>()).Returns([@"D:\Empty"]);
        _rotation.NextAsync("MON-L", Arg.Any<CancellationToken>()).Returns(Result(WallpaperChangeStatus.NoImages, Left));

        await _sut.AddFolderCommand.ExecuteAsync(null);

        Assert.True(_sut.IsStatusError);
        Assert.StartsWith("1 件のフォルダを追加しました。壁紙は変更されませんでした。", _sut.StatusMessage, StringComparison.Ordinal);
        Assert.Equal([@"D:\Empty"], _settings.Current.GetMonitor("MON-L").Folders);
    }

    private static WallpaperChangeResult Changed(params MonitorInfo[] monitors) => Result(WallpaperChangeStatus.Changed, monitors);

    private static WallpaperChangeResult Result(WallpaperChangeStatus status, params MonitorInfo[] monitors) =>
        new([.. monitors.Select(m => new MonitorChangeResult(m, status))]);

    [Fact]
    public async Task 初期化でモニター一覧と設定を読み込みメインモニターを選択する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);

        Assert.Equal(["Left", "Primary"], _sut.Monitors.Select(m => m.DisplayName));
        Assert.Equal([1, 2], _sut.Monitors.Select(m => m.Number));
        Assert.Equal("MON-P", _sut.SelectedMonitor?.Id);
        Assert.Equal([@"C:\Wallpapers"], _sut.Folders);
        Assert.False(_sut.IncludeSubfolders);
        Assert.True(_sut.IsSequentialSelection);
        Assert.Equal("2", _sut.IntervalText);
        Assert.Equal(IntervalUnitOption.Hours, _sut.SelectedIntervalUnit);
        Assert.Equal(0, _settings.UpdateCount);
    }

    [Fact]
    public async Task モニターを切り替えるとそのモニターの設定を表示する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);

        _sut.SelectedMonitor = _sut.Monitors[0];

        Assert.Empty(_sut.Folders);
        Assert.True(_sut.IncludeSubfolders);
        Assert.True(_sut.IsRandomSelection);
        Assert.Equal(0, _settings.UpdateCount);
    }

    [Fact]
    public async Task 向きと大きさの条件を選んだモニターに保存して切り替えると表示する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);

        _sut.MatchOrientation = true;
        _sut.SkipSmallImages = true;

        MonitorSettings saved = _settings.Current.GetMonitor("MON-P");
        Assert.True(saved.MatchOrientation);
        Assert.True(saved.SkipSmallImages);
        Assert.False(_settings.Current.GetMonitor("MON-L").MatchOrientation);
        await _rotation.DidNotReceive().NextAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>());

        _sut.SelectedMonitor = _sut.Monitors[0];
        Assert.False(_sut.MatchOrientation);
        Assert.False(_sut.SkipSmallImages);

        _sut.SelectedMonitor = _sut.Monitors[1];
        Assert.True(_sut.MatchOrientation);
        Assert.True(_sut.SkipSmallImages);
    }

    // ---- ロック画面 ----

    [Fact]
    public async Task ロック画面にも壁紙を使う設定はオンにする前に確かめてから保存する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _messageDialog.Confirm(Arg.Any<string>(), Arg.Any<string>()).Returns(true);

        _sut.UseWallpaperForLockScreen = true;

        _messageDialog.Received(1).Confirm(Arg.Any<string>(), Arg.Any<string>());
        Assert.True(_settings.Current.UseWallpaperForLockScreen);

        // オフに戻すときは確かめない
        _sut.UseWallpaperForLockScreen = false;

        _messageDialog.Received(1).Confirm(Arg.Any<string>(), Arg.Any<string>());
        Assert.False(_settings.Current.UseWallpaperForLockScreen);
    }

    [Fact]
    public async Task ロック画面の確認でキャンセルしたらオフのままにする()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _messageDialog.Confirm(Arg.Any<string>(), Arg.Any<string>()).Returns(false);

        _sut.UseWallpaperForLockScreen = true;

        Assert.False(_sut.UseWallpaperForLockScreen);
        Assert.False(_settings.Current.UseWallpaperForLockScreen);
    }

    [Fact]
    public async Task 保存したロック画面の設定は確かめずに読み込む()
    {
        await _settings.UpdateAsync(s => s with { UseWallpaperForLockScreen = true }, TestContext.Current.CancellationToken);
        _lockScreen.IsSupported.Returns(true);

        await _sut.InitializeCommand.ExecuteAsync(null);

        Assert.True(_sut.UseWallpaperForLockScreen);
        Assert.True(_sut.IsLockScreenSupported);
        _messageDialog.DidNotReceive().Confirm(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task スパンでは向きと大きさの条件を表示しない()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        Assert.True(_sut.ShowsImageConditions);

        _sut.IsSpanLayout = true;

        Assert.False(_sut.ShowsImageConditions);
    }

    [Fact]
    public async Task フォルダ追加で保存し初回登録時は壁紙を即時変更する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.SelectedMonitor = _sut.Monitors[0];
        _folderPicker.PickFolders(Arg.Any<string>()).Returns([@"D:\Photos"]);

        await _sut.AddFolderCommand.ExecuteAsync(null);

        Assert.Equal([@"D:\Photos"], _settings.Current.GetMonitor("MON-L").Folders);
        Assert.Equal([@"D:\Photos"], _sut.Folders);
        await _rotation.Received(1).NextAsync("MON-L", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task フォルダ削除で保存する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.SelectedFolder = @"C:\Wallpapers";

        await _sut.RemoveFolderCommand.ExecuteAsync(null);

        Assert.Empty(_settings.Current.GetMonitor("MON-P").Folders);
        Assert.Empty(_sut.Folders);
    }

    [Fact]
    public async Task 選択方法とサブフォルダ設定の変更を保存する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);

        _sut.IsRandomSelection = true;
        _sut.IncludeSubfolders = true;

        MonitorSettings saved = _settings.Current.GetMonitor("MON-P");
        Assert.Equal(ImageSelectionMode.Random, saved.SelectionMode);
        Assert.True(saved.IncludeSubfolders);
    }

    // ---- 設定の書き出し・読み込み ----

    [Fact]
    public async Task 選んだファイルに設定を書き出す()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _settingsFileDialog.PickExportPath(SettingsViewModel.ExportFileName).Returns(@"C:\Backup\aurora.json");

        await _sut.ExportSettingsCommand.ExecuteAsync(null);

        (string path, AppSettings settings) = Assert.Single(_settings.Exported);
        Assert.Equal(@"C:\Backup\aurora.json", path);
        Assert.Same(_settings.Current, settings);
        Assert.False(_sut.IsStatusError);
        Assert.Equal(@"設定を C:\Backup\aurora.json に書き出しました。", _sut.StatusMessage);
    }

    [Fact]
    public async Task 書き出し先を選ばなければ書き出さない()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _settingsFileDialog.PickExportPath(Arg.Any<string>()).Returns((string?)null);

        await _sut.ExportSettingsCommand.ExecuteAsync(null);

        Assert.Empty(_settings.Exported);
        Assert.Null(_sut.StatusMessage);
    }

    [Fact]
    public async Task 設定を読み込むと今の設定を置き換えて同じ型番のモニターに当てはめ壁紙を選び直す()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        // 表示言語は今の表示（日本語）と同じにする。既定の「Windows の設定に合わせる」では、英語の Windows（CI など）で再起動の案内が加わる
        _settings.ImportFiles[@"C:\Backup\aurora.json"] = new AppSettings { IntervalMinutes = 45, Language = AppLanguage.Japanese }
            .WithMonitor(MonitorSettings.CreateDefault("MON-L").AddFolder(@"D:\Left"))
            .WithMonitor(MonitorSettings.CreateDefault("MON-OTHER-PC").AddFolder(@"D:\Other") with { DisplayName = "Other" });
        _settingsFileDialog.PickImportPath().Returns(@"C:\Backup\aurora.json");
        _messageDialog.Confirm(Arg.Any<string>(), Arg.Any<string>()).Returns(true);

        await _sut.ImportSettingsCommand.ExecuteAsync(null);

        _messageDialog.Received(1).Confirm(
            "設定を読み込む",
            Arg.Is<string>(m => m.StartsWith("aurora.json の設定を読み込みます。\n", StringComparison.Ordinal)));
        Assert.Equal(45, _settings.Current.IntervalMinutes);
        Assert.Empty(_settings.Current.GetMonitor("MON-P").Folders);
        await _inheritor.Received(1).InheritAsync(
            Arg.Is<IReadOnlyList<MonitorInfo>>(l => l.Count == 2 && l[0].Id == "MON-L" && l[1].Id == "MON-P"),
            Arg.Any<CancellationToken>());

        // 画面も読み込んだ設定で表示し直す
        Assert.Equal("45", _sut.IntervalText);
        Assert.Equal("MON-P", _sut.SelectedMonitor?.Id);
        Assert.Empty(_sut.Folders);
        Assert.Contains(_sut.CopySources, c => c.MonitorId == "MON-OTHER-PC" && !c.IsConnected);
        await _scheduler.Received(1).RefreshNowAsync(Arg.Any<CancellationToken>());
        Assert.False(_sut.IsStatusError);
        Assert.Equal(
            "設定を読み込みました。接続していないモニターの設定は、「ほかのモニターの設定をコピー」で接続中のモニターにコピーできます。",
            _sut.StatusMessage);
    }

    [Fact]
    public async Task 表示言語の違う設定を読み込むと再起動を案内する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _settings.ImportFiles[@"C:\Backup\aurora.json"] = new AppSettings { Language = AppLanguage.English }
            .WithMonitor(MonitorSettings.CreateDefault("MON-P").AddFolder(@"D:\Primary"));
        _settingsFileDialog.PickImportPath().Returns(@"C:\Backup\aurora.json");
        _messageDialog.Confirm(Arg.Any<string>(), Arg.Any<string>()).Returns(true);

        await _sut.ImportSettingsCommand.ExecuteAsync(null);

        Assert.Equal(AppLanguage.English, _sut.SelectedLanguage.Language);
        Assert.Equal([@"D:\Primary"], _sut.Folders);
        Assert.Equal("設定を読み込みました。表示言語（English）は、アプリを再起動すると反映されます。", _sut.StatusMessage);
    }

    [Fact]
    public async Task 読み込みの確認でキャンセルすると設定を変えない()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _settings.ImportFiles[@"C:\Backup\aurora.json"] = new AppSettings { IntervalMinutes = 45 };
        _settingsFileDialog.PickImportPath().Returns(@"C:\Backup\aurora.json");
        _messageDialog.Confirm(Arg.Any<string>(), Arg.Any<string>()).Returns(false);

        await _sut.ImportSettingsCommand.ExecuteAsync(null);

        Assert.Equal(120, _settings.Current.IntervalMinutes);
        await _inheritor.DidNotReceive().InheritAsync(Arg.Any<IReadOnlyList<MonitorInfo>>(), Arg.Any<CancellationToken>());
        await _scheduler.DidNotReceive().RefreshNowAsync(Arg.Any<CancellationToken>());
        Assert.Null(_sut.StatusMessage);
    }

    [Fact]
    public async Task ネットワーク上のフォルダがある設定は読み込む前の確認で一覧を出して警告する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        AppSettings imported = new AppSettings()
            .WithMonitor(MonitorSettings.CreateDefault("MON-L").AddFolder(@"D:\Local").AddFolder(@"\\nas\photos"))
            .WithMonitor(MonitorSettings.CreateDefault("MON-P").AddTileFolder(1, @"\\?\UNC\server\share"));
        _settings.ImportFiles[@"C:\Backup\aurora.json"] = imported;
        _settingsFileDialog.PickImportPath().Returns(@"C:\Backup\aurora.json");
        string? message = null;
        _messageDialog.Confirm(Arg.Any<string>(), Arg.Do<string>(m => message = m)).Returns(false);

        await _sut.ImportSettingsCommand.ExecuteAsync(null);

        Assert.NotNull(message);
        Assert.StartsWith("aurora.json の設定を読み込みます。\n", message, StringComparison.Ordinal);
        Assert.EndsWith(
            "\n\nこの設定には、ネットワーク上のフォルダがあります。読み込むとすぐにアクセスし、Windows の認証情報が相手のサーバーに送られることがあります。人から受け取った設定ファイルなら、知らないサーバーが無いか確かめてください。"
            + "\n・\\\\nas\\photos\n・\\\\?\\UNC\\server\\share",
            message,
            StringComparison.Ordinal);
        Assert.DoesNotContain(@"D:\Local", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ネットワーク上のフォルダが多いときは確認に10件まで出して残りは件数にする()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        MonitorSettings monitor = MonitorSettings.CreateDefault("MON-L");
        for (int i = 1; i <= 12; i++)
        {
            monitor = monitor.AddFolder($@"\\nas\photos{i}");
        }

        _settings.ImportFiles[@"C:\Backup\aurora.json"] = new AppSettings().WithMonitor(monitor);
        _settingsFileDialog.PickImportPath().Returns(@"C:\Backup\aurora.json");
        string? message = null;
        _messageDialog.Confirm(Arg.Any<string>(), Arg.Do<string>(m => message = m)).Returns(false);

        await _sut.ImportSettingsCommand.ExecuteAsync(null);

        Assert.NotNull(message);
        Assert.Contains(@"・\\nas\photos10", message, StringComparison.Ordinal);
        Assert.DoesNotContain(@"photos11", message, StringComparison.Ordinal);
        Assert.EndsWith("\nほか 2 件", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 設定ファイルでなければ読み込まずに伝える()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _settingsFileDialog.PickImportPath().Returns(@"C:\Backup\photo.json");
        _messageDialog.Confirm(Arg.Any<string>(), Arg.Any<string>()).Returns(true);

        await _sut.ImportSettingsCommand.ExecuteAsync(null);

        // 読めないファイルでは、読み込むかの確認も出さない
        _messageDialog.DidNotReceive().Confirm(Arg.Any<string>(), Arg.Any<string>());
        Assert.Equal(120, _settings.Current.IntervalMinutes);
        await _scheduler.DidNotReceive().RefreshNowAsync(Arg.Any<CancellationToken>());
        Assert.True(_sut.IsStatusError);
        Assert.Equal(
            "photo.json は、このアプリの設定ファイルではないか、壊れているため、読み込めませんでした。今の設定は変わっていません。",
            _sut.StatusMessage);
    }

    // ---- アプリの情報 ----

    [Fact]
    public void このアプリについてはアプリ名とバージョンと著作権表記を表示する()
    {
        _sut.ShowAboutCommand.Execute(null);

        _messageDialog.Received(1).ShowMessage(
            "オーロラ壁紙チェンジャー について",
            "オーロラ壁紙チェンジャー\nバージョン 1.3.0\n\n© 2026 SystemAzmax");
    }

    [Fact]
    public void ライセンス情報はライセンス表示のファイルを既定のアプリで開く()
    {
        _sut.ShowThirdPartyNoticesCommand.Execute(null);

        _folderLauncher.Received(1).OpenFile(AppInfoProvider.ThirdPartyNoticesPath);
        _messageDialog.DidNotReceiveWithAnyArgs().ShowMessage(default!, default!);
    }

    [Fact]
    public void ライセンス情報を開けなければファイルと理由を表示する()
    {
        _folderLauncher.When(f => f.OpenFile(Arg.Any<string>())).Do(_ => throw new System.ComponentModel.Win32Exception("関連付けがありません"));

        _sut.ShowThirdPartyNoticesCommand.Execute(null);

        _messageDialog.Received(1).ShowMessage(
            "ライセンス情報",
            $"ライセンス情報のファイルを開けませんでした。\n\nファイル: {AppInfoProvider.ThirdPartyNoticesPath}\n詳細: 関連付けがありません");
    }

    [Fact]
    public void 使い方は表示言語の使い方ガイドをブラウザーで開く()
    {
        _sut.ShowUserGuideCommand.Execute(null);

        _folderLauncher.Received(1).OpenWebPage("https://github.com/SystemAzmax/Aurora/blob/master/docs/UserGuide_ja.md");
        _messageDialog.DidNotReceiveWithAnyArgs().ShowMessage(default!, default!);
    }

    [Fact]
    public void 使い方ガイドを開けなければURLと理由を表示する()
    {
        _folderLauncher.When(f => f.OpenWebPage(Arg.Any<string>())).Do(_ => throw new System.ComponentModel.Win32Exception("ブラウザーがありません"));

        _sut.ShowUserGuideCommand.Execute(null);

        _messageDialog.Received(1).ShowMessage(
            "使い方",
            $"使い方ガイドを開けませんでした。\n\nURL: {AppInfoProvider.UserGuideUrl}\n詳細: ブラウザーがありません");
    }

    [Fact]
    public void リリースノートは表示言語のリリースノートをブラウザーで開く()
    {
        _sut.ShowReleaseNotesCommand.Execute(null);

        _folderLauncher.Received(1).OpenWebPage("https://github.com/SystemAzmax/Aurora/blob/master/docs/ReleaseNotes_ja.md");
        _messageDialog.DidNotReceiveWithAnyArgs().ShowMessage(default!, default!);
    }

    [Fact]
    public void ほかのアプリは紹介のページをブラウザーで開く()
    {
        _sut.ShowMoreAppsCommand.Execute(null);

        _folderLauncher.Received(1).OpenWebPage("https://systemazmax.com/apps/");
        _messageDialog.DidNotReceiveWithAnyArgs().ShowMessage(default!, default!);
    }

    [Fact]
    public void アプリを評価するはストアの評価の画面を開く()
    {
        _sut.RateAppCommand.Execute(null);

        _folderLauncher.Received(1).OpenStorePage("ms-windows-store://review/?ProductId=9PNK3KC7PLXK");
        _folderLauncher.DidNotReceiveWithAnyArgs().OpenWebPage(default!);
        _messageDialog.DidNotReceiveWithAnyArgs().ShowMessage(default!, default!);
    }

    [Fact]
    public void 外のページを開けなければURLと理由を表示する()
    {
        var error = new System.ComponentModel.Win32Exception("開くアプリがありません");
        _folderLauncher.When(f => f.OpenWebPage(Arg.Any<string>())).Do(_ => throw error);
        _folderLauncher.When(f => f.OpenStorePage(Arg.Any<string>())).Do(_ => throw error);

        _sut.ShowReleaseNotesCommand.Execute(null);
        _sut.ShowMoreAppsCommand.Execute(null);
        _sut.RateAppCommand.Execute(null);

        _messageDialog.Received(1).ShowMessage(
            "リリースノート",
            $"リリースノートを開けませんでした。\n\nURL: {AppInfoProvider.ReleaseNotesUrl}\n詳細: 開くアプリがありません");
        _messageDialog.Received(1).ShowMessage(
            "ほかのアプリ",
            $"ほかのアプリのページを開けませんでした。\n\nURL: {AppInfoProvider.MoreAppsUrl}\n詳細: 開くアプリがありません");
        _messageDialog.Received(1).ShowMessage(
            "アプリを評価する",
            $"Microsoft Store の評価の画面を開けませんでした。\n\nURL: {AppInfoProvider.StoreReviewUrl}\n詳細: 開くアプリがありません");
    }

    [Fact]
    public async Task 表示言語を保存し起動したときの言語と違う間だけ再起動を案内する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        Assert.Equal(AppLanguage.System, _sut.SelectedLanguage.Language);
        Assert.Equal(["Windows の設定に合わせる", "日本語", "English"], _sut.Languages.Select(l => l.DisplayName));

        _sut.SelectedLanguage = LanguageOption.From(AppLanguage.English);

        Assert.Equal(AppLanguage.English, _settings.Current.Language);
        Assert.True(_sut.IsLanguageRestartRequired);

        // 起動したときの言語（テストでは日本語）に戻したときは、再起動は要らない
        _sut.SelectedLanguage = LanguageOption.From(AppLanguage.Japanese);

        Assert.Equal(AppLanguage.Japanese, _settings.Current.Language);
        Assert.False(_sut.IsLanguageRestartRequired);
    }

    [Fact]
    public async Task 再起動の案内は起動し直したあとの言語で出す()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);

        _sut.SelectedLanguage = LanguageOption.From(AppLanguage.English);

        // 起動したときの言語（テストでは日本語）ではなく、選んだ英語で案内する
        Assert.Equal(Localizer.Get(nameof(Strings.LanguageRestartRequired), AppLanguage.English), _sut.LanguageRestartRequiredText);
        Assert.Equal(Localizer.Get(nameof(Strings.RestartNow), AppLanguage.English), _sut.RestartNowText);
        Assert.Equal("en-us", _sut.RestartXmlLanguage.IetfLanguageTag, ignoreCase: true);
    }

    [Fact]
    public async Task 表示言語を保存できなかったときは再起動を案内せず選択を戻す()
    {
        // 保存されている言語は、起動したときの言語（テストでは日本語）にしておく。
        // 「Windows の設定に合わせる」のままだと、英語の Windows（CI）では、はじめから再起動の案内が出る
        await _settings.UpdateAsync(s => s with { Language = AppLanguage.Japanese }, TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);
        _settings.UpdateException = new IOException("ディスクがいっぱいです");
        var changed = new List<string?>();
        _sut.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _sut.SelectedLanguage = LanguageOption.From(AppLanguage.English);

        Assert.Equal(AppLanguage.Japanese, _settings.Current.Language);
        Assert.Equal(AppLanguage.Japanese, _sut.SelectedLanguage.Language);
        Assert.False(_sut.IsLanguageRestartRequired);
        Assert.DoesNotContain(nameof(SettingsViewModel.IsLanguageRestartRequired), changed);
    }

    [Fact]
    public async Task 先に選んだ言語の保存があとから失敗しても最後に選んだ言語に合わせる()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        var first = new TaskCompletionSource();
        var second = new TaskCompletionSource();
        var saves = new Queue<Task>([first.Task, second.Task]);
        _settings.BeforeUpdate = saves.Dequeue;

        _sut.SelectedLanguage = LanguageOption.From(AppLanguage.English);
        _sut.SelectedLanguage = LanguageOption.From(AppLanguage.Japanese);

        // 英語の保存が、日本語の保存が終わる前に失敗する
        first.SetException(new IOException("ディスクがいっぱいです"));
        await WaitUntilAsync(() => _sut.IsStatusError);
        Assert.Equal(AppLanguage.Japanese, _sut.SelectedLanguage.Language);

        second.SetResult();
        await WaitUntilAsync(() => _settings.Current.Language == AppLanguage.Japanese);

        Assert.Equal(AppLanguage.Japanese, _sut.SelectedLanguage.Language);
        Assert.False(_sut.IsLanguageRestartRequired);
    }

    [Fact]
    public async Task あとに選んだ言語の保存が先に失敗しても最後には保存した言語に選択を合わせる()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        var first = new TaskCompletionSource();
        var second = new TaskCompletionSource();
        var saves = new Queue<Task>([first.Task, second.Task]);
        _settings.BeforeUpdate = saves.Dequeue;

        _sut.SelectedLanguage = LanguageOption.From(AppLanguage.English);
        _sut.SelectedLanguage = LanguageOption.From(AppLanguage.Japanese);

        // 日本語の保存が先に失敗する。英語の保存が続いているので、まだ選択は戻さない
        second.SetException(new IOException("ディスクがいっぱいです"));
        await WaitUntilAsync(() => _sut.IsStatusError);
        Assert.Equal(AppLanguage.Japanese, _sut.SelectedLanguage.Language);

        // 英語の保存が済むと、選択と再起動の案内を、保存した英語に合わせる
        first.SetResult();
        await WaitUntilAsync(() => _sut.SelectedLanguage.Language == AppLanguage.English);

        Assert.Equal(AppLanguage.English, _settings.Current.Language);
        Assert.True(_sut.IsLanguageRestartRequired);
    }

    [Fact]
    public async Task テーマを保存する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        Assert.Equal(AppTheme.System, _sut.SelectedTheme.Theme);
        Assert.Equal(["Windows の設定に合わせる", "ライト", "ダーク"], _sut.Themes.Select(t => t.DisplayName));

        _sut.SelectedTheme = ThemeOption.From(AppTheme.Dark);

        Assert.Equal(AppTheme.Dark, _settings.Current.Theme);
    }

    [Fact]
    public void 今すぐ再起動で起動し直せなかったときは理由を出す()
    {
        _appearance.Restart().Returns("アクセスが拒否されました。");

        _sut.RestartAppCommand.Execute(null);

        Assert.True(_sut.IsStatusError);
        Assert.Equal("再起動できませんでした（アクセスが拒否されました。）。アプリを閉じて、もう一度開いてください。", _sut.StatusMessage);
    }

    [Fact]
    public async Task 自動切り替えを見合わせる条件を読み込んで保存する()
    {
        await _settings.UpdateAsync(s => s with { SkipConditions = new SkipConditions { OnBattery = false } }, TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);
        Assert.True(_sut.SkipWhenFullScreen);
        Assert.False(_sut.SkipOnBattery);

        _sut.SkipWhenFullScreen = false;
        _sut.SkipOnBattery = true;

        Assert.Equal(new SkipConditions { WhenFullScreen = false, OnBattery = true }, _settings.Current.SkipConditions);
        Assert.Equal("バッテリーで動作しているときは、自動で切り替えないようにしました。", _sut.StatusMessage);
    }

    [Fact]
    public async Task 切り替えを待っている間は理由を表示する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        Assert.Equal("2 時間ごとに自動で切り替えます", _sut.ScheduleStatusText);

        _scheduler.Hold.Returns(AutoChangeHold.FullScreen);
        _scheduler.StateChanged += Raise.Event();
        Assert.Contains("全画面表示のアプリの実行中のため", _sut.ScheduleStatusText, StringComparison.Ordinal);

        _scheduler.Hold.Returns(AutoChangeHold.OnBattery);
        _scheduler.StateChanged += Raise.Event();
        Assert.Contains("バッテリーで動作中のため", _sut.ScheduleStatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 切り替え間隔を保存し範囲外はエラーを表示する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);

        _sut.SelectedIntervalUnit = IntervalUnitOption.Minutes;
        EnterInterval("15");
        Assert.Equal(15, _settings.Current.IntervalMinutes);
        Assert.False(_sut.HasIntervalError);

        _sut.SelectedIntervalUnit = IntervalUnitOption.Hours;
        Assert.Equal(15 * 60, _settings.Current.IntervalMinutes);

        EnterInterval("25");
        Assert.True(_sut.HasIntervalError);
        Assert.Equal(15 * 60, _settings.Current.IntervalMinutes);

        EnterInterval("24");
        Assert.False(_sut.HasIntervalError);
        Assert.Equal(AppSettings.MaxIntervalMinutes, _settings.Current.IntervalMinutes);
    }

    [Theory]
    [InlineData(71_582_789)] // × 60 が int で桁あふれすると 44 分になる値
    [InlineData(int.MaxValue)]
    [InlineData(-71_582_788)] // × 60 が int で桁あふれすると正の値になる値
    [InlineData(0)]
    public async Task 時間単位で大きすぎる値は桁あふれせず範囲外のエラーになる(int hours)
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.SelectedIntervalUnit = IntervalUnitOption.Hours;

        EnterInterval(hours.ToString(CultureInfo.InvariantCulture));

        Assert.True(_sut.HasIntervalError);
        Assert.Equal(120, _settings.Current.IntervalMinutes);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("abc")]
    [InlineData("1.5")]
    [InlineData("１．５")]
    [InlineData("99999999999")] // int に収まらない値
    [InlineData("1,5")] // 小数のつもりの「,」。15 と読まない
    [InlineData("0,0,5")]
    [InlineData("0,005")]
    public async Task 整数に読めない切り替え間隔はエラーを表示して保存しない(string text)
    {
        await _sut.InitializeCommand.ExecuteAsync(null);

        EnterInterval(text);

        Assert.Equal(Strings.IntervalOutOfRange, _sut.IntervalError);
        Assert.Equal(120, _settings.Current.IntervalMinutes);

        // 保存してある値に戻すと、エラーが消える
        EnterInterval("2");
        Assert.False(_sut.HasIntervalError);
        Assert.Equal(0, _settings.UpdateCount);
    }

    [Theory]
    [InlineData("300", 300)]
    [InlineData("３００", 300)] // 日本語入力のまま打った全角の数字
    [InlineData(" 300 ", 300)]
    [InlineData("３００　", 300)] // 全角の空白
    [InlineData("1,440", 1440)]
    [InlineData("１，４４０", 1440)]
    public async Task 全角の数字や桁区切りや前後の空白のある切り替え間隔も保存する(string text, int expectedMinutes)
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.SelectedIntervalUnit = IntervalUnitOption.Minutes;

        EnterInterval(text);

        Assert.False(_sut.HasIntervalError);
        Assert.Equal(expectedMinutes, _settings.Current.IntervalMinutes);
    }

    [Fact]
    public async Task 切り替え間隔は打ち終わってから一度だけ保存する()
    {
        int before = await InitializeWithIntervalAsync(30);

        _sut.IntervalText = "4";
        _time.Advance(SettingsViewModel.IntervalInputDelay / 2);
        _sut.IntervalText = "";
        _time.Advance(SettingsViewModel.IntervalInputDelay / 2);
        _sut.IntervalText = "45";
        _time.Advance(SettingsViewModel.IntervalInputDelay - TimeSpan.FromMilliseconds(1));
        Assert.False(_sut.HasIntervalError);
        Assert.Equal(before, _settings.UpdateCount);

        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(45, _settings.Current.IntervalMinutes);

        _time.Advance(SettingsViewModel.IntervalInputDelay * 2);
        Assert.Equal(before + 1, _settings.UpdateCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task 切り替え間隔の保存が終わる前に元の値へ戻しても最後の値を保存する(bool firstSaveFails)
    {
        await InitializeWithIntervalAsync(30);

        await CompleteTwoSavesAsync(firstSaveFails, () =>
        {
            EnterInterval("45");
            EnterInterval("30");
        }, () => _sut.StatusMessage == "切り替え間隔を 30 分 に変更しました。");

        Assert.Equal(30, _settings.Current.IntervalMinutes);
        Assert.False(_sut.HasIntervalError);

        // 保存がすべて終わったあとは、元の値に戻しても保存し直さない
        int saved = _settings.UpdateCount;
        _sut.IntervalText = "45";
        EnterInterval("30");
        Assert.Equal(saved, _settings.UpdateCount);
    }

    [Theory]
    [InlineData(30)] // 前の数のままだと 30 時間で、範囲外のエラーになる
    [InlineData(10)] // 前の数のままだと 10 時間で保存される
    public async Task 数を打ってすぐ単位を変えると新しい組み合わせだけを保存する(int minutes)
    {
        int before = await InitializeWithIntervalAsync(minutes);
        List<string> errors = RecordIntervalErrors();

        _sut.IntervalText = "2";
        _sut.SelectedIntervalUnit = IntervalUnitOption.Hours;
        Assert.Equal(120, _settings.Current.IntervalMinutes);

        _time.Advance(SettingsViewModel.IntervalInputDelay * 2);
        Assert.Equal(before + 1, _settings.UpdateCount);
        Assert.Empty(errors);
    }

    [Fact]
    public async Task 正しくない数を打ってすぐ単位を変えてもエラーは一度だけ出す()
    {
        await InitializeWithIntervalAsync(30);
        List<string> errors = RecordIntervalErrors();

        _sut.IntervalText = "abc";
        _sut.SelectedIntervalUnit = IntervalUnitOption.Hours;
        _time.Advance(SettingsViewModel.IntervalInputDelay * 2);

        Assert.Equal([Strings.IntervalOutOfRange], errors);
    }

    [Fact]
    public async Task 打っている途中の切り替え間隔は読み直した設定を上書きしない()
    {
        int before = await InitializeWithIntervalAsync(30);

        _sut.IntervalText = "45";
        await _sut.InitializeCommand.ExecuteAsync(null);
        _time.Advance(SettingsViewModel.IntervalInputDelay * 2);

        Assert.Equal("30", _sut.IntervalText);
        Assert.Equal(before, _settings.UpdateCount);
    }

    [Fact]
    public async Task 破棄したあとは待っていた入力を保存しない()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.IntervalText = "5";
        _sut.TileGap = 20;

        _sut.Dispose();
        _time.Advance(SettingsViewModel.IntervalInputDelay * 2);

        Assert.Equal(0, _settings.UpdateCount);
    }

    [Fact]
    public async Task 操作の失敗は画面下部にエラーとして表示する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _rotation.NextAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<WallpaperChangeResult>(new IOException("ファイルにアクセスできません")));

        await _sut.ChangeSelectedMonitorNowCommand.ExecuteAsync(null);

        Assert.True(_sut.IsStatusError);
        Assert.Contains("ファイルにアクセスできません", _sut.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 表示レイアウトを切り替えると保存して即時に表示し直す()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        Assert.True(_sut.IsSingleImageLayout);

        _sut.IsGridLayout = true;

        Assert.Equal(WallpaperLayout.Grid2x2, _settings.Current.GetMonitor("MON-P").Layout);
        await _rotation.Received(1).NextAsync("MON-P", Arg.Any<CancellationToken>());
    }

    // ---- スパン ----

    [Fact]
    public async Task スパンを選ぶとスパンで共通のフォルダとサブフォルダと選び方を編集する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        Assert.False(_sut.IncludeSubfolders); // MON-P 自身の設定

        _sut.IsSpanLayout = true;

        Assert.Equal(WallpaperLayout.Span, _settings.Current.GetMonitor("MON-P").Layout);
        Assert.Same(_sut.SpanFolders, _sut.EditingFolders);
        Assert.True(_sut.IncludeSubfolders);                      // スパンの既定値
        Assert.Equal(ImageSelectionMode.Random, _sut.SelectionMode); // スパンの既定値
        Assert.Contains("接続中の 1 台", _sut.FolderCaption, StringComparison.Ordinal);
        await _rotation.DidNotReceive().ReapplyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()); // スパンのフォルダが無い

        _folderPicker.PickFolders(Arg.Any<string>()).Returns([@"D:\Panorama"]);
        await _sut.AddFolderCommand.ExecuteAsync(null);
        _sut.IncludeSubfolders = false;
        _sut.IsSequentialSelection = true;

        AppSettings saved = _settings.Current;
        Assert.Equal([@"D:\Panorama"], saved.Span.Folders);
        Assert.Equal((false, ImageSelectionMode.Sequential), (saved.Span.IncludeSubfolders, saved.Span.SelectionMode));
        Assert.Equal([@"C:\Wallpapers"], saved.GetMonitor("MON-P").Folders); // モニター自身の設定はそのまま残す
        Assert.Equal([@"D:\Panorama"], _sut.SpanFolders);
        await _rotation.Received(1).NextAsync("MON-P", Arg.Any<CancellationToken>());

        _sut.SelectedFolder = @"D:\Panorama";
        await _sut.RemoveFolderCommand.ExecuteAsync(null);
        Assert.Empty(_settings.Current.Span.Folders);
    }

    [Theory]
    [InlineData(WallpaperLayout.SingleImage, WallpaperLayout.Span, false)]
    [InlineData(WallpaperLayout.Span, WallpaperLayout.SingleImage, false)]
    [InlineData(WallpaperLayout.SingleImage, WallpaperLayout.Span, true)] // 保存に失敗すると、前のレイアウトのまま
    [InlineData(WallpaperLayout.Span, WallpaperLayout.SingleImage, true)]
    public async Task レイアウトの保存が終わる前に変えたサブフォルダの検索は保存されたレイアウトで使う設定に保存する(
        WallpaperLayout from, WallpaperLayout to, bool layoutSaveFails)
    {
        await InitializeWithLayoutAsync(from);

        await CompleteTwoSavesAsync(layoutSaveFails, () =>
        {
            _sut.Layout = to;
            _sut.IncludeSubfolders = true;
        }, () => _sut.IncludeSubfolders && _sut.Layout == _settings.Current.GetMonitor("MON-P").Layout);

        bool isSpan = (layoutSaveFails ? from : to) == WallpaperLayout.Span;
        Assert.Equal(isSpan, _sut.IsSpanLayout);
        Assert.Equal(isSpan, _settings.Current.Span.IncludeSubfolders);
        Assert.Equal(!isSpan, _settings.Current.GetMonitor("MON-P").IncludeSubfolders);
    }

    [Theory]
    [InlineData(WallpaperLayout.SingleImage, WallpaperLayout.Span, false)]
    [InlineData(WallpaperLayout.Span, WallpaperLayout.SingleImage, false)]
    [InlineData(WallpaperLayout.SingleImage, WallpaperLayout.Span, true)]
    [InlineData(WallpaperLayout.Span, WallpaperLayout.SingleImage, true)]
    public async Task レイアウトの保存が終わる前に変えた選び方は保存されたレイアウトで使う設定に保存する(
        WallpaperLayout from, WallpaperLayout to, bool layoutSaveFails)
    {
        await InitializeWithLayoutAsync(from);

        await CompleteTwoSavesAsync(layoutSaveFails, () =>
        {
            _sut.Layout = to;
            _sut.SelectionMode = ImageSelectionMode.Random;
        }, () => _sut.SelectionMode == ImageSelectionMode.Random && _sut.Layout == _settings.Current.GetMonitor("MON-P").Layout);

        bool isSpan = (layoutSaveFails ? from : to) == WallpaperLayout.Span;
        Assert.Equal(isSpan, _sut.IsSpanLayout);
        Assert.Equal(isSpan, _settings.Current.Span.SelectionMode == ImageSelectionMode.Random);
        Assert.Equal(!isSpan, _settings.Current.GetMonitor("MON-P").SelectionMode == ImageSelectionMode.Random);
    }

    [Fact]
    public async Task スパンで共通の設定を保存している間に選んだスパンのモニターにも新しい設定を表示する()
    {
        await _settings.UpdateAsync(
            s => s.WithMonitor(s.GetMonitor("MON-L") with { Layout = WallpaperLayout.Span }), TestContext.Current.CancellationToken);
        await InitializeWithLayoutAsync(WallpaperLayout.Span);
        var saving = new TaskCompletionSource();
        _settings.BeforeUpdate = () => saving.Task;

        _sut.IncludeSubfolders = true;
        _sut.SelectedMonitor = _sut.Monitors.Single(m => m.Id == "MON-L");
        Assert.False(_sut.IncludeSubfolders); // 保存が終わるまでは前の設定
        saving.SetResult();

        await WaitUntilAsync(() => _sut.IncludeSubfolders);
        Assert.True(_settings.Current.Span.IncludeSubfolders);
    }

    [Fact]
    public async Task スパンに加わるときは今のスパンの画像のまま作り直す()
    {
        _rotation.ReapplyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Changed(Left, Primary));
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON-L") with { Layout = WallpaperLayout.Span }) with
        {
            Span = new SpanSettings().AddFolder(@"D:\Panorama"),
        }, TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);

        _sut.IsSpanLayout = true;

        await _rotation.Received(1).ReapplyAsync("MON-P", Arg.Any<CancellationToken>());
        await _rotation.DidNotReceive().NextAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>());
        Assert.Contains("スパンを選んだモニターは 2 台", _sut.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task スパンから外れると残りのスパンのモニターを作り直す()
    {
        _rotation.ReapplyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Changed(Left));
        await _settings.UpdateAsync(s => s
            .WithMonitor(s.GetMonitor("MON-L") with { Layout = WallpaperLayout.Span })
            .WithMonitor(s.GetMonitor("MON-P") with { Layout = WallpaperLayout.Span }) with
        {
            Span = new SpanSettings().AddFolder(@"D:\Panorama"),
        }, TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);

        _sut.IsSingleImageLayout = true;

        await _rotation.Received(1).NextAsync("MON-P", Arg.Any<CancellationToken>());
        await _rotation.Received(1).ReapplyAsync("MON-L", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task スパンから外れる保存に失敗したあとに別のレイアウトを選んでも残りのスパンのモニターを作り直す()
    {
        _rotation.ReapplyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Changed(Left));
        await _settings.UpdateAsync(s => s
            .WithMonitor(s.GetMonitor("MON-L") with { Layout = WallpaperLayout.Span })
            .WithMonitor(s.GetMonitor("MON-P") with { Layout = WallpaperLayout.Span }) with
        {
            Span = new SpanSettings().AddFolder(@"D:\Panorama"),
        }, TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);
        _settings.UpdateException = new IOException("ディスクがいっぱいです");
        _sut.IsSingleImageLayout = true;
        Assert.True(_sut.IsStatusError);
        _settings.UpdateException = null;

        // 画面の前のレイアウトは 1 枚表示でも、保存されているのはスパン
        _sut.IsGridLayout = true;

        Assert.Equal(WallpaperLayout.Grid2x2, _settings.Current.GetMonitor("MON-P").Layout);
        await _rotation.Received(1).NextAsync("MON-P", Arg.Any<CancellationToken>());
        await _rotation.Received(1).ReapplyAsync("MON-L", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task スパンの設定のコピーを保存している間に別のレイアウトを選んでも残りのスパンのモニターを作り直す()
    {
        _rotation.ReapplyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Changed(Left, Primary));
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON-L").AddFolder(@"C:\Left") with { Layout = WallpaperLayout.Span }) with
        {
            Span = new SpanSettings().AddFolder(@"D:\Panorama"),
        }, TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.SelectedCopySource = _sut.CopySources.Single(c => c.MonitorId == "MON-L");

        await CompleteTwoSavesAsync(firstSaveFails: false, () =>
        {
            _sut.CopySettingsCommand.Execute(null);
            _sut.IsGridLayout = true;
        }, () => _sut.IsGridLayout && _settings.Current.GetMonitor("MON-P").Layout == WallpaperLayout.Grid2x2);

        await _rotation.Received(1).ReapplyAsync("MON-P", Arg.Any<CancellationToken>()); // コピーでスパンに加わったとき
        await _rotation.Received(1).ReapplyAsync("MON-L", Arg.Any<CancellationToken>()); // レイアウトを変えてスパンから外れたとき
    }

    [Fact]
    public async Task レイアウトの保存に失敗したあとに元のレイアウトへ戻しても表示し直さない()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _settings.UpdateException = new IOException("ディスクがいっぱいです");
        _sut.IsGridLayout = true;
        Assert.True(_sut.IsStatusError);
        _settings.UpdateException = null;

        // 壁紙は 1 枚表示のまま変わっていない
        _sut.IsSingleImageLayout = true;

        Assert.False(_sut.IsStatusError);
        await _rotation.DidNotReceive().NextAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task スパンの収め方を変えると保存して作り直す()
    {
        _rotation.ReapplyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Changed(Primary));
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON-P") with { Layout = WallpaperLayout.Span }) with
        {
            Span = new SpanSettings().AddFolder(@"D:\Panorama"),
        }, TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);
        Assert.True(_sut.IsSpanFill);

        _sut.IsSpanFitWhole = true;

        Assert.Equal(ImageFit.Fit, _settings.Current.Span.Fit);
        await _rotation.Received(1).ReapplyAsync("MON-P", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task スパンの次の壁紙はスパン全体を変えたと伝える()
    {
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON-P") with { Layout = WallpaperLayout.Span }) with
        {
            Span = new SpanSettings().AddFolder(@"D:\Panorama"),
        }, TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);

        await _sut.ChangeSelectedMonitorNowCommand.ExecuteAsync(null);

        Assert.Equal("スパン（複数モニター） の壁紙を変更しました。", _sut.StatusMessage);
    }

    [Fact]
    public async Task 一枚表示の表示方法は保存した設定を選択した状態で表示する()
    {
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON-P") with { SingleImageFit = ImageFit.Center }),
            TestContext.Current.CancellationToken);

        await _sut.InitializeCommand.ExecuteAsync(null);

        Assert.Equal(ImageFit.Center, _sut.SelectedSingleImageFit.Fit);
        _sut.SelectedMonitor = _sut.Monitors.Single(m => m.Id == "MON-L");
        Assert.Same(SingleImageFitOption.Windows, _sut.SelectedSingleImageFit);
        await _rotation.DidNotReceive().ReapplyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 一枚表示の表示方法を変えると保存して今の画像を表示し直す()
    {
        _rotation.ReapplyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Changed(Primary));
        await _sut.InitializeCommand.ExecuteAsync(null);

        _sut.SelectedSingleImageFit = _sut.SingleImageFits.Single(o => o.Fit == ImageFit.Fit);

        Assert.Equal(ImageFit.Fit, _settings.Current.GetMonitor("MON-P").SingleImageFit);
        await _rotation.Received(1).ReapplyAsync("MON-P", Arg.Any<CancellationToken>());
        await _rotation.DidNotReceive().NextAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>());
        Assert.False(_sut.IsStatusError);
        Assert.Equal("1 枚表示の表示方法を「全体を表示」に変更しました。", _sut.StatusMessage);

        // Windows の設定に戻す
        _sut.SelectedSingleImageFit = SingleImageFitOption.Windows;

        Assert.Null(_settings.Current.GetMonitor("MON-P").SingleImageFit);
        await _rotation.Received(2).ReapplyAsync("MON-P", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 分割表示の収め方と間隔と色は保存した設定を選択した状態で表示する()
    {
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON-P") with
        {
            Layout = WallpaperLayout.Grid2x2,
            TileStyle = new TileStyle { Fit = ImageFit.Fit, Gap = 10, GapColor = 0xFFFFFF, EmptyColor = 0x123456 }, // 空きマスは用意した色に無い色
        }), TestContext.Current.CancellationToken);

        await _sut.InitializeCommand.ExecuteAsync(null);

        Assert.True(_sut.IsTileFitWhole);
        Assert.False(_sut.IsTileFill);
        Assert.Equal(10, _sut.TileGap);
        Assert.Equal("10 px", _sut.TileGapText);
        Assert.Equal("白", _sut.SelectedTileGapColor?.DisplayName);
        Assert.Equal("#123456", _sut.SelectedEmptyTileColor?.DisplayName);
        Assert.Contains(_sut.SelectedEmptyTileColor, _sut.EmptyTileColors);

        // 設定の無いモニターは既定値
        _sut.SelectedMonitor = _sut.Monitors.Single(m => m.Id == "MON-L");
        Assert.True(_sut.IsTileFill);
        Assert.Equal(TileStyle.DefaultGap, _sut.TileGap);
        Assert.Equal("濃い灰色", _sut.SelectedTileGapColor?.DisplayName);
        Assert.Equal("黒", _sut.SelectedEmptyTileColor?.DisplayName);
        Assert.Same(TileColorOption.Presets, _sut.EmptyTileColors);
        await _rotation.DidNotReceive().ReapplyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 分割表示の収め方と間隔と色を変えると保存して今の画像を表示し直す()
    {
        _rotation.ReapplyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Changed(Primary));
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON-P") with { Layout = WallpaperLayout.Grid2x2 }),
            TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);

        _sut.IsTileFitWhole = true;
        MoveTileGap(0);
        _sut.SelectedTileGapColor = TileColorOption.Presets.Single(c => c.DisplayName == "白");
        _sut.SelectedEmptyTileColor = TileColorOption.Presets.Single(c => c.DisplayName == "灰色");

        Assert.Equal(
            new TileStyle { Fit = ImageFit.Fit, Gap = 0, GapColor = 0xFFFFFF, EmptyColor = 0x808080 },
            _settings.Current.GetMonitor("MON-P").TileStyle);
        await _rotation.Received(4).ReapplyAsync("MON-P", Arg.Any<CancellationToken>());
        await _rotation.DidNotReceive().NextAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>());
        Assert.Equal("空きマス・余白の色を「灰色」に変更しました。", _sut.StatusMessage);
    }

    [Fact]
    public async Task 一枚表示のときに分割表示の見た目を変えても表示し直さない()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);

        MoveTileGap(16);

        Assert.Equal(16, _settings.Current.GetMonitor("MON-P").TileStyle.Gap);
        await _rotation.DidNotReceive().ReapplyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task マスの間隔はスライダーが止まってから一度だけ保存する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);

        for (int gap = TileStyle.DefaultGap + 1; gap <= 20; gap++)
        {
            _sut.TileGap = gap;
            _time.Advance(SettingsViewModel.TileGapInputDelay / 2);
        }

        Assert.Equal("20 px", _sut.TileGapText);
        Assert.Equal(0, _settings.UpdateCount);

        _time.Advance(SettingsViewModel.TileGapInputDelay);
        Assert.Equal(20, _settings.Current.GetMonitor("MON-P").TileStyle.Gap);
        Assert.Equal(1, _settings.UpdateCount);

        // 動かしてから元の値に戻したときは、保存し直さない
        _sut.TileGap = 10;
        _sut.TileGap = 20;
        _time.Advance(SettingsViewModel.TileGapInputDelay);
        Assert.Equal(1, _settings.UpdateCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task マスの間隔の保存が終わる前に元の値へ戻しても最後の値を保存する(bool firstSaveFails)
    {
        await _sut.InitializeCommand.ExecuteAsync(null);

        await CompleteTwoSavesAsync(firstSaveFails, () =>
        {
            MoveTileGap(20);
            MoveTileGap(TileStyle.DefaultGap);
        }, () => _sut.StatusMessage == $"マスの間隔を {TileStyle.DefaultGap} px に変更しました。");

        Assert.Equal(TileStyle.DefaultGap, _settings.Current.GetMonitor("MON-P").TileStyle.Gap);
        Assert.Equal(TileStyle.DefaultGap, _sut.TileGap);

        // 保存がすべて終わったあとは、元の値に戻しても保存し直さない
        int saved = _settings.UpdateCount;
        _sut.TileGap = 20;
        MoveTileGap(TileStyle.DefaultGap);
        Assert.Equal(saved, _settings.UpdateCount);
    }

    [Theory]
    [InlineData(TileStyle.DefaultGap)] // 2 台とも同じ間隔
    [InlineData(12)]
    public async Task マスの間隔を動かしてすぐ別のモニターを選んでも動かしたモニターに保存する(int otherGap)
    {
        _rotation.ReapplyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Changed(Primary));
        await _settings.UpdateAsync(s => s
            .WithMonitor(s.GetMonitor("MON-P") with { Layout = WallpaperLayout.Grid2x2 })
            .WithMonitor(s.GetMonitor("MON-L") with { TileStyle = new TileStyle { Gap = otherGap } }), TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);

        _sut.TileGap = 20;
        _sut.SelectedMonitor = _sut.Monitors.Single(m => m.Id == "MON-L");
        Assert.Equal(otherGap, _sut.TileGap);
        _time.Advance(SettingsViewModel.TileGapInputDelay * 2);

        Assert.Equal(20, _settings.Current.GetMonitor("MON-P").TileStyle.Gap);
        Assert.Equal(otherGap, _settings.Current.GetMonitor("MON-L").TileStyle.Gap);
        await _rotation.Received(1).ReapplyAsync("MON-P", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task マスの間隔を保存している間にモニターを検出し直しても保存した値を表示する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        var saving = new TaskCompletionSource();
        _settings.BeforeUpdate = () => saving.Task;

        _sut.TileGap = 20;
        await _sut.RefreshMonitorsCommand.ExecuteAsync(null);
        saving.SetResult();
        await WaitUntilAsync(() => _settings.UpdateCount == 1);

        Assert.Equal(20, _settings.Current.GetMonitor("MON-P").TileStyle.Gap);
        await WaitUntilAsync(() => _sut.TileGap == 20);
    }

    [Fact]
    public async Task スライダーを動かしている間にほかの変更を保存しても前の間隔に戻さない()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);

        _sut.TileGap = 20;
        _sut.SelectedTileGapColor = TileColorOption.Presets.Single(c => c.DisplayName == "白");
        Assert.Equal(20, _sut.TileGap);
        _time.Advance(SettingsViewModel.TileGapInputDelay);

        TileStyle style = _settings.Current.GetMonitor("MON-P").TileStyle;
        Assert.Equal((20, 0xFFFFFF), (style.Gap, style.GapColor));
    }

    [Fact]
    public async Task 十六分割に切り替えると4分割と共通の区画のフォルダを編集対象にする()
    {
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON-P").AddTileFolder(2, @"D:\Birds")),
            TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);
        _rotation.ClearReceivedCalls();

        _sut.IsGrid4x4Layout = true;

        Assert.Equal(WallpaperLayout.Grid4x4, _settings.Current.GetMonitor("MON-P").Layout);
        Assert.False(_sut.IsGridLayout);
        Assert.True(_sut.IsSplitLayout);
        Assert.Same(_sut.Tiles[0].Folders, _sut.EditingFolders);
        Assert.Equal("左上 の区画のフォルダ", _sut.EditingTargetText);
        Assert.Equal("未設定（この区画は空きマスとして表示）", _sut.EmptyFoldersMessage);
        Assert.Equal("16 分割表示に切り替えました。", _sut.StatusMessage);
        await _rotation.Received(1).NextAsync("MON-P", Arg.Any<CancellationToken>());

        _sut.SelectedTile = _sut.Tiles[2];
        Assert.Equal([@"D:\Birds"], _sut.EditingFolders);
    }

    [Fact]
    public async Task 十六分割では追加ボタンで選択中の区画にフォルダを追加する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.IsGrid4x4Layout = true;
        _rotation.ClearReceivedCalls();
        _sut.SelectedTile = _sut.Tiles[1];
        _folderPicker.PickFolders(Arg.Any<string>()).Returns([@"D:\Cats"]);

        await _sut.AddFolderCommand.ExecuteAsync(null);

        MonitorSettings saved = _settings.Current.GetMonitor("MON-P");
        Assert.Equal([@"D:\Cats"], saved.GetTile(1).Folders);
        Assert.Equal([@"D:\Cats"], saved.GetEffectiveTileFolders(2));
        Assert.Equal("右上の区画に 1 件のフォルダを追加しました。", _sut.StatusMessage);
        _folderPicker.Received(1).PickFolders(Arg.Is<string>(t => t.Contains("右上の区画", StringComparison.Ordinal)));
        await _rotation.Received(1).NextAsync("MON-P", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 十六分割で全区画が未設定になると1枚表示のフォルダから16枚を選ぶと案内する()
    {
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON-P").AddTileFolder(0, @"D:\A") with
        {
            Layout = WallpaperLayout.Grid4x4,
        }), TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.SelectedTile = _sut.Tiles[0];
        _sut.SelectedFolder = @"D:\A";

        await _sut.RemoveFolderCommand.ExecuteAsync(null);

        Assert.Equal("すべての区画が未設定になったため、1 枚表示のフォルダから 16 枚を選びます。", _sut.StatusMessage);
    }

    [Fact]
    public async Task 保存済みの表示レイアウトを読み込む()
    {
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON-L") with { Layout = WallpaperLayout.Grid2x2 }),
            TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);

        _sut.SelectedMonitor = _sut.Monitors[0];

        Assert.True(_sut.IsGridLayout);
        await _rotation.DidNotReceive().NextAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 編集中のフォルダ一覧は表示レイアウトと選択中のマスで切り替わる()
    {
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON-P").AddTileFolder(2, @"D:\Birds")),
            TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);

        Assert.Same(_sut.Folders, _sut.EditingFolders);
        Assert.Null(_sut.EditingTargetText);

        _sut.IsGridLayout = true;
        Assert.Same(_sut.Tiles[0].Folders, _sut.EditingFolders);
        Assert.Equal("左上 のマスのフォルダ", _sut.EditingTargetText);

        _sut.SelectedTile = _sut.Tiles[2];
        Assert.Equal([@"D:\Birds"], _sut.EditingFolders);

        _sut.IsSingleImageLayout = true;
        Assert.Equal([@"C:\Wallpapers"], _sut.EditingFolders);
    }

    [Fact]
    public async Task 四分割では追加ボタンで選択中のマスにフォルダを追加し表示し直す()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.IsGridLayout = true;
        _rotation.ClearReceivedCalls();
        _sut.SelectedTile = _sut.Tiles[3];
        _folderPicker.PickFolders(Arg.Any<string>()).Returns([@"D:\Cats"]);

        await _sut.AddFolderCommand.ExecuteAsync(null);

        MonitorSettings saved = _settings.Current.GetMonitor("MON-P");
        Assert.Equal([@"D:\Cats"], saved.GetTile(3).Folders);
        Assert.Equal([@"C:\Wallpapers"], saved.Folders);
        Assert.Equal([@"D:\Cats"], _sut.EditingFolders);
        Assert.Equal("Cats", _sut.Tiles[3].Summary);
        // 1 つのマスに専用フォルダができたので、他の未設定のマスは空きマスとして表示される
        Assert.Equal("未設定（空き）", _sut.Tiles[0].Summary);
        Assert.True(_sut.Tiles[0].IsBlank);
        Assert.Same(_sut.Tiles[3], _sut.SelectedTile);
        _folderPicker.Received(1).PickFolders(Arg.Is<string>(t => t.Contains("右下", StringComparison.Ordinal)));
        await _rotation.Received(1).NextAsync("MON-P", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task 四分割では削除ボタンで選択中のマスのフォルダを削除する()
    {
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON-P").AddTileFolder(1, @"D:\Dogs") with
        {
            Layout = WallpaperLayout.Grid2x2,
        }), TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.SelectedTile = _sut.Tiles[1];
        _sut.SelectedFolder = @"D:\Dogs";

        await _sut.RemoveFolderCommand.ExecuteAsync(null);

        MonitorSettings saved = _settings.Current.GetMonitor("MON-P");
        Assert.Empty(saved.GetTile(1).Folders);
        Assert.Equal([@"C:\Wallpapers"], saved.Folders);
        Assert.False(_sut.Tiles[1].HasOwnFolders);
        Assert.Contains("1 枚表示のフォルダ", _sut.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 未設定のマスの案内は他のマスの設定有無で変わる()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.IsGridLayout = true;

        Assert.Equal("未設定（1 枚表示のフォルダから選ぶ）", _sut.EmptyFoldersMessage);
        Assert.All(_sut.Tiles, t => Assert.Equal("未設定", t.Summary));

        _sut.SelectedTile = _sut.Tiles[0];
        _folderPicker.PickFolders(Arg.Any<string>()).Returns([@"D:\Cats"]);
        await _sut.AddFolderCommand.ExecuteAsync(null);
        _sut.SelectedTile = _sut.Tiles[1];

        Assert.Equal("未設定（このマスは空きマスとして表示）", _sut.EmptyFoldersMessage);
    }

    [Fact]
    public async Task 四分割でマスのフォルダを削除すると表示し直す()
    {
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON-P")
            .AddTileFolder(0, @"D:\A")
            .AddTileFolder(1, @"D:\B") with { Layout = WallpaperLayout.Grid2x2 }), TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.SelectedTile = _sut.Tiles[1];
        _sut.SelectedFolder = @"D:\B";

        await _sut.RemoveFolderCommand.ExecuteAsync(null);

        Assert.Equal("未設定（空き）", _sut.Tiles[1].Summary);
        Assert.Contains("空きマスとして表示", _sut.StatusMessage, StringComparison.Ordinal);
        await _rotation.Received(1).NextAsync("MON-P", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task マスやレイアウトを切り替えるとフォルダの選択を解除する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.SelectedFolder = @"C:\Wallpapers";

        _sut.IsGridLayout = true;
        Assert.Null(_sut.SelectedFolder);
        Assert.False(_sut.RemoveFolderCommand.CanExecute(null));
    }

    [Fact]
    public async Task モニターを切り替えるとマスのフォルダも切り替わる()
    {
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON-P").AddTileFolder(0, @"D:\P0")),
            TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);
        Assert.Equal([@"D:\P0"], _sut.Tiles[0].Folders);

        _sut.SelectedMonitor = _sut.Monitors[0];

        Assert.All(_sut.Tiles, t => Assert.Empty(t.Folders));
    }

    [Fact]
    public async Task 識別では一覧と同じ番号で全モニターに表示し選択中のモニターを強調する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        IReadOnlyList<MonitorIdentification>? shown = null;
        await _identifier.ShowAsync(Arg.Do<IReadOnlyList<MonitorIdentification>>(m => shown = m), Arg.Any<CancellationToken>());

        await _sut.IdentifyMonitorsCommand.ExecuteAsync(null);

        Assert.NotNull(shown);
        Assert.Equal([(1, "MON-L", false), (2, "MON-P", true)], shown.Select(m => (m.Number, m.Monitor.Id, m.IsSelected)));
    }

    [Fact]
    public async Task 識別の表示に失敗したら画面下部にエラーを表示する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _identifier.ShowAsync(Arg.Any<IReadOnlyList<MonitorIdentification>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("表示できません")));

        await _sut.IdentifyMonitorsCommand.ExecuteAsync(null);

        Assert.True(_sut.IsStatusError);
        Assert.Contains("表示できません", _sut.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 自動起動のチェックは登録状態を表示し読み込み時には登録を変更しない()
    {
        _startup.IsEnabled().Returns(true);

        await _sut.InitializeCommand.ExecuteAsync(null);

        Assert.True(_sut.StartWithWindows);
        _startup.DidNotReceive().Enable();
        _startup.DidNotReceive().Disable();
    }

    [Fact]
    public async Task 自動起動のチェックを切り替えると登録と解除を行う()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);

        _sut.StartWithWindows = true;
        _startup.Received(1).Enable();

        _sut.StartWithWindows = false;
        _startup.Received(1).Disable();
        Assert.False(_sut.IsStatusError);
    }

    [Fact]
    public async Task 自動起動の登録に失敗したらチェックを実際の状態に戻してエラーを表示する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _startup.When(s => s.Enable()).Do(_ => throw new UnauthorizedAccessException("アクセスが拒否されました"));
        _startup.IsEnabled().Returns(false);

        _sut.StartWithWindows = true;

        Assert.False(_sut.StartWithWindows);
        Assert.True(_sut.IsStatusError);
        Assert.Contains("アクセスが拒否されました", _sut.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Windowsの設定で無効にされていて自動起動を有効にできない場合は理由を表示する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        _startup.When(s => s.Enable()).Do(_ => throw new InvalidOperationException("Windows の設定で無効にされています"));
        _startup.IsEnabled().Returns(false);

        _sut.StartWithWindows = true;

        Assert.False(_sut.StartWithWindows);
        Assert.True(_sut.IsStatusError);
        Assert.Contains("Windows の設定で無効にされています", _sut.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task モニター構成が変わったら選択を保ったまま一覧を更新する()
    {
        await _sut.InitializeCommand.ExecuteAsync(null);
        MonitorInfo added = new("MON-R", 2, "Right", new MonitorBounds(2560, 0, 4480, 1080), 1920, 1080);
        _monitors.GetMonitorsAsync(Arg.Any<CancellationToken>()).Returns([Left, Primary, added]);

        _watcher.ConfigurationChanged += Raise.EventWith(_watcher,
            new MonitorConfigurationChangedEventArgs([added], [], [], [Left, Primary, added]));
        await WaitUntilAsync(() => _sut.Monitors.Count == 3);

        Assert.Equal(["Left", "Primary", "Right"], _sut.Monitors.Select(m => m.DisplayName));
        Assert.Equal("MON-P", _sut.SelectedMonitor?.Id);
        Assert.Contains("接続: Right", _sut.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ログフォルダを開く()
    {
        _logDirectory.LogDirectory.Returns(@"C:\Logs\WallpaperChanger");

        await _sut.OpenLogFolderCommand.ExecuteAsync(null);

        _folderLauncher.Received(1).OpenFolder(@"C:\Logs\WallpaperChanger");
        Assert.Equal(@"C:\Logs\WallpaperChanger", _sut.LogDirectory);
    }

    /// <summary>切り替え間隔を決めて画面を開く。それまでに保存した回数を返す。</summary>
    private async Task<int> InitializeWithIntervalAsync(int minutes)
    {
        await _settings.UpdateAsync(s => s.WithInterval(minutes), TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);
        return _settings.UpdateCount;
    }

    /// <summary>主モニターを選んだ状態で、マスの間隔だけを決めたもう 1 台をコピー元に選ぶ。それまでに保存した回数を返す。</summary>
    private async Task<int> InitializeWithCopySourceAsync(int sourceGap)
    {
        await _settings.UpdateAsync(
            s => s.WithMonitor(s.GetMonitor("MON-L").AddFolder(@"C:\Left") with { TileStyle = new TileStyle { Gap = sourceGap } }),
            TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);
        _sut.SelectedCopySource = _sut.CopySources.Single(c => c.MonitorId == "MON-L");
        return _settings.UpdateCount;
    }

    /// <summary>MON-P のレイアウトを指定し、モニターの設定とスパンで共通の設定の両方で、サブフォルダの検索なし、順送りにして始める。</summary>
    private async Task InitializeWithLayoutAsync(WallpaperLayout layout)
    {
        await _settings.UpdateAsync(s => s.WithMonitor(s.GetMonitor("MON-P") with { Layout = layout }) with
        {
            Span = new SpanSettings { IncludeSubfolders = false, SelectionMode = ImageSelectionMode.Sequential },
        }, TestContext.Current.CancellationToken);
        await _sut.InitializeCommand.ExecuteAsync(null);
        Assert.Equal((layout, false, ImageSelectionMode.Sequential), (_sut.Layout, _sut.IncludeSubfolders, _sut.SelectionMode));
    }

    /// <summary>2 回の保存を始める操作をしてから、始めた順に保存を終わらせる。最後の保存の結果が画面に出るまで待つ。</summary>
    private async Task CompleteTwoSavesAsync(bool firstSaveFails, Action startSaves, Func<bool> isLastResultShown)
    {
        var first = new TaskCompletionSource();
        var second = new TaskCompletionSource();
        int before = _settings.UpdateCount;
        _settings.BeforeUpdate = new Queue<Task>([first.Task, second.Task]).Dequeue;

        startSaves();
        Assert.Equal(before, _settings.UpdateCount);

        if (firstSaveFails)
        {
            first.SetException(new IOException("ディスクがいっぱいです"));
            await WaitUntilAsync(() => _sut.IsStatusError);
        }
        else
        {
            first.SetResult();
            await WaitUntilAsync(() => _settings.UpdateCount == before + 1);
        }

        second.SetResult();
        await WaitUntilAsync(isLastResultShown);
        _settings.BeforeUpdate = null;
    }

    /// <summary>切り替え間隔のエラーが出るたびに記録する（消えたことは記録しない）。</summary>
    private List<string> RecordIntervalErrors()
    {
        var errors = new List<string>();
        _sut.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.IntervalError) && _sut.IntervalError is { } error)
            {
                errors.Add(error);
            }
        };
        return errors;
    }

    /// <summary>切り替え間隔を打ち、打ち終わったとみなす時間まで進める。</summary>
    private void EnterInterval(string text)
    {
        _sut.IntervalText = text;
        _time.Advance(SettingsViewModel.IntervalInputDelay);
    }

    /// <summary>マスの間隔のスライダーを動かし、止まったとみなす時間まで進める。</summary>
    private void MoveTileGap(int gap)
    {
        _sut.TileGap = gap;
        _time.Advance(SettingsViewModel.TileGapInputDelay);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (int i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(condition());
    }

    [Fact]
    public void IntervalUnitOptionは分数を時間と分に分解する()
    {
        Assert.Equal((90, IntervalUnitOption.Minutes), IntervalUnitOption.FromMinutes(90));
        Assert.Equal((3, IntervalUnitOption.Hours), IntervalUnitOption.FromMinutes(180));
        Assert.Equal("1 時間 30 分", IntervalUnitOption.Format(TimeSpan.FromMinutes(90)));
        Assert.Equal("24 時間", IntervalUnitOption.Format(TimeSpan.FromMinutes(1440)));
        Assert.Equal("5 分", IntervalUnitOption.Format(TimeSpan.FromMinutes(5)));
    }
}
