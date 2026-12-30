using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Threading;

namespace WallpaperChanger.UI.Views;

/// <summary>
/// 操作の結果やエラーが出たことを、スクリーン リーダー（ナレーターなど）に知らせ、見える位置まで画面を動かす添付プロパティ。
/// </summary>
/// <remarks>
/// 文を表示する部品で、知らせる文にバインドして使う。文が変わるたびに 1 回知らせ、空の文は知らせない。
/// 同じ文をもう一度知らせるには、いったん空にしてから入れ直す。
/// 文そのものを通知に載せる。部品が変わったことだけを知らせる LiveRegionChanged では、スクリーン リーダーが文字を読みに来るまでの間に
/// 表示が変わると（ステータスの行に切り替えの進み具合が出るなど）、別の文が読まれるため使わない。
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
        if (d is not FrameworkElement element || e.NewValue is not string { Length: > 0 } text)
        {
            return;
        }

        // スクリーン リーダーなどが待っていなければ、知らせない。読んでいる途中の文は最後まで読み、そのあとに一番新しい文を読む
        if (AutomationPeer.ListenerExists(AutomationEvents.Notification))
        {
            UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseNotificationEvent(
                AutomationNotificationKind.Other,
                AutomationNotificationProcessing.CurrentThenMostRecent,
                text,
                AutomationProperties.GetAutomationId(element));
        }

        // 表示されて位置が決まってから動かす。それまでに文が消えていれば動かさない
        element.Dispatcher.InvokeAsync(
            () =>
            {
                if (!string.IsNullOrEmpty(GetText(element)))
                {
                    element.BringIntoView();
                }
            },
            DispatcherPriority.Loaded);
    }
}
