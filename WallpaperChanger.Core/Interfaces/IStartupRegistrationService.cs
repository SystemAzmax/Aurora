namespace WallpaperChanger.Core.Interfaces;

/// <summary>
/// Windows へのサインイン時にアプリを自動起動するための登録を管理する。
/// 登録状態は OS 側（スタートアップ タスク）を正とし、アプリの設定ファイルには保存しない。
/// </summary>
public interface IStartupRegistrationService
{
    /// <summary>
    /// 自動起動が有効か。登録されていても、タスク マネージャーの「スタートアップ アプリ」で無効にされている場合は false。
    /// </summary>
    bool IsEnabled();

    /// <summary>
    /// 自動起動を有効にする。タスク マネージャーや Windows の設定で無効にされているなど、有効にできない場合は <see cref="InvalidOperationException"/>。
    /// </summary>
    void Enable();

    /// <summary>自動起動を無効にする。</summary>
    void Disable();
}
