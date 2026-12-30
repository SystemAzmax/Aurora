using System.Globalization;
using System.Windows.Data;

namespace WallpaperChanger.UI.Converters;

/// <summary>
/// メッセージ（1 つ目の値）を、画面に出ている文字（2 つ目の値）と同じになったときだけ渡す。違う間は、前に渡した値のままにする。
/// メッセージが消えたら空の文字を渡し、次のメッセージが前と同じ文でも、変わったことが分かるようにする。
/// </summary>
/// <remarks>
/// ステータスの行は、壁紙の切り替え中だけ進み具合を表示し、終わると前のメッセージに戻る。
/// 画面の文字をそのままスクリーン リーダーに知らせると、戻ったときに、前のメッセージがもう一度知らされる。
/// 反対に、メッセージが変わったときに知らせると、切り替え中は、画面に出ている進み具合のほうが読まれる。
/// </remarks>
public sealed class DisplayedMessageConverter : IMultiValueConverter
{
    public object? Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture) =>
        values switch
        {
            [null or "", _] => string.Empty,
            [string message, string displayed] when message == displayed => message,
            _ => Binding.DoNothing,
        };

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
