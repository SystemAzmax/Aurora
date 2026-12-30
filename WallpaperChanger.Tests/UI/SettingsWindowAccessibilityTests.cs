using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Extensions.Logging.Abstractions;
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
    public Task 切り替えの進み具合とそのあとに戻る前の結果は知らせない() => RunAsync((root, viewModel) =>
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
    public Task 切り替え中に出た結果は画面に出てから知らせる() => RunAsync((root, viewModel) =>
    {
        TextBlock status = GetStatus(root);
        List<string?> notified = RecordNotifications(status);

        // 切り替え中は画面に進み具合が出ているため、ここで知らせると、進み具合のほうが読まれる
        viewModel.ChangeProgressText = "1 台目";
        viewModel.StatusMessage = "切り替え中の結果";
        Assert.Equal("1 台目", status.Text);
        Assert.Empty(notified);

        viewModel.ChangeProgressText = null;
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
    public Task 切り替え間隔を範囲外の値にするたびに知らせる() => RunAsync((root, viewModel) =>
    {
        TextBlock error = GetLiveTexts(root)[0];
        List<string?> notified = RecordNotifications(error);

        viewModel.IntervalValue = 0;
        Assert.Equal([Strings.IntervalOutOfRange], notified);

        // 直した値も範囲外（25 時間）
        viewModel.IntervalValue = 1500;
        Assert.Equal([Strings.IntervalOutOfRange, Strings.IntervalOutOfRange], notified);

        // 範囲内に直したら、エラーを消すだけで知らせない
        viewModel.IntervalValue = 30;
        Assert.Equal(string.Empty, error.Text);
        Assert.Equal(2, notified.Count);
    });

    /// <summary>変わったことを知らせる文字。画面の上から、切り替え間隔のエラーと、画面下部の操作の結果。</summary>
    private static TextBlock[] GetLiveTexts(FrameworkElement root)
    {
        TextBlock[] texts = [.. FindLogicalDescendants(root).OfType<TextBlock>()
            .Where(t => AutomationProperties.GetLiveSetting(t) == AutomationLiveSetting.Polite)];
        Assert.Equal(2, texts.Length);
        return texts;
    }

    /// <summary>画面下部の、操作の結果とエラーを出す文字。</summary>
    private static TextBlock GetStatus(FrameworkElement root) => GetLiveTexts(root)[1];

    /// <summary>
    /// スクリーン リーダーに知らせる文字の変化を記録する。知らせる時点で、画面に同じ文字が出ていることも確かめる。
    /// 空の文字は知らせないため、記録しない。
    /// </summary>
    private static List<string?> RecordNotifications(TextBlock element)
    {
        var notified = new List<string?>();
        DependencyPropertyDescriptor.FromProperty(LiveRegion.TextProperty, typeof(TextBlock)).AddValueChanged(element, (_, _) =>
        {
            if (LiveRegion.GetText(element) is { Length: > 0 } text)
            {
                Assert.Equal(element.Text, text);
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

    internal static SettingsViewModel CreateSettingsViewModel(IWallpaperRotationService? rotation = null)
    {
        var monitors = Substitute.For<IMonitorService>();
        monitors.GetMonitorsAsync(Arg.Any<CancellationToken>()).Returns([Left, Primary]);
        var scheduler = Substitute.For<IWallpaperScheduler>();
        scheduler.Interval.Returns(TimeSpan.FromMinutes(30));
        var settings = new InMemorySettingsService(new AppSettings()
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
            NullLogger<SettingsViewModel>.Instance);
    }
}
