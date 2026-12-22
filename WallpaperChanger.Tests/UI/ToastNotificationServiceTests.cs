using Microsoft.Extensions.Logging.Abstractions;
using WallpaperChanger.UI.Services;

namespace WallpaperChanger.Tests.UI;

/// <summary>
/// <see cref="ToastNotificationService"/> のテスト。テストはパッケージなしで実行されるため、トーストは表示しない。
/// </summary>
public class ToastNotificationServiceTests
{
    [Fact]
    public void パッケージなしで実行した場合はトーストを使わずfalseを返す()
    {
        var sut = new ToastNotificationService(NullLogger<ToastNotificationService>.Instance);

        Assert.False(sut.TryShow("オーロラ壁紙チェンジャー", "本文"));
    }

    [Fact]
    public void 内容は見出しと本文の2行で表示言語を指定する()
    {
        var document = ToastNotificationService.CreateContent("見出し", "本文", "ja-JP");

        Assert.Equal(
            """<toast><visual lang="ja-JP"><binding template="ToastGeneric"><text>見出し</text><text>本文</text></binding></visual></toast>""",
            document.GetXml());
    }

    [Fact]
    public void 文言にXMLの記号があってもそのまま表示する()
    {
        var document = ToastNotificationService.CreateContent("A & B", "<C:\\画像> \"x\"", "en-US");

        var texts = document.GetElementsByTagName("text");
        Assert.Equal("A & B", texts[0].InnerText);
        Assert.Equal("<C:\\画像> \"x\"", texts[1].InnerText);
    }
}
