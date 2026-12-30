using WallpaperChanger.Core.Models;
using WallpaperChanger.Core.Services;

namespace WallpaperChanger.Tests.Core;

public class AppSettingsTests
{
    [Fact]
    public void 未登録モニターは既定値を返す()
    {
        var settings = new AppSettings();

        MonitorSettings monitor = settings.GetMonitor("MON1");

        Assert.Equal("MON1", monitor.MonitorId);
        Assert.Empty(monitor.Folders);
        Assert.True(monitor.IncludeSubfolders);
        Assert.Equal(ImageSelectionMode.Random, monitor.SelectionMode);
    }

    [Fact]
    public void WithMonitorは同じIDの設定を置き換える()
    {
        var settings = new AppSettings()
            .WithMonitor(MonitorSettings.CreateDefault("MON1"))
            .WithMonitor(MonitorSettings.CreateDefault("mon1") with { SelectionMode = ImageSelectionMode.Sequential });

        MonitorSettings monitor = Assert.Single(settings.Monitors);
        Assert.Equal(ImageSelectionMode.Sequential, monitor.SelectionMode);
    }

    [Fact]
    public void フォルダは重複せずに追加され削除できる()
    {
        MonitorSettings monitor = MonitorSettings.CreateDefault("MON1")
            .AddFolder(@"C:\Pictures\")
            .AddFolder(@"c:\pictures");

        Assert.Equal([@"C:\Pictures"], monitor.Folders);

        monitor = monitor.RemoveFolder(@"C:\PICTURES");

        Assert.Empty(monitor.Folders);
    }

    [Fact]
    public void マスの設定は足りない分を既定値で補って保存する()
    {
        MonitorSettings monitor = MonitorSettings.CreateDefault("MON1")
            .AddFolder(@"C:\common")
            .AddTileFolder(2, @"C:\tile2\");

        Assert.Equal(3, monitor.Tiles.Count);
        Assert.Empty(monitor.GetTile(0).Folders);
        Assert.Equal([@"C:\tile2"], monitor.GetTile(2).Folders);
        Assert.Empty(monitor.GetTile(3).Folders);

        monitor = monitor.RemoveTileFolder(2, @"c:\TILE2");
        Assert.Empty(monitor.GetTile(2).Folders);
    }

    [Fact]
    public void 全マス未設定なら1枚表示のフォルダを使い1つでも設定があれば未設定のマスは空になる()
    {
        MonitorSettings monitor = MonitorSettings.CreateDefault("MON1").AddFolder(@"C:\common")
            with { Layout = WallpaperLayout.Grid2x2 };

        Assert.False(monitor.UsesTileFolders);
        Assert.All(Enumerable.Range(0, 4), i => Assert.Equal([@"C:\common"], monitor.GetEffectiveTileFolders(i)));

        monitor = monitor.AddTileFolder(2, @"C:\tile2");

        Assert.True(monitor.UsesTileFolders);
        Assert.Empty(monitor.GetEffectiveTileFolders(0));
        Assert.Equal([@"C:\tile2"], monitor.GetEffectiveTileFolders(2));
        Assert.False((monitor with { Layout = WallpaperLayout.SingleImage }).UsesTileFolders);
    }

    [Fact]
    public void マス専用フォルダは分割表示のときだけ取得元として数える()
    {
        MonitorSettings monitor = MonitorSettings.CreateDefault("MON1").AddTileFolder(0, @"C:\tile0");

        Assert.False(monitor.HasAnyFolder());
        Assert.True((monitor with { Layout = WallpaperLayout.Grid2x2 }).HasAnyFolder());
    }

    [Fact]
    public void 十六分割では各マスが属する区画のフォルダを使う()
    {
        MonitorSettings monitor = MonitorSettings.CreateDefault("MON1").AddFolder(@"C:\common")
            with { Layout = WallpaperLayout.Grid4x4 };

        Assert.False(monitor.UsesTileFolders);
        Assert.All(Enumerable.Range(0, 16), i => Assert.Equal([@"C:\common"], monitor.GetEffectiveTileFolders(i)));

        // 左下の区画 = 16 分割の 8, 9, 12, 13 番目のマス
        monitor = monitor.AddTileFolder(2, @"C:\lowerLeft");

        Assert.True(monitor.UsesTileFolders);
        int[] lowerLeft = [8, 9, 12, 13];
        Assert.All(lowerLeft, i => Assert.Equal([@"C:\lowerLeft"], monitor.GetEffectiveTileFolders(i)));
        Assert.All(Enumerable.Range(0, 16).Except(lowerLeft), i => Assert.Empty(monitor.GetEffectiveTileFolders(i)));
    }

    [Fact]
    public void 十六分割は区画のフォルダだけでも取得元がある()
    {
        MonitorSettings monitor = MonitorSettings.CreateDefault("MON1").AddTileFolder(3, @"C:\lowerRight")
            with { Layout = WallpaperLayout.Grid4x4 };

        Assert.True(monitor.HasAnyFolder());
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(1440, true)]
    [InlineData(1441, false)]
    public void 切り替え間隔は1分から24時間(int minutes, bool expected)
    {
        Assert.Equal(expected, AppSettings.IsValidInterval(minutes));
    }

    [Fact]
    public void 範囲外の間隔はWithIntervalで例外になる()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AppSettings().WithInterval(0));
    }

    [Fact]
    public void Normalizeは範囲外の間隔を補正する()
    {
        var settings = new AppSettings { IntervalMinutes = 99999 }.Normalize();

        Assert.Equal(AppSettings.MaxIntervalMinutes, settings.IntervalMinutes);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(1000, TileStyle.MaxGap)]
    public void Normalizeは範囲外のマスの間隔と色と収め方を補正する(int gap, int expectedGap)
    {
        var settings = new AppSettings().WithMonitor(MonitorSettings.CreateDefault("M") with
        {
            TileStyle = new TileStyle { Gap = gap, GapColor = unchecked((int)0xFF123456), EmptyColor = -1, Fit = (ImageFit)99 },
            SingleImageFit = (ImageFit)99,
        }).Normalize();

        MonitorSettings monitor = settings.GetMonitor("M");
        Assert.Equal(new TileStyle { Gap = expectedGap, GapColor = 0x123456, EmptyColor = 0xFFFFFF, Fit = ImageFit.Fill }, monitor.TileStyle);
        Assert.Null(monitor.SingleImageFit);
    }

    [Fact]
    public void 余白をぼかす表示方法は1枚表示だけで使え分割表示とスパンでは埋めるに直す()
    {
        AppSettings settings = (new AppSettings { Span = new SpanSettings { Fit = ImageFit.FitWithBlur } })
            .WithMonitor(MonitorSettings.CreateDefault("M") with
            {
                SingleImageFit = ImageFit.FitWithBlur,
                TileStyle = new TileStyle { Fit = ImageFit.FitWithBlur },
            })
            .Normalize();

        Assert.Equal(ImageFit.FitWithBlur, settings.GetMonitor("M").SingleImageFit);
        Assert.Equal(ImageFit.Fill, settings.GetMonitor("M").TileStyle.Fit);
        Assert.Equal(ImageFit.Fill, settings.Span.Fit);
    }

    [Fact]
    public void Normalizeは分割表示の見た目が無い設定を既定値にする()
    {
        var settings = new AppSettings().WithMonitor(MonitorSettings.CreateDefault("M") with { TileStyle = null! }).Normalize();

        Assert.Equal(new TileStyle(), settings.GetMonitor("M").TileStyle);
    }

    [Fact]
    public void MoveMonitorは設定を新しいIDに移し移し先の設定を置き換える()
    {
        var settings = new AppSettings()
            .WithMonitor(MonitorSettings.CreateDefault("OLD").AddFolder(@"C:\w") with { DisplayName = "LG" })
            .WithMonitor(MonitorSettings.CreateDefault("NEW") with { Layout = WallpaperLayout.Grid2x2 })
            .WithMonitor(MonitorSettings.CreateDefault("OTHER"));

        settings = settings.MoveMonitor("old", "NEW");

        Assert.Equal(["OTHER", "NEW"], settings.Monitors.Select(m => m.MonitorId));
        MonitorSettings moved = settings.GetMonitor("NEW");
        Assert.Equal([@"C:\w"], moved.Folders);
        Assert.Equal(WallpaperLayout.SingleImage, moved.Layout);
        Assert.Equal("LG", moved.DisplayName);
    }

    [Fact]
    public void MoveMonitorは移し元の設定が無ければ何もしない()
    {
        var settings = new AppSettings().WithMonitor(MonitorSettings.CreateDefault("NEW").AddFolder(@"C:\w"));

        Assert.Same(settings, settings.MoveMonitor("OLD", "NEW"));
    }

    [Fact]
    public void RecordMonitorNamesは設定のあるモニターにだけ名前を記録する()
    {
        var settings = new AppSettings().WithMonitor(MonitorSettings.CreateDefault("MON1"));

        settings = settings.RecordMonitorNames(
        [
            new MonitorInfo("mon1", 0, "LG", new MonitorBounds(0, 0, 1920, 1080), 1920, 1080),
            new MonitorInfo("MON2", 1, "DELL", new MonitorBounds(1920, 0, 3840, 1080), 1920, 1080),
        ]);

        Assert.Equal("LG", Assert.Single(settings.Monitors).DisplayName);
    }

    [Fact]
    public void WithSettingsFromはIDと名前を残してほかの設定をコピーする()
    {
        MonitorSettings source = MonitorSettings.CreateDefault("SRC").AddFolder(@"C:\w").AddTileFolder(1, @"C:\b") with
        {
            DisplayName = "Source",
            IncludeSubfolders = false,
            SelectionMode = ImageSelectionMode.Sequential,
            Layout = WallpaperLayout.Grid4x4,
            SingleImageFit = ImageFit.Center,
            TileStyle = new TileStyle { Fit = ImageFit.Fit, Gap = 0, GapColor = 0xFFFFFF, EmptyColor = 0x808080 },
        };
        MonitorSettings target = MonitorSettings.CreateDefault("DST") with { DisplayName = "Target" };

        MonitorSettings copied = target.WithSettingsFrom(source);

        Assert.Equal(source with { MonitorId = "DST", DisplayName = "Target" }, copied);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    public void HasFolderSettingsは今のレイアウトに関わらずフォルダの有無を返す(bool hasFolder, bool hasTileFolder, bool expected)
    {
        MonitorSettings settings = MonitorSettings.CreateDefault("MON1");
        if (hasFolder)
        {
            settings = settings.AddFolder(@"C:\w");
        }

        if (hasTileFolder)
        {
            settings = settings.AddTileFolder(2, @"C:\c");
        }

        // 1 枚表示ではマスのフォルダを使わないが、設定はしてある
        Assert.Equal(expected, settings.HasFolderSettings);
    }

    [Fact]
    public void 表示しない画像は重複せずに追加され大文字小文字を区別せずに判定し削除できる()
    {
        AppSettings settings = new AppSettings()
            .AddExcludedImage(@"C:\Pictures\a.jpg")
            .AddExcludedImage(@"c:\pictures\A.JPG");

        Assert.Equal([@"C:\Pictures\a.jpg"], settings.ExcludedImages);
        Assert.True(settings.IsExcluded(@"C:\PICTURES\A.jpg"));
        Assert.False(settings.IsExcluded(@"C:\Pictures\b.jpg"));

        settings = settings.RemoveExcludedImage(@"C:\PICTURES\A.JPG");

        Assert.Empty(settings.ExcludedImages);
    }

    [Fact]
    public void Normalizeは表示しない画像の空の値を除く()
    {
        var settings = new AppSettings { ExcludedImages = [@"C:\a.jpg", " ", null!] }.Normalize();

        Assert.Equal([@"C:\a.jpg"], settings.ExcludedImages);
    }

    [Fact]
    public void Normalizeはモニターの範囲外のレイアウトと選び方を既定値にする()
    {
        MonitorSettings monitor = new AppSettings()
            .WithMonitor(MonitorSettings.CreateDefault("M") with { Layout = (WallpaperLayout)7, SelectionMode = (ImageSelectionMode)5 })
            .Normalize()
            .GetMonitor("M");

        Assert.Equal(WallpaperLayout.SingleImage, monitor.Layout);
        Assert.Equal(ImageSelectionMode.Random, monitor.SelectionMode);

        // 正しい値は変えない
        monitor = new AppSettings()
            .WithMonitor(MonitorSettings.CreateDefault("M") with { Layout = WallpaperLayout.Grid4x4, SelectionMode = ImageSelectionMode.Sequential })
            .Normalize()
            .GetMonitor("M");
        Assert.Equal(WallpaperLayout.Grid4x4, monitor.Layout);
        Assert.Equal(ImageSelectionMode.Sequential, monitor.SelectionMode);
    }

    [Fact]
    public void Normalizeはフォルダの一覧の空の値を除く()
    {
        AppSettings settings = new AppSettings { Span = new SpanSettings { Folders = [null!, @"C:\span"] } }
            .WithMonitor(MonitorSettings.CreateDefault("M") with
            {
                Folders = [@"C:\a", null!, " "],
                Tiles = [new TileSettings { Folders = [null!, @"C:\tile"] }],
            })
            .Normalize();

        Assert.Equal([@"C:\a"], settings.GetMonitor("M").Folders);
        Assert.Equal([@"C:\tile"], settings.GetMonitor("M").Tiles[0].Folders);
        Assert.Equal([@"C:\span"], settings.Span.Folders);
    }

    [Fact]
    public void Normalizeはモニターの一覧のnullを除く()
    {
        AppSettings settings = new AppSettings { Monitors = [null!, MonitorSettings.CreateDefault("M")] }.Normalize();

        Assert.Equal("M", Assert.Single(settings.Monitors).MonitorId);
    }

    // ---- スパン ----

    [Fact]
    public void スパンのモニターはスパンのフォルダの有無で判定する()
    {
        var settings = new AppSettings()
            .WithMonitor(MonitorSettings.CreateDefault("SPAN").AddFolder(@"C:\own") with { Layout = WallpaperLayout.Span });

        // モニター自身のフォルダがあっても、スパンでは使わない
        Assert.False(settings.HasFoldersFor("SPAN"));
        Assert.False(settings.HasAnyFolder());

        settings = settings with { Span = new SpanSettings().AddFolder(@"C:\panorama") };
        Assert.True(settings.HasFoldersFor("SPAN"));
        Assert.True(settings.HasAnyFolder());
    }

    [Fact]
    public void スパンのモニターはマスのフォルダを使わない()
    {
        MonitorSettings settings = MonitorSettings.CreateDefault("M").AddFolder(@"C:\w").AddTileFolder(1, @"C:\b") with
        {
            Layout = WallpaperLayout.Span,
        };

        Assert.False(settings.UsesTileFolders);
        Assert.Equal([@"C:\w"], settings.GetEffectiveTileFolders(0));
    }

    [Fact]
    public void スパンに参加するモニターはフォルダが無くても設定済みとして扱う()
    {
        // 接続先を変えたときの引き継ぎで、スパンの設定が上書きされないように
        Assert.True((MonitorSettings.CreateDefault("M") with { Layout = WallpaperLayout.Span }).HasFolderSettings);
    }

    [Fact]
    public void Normalizeはスパンの設定が無ければ既定値にし範囲外の値を補正する()
    {
        Assert.Equal(new SpanSettings(), (new AppSettings { Span = null! }).Normalize().Span);

        SpanSettings span = (new AppSettings
        {
            Span = new SpanSettings { Folders = null!, Fit = ImageFit.Center, SelectionMode = (ImageSelectionMode)99 },
        }).Normalize().Span;
        Assert.Empty(span.Folders);
        Assert.Equal(ImageFit.Fill, span.Fit);
        Assert.Equal(ImageSelectionMode.Random, span.SelectionMode);
    }

    [Fact]
    public void 自動切り替えを見合わせる条件は既定で全画面アプリの実行中とバッテリー駆動中()
    {
        SkipConditions conditions = new AppSettings().SkipConditions;

        Assert.True(conditions.WhenFullScreen);
        Assert.True(conditions.OnBattery);
    }

    [Fact]
    public void Normalizeは自動切り替えを見合わせる条件が無ければ既定値にする()
    {
        Assert.Equal(new SkipConditions(), (new AppSettings { SkipConditions = null! }).Normalize().SkipConditions);
    }

    [Fact]
    public void 表示言語は既定でWindowsに合わせ範囲外の値はWindowsに合わせる()
    {
        Assert.Equal(AppLanguage.System, new AppSettings().Language);
        Assert.Equal(AppLanguage.English, new AppSettings { Language = AppLanguage.English }.Normalize().Language);
        Assert.Equal(AppLanguage.System, new AppSettings { Language = (AppLanguage)99 }.Normalize().Language);
    }

    [Fact]
    public void テーマは既定でWindowsに合わせ範囲外の値はWindowsに合わせる()
    {
        Assert.Equal(AppTheme.System, new AppSettings().Theme);
        Assert.Equal(AppTheme.Dark, new AppSettings { Theme = AppTheme.Dark }.Normalize().Theme);
        Assert.Equal(AppTheme.System, new AppSettings { Theme = (AppTheme)99 }.Normalize().Theme);
    }

    [Fact]
    public void Normalizeは表示しない画像が無い設定を空にする()
    {
        var settings = new AppSettings { ExcludedImages = null! }.Normalize();

        Assert.Empty(settings.ExcludedImages);
    }

    [Fact]
    public void すべてのフォルダはモニターと分割のマスとスパンのフォルダを重複なく返す()
    {
        AppSettings settings = new AppSettings
        {
            Span = new SpanSettings().AddFolder(@"E:\span").AddFolder(@"C:\a"),
        }
            .WithMonitor(MonitorSettings.CreateDefault("MON1").AddFolder(@"C:\a").AddTileFolder(3, @"D:\tile"))
            .WithMonitor(MonitorSettings.CreateDefault("MON2").AddFolder(@"c:\A"));

        Assert.Equal([@"C:\a", @"D:\tile", @"E:\span"], settings.GetAllFolders());
    }
}
