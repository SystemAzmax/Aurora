namespace WallpaperChanger.Core.Models;

/// <summary>
/// 画面・通知の表示言語。
/// 設定ファイルには名前（"Japanese" など）で保存する。設定ファイルに無いとき（以前の版の設定ファイル）は 0 になるため、
/// 既定値の <see cref="System"/> を 0 にする。
/// </summary>
public enum AppLanguage
{
    /// <summary>Windows の設定に合わせる（既定）。Windows の表示言語が日本語なら日本語、それ以外は英語。</summary>
    System = 0,

    /// <summary>日本語。</summary>
    Japanese = 1,

    /// <summary>英語。</summary>
    English = 2,
}
