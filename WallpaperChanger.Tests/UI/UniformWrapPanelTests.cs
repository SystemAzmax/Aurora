using System.Windows;
using System.Windows.Controls;
using WallpaperChanger.Tests.Fakes;
using WallpaperChanger.UI.Views;

namespace WallpaperChanger.Tests.UI;

/// <summary>
/// <see cref="UniformWrapPanel"/> の、列の数と子の位置を確かめる。子は一番大きいものが 50 × 20。
/// </summary>
public sealed class UniformWrapPanelTests
{
    [Theory]
    [InlineData(double.PositiveInfinity, 8, 3)] // 幅の決まりが無ければ、上限まで並べる
    [InlineData(166, 8, 3)] // ちょうど収まる幅（50 × 3 + 8 × 2）
    [InlineData(165, 8, 2)]
    [InlineData(107, 8, 1)]
    [InlineData(30, 8, 1)] // 1 つも収まらない幅
    [InlineData(0, 8, 1)]
    [InlineData(150, 0, 3)]
    [InlineData(149, 0, 2)]
    public Task 幅に収まるだけの列に並べる(double width, double spacing, int columns) => RunAsync(() =>
    {
        // 割り切れない個数
        UniformWrapPanel panel = CreatePanel(spacing, 5);

        Layout(panel, width);

        double cellWidth = Math.Min(50, width);
        int rows = (5 + columns - 1) / columns;
        Assert.Equal(new Size((columns * cellWidth) + ((columns - 1) * spacing), (rows * 20) + ((rows - 1) * spacing)), panel.DesiredSize);
        Assert.Equal(
            Enumerable.Range(0, 5).Select(i => new Rect(i % columns * (cellWidth + spacing), i / columns * (20 + spacing), cellWidth, 20)),
            panel.Children.Cast<FrameworkElement>().Select(System.Windows.Controls.Primitives.LayoutInformation.GetLayoutSlot));
    });

    [Fact]
    public Task 間隔も幅も0なら例外にせず大きさを0にする() => RunAsync(() =>
    {
        UniformWrapPanel panel = CreatePanel(spacing: 0, count: 5);

        Layout(panel, 0);

        Assert.Equal(0, panel.DesiredSize.Width);
    });

    [Fact]
    public Task 表示しない子は詰めて場所だけ取る子は空けておく() => RunAsync(() =>
    {
        UniformWrapPanel panel = CreatePanel(spacing: 8, count: 4);
        panel.Children[0].Visibility = Visibility.Collapsed;
        panel.Children[1].Visibility = Visibility.Hidden;

        Layout(panel, 200);

        Assert.Equal(new Size(166, 20), panel.DesiredSize);
        Assert.Equal(58, System.Windows.Controls.Primitives.LayoutInformation.GetLayoutSlot((FrameworkElement)panel.Children[2]).X);
    });

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public Task 表示する子が無ければ大きさを0にする(int collapsedCount) => RunAsync(() =>
    {
        UniformWrapPanel panel = CreatePanel(spacing: 8, collapsedCount);
        foreach (UIElement child in panel.Children)
        {
            child.Visibility = Visibility.Collapsed;
        }

        Layout(panel, 200);

        Assert.Equal(default, panel.DesiredSize);
    });

    [Fact]
    public Task 幅が変わると列の数を変えて並べ直す() => RunAsync(() =>
    {
        UniformWrapPanel panel = CreatePanel(spacing: 8, count: 3);

        Layout(panel, 200);
        Assert.Equal(new Size(166, 20), panel.DesiredSize);

        Layout(panel, 120);
        Assert.Equal(new Size(108, 48), panel.DesiredSize);
    });

    private static UniformWrapPanel CreatePanel(double spacing, int count)
    {
        var panel = new UniformWrapPanel { MaxColumns = 3, Spacing = spacing };
        for (int i = 0; i < count; i++)
        {
            // 最後の子だけを大きくして、ほかの子も同じ大きさの場所になることを確かめる
            panel.Children.Add(new Border { Width = i == count - 1 ? 50 : 30, Height = i == count - 1 ? 20 : 10 });
        }

        return panel;
    }

    private static void Layout(UniformWrapPanel panel, double width)
    {
        panel.Measure(new Size(width, double.PositiveInfinity));
        panel.Arrange(new Rect(panel.DesiredSize));
    }

    private static Task RunAsync(Action verify) => WpfTestApplication.RunAsync(() =>
    {
        verify();
        return Task.CompletedTask;
    });
}
