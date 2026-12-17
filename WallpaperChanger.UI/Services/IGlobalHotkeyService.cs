namespace WallpaperChanger.UI.Services;

/// <summary>
/// どのアプリを使っているときでも押せるショートカットキー（壁紙を隠す・表示するの切り替え）。
/// </summary>
public interface IGlobalHotkeyService
{
    /// <summary>キーを登録できているか。ほかのアプリが同じキーを使っていると登録できない。</summary>
    bool IsRegistered { get; }

    /// <summary>メニューに添えて出す、キーの書き方。</summary>
    string GestureText { get; }

    /// <summary>キーが押されたときに発生する（UI スレッドで）。</summary>
    event EventHandler? Pressed;

    /// <summary>キーを登録する。UI スレッドから呼ぶ。</summary>
    /// <returns>登録できたか。</returns>
    bool Register();

    /// <summary>キーの登録を解く。UI スレッドから呼ぶ。</summary>
    void Unregister();
}
