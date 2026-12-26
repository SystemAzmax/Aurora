namespace WallpaperChanger.Core.Interfaces;

/// <summary>
/// タスクトレイアイコンの表示を管理する。
/// </summary>
public interface ITrayIconService : IDisposable
{
    /// <summary>タスクトレイにアイコンを表示する。UI スレッドから呼び出すこと。</summary>
    void Show();

    /// <summary>通知を表示する（Windows の標準の通知（トースト）。使えないときはバルーン通知）。</summary>
    void ShowNotification(string title, string message);
}
