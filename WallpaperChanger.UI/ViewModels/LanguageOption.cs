using WallpaperChanger.Core.Models;
using WallpaperChanger.Core.Services;
using WallpaperChanger.UI.Resources;

namespace WallpaperChanger.UI.ViewModels;

/// <summary>
/// 表示言語の選択肢。並びは「Windows の設定に合わせる / 日本語 / English」。
/// 「日本語」と「English」は、今の表示言語が読めない人にも分かるよう、どちらの言語の画面でもこの書き方で出す（訳さない）。
/// </summary>
public sealed record LanguageOption(AppLanguage Language, string DisplayName)
{
    public static IReadOnlyList<LanguageOption> All { get; } =
    [
        new(AppLanguage.System, Strings.UseWindowsSetting),
        new(AppLanguage.Japanese, AppAppearance.JAPANESE_NAME),
        new(AppLanguage.English, AppAppearance.ENGLISH_NAME),
    ];

    /// <summary>スクリーン リーダーが読み上げる、項目の名前。</summary>
    public override string ToString() => DisplayName;

    /// <summary>設定の値に当たる選択肢。</summary>
    public static LanguageOption From(AppLanguage language) => All.FirstOrDefault(o => o.Language == language) ?? All[0];
}
