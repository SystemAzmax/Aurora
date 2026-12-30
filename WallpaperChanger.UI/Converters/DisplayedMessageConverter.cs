using System.Globalization;
using System.Windows.Data;

namespace WallpaperChanger.UI.Converters;

/// <summary>
/// メッセージ（1 つ目の値）を、画面に出ている文字（2 つ目の値）と同じになったときだけ渡す。違う間は、前に渡した値のままにする。
/// </summary>
/// <remarks>
/// ステータスの行は、壁紙の切り替え中だけ進み具合を表示し、終わると前のメッセージに戻る。
/// 画面の文字をそのままスクリーン リーダーに知らせると、戻ったときに、前のメッセージがもう一度知らされる。
/// 反対に、メッセージが変わったときに知らせると、切り替え中は、画面に出ている進み具合のほうが読まれる。
/// </remarks>
public sealed class DisplayedMessageConverter : IMultiValueConverter
{
    public object? Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture) =>
        values is [string message, string displayed] && message == displayed ? message : Binding.DoNothing;

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
