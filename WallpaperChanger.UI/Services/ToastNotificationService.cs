using Microsoft.Extensions.Logging;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;
using WallpaperChanger.Infrastructure;
using WallpaperChanger.UI.Resources;

namespace WallpaperChanger.UI.Services;

/// <summary>
/// ストア版（パッケージで動くとき）に、Windows の標準の通知（トースト）を表示する。
/// </summary>
/// <remarks>
/// <para>
/// トーストを出すには、アプリの識別子（AppUserModelID）とスタートメニューの項目が要る。
/// パッケージで動くときはパッケージの識別子と項目があるため、そのまま出せる。
/// パッケージなしで動くとき（開発中の実行）はどちらも無いため、トーストは使わず、呼び出し側でバルーン通知にする。
/// </para>
/// <para>
/// クリックしたときの処理（Activated）は受け取らない。パッケージのアプリは、トーストをクリックすると起動されるため、
/// 起動中なら多重起動の防止（SingleInstance）で設定画面が前面に出る。終了していれば、アプリが起動する。
/// </para>
/// </remarks>
internal sealed partial class ToastNotificationService(ILogger<ToastNotificationService> logger) : IToastNotificationService
{
    private readonly ILogger<ToastNotificationService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    private ToastNotifier? _notifier;

    public bool TryShow(string title, string message)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(message);

        if (!AppDataLocation.IsPackaged)
        {
            return false;
        }

        try
        {
            _notifier ??= ToastNotificationManager.CreateToastNotifier();

            // ユーザーが Windows の設定で通知を止めている場合は、その意向に従い、バルーン通知にも切り替えない。
            // マニフェストの設定で出せない場合（DisabledByManifest）は、出せる通知にする。
            NotificationSetting setting = _notifier.Setting;
            if (setting != NotificationSetting.Enabled)
            {
                LogToastDisabled(setting);
                return setting != NotificationSetting.DisabledByManifest;
            }

            _notifier.Show(new ToastNotification(CreateContent(title, message, Localizer.CurrentXmlLanguage.IetfLanguageTag)));
            return true;
        }
        catch (Exception ex)
        {
            // 通知のために、アプリの動きを止めない。バルーン通知で伝える
            LogToastFailed(ex);
            return false;
        }
    }

    /// <summary>
    /// トーストの内容（XML）を作る。1 行目が見出し、2 行目が本文。
    /// </summary>
    /// <param name="language">
    /// 表示言語（IETF 言語タグ）。英語の Windows で日本語を表示するときなどに、漢字を表示言語の字形で出すため。
    /// </param>
    internal static XmlDocument CreateContent(string title, string message, string language)
    {
        // 文字列を XML に組み立てず、要素とテキストを作って追加する（文言に < や & があっても壊れないように）
        var document = new XmlDocument();
        XmlElement toast = document.CreateElement("toast");
        XmlElement visual = document.CreateElement("visual");
        visual.SetAttribute("lang", language);
        XmlElement binding = document.CreateElement("binding");
        binding.SetAttribute("template", "ToastGeneric");

        foreach (string text in (ReadOnlySpan<string>)[title, message])
        {
            XmlElement element = document.CreateElement("text");
            element.AppendChild(document.CreateTextNode(text));
            binding.AppendChild(element);
        }

        visual.AppendChild(binding);
        toast.AppendChild(visual);
        document.AppendChild(toast);
        return document;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "通知が Windows の設定で止められているため、トーストを表示しませんでした（{Setting}）")]
    private partial void LogToastDisabled(NotificationSetting setting);

    [LoggerMessage(Level = LogLevel.Warning, Message = "トーストを表示できなかったため、バルーン通知で表示します")]
    private partial void LogToastFailed(Exception exception);
}
