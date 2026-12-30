using WallpaperChanger.Core.Services;
using WallpaperChanger.UI.Resources;

namespace WallpaperChanger.UI.ViewModels;

/// <summary>
/// テーマ（外観）の選択肢。並びは「Windows の設定に合わせる / ライト / ダーク」。
/// </summary>
public sealed record ThemeOption(AppTheme Theme, string DisplayName)
{
    public static IReadOnlyList<ThemeOption> All { get; } =
    [
        new(AppTheme.System, Strings.UseWindowsSetting),
        new(AppTheme.Light, Strings.ThemeLight),
        new(AppTheme.Dark, Strings.ThemeDark),
    ];

    /// <summary>スクリーン リーダーが読み上げる、項目の名前。</summary>
    public override string ToString() => DisplayName;

    /// <summary>設定の値に当たる選択肢。</summary>
    public static ThemeOption From(AppTheme theme) => All.FirstOrDefault(o => o.Theme == theme) ?? All[0];
}
