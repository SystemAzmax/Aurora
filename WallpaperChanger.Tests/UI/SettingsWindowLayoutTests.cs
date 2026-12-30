using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using WallpaperChanger.Tests.Fakes;
using WallpaperChanger.UI.Resources;
using WallpaperChanger.UI.ViewModels;
using WallpaperChanger.UI.Views;

namespace WallpaperChanger.Tests.UI;

/// <summary>
/// 「アプリの情報」のボタンが、画面の幅、言語、文字の大きさが変わっても、文字が切れずに同じ幅で並ぶことを確かめる。
/// 画面の中身だけを組み立て、ウィンドウは表示しない。
/// </summary>
public sealed class SettingsWindowLayoutTests
{
    /// <summary>ウィンドウの左右の枠の幅の合計。中身の幅は、ウィンドウの幅からこの分だけ狭くなる。</summary>
    private const double WindowFrameWidth = 16;

    /// <summary>Windows の「テキストのサイズ」が 100% のときの、画面の文字の大きさ。</summary>
    private const double NormalFontSize = 14;

    /// <summary>ボタンの文言のリソースの名前。画面に並べる順。</summary>
    private static readonly string[] ButtonTexts =
    [
        nameof(Strings.About), nameof(Strings.ThirdPartyNotices), nameof(Strings.UserGuide),
        nameof(Strings.ReleaseNotes), nameof(Strings.MoreApps), nameof(Strings.RateApp),
    ];

    [Theory]
    [InlineData("ja-JP", false, 1.0, 3)]
    [InlineData("ja-JP", true, 1.0, 2)]
    [InlineData("en-US", false, 1.0, 3)]
    [InlineData("en-US", true, 1.0, 2)]
    [InlineData("ja-JP", true, 2.25, 1)] // 「テキストのサイズ」の上限
    [InlineData("en-US", true, 2.25, 1)]
    public Task アプリの情報のボタンは画面の幅と言語と文字の大きさが変わっても切れずに同じ幅で並ぶ(
        string cultureName, bool isSmallest, double textScale, int expectedColumns) => WpfTestApplication.RunAsync(async () =>
    {
        using SettingsViewModel viewModel = SettingsWindowAccessibilityTests.CreateSettingsViewModel();
        var window = new SettingsWindow();
        window.InitializeComponent();
        var root = (FrameworkElement)window.Content;
        window.Content = null; // ウィンドウを表示せずにレイアウトさせるため、中身だけを使う
        root.DataContext = viewModel;
        // 文字の大きさは、テストを流す PC の「テキストのサイズ」の設定で変わる。並ぶ列の数も変わるため、決めた大きさにする
        TextElement.SetFontSize(root, NormalFontSize * textScale);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        // 表示言語はほかのテストと共有しているため変えず、ボタンの文言だけをその言語のものにする
        Button[] buttons = [.. ButtonTexts.Select(name => FindButton(root, Strings.ResourceManager.GetString(name, Strings.Culture)!))];
        foreach ((Button button, string name) in buttons.Zip(ButtonTexts))
        {
            button.Content = Strings.ResourceManager.GetString(name, CultureInfo.GetCultureInfo(cultureName));
        }

        var size = isSmallest
            ? new Size(window.MinWidth - WindowFrameWidth, window.MinHeight)
            : new Size(window.Width - WindowFrameWidth, window.Height);
        root.Measure(size);
        root.Arrange(new Rect(size));
        await WpfTestApplication.FlushAsync();

        var panel = (FrameworkElement)buttons[0].Parent;
        var card = (FrameworkElement)panel.Parent;
        Rect[] bounds = [.. buttons.Select(b => b.TransformToAncestor(card).TransformBounds(new Rect(b.RenderSize)))];

        Assert.All(buttons, b => Assert.Equal(NormalFontSize * textScale, b.FontSize));
        int columns = bounds.Count(b => b.Top == bounds[0].Top);
        Assert.Equal(expectedColumns, columns);
        Assert.All(bounds, (b, i) =>
        {
            Assert.Equal(bounds[0].Width, b.Width, tolerance: 1.0); // 画素への丸めの差は許す
            Assert.Equal(bounds[i % columns].Left, b.Left);
            Assert.Equal(bounds[i / columns * columns].Top, b.Top);
            Assert.InRange(b.Right, 1, card.ActualWidth);
        });

        // 文言を収めるのに要る幅より、ボタンが狭くなっていないこと
        Assert.All(buttons, b =>
        {
            double actual = b.ActualWidth;
            b.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.True(actual >= b.DesiredSize.Width - 0.5, $"「{b.Content}」のボタンの幅 {actual} が、要る幅 {b.DesiredSize.Width} より狭い");
        });
    });

    private static Button FindButton(DependencyObject parent, string text) =>
        FindLogicalDescendants(parent).OfType<Button>().Single(b => text.Equals(b.Content));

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
}
