using System.Windows;
using System.Windows.Controls;

namespace WallpaperChanger.UI.Views;

/// <summary>
/// 子をすべて、一番大きい子と同じ大きさにして左から並べるパネル。
/// 幅が足りなければ、子を縮めずに列の数を減らして次の段に送る。
/// </summary>
/// <remarks>
/// UniformGrid は幅が足りないと列の数を変えずに子を縮め、ボタンの文字が切れる。WrapPanel は子の幅をそろえない。
/// 言語や画面の幅が変わっても文字が切れないよう、両方の性質を持たせた。
/// </remarks>
public sealed class UniformWrapPanel : Panel
{
    /// <summary>列の数の上限。</summary>
    public static readonly DependencyProperty MaxColumnsProperty = DependencyProperty.Register(
        nameof(MaxColumns), typeof(int), typeof(UniformWrapPanel),
        new FrameworkPropertyMetadata(int.MaxValue, FrameworkPropertyMetadataOptions.AffectsMeasure),
        value => (int)value >= 1);

    /// <summary>子と子の間隔（横と縦で同じ）。端には付けない。</summary>
    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(
        nameof(Spacing), typeof(double), typeof(UniformWrapPanel),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsMeasure),
        value => (double)value is >= 0 and < double.PositiveInfinity);

    // 大きさを決めたときの値を、並べるときにも使う（計算し直すと、小数の誤差で列の数が変わることがあるため）
    private Size _cell;
    private int _columns = 1;

    public int MaxColumns
    {
        get => (int)GetValue(MaxColumnsProperty);
        set => SetValue(MaxColumnsProperty, value);
    }

    public double Spacing
    {
        get => (double)GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        UIElement[] children = VisibleChildren();
        if (children.Length == 0)
        {
            return default;
        }

        // 1 列でも収まらない幅のときだけ、その幅に縮める
        var constraint = new Size(availableSize.Width, double.PositiveInfinity);
        foreach (UIElement child in children)
        {
            child.Measure(constraint);
        }

        _cell = new Size(children.Max(c => c.DesiredSize.Width), children.Max(c => c.DesiredSize.Height));
        int maxColumns = Math.Min(MaxColumns, children.Length);
        double pitch = _cell.Width + Spacing;
        _columns = pitch > 0
            ? (int)Math.Clamp(Math.Floor((availableSize.Width + Spacing) / pitch), 1, maxColumns)
            : maxColumns; // 子の幅も間隔も 0 のとき。0 で割ると列の数が決まらない

        int rows = (children.Length + _columns - 1) / _columns;
        return new Size(
            (_columns * _cell.Width) + ((_columns - 1) * Spacing),
            (rows * _cell.Height) + ((rows - 1) * Spacing));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        UIElement[] children = VisibleChildren();
        for (int i = 0; i < children.Length; i++)
        {
            children[i].Arrange(new Rect(
                new Point((i % _columns) * (_cell.Width + Spacing), (i / _columns) * (_cell.Height + Spacing)),
                _cell));
        }

        return finalSize;
    }

    private UIElement[] VisibleChildren() =>
        [.. InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed)];
}
