using System.Windows;
using System.Windows.Automation.Peers;

namespace WallpaperChanger.UI.Views;

/// <summary>
/// 文字が変わったことを、スクリーン リーダー（ナレーターなど）に知らせる添付プロパティ。
/// </summary>
/// <remarks>
/// WPF は、AutomationProperties.LiveSetting を付けても、変わったことを自動では知らせない。
/// 知らせたい部品で、LiveSetting と一緒に、このプロパティを自分の文字にバインドして使う。
/// スクリーン リーダーは部品の文字を読むため、このプロパティは、文字が画面に出てから変わるようにする。
/// </remarks>
public static class LiveRegion
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(LiveRegion), new PropertyMetadata(null, OnTextChanged));

    public static string? GetText(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (string?)element.GetValue(TextProperty);
    }

    public static void SetText(DependencyObject element, string? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(TextProperty, value);
    }

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        // スクリーン リーダーなどが待っていなければ、何もしない
        if (d is UIElement element
            && !string.IsNullOrEmpty(e.NewValue as string)
            && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }
}
