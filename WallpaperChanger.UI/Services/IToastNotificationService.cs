namespace WallpaperChanger.UI.Services;

/// <summary>
/// Windows の標準の通知（トースト）を表示する。トーストは通知センターに残る。
/// </summary>
public interface IToastNotificationService
{
    /// <summary>
    /// トーストを表示する。トーストを使えない場合は false を返すため、呼び出し側でバルーン通知に切り替える。
    /// </summary>
    /// <returns>
    /// 表示した場合と、ユーザーが Windows の設定で通知を止めているため表示しなかった場合は true。
    /// トーストを使えない場合（パッケージなしで動いているとき）と、表示に失敗した場合は false。
    /// </returns>
    bool TryShow(string title, string message);
}
