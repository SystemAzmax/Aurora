using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using WallpaperChanger.Core.Interfaces;
using WallpaperChanger.Core.Models;
using WallpaperChanger.Tests.Fakes;
using WallpaperChanger.UI.Resources;
using WallpaperChanger.UI.Services;
using WallpaperChanger.UI.ViewModels;
using WallpaperChanger.UI.Views;

namespace WallpaperChanger.Tests.UI;

/// <summary>
/// 設定画面の部品と一覧の項目に、スクリーン リーダーが読み上げる名前があることを確かめる。
/// 画面の中身だけを組み立て、ウィンドウは表示しない。
/// </summary>
public sealed class SettingsWindowAccessibilityTests
{
    private static readonly MonitorInfo Left = new("MON-L", 1, "Left", new MonitorBounds(-1920, 0, 0, 1080), 1920, 1080);
    private static readonly MonitorInfo Primary = new("MON-P", 0, "Primary", new MonitorBounds(0, 0, 2560, 1440), 2560, 1440);

    /// <summary>打ち終わるのを待つ時間などを進める時計。UI スレッドだけで使う。</summary>
    private static readonly FakeTimeProvider Time = new();

    [Fact]
    public Task 操作できる部品にはすべて名前がある() => RunAsync((root, _) =>
    {
        Control[] controls = [.. FindLogicalDescendants(root).OfType<Control>()
            .Where(c => c is ButtonBase or RangeBase or TextBoxBase or Selector)];

        // 部品を探せていることの確認（1 つも無いと、下の確認が常に成功してしまう）
        Assert.Equal(16, controls.Count(c => c is CheckBox or RadioButton && c is ContentControl { Content: Panel }));
        Assert.Equal(7, controls.Count(c => c is ComboBox));
        Assert.Equal(4, controls.Count(c => c is ListBox));
        Assert.Contains(controls, c => c is Slider);
        Assert.Contains(controls, c => c is TextBox);
        Assert.All(controls, c => AssertReadable(GetName(c), $"{c.GetType().Name} ({c.DataContext})"));
    });

    [Fact]
    public Task 見出しと説明を並べた部品は見出しを名前にして説明も読み上げる() => RunAsync((root, _) =>
    {
        ContentControl[] controls = [.. FindLogicalDescendants(root).OfType<ContentControl>()
            .Where(c => c is CheckBox or RadioButton && c.Content is Panel)];

        Assert.All(controls, c =>
        {
            string[] texts = [.. FindLogicalDescendants(c).OfType<TextBlock>().Select(t => t.Text)];
            Assert.Equal(texts, new[] { GetName(c), AutomationProperties.GetHelpText(c) });
        });
    });

    [Fact]
    public Task 一覧と選択肢の項目は表示している文字を名前にする() => RunAsync((root, viewModel) =>
    {
        Assert.Equal($"1. Left, {Left.ResolutionText}", GetItemName(viewModel.Monitors[0]));
        Assert.Equal($"2. Primary, {viewModel.Monitors[1].Details}", GetItemName(viewModel.Monitors[1]));
        Assert.Equal($"{Strings.QuadrantBottomRight}, Tile", GetItemName(viewModel.Tiles[3]));

        ComboBox[] comboBoxes = [.. FindLogicalDescendants(root).OfType<ComboBox>()];
        Assert.All(comboBoxes, c =>
        {
            Assert.NotEmpty(c.Items);
            Assert.All(c.Items.Cast<object>(), item =>
            {
                string path = string.IsNullOrEmpty(c.DisplayMemberPath) ? "DisplayName" : c.DisplayMemberPath;
                Assert.Equal(item.GetType().GetProperty(path)!.GetValue(item), GetItemName(item));
            });
        });
    });

    [Fact]
    public Task 切り替えの進み具合と前の結果に戻ったことは知らせない() => RunAsync((root, viewModel) =>
    {
        TextBlock status = GetStatus(root);
        List<string?> notified = RecordNotifications(status);

        viewModel.StatusMessage = "前の結果";
        Assert.Equal(["前の結果"], notified);

        viewModel.ChangeProgressText = "1 台目";
        viewModel.ChangeProgressText = "2 台目";
        Assert.Equal("2 台目", status.Text);
        viewModel.ChangeProgressText = null;
        Assert.Equal("前の結果", status.Text);
        Assert.Equal(["前の結果"], notified);

        viewModel.StatusMessage = "新しい結果";
        Assert.Equal(["前の結果", "新しい結果"], notified);
    });

    [Fact]
    public Task 切り替え中に出た結果は進み具合ではなく結果の文を知らせる() => RunAsync((root, viewModel) =>
    {
        TextBlock status = GetStatus(root);
        List<string?> notified = RecordNotifications(status);

        // 画面には進み具合が出ていても、知らせるのは結果の文
        viewModel.ChangeProgressText = "1 台目";
        viewModel.StatusMessage = "切り替え中の結果";
        Assert.Equal("1 台目", status.Text);
        Assert.Equal(["切り替え中の結果"], notified);

        viewModel.ChangeProgressText = null;
        Assert.Equal("切り替え中の結果", status.Text);
        Assert.Equal(["切り替え中の結果"], notified);
    });

    [Theory]
    [InlineData(WallpaperChangeStatus.Changed)]
    [InlineData(WallpaperChangeStatus.NoImages)]
    public Task 同じ切り替えを続けて同じ結果になっても毎回知らせる(WallpaperChangeStatus result)
    {
        var rotation = Substitute.For<IWallpaperRotationService>();
        rotation.NextAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(_ => ChangeAsync());
        return RunAsync(async (root, viewModel) =>
        {
            List<string?> notified = RecordNotifications(GetStatus(root));

            await viewModel.ChangeSelectedMonitorNowCommand.ExecuteAsync(null);
            string? message = viewModel.StatusMessage;
            Assert.False(string.IsNullOrEmpty(message));
            Assert.Equal([message], notified);

            await viewModel.ChangeSelectedMonitorNowCommand.ExecuteAsync(null);
            Assert.Equal([message, message], notified);
        }, rotation);

        // 実際の切り替えと同じく、進み具合を出してから結果を返す
        async Task<WallpaperChangeResult> ChangeAsync()
        {
            await Task.Yield();
            rotation.ProgressChanged += Raise.EventWith(new WallpaperChangeProgressEventArgs(0, 1, Primary));
            rotation.ProgressChanged += Raise.EventWith(new WallpaperChangeProgressEventArgs(1, 1, null));
            return new WallpaperChangeResult([new MonitorChangeResult(Primary, result)]);
        }
    }

    [Fact]
    public Task 進み具合の出ない操作を続けても毎回知らせる() => RunAsync(async (root, viewModel) =>
    {
        List<string?> notified = RecordNotifications(GetStatus(root));

        await viewModel.RefreshMonitorsCommand.ExecuteAsync(null);
        await viewModel.RefreshMonitorsCommand.ExecuteAsync(null);

        string message = Localizer.Format(Strings.MonitorsDetectedFormat, 2);
        Assert.Equal([message, message], notified);
    });

    [Fact]
    public Task 切り替え間隔に正しくない値を入れるたびに知らせる() => RunAsync(async (root, _) =>
    {
        TextBlock error = GetIntervalError(root);
        List<string?> notified = RecordNotifications(error);

        // 範囲外の値、別の範囲外の値（25 時間）、小数、文字、空の順に直しても、毎回知らせる
        string[] invalid = ["0", "1500", "1.5", "abc", ""];
        for (int i = 0; i < invalid.Length; i++)
        {
            await EnterIntervalAsync(root, invalid[i]);
            Assert.Equal(Strings.IntervalOutOfRange, error.Text);
            Assert.Equal(Enumerable.Repeat(Strings.IntervalOutOfRange, i + 1), notified);
        }

        // 正しい値に直したら、エラーを消すだけで知らせない
        await EnterIntervalAsync(root, "30");
        Assert.Equal(string.Empty, error.Text);
        Assert.Equal(invalid.Length, notified.Count);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task 切り替え間隔のエラーは見える位置まで画面を動かして出す(bool isSplit) => RunAsync(async (root, viewModel) =>
    {
        viewModel.IsSingleImageLayout = !isSplit;
        await WpfTestApplication.FlushAsync();
        TextBlock error = GetIntervalError(root);
        TextBox input = GetIntervalInput(root);
        ScrollViewer scrollViewer = FindLogicalAncestors(error).OfType<ScrollViewer>().First();

        // Tab キーで上から移ってきたときと同じく、入力欄が見える範囲の一番下に来るようにする
        input.BringIntoView();
        await WpfTestApplication.FlushAsync();
        double before = scrollViewer.VerticalOffset;
        Assert.InRange(before, 1, double.MaxValue);

        await EnterIntervalAsync(root, "1.5");

        Assert.True(scrollViewer.VerticalOffset > before);
        AssertInView(error);
        AssertInView(input);

        // 正しい値に直しても、画面は動かさない
        double shown = scrollViewer.VerticalOffset;
        await EnterIntervalAsync(root, "45");
        Assert.Equal(shown, scrollViewer.VerticalOffset);

        void AssertInView(FrameworkElement element)
        {
            Rect bounds = element.TransformToAncestor(scrollViewer).TransformBounds(new Rect(element.RenderSize));
            Assert.InRange(bounds.Top, 0, scrollViewer.ActualHeight);
            Assert.InRange(bounds.Bottom, bounds.Top + 1, scrollViewer.ActualHeight);
        }
    });

    [Fact]
    public Task 続けて打ったり動かしたりしている間は保存せず止まってから一度だけ保存する() => WpfTestApplication.RunAsync(async () =>
    {
        var settings = new InMemorySettingsService();
        using SettingsViewModel viewModel = CreateSettingsViewModel(settings: settings);
        SettingsWindow window = SettingsWindowService.CreateWindow(viewModel);
        await viewModel.InitializeCommand.ExecuteAsync(null);
        await WpfTestApplication.FlushAsync();

        // 次の入力でやめた前の待ちの続きは、あとから UI スレッドで動く。そのときに、待っている新しい入力を反映しない
        foreach ((string interval, int gap) in ((string, int)[])[("4", 10), ("", 15), ("45", 20)])
        {
            GetIntervalInput(window).Text = interval;
            FindLogicalDescendants(window).OfType<Slider>().Single().Value = gap;
            await WpfTestApplication.FlushAsync();
            Assert.Equal(0, settings.UpdateCount);
            Assert.False(viewModel.HasIntervalError);
        }

        Time.Advance(SettingsViewModel.IntervalInputDelay);
        await WpfTestApplication.FlushAsync();
        Assert.Equal(45, settings.Current.IntervalMinutes);
        Assert.Equal(20, settings.Current.GetMonitor(viewModel.SelectedMonitor!.Id).TileStyle.Gap);
        Assert.Equal(2, settings.UpdateCount);
        window.Close();
    });

    [Fact]
    public Task 打った直後に画面を閉じても切り替え間隔とマスの間隔を保存する() => WpfTestApplication.RunAsync(async () =>
    {
        var settings = new InMemorySettingsService();
        using SettingsViewModel viewModel = CreateSettingsViewModel(settings: settings);
        SettingsWindow window = SettingsWindowService.CreateWindow(viewModel);
        await viewModel.InitializeCommand.ExecuteAsync(null);
        await WpfTestApplication.FlushAsync();

        GetIntervalInput(window).Text = "45";
        FindLogicalDescendants(window).OfType<Slider>().Single().Value = 20;
        Assert.Equal(0, settings.UpdateCount);
        window.Close();

        Assert.Equal(45, settings.Current.IntervalMinutes);
        Assert.Equal(20, settings.Current.GetMonitor(viewModel.SelectedMonitor!.Id).TileStyle.Gap);
        Assert.Equal(2, settings.UpdateCount);
    });

    /// <summary>切り替え間隔のエラーを出す文字。</summary>
    private static TextBlock GetIntervalError(FrameworkElement root) => GetLiveText(root, "IntervalError");

    /// <summary>画面下部の、操作の結果とエラーを出す文字。</summary>
    private static TextBlock GetStatus(FrameworkElement root) => GetLiveText(root, "OperationStatus");

    private static TextBlock GetLiveText(FrameworkElement root, string automationId) =>
        FindLogicalDescendants(root).OfType<TextBlock>().Single(t => AutomationProperties.GetAutomationId(t) == automationId);

    private static TextBox GetIntervalInput(FrameworkElement root) =>
        FindLogicalDescendants(root).OfType<TextBox>().Single(t => AutomationProperties.GetName(t) == Strings.Interval);

    /// <summary>切り替え間隔の入力欄に打ち、打ち終わったとみなす時間まで進める。</summary>
    private static async Task EnterIntervalAsync(FrameworkElement root, string text)
    {
        GetIntervalInput(root).Text = text;
        Time.Advance(SettingsViewModel.IntervalInputDelay);
        await WpfTestApplication.FlushAsync();
    }

    /// <summary>スクリーン リーダーに知らせる文を記録する。空の文は知らせないため、記録しない。</summary>
    private static List<string?> RecordNotifications(TextBlock element)
    {
        var notified = new List<string?>();
        DependencyPropertyDescriptor.FromProperty(LiveRegion.TextProperty, typeof(TextBlock)).AddValueChanged(element, (_, _) =>
        {
            if (LiveRegion.GetText(element) is { Length: > 0 } text)
            {
                notified.Add(text);
            }
        });
        return notified;
    }

    private static void AssertReadable(string name, string control)
    {
        Assert.False(string.IsNullOrWhiteSpace(name), $"名前がありません: {control}");
        Assert.DoesNotContain("WallpaperChanger.", name, StringComparison.Ordinal);
        Assert.DoesNotContain("{", name, StringComparison.Ordinal);
    }

    private static string GetName(UIElement element) => UIElementAutomationPeer.CreatePeerForElement(element).GetName();

    private static string GetItemName(object item) => GetName(new ListBoxItem { Content = item });

    private static IEnumerable<DependencyObject> FindLogicalDescendants(DependencyObject parent)
    {
        foreach (DependencyObject child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            yield return child;
            foreach (DependencyObject descendant in FindLogicalDescendants(child))
            {
                yield return descendant;
            }
        }
    }

    private static IEnumerable<DependencyObject> FindLogicalAncestors(DependencyObject element)
    {
        for (DependencyObject? parent = LogicalTreeHelper.GetParent(element); parent is not null; parent = LogicalTreeHelper.GetParent(parent))
        {
            yield return parent;
        }
    }

    private static Task RunAsync(Action<FrameworkElement, SettingsViewModel> verify) => RunAsync((root, viewModel) =>
    {
        verify(root, viewModel);
        return Task.CompletedTask;
    });

    private static Task RunAsync(
        Func<FrameworkElement, SettingsViewModel, Task> verify, IWallpaperRotationService? rotation = null) => WpfTestApplication.RunAsync(async () =>
    {
        using SettingsViewModel viewModel = CreateSettingsViewModel(rotation);
        var window = new SettingsWindow();
        window.InitializeComponent();
        var root = (FrameworkElement)window.Content;
        window.Content = null; // ウィンドウを表示せずにレイアウトさせるため、中身だけを使う
        root.DataContext = viewModel;
        await viewModel.InitializeCommand.ExecuteAsync(null);
        viewModel.SelectedMonitor = viewModel.Monitors[1];
        root.Measure(new Size(1000, 700));
        root.Arrange(new Rect(0, 0, 1000, 700));
        await WpfTestApplication.FlushAsync();
        await verify(root, viewModel);
    });

    internal static SettingsViewModel CreateSettingsViewModel(
        IWallpaperRotationService? rotation = null, InMemorySettingsService? settings = null)
    {
        var monitors = Substitute.For<IMonitorService>();
        monitors.GetMonitorsAsync(Arg.Any<CancellationToken>()).Returns([Left, Primary]);
        var scheduler = Substitute.For<IWallpaperScheduler>();
        scheduler.Interval.Returns(TimeSpan.FromMinutes(30));
        settings ??= new InMemorySettingsService(new AppSettings()
            .WithMonitor(MonitorSettings.CreateDefault("MON-P").AddFolder(@"C:\Wallpapers").AddTileFolder(3, @"C:\Tile") with
            {
                Layout = WallpaperLayout.Grid2x2,
            })
            .WithMonitor(MonitorSettings.CreateDefault("MON-OLD").AddFolder(@"C:\Old") with { DisplayName = "Old" }));
        var logDirectory = Substitute.For<ILogDirectoryProvider>();
        logDirectory.LogDirectory.Returns(@"C:\Logs");
        var lockScreen = Substitute.For<ILockScreenService>();
        lockScreen.IsSupported.Returns(true);

        return new SettingsViewModel(
            monitors,
            settings,
            Substitute.For<IWallpaperService>(),
            rotation ?? Substitute.For<IWallpaperRotationService>(),
            scheduler,
            Substitute.For<IFolderPickerService>(),
            Substitute.For<IImagePreviewLoader>(),
            Substitute.For<IMonitorIdentifierService>(),
            Substitute.For<IStartupRegistrationService>(),
            Substitute.For<IMonitorConfigurationWatcher>(),
            logDirectory,
            Substitute.For<IFolderLauncher>(),
            Substitute.For<IMessageDialogService>(),
            Substitute.For<ISettingsFileDialogService>(),
            Substitute.For<IMonitorSettingsInheritor>(),
            Substitute.For<IAppearanceService>(),
            lockScreen,
            new InlineUiDispatcher(),
            Time,
            NullLogger<SettingsViewModel>.Instance);
    }
}
