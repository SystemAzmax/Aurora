using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using WallpaperChanger.Core.Models;
using WallpaperChanger.Core.Services;
using WallpaperChanger.Infrastructure.Settings;
using WallpaperChanger.Tests.Fakes;

namespace WallpaperChanger.Tests.Infrastructure;

public sealed class JsonSettingsServiceTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly string _filePath;

    public JsonSettingsServiceTests()
    {
        _filePath = Path.Combine(_temp.Path, "sub", "settings.json");
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task ファイルが無い場合は既定値になる()
    {
        using JsonSettingsService sut = CreateSut();

        await sut.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(AppSettings.DefaultIntervalMinutes, sut.Current.IntervalMinutes);
        Assert.Empty(sut.Current.Monitors);
    }

    [Fact]
    public async Task 保存した設定を再読み込みできる()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using (JsonSettingsService writer = CreateSut())
        {
            await writer.UpdateAsync(
                s => s.WithInterval(90).WithMonitor(
                    MonitorSettings.CreateDefault(@"\\?\DISPLAY#ABC")
                        .AddFolder(@"C:\Pictures") with { IncludeSubfolders = false, SelectionMode = ImageSelectionMode.Sequential })
                    with { IsPaused = true },
                ct);
        }

        using JsonSettingsService reader = CreateSut();
        await reader.LoadAsync(ct);

        Assert.Equal(90, reader.Current.IntervalMinutes);
        Assert.True(reader.Current.IsPaused);
        MonitorSettings monitor = Assert.Single(reader.Current.Monitors);
        Assert.Equal(@"\\?\DISPLAY#ABC", monitor.MonitorId);
        Assert.Equal([@"C:\Pictures"], monitor.Folders);
        Assert.False(monitor.IncludeSubfolders);
        Assert.Equal(ImageSelectionMode.Sequential, monitor.SelectionMode);
    }

    [Fact]
    public async Task モニターの名前を保存して再読み込みできる()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using (JsonSettingsService writer = CreateSut())
        {
            await writer.UpdateAsync(s => s.WithMonitor(MonitorSettings.CreateDefault("M") with { DisplayName = "LG ULTRAGEAR" }), ct);
        }

        using JsonSettingsService reader = CreateSut();
        await reader.LoadAsync(ct);

        Assert.Equal("LG ULTRAGEAR", reader.Current.GetMonitor("M").DisplayName);
    }

    [Fact]
    public async Task 表示しない画像を保存して再読み込みできる()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using (JsonSettingsService writer = CreateSut())
        {
            await writer.UpdateAsync(s => s.AddExcludedImage(@"C:\w\a.jpg").AddExcludedImage(@"C:\w\b.jpg"), ct);
        }

        using JsonSettingsService reader = CreateSut();
        await reader.LoadAsync(ct);

        Assert.Equal([@"C:\w\a.jpg", @"C:\w\b.jpg"], reader.Current.ExcludedImages);
    }

    [Fact]
    public async Task マスごとのフォルダとレイアウトを保存して再読み込みできる()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using (JsonSettingsService writer = CreateSut())
        {
            await writer.UpdateAsync(s => s.WithMonitor(MonitorSettings.CreateDefault("M")
                .AddTileFolder(1, @"C:\B")
                .AddTileFolder(3, @"C:\D") with { Layout = WallpaperLayout.Grid2x2 }), ct);
        }

        using JsonSettingsService reader = CreateSut();
        await reader.LoadAsync(ct);

        MonitorSettings monitor = reader.Current.GetMonitor("M");
        Assert.Equal(WallpaperLayout.Grid2x2, monitor.Layout);
        Assert.Empty(monitor.GetTile(0).Folders);
        Assert.Equal([@"C:\B"], monitor.GetTile(1).Folders);
        Assert.Equal([@"C:\D"], monitor.GetTile(3).Folders);
    }

    [Fact]
    public async Task 一枚表示の表示方法を保存して再読み込みできる()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using (JsonSettingsService writer = CreateSut())
        {
            await writer.UpdateAsync(
                s => s
                    .WithMonitor(MonitorSettings.CreateDefault("FIT") with { SingleImageFit = ImageFit.Fit })
                    .WithMonitor(MonitorSettings.CreateDefault("WINDOWS")),
                ct);
        }

        using JsonSettingsService reader = CreateSut();
        await reader.LoadAsync(ct);

        Assert.Equal(ImageFit.Fit, reader.Current.GetMonitor("FIT").SingleImageFit);
        Assert.Null(reader.Current.GetMonitor("WINDOWS").SingleImageFit);
        Assert.Contains("\"singleImageFit\": \"Fit\"", await File.ReadAllTextAsync(_filePath, ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task 分割表示の収め方と間隔と色を保存して再読み込みできる()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using (JsonSettingsService writer = CreateSut())
        {
            await writer.UpdateAsync(
                s => s.WithMonitor(MonitorSettings.CreateDefault("M") with
                {
                    TileStyle = new TileStyle { Fit = ImageFit.Fit, Gap = 0, GapColor = 0xFFFFFF, EmptyColor = 0x808080 },
                }),
                ct);
        }

        using JsonSettingsService reader = CreateSut();
        await reader.LoadAsync(ct);

        MonitorSettings monitor = reader.Current.GetMonitor("M");
        Assert.Equal(new TileStyle { Fit = ImageFit.Fit, Gap = 0, GapColor = 0xFFFFFF, EmptyColor = 0x808080 }, monitor.TileStyle);
    }

    [Fact]
    public async Task 分割表示の見た目の設定が無いファイルは既定値で読み込む()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        await File.WriteAllTextAsync(_filePath, """{ "monitors": [ { "monitorId": "M", "layout": "Grid2x2" } ] }""", ct);

        using JsonSettingsService sut = CreateSut();
        await sut.LoadAsync(ct);

        // この設定を追加する前の設定ファイルでも、今までと同じ見た目（4 px・濃い灰色の間隔、黒の空きマス）になる
        TileStyle style = sut.Current.GetMonitor("M").TileStyle;
        Assert.Equal((ImageFit.Fill, 4, 0x202020, 0x000000), (style.Fit, style.Gap, style.GapColor, style.EmptyColor));
    }

    [Fact]
    public async Task スパンの設定とレイアウトを保存して再読み込みできる()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var span = new SpanSettings
        {
            IncludeSubfolders = false,
            SelectionMode = ImageSelectionMode.Sequential,
            Fit = ImageFit.Fit,
        };
        using (JsonSettingsService writer = CreateSut())
        {
            await writer.UpdateAsync(
                s => s.WithMonitor(MonitorSettings.CreateDefault("M") with { Layout = WallpaperLayout.Span }) with
                {
                    Span = span.AddFolder(@"C:\Panorama"),
                },
                ct);
        }

        using JsonSettingsService reader = CreateSut();
        await reader.LoadAsync(ct);

        Assert.Equal(WallpaperLayout.Span, reader.Current.GetMonitor("M").Layout);
        SpanSettings loaded = reader.Current.Span;
        Assert.Equal([@"C:\Panorama"], loaded.Folders);
        Assert.Equal((false, ImageSelectionMode.Sequential, ImageFit.Fit), (loaded.IncludeSubfolders, loaded.SelectionMode, loaded.Fit));
    }

    [Fact]
    public async Task スパンの設定が無いファイルは既定値で読み込む()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        await File.WriteAllTextAsync(_filePath, """{ "intervalMinutes": 30 }""", ct);

        using JsonSettingsService sut = CreateSut();
        await sut.LoadAsync(ct);

        Assert.Equal(new SpanSettings(), sut.Current.Span);
        Assert.True(sut.Current.Span.IncludeSubfolders);
    }

    [Fact]
    public async Task 自動切り替えを見合わせる条件を保存して読み込む()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using (JsonSettingsService writer = CreateSut())
        {
            await writer.UpdateAsync(
                s => s with { SkipConditions = new SkipConditions { WhenFullScreen = false, OnBattery = true } }, ct);
        }

        using JsonSettingsService reader = CreateSut();
        await reader.LoadAsync(ct);

        Assert.Equal(new SkipConditions { WhenFullScreen = false, OnBattery = true }, reader.Current.SkipConditions);
    }

    [Fact]
    public async Task 自動切り替えを見合わせる条件が無いファイルは既定値で読み込む()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        await File.WriteAllTextAsync(_filePath, """{ "intervalMinutes": 30 }""", ct);

        using JsonSettingsService sut = CreateSut();
        await sut.LoadAsync(ct);

        Assert.True(sut.Current.SkipConditions.WhenFullScreen);
        Assert.True(sut.Current.SkipConditions.OnBattery);
    }

    [Fact]
    public async Task 表示言語とテーマを保存して読み込み無いファイルはWindowsに合わせる()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using (JsonSettingsService writer = CreateSut())
        {
            await writer.UpdateAsync(s => s with { Language = AppLanguage.English, Theme = AppTheme.Dark }, ct);
        }

        string json = await File.ReadAllTextAsync(_filePath, ct);
        Assert.Contains("\"English\"", json, StringComparison.Ordinal);
        Assert.Contains("\"Dark\"", json, StringComparison.Ordinal);

        using (JsonSettingsService reader = CreateSut())
        {
            await reader.LoadAsync(ct);
            Assert.Equal(AppLanguage.English, reader.Current.Language);
            Assert.Equal(AppTheme.Dark, reader.Current.Theme);
        }

        await File.WriteAllTextAsync(_filePath, """{ "intervalMinutes": 30 }""", ct);
        using JsonSettingsService old = CreateSut();
        await old.LoadAsync(ct);
        Assert.Equal(AppLanguage.System, old.Current.Language);
        Assert.Equal(AppTheme.System, old.Current.Theme);
    }

    [Fact]
    public async Task 保存内容はキャメルケースで列挙型は文字列になる()
    {
        using JsonSettingsService sut = CreateSut();

        await sut.UpdateAsync(s => s.WithMonitor(MonitorSettings.CreateDefault("M")), TestContext.Current.CancellationToken);

        string json = await File.ReadAllTextAsync(_filePath, TestContext.Current.CancellationToken);
        Assert.Contains("\"intervalMinutes\"", json, StringComparison.Ordinal);
        Assert.Contains("\"Random\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"interval\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("usesTileFolders", json, StringComparison.Ordinal);
        Assert.DoesNotContain("hasFolderSettings", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 更新時にSettingsChangedが発生する()
    {
        using JsonSettingsService sut = CreateSut();
        AppSettings? received = null;
        sut.SettingsChanged += (_, s) => received = s;

        await sut.UpdateAsync(s => s.WithInterval(5), TestContext.Current.CancellationToken);

        Assert.Equal(5, received?.IntervalMinutes);
    }

    [Fact]
    public async Task 保存を続けても変更の知らせは保存した順に届き終わる()
    {
        using JsonSettingsService sut = CreateSut();
        using var releaseFirst = new ManualResetEventSlim();
        var finished = new ConcurrentQueue<int>();
        sut.SettingsChanged += (_, s) =>
        {
            // 起動して最初の知らせのように、1 回目だけ時間がかかる
            if (s.IntervalMinutes == 5)
            {
                releaseFirst.Wait(TimeSpan.FromSeconds(10));
            }

            finished.Enqueue(s.IntervalMinutes);
        };

        Task first = Task.Run(() => sut.UpdateAsync(s => s.WithInterval(5)), TestContext.Current.CancellationToken);
        while (sut.Current.IntervalMinutes != 5)
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }

        // 1 回目の知らせが終わる前に、2 回目の保存を始める。先に終わってしまうなら、その時間を与える
        Task second = Task.Run(() => sut.UpdateAsync(s => s.WithInterval(10)), TestContext.Current.CancellationToken);
        await Task.WhenAny(second, Task.Delay(300, TestContext.Current.CancellationToken));
        releaseFirst.Set();
        await Task.WhenAll(first, second);

        Assert.Equal([5, 10], finished);
        Assert.Equal(10, sut.Current.IntervalMinutes);
    }

    [Fact]
    public async Task 破損ファイルは退避して既定値で読み込む()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        await File.WriteAllTextAsync(_filePath, "{ not json", TestContext.Current.CancellationToken);
        using JsonSettingsService sut = CreateSut();

        await sut.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(AppSettings.DefaultIntervalMinutes, sut.Current.IntervalMinutes);
        Assert.False(File.Exists(_filePath));
        string backup = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(_filePath)!, "*.corrupt"));
        Assert.Equal($"設定ファイルが壊れていたため、既定の設定で起動しました。壊れたファイルは次の場所に退避しました: {backup}", sut.LoadWarning);
    }

    [Fact]
    public async Task 正常に読み込めた場合は警告が無い()
    {
        await SaveIntervalAsync(90);
        using JsonSettingsService sut = CreateSut();

        await sut.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(90, sut.Current.IntervalMinutes);
        Assert.Null(sut.LoadWarning);
    }

    [Fact]
    public async Task 一時的にロックされていても再試行して読み込む()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await SaveIntervalAsync(90);
        using JsonSettingsService sut = CreateSut(readAttempts: 50, readRetryDelay: TimeSpan.FromMilliseconds(20));
        FileStream lockStream = LockExclusively();

        Task load = sut.LoadAsync(ct);
        await Task.Delay(100, ct);
        await lockStream.DisposeAsync();
        await load;

        Assert.Equal(90, sut.Current.IntervalMinutes);
        Assert.Null(sut.LoadWarning);
    }

    [Fact]
    public async Task 読み込めない場合は既定値で起動し元のファイルを退避してから保存する()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await SaveIntervalAsync(90);
        string original = await File.ReadAllTextAsync(_filePath, ct);
        using JsonSettingsService sut = CreateSut();

        using (LockExclusively())
        {
            await sut.LoadAsync(ct);
        }

        Assert.Equal(AppSettings.DefaultIntervalMinutes, sut.Current.IntervalMinutes);
        Assert.StartsWith("設定ファイルを読み込めなかったため、既定の設定で起動しました。", sut.LoadWarning, StringComparison.Ordinal);

        await sut.UpdateAsync(s => s.WithInterval(5), ct);

        string backup = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(_filePath)!, "*.unreadable"));
        Assert.Equal(original, await File.ReadAllTextAsync(backup, ct));
        Assert.Contains("\"intervalMinutes\": 5", await File.ReadAllTextAsync(_filePath, ct), StringComparison.Ordinal);

        // 退避は 1 回だけ（2 回目以降の保存では退避しない）
        await sut.UpdateAsync(s => s.WithInterval(6), ct);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(_filePath)!, "*.unreadable"));
    }

    [Fact]
    public async Task 元のファイルを退避できない間は保存せず設定も変えない()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await SaveIntervalAsync(90);
        string original = await File.ReadAllTextAsync(_filePath, ct);
        using JsonSettingsService sut = CreateSut();

        using (LockExclusively())
        {
            await sut.LoadAsync(ct);
            await Assert.ThrowsAnyAsync<IOException>(() => sut.UpdateAsync(s => s.WithInterval(5), ct));
        }

        Assert.Equal(AppSettings.DefaultIntervalMinutes, sut.Current.IntervalMinutes);
        Assert.Equal(original, await File.ReadAllTextAsync(_filePath, ct));
    }

    [Fact]
    public async Task 破損ファイルを退避できない場合も起動し保存時に退避する()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        await File.WriteAllTextAsync(_filePath, "{ not json", ct);
        using JsonSettingsService sut = CreateSut();

        // 読み取りは許可するが、移動（削除）は許可しない
        using (new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await sut.LoadAsync(ct);
        }

        Assert.Equal(AppSettings.DefaultIntervalMinutes, sut.Current.IntervalMinutes);
        Assert.Equal(
            "設定ファイルが壊れていたため、既定の設定で起動しました。設定を変更すると、壊れたファイルを退避してから保存します。",
            sut.LoadWarning);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(_filePath)!, "*.corrupt"));

        await sut.UpdateAsync(s => s.WithInterval(5), ct);

        string backup = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(_filePath)!, "*.unreadable"));
        Assert.Equal("{ not json", await File.ReadAllTextAsync(backup, ct));
    }

    [Theory]
    [InlineData("""{ "intervalMinutes": -5 }""", AppSettings.MinIntervalMinutes)]
    [InlineData("""{ "intervalMinutes": 99999 }""", AppSettings.MaxIntervalMinutes)]
    [InlineData("""{ "monitors": [] }""", AppSettings.DefaultIntervalMinutes)] // 間隔が書かれていない
    public async Task 範囲外の間隔は範囲内に直し書かれていなければ既定値にする(string json, int expected)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        await File.WriteAllTextAsync(_filePath, json, TestContext.Current.CancellationToken);
        using JsonSettingsService sut = CreateSut();

        await sut.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expected, sut.Current.IntervalMinutes);
    }

    // ---- 設定の書き出し・読み込み ----

    [Fact]
    public async Task 書き出した設定を読み込むと今の設定をすべて置き換えて保存する()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string exportPath = Path.Combine(_temp.Path, "backup", "exported.json");
        Directory.CreateDirectory(Path.GetDirectoryName(exportPath)!);
        using (JsonSettingsService otherPc = CreateSut(filePath: Path.Combine(_temp.Path, "other-pc", "settings.json")))
        {
            await otherPc.UpdateAsync(
                s => s.WithInterval(90)
                    .WithMonitor(MonitorSettings.CreateDefault("MON-OTHER").AddFolder(@"D:\Pictures") with { DisplayName = "Other" })
                    .AddExcludedImage(@"D:\Pictures\hidden.jpg") with { Language = AppLanguage.English },
                ct);
            await otherPc.ExportAsync(exportPath, ct);
        }

        using JsonSettingsService sut = CreateSut();
        await sut.UpdateAsync(s => s.WithMonitor(MonitorSettings.CreateDefault("MON-MINE").AddFolder(@"C:\Mine")), ct);
        AppSettings? changed = null;
        sut.SettingsChanged += (_, s) => changed = s;

        AppSettings imported = await sut.ReadImportFileAsync(exportPath, ct);
        Assert.Null(changed); // 読んだだけでは今の設定を変えない

        await sut.ImportAsync(imported, ct);

        Assert.Same(sut.Current, changed);
        AssertImported(sut.Current);

        // 設定ファイルにも保存している
        using JsonSettingsService reader = CreateSut();
        await reader.LoadAsync(ct);
        AssertImported(reader.Current);

        static void AssertImported(AppSettings settings)
        {
            Assert.Equal(90, settings.IntervalMinutes);
            Assert.Equal(AppLanguage.English, settings.Language);
            Assert.Equal([@"D:\Pictures\hidden.jpg"], settings.ExcludedImages);
            MonitorSettings monitor = Assert.Single(settings.Monitors);
            Assert.Equal("MON-OTHER", monitor.MonitorId);
            Assert.Equal("Other", monitor.DisplayName);
            Assert.Equal([@"D:\Pictures"], monitor.Folders);
        }
    }

    [Fact]
    public async Task 設定を読み込んでもロック画面に壁紙を使うかは今の設定のままにする()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using JsonSettingsService sut = CreateSut();

        await sut.ImportAsync(new AppSettings { UseWallpaperForLockScreen = true, IntervalMinutes = 90 }, ct);
        Assert.False(sut.Current.UseWallpaperForLockScreen);
        Assert.Equal(90, sut.Current.IntervalMinutes);

        await sut.UpdateAsync(s => s with { UseWallpaperForLockScreen = true }, ct);
        await sut.ImportAsync(new AppSettings(), ct);
        Assert.True(sut.Current.UseWallpaperForLockScreen);
    }

    [Fact]
    public async Task 設定を読み込んでも壁紙を隠しているかは今の状態のままにする()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using JsonSettingsService sut = CreateSut();

        // 隠している間に書き出したファイルを読み込んでも、表示している壁紙を隠したことにしない
        await sut.ImportAsync(new AppSettings { IsWallpaperHidden = true, IntervalMinutes = 90 }, ct);
        Assert.False(sut.Current.IsWallpaperHidden);
        Assert.Equal(90, sut.Current.IntervalMinutes);

        await sut.UpdateAsync(s => s with { IsWallpaperHidden = true }, ct);
        await sut.ImportAsync(new AppSettings(), ct);
        Assert.True(sut.Current.IsWallpaperHidden);
    }

    [Fact]
    public async Task 書き出し先にファイルがあれば上書きする()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string exportPath = Path.Combine(_temp.Path, "exported.json");
        await File.WriteAllTextAsync(exportPath, "古い内容", ct);
        using JsonSettingsService sut = CreateSut();
        await sut.UpdateAsync(s => s.WithInterval(45), ct);

        await sut.ExportAsync(exportPath, ct);

        Assert.Contains("\"intervalMinutes\": 45", await File.ReadAllTextAsync(exportPath, ct), StringComparison.Ordinal);
        Assert.Equal([exportPath], Directory.GetFiles(_temp.Path, "exported.json*"));
    }

    [Fact]
    public async Task 書き出し先の隣にある同じ名前のtmpファイルは消さない()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string exportPath = Path.Combine(_temp.Path, "exported.json");
        await File.WriteAllTextAsync(exportPath + ".tmp", "利用者のファイル", ct);
        using JsonSettingsService sut = CreateSut();

        await sut.ExportAsync(exportPath, ct);

        Assert.True(File.Exists(exportPath));
        Assert.Equal("利用者のファイル", await File.ReadAllTextAsync(exportPath + ".tmp", ct));
    }

    [Fact]
    public async Task 書き出しに失敗したら一時ファイルを残さない()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;

        // 書き出し先と同じ名前のフォルダがあると、一時ファイルを置き換えられずに失敗する
        string exportPath = Path.Combine(_temp.Path, "exported.json");
        Directory.CreateDirectory(exportPath);
        using JsonSettingsService sut = CreateSut();

        await Assert.ThrowsAnyAsync<Exception>(() => sut.ExportAsync(exportPath, ct));

        Assert.Empty(Directory.GetFiles(_temp.Path, "exported.json*"));
    }

    [Theory]
    [InlineData("{ \"name\": \"other app\" }")]
    [InlineData("[1, 2, 3]")]
    [InlineData("null")]
    [InlineData("{ \"monitors\": 1 }")]
    [InlineData("{ \"monitors\": [], \"intervalMinutes\": \"abc\" }")]
    [InlineData("{ \"monitors\": [ ")]
    [InlineData("")]
    public async Task 設定ファイルでないファイルは読み込まず今の設定も変えない(string content)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string importPath = Path.Combine(_temp.Path, "not-settings.json");
        await File.WriteAllTextAsync(importPath, content, ct);
        using JsonSettingsService sut = CreateSut();
        await sut.UpdateAsync(s => s.WithInterval(45), ct);
        string saved = await File.ReadAllTextAsync(_filePath, ct);
        bool changed = false;
        sut.SettingsChanged += (_, _) => changed = true;

        await Assert.ThrowsAsync<InvalidDataException>(() => sut.ReadImportFileAsync(importPath, ct));

        Assert.False(changed);
        Assert.Equal(45, sut.Current.IntervalMinutes);
        Assert.Equal(saved, await File.ReadAllTextAsync(_filePath, ct));
    }

    private JsonSettingsService CreateSut(int readAttempts = 2, TimeSpan? readRetryDelay = null, string? filePath = null) => new(
        Options.Create(new SettingsStorageOptions
        {
            FilePath = filePath ?? _filePath,
            ReadAttempts = readAttempts,
            ReadRetryDelay = readRetryDelay ?? TimeSpan.Zero,
        }),
        NullLogger<JsonSettingsService>.Instance);

    private async Task SaveIntervalAsync(int minutes)
    {
        using JsonSettingsService writer = CreateSut();
        await writer.UpdateAsync(s => s.WithInterval(minutes), TestContext.Current.CancellationToken);
    }

    /// <summary>他のプロセスが排他的に開いている状態を再現する。</summary>
    private FileStream LockExclusively() => new(_filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
}
