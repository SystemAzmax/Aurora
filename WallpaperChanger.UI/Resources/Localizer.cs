using System.Globalization;
using System.Windows.Markup;
using WallpaperChanger.Core.Models;
using WallpaperChanger.Core.Services;
using WallpaperChanger.Infrastructure;

namespace WallpaperChanger.UI.Resources;

/// <summary>
/// 表示言語の切り替えと、文言の書式設定。
/// 文言は Strings.resx（日本語、既定）と Strings.en.resx（英語）に置き、生成される <see cref="Strings"/> から取り出す。
/// </summary>
/// <remarks>
/// 言語はアプリの起動時（設定の読み込み直後、画面を作る前）に 1 回だけ反映する。
/// 画面の文言は作るときに取り出すため、設定で言語を変えた場合は、アプリを再起動すると反映される。
/// ログは調査用のため、言語にかかわらず日本語のまま書く。
/// </remarks>
public static class Localizer
{
    /// <summary>
    /// Windows の表示言語。<see cref="Apply"/> でスレッドの言語を変える前に覚えておき、
    /// 「Windows の設定に合わせる」の言語を決めるのに使う。
    /// </summary>
    private static readonly CultureInfo WindowsUiCulture = CultureInfo.CurrentUICulture;

    /// <summary>今の表示言語（起動時に反映した言語）。<see cref="AppLanguage.System"/> にはならない。</summary>
    public static AppLanguage CurrentLanguage { get; private set; } = AppLanguage.Japanese;

    /// <summary>
    /// 画面の文字に使う言語を決める。「Windows の設定に合わせる」は、Windows の表示言語が日本語なら日本語、それ以外は英語。
    /// </summary>
    public static AppLanguage Resolve(AppLanguage language) => ResolveFor(language, WindowsUiCulture);

    /// <summary>Windows の表示言語を指定して、画面の文字に使う言語を決める（テスト用）。</summary>
    internal static AppLanguage ResolveFor(AppLanguage language, CultureInfo windowsUiCulture) => language switch
    {
        AppLanguage.Japanese or AppLanguage.English => language,
        _ => AppAppearance.ResourceLanguage(null, windowsUiCulture) == AppAppearance.JAPANESE
            ? AppLanguage.Japanese
            : AppLanguage.English,
    };

    /// <summary>表示言語に当たるカルチャ。</summary>
    public static CultureInfo GetCulture(AppLanguage language) => Resolve(language) switch
    {
        AppLanguage.English => CultureInfo.GetCultureInfo(AppAppearance.ENGLISH),
        _ => CultureInfo.GetCultureInfo(AppAppearance.JAPANESE),
    };

    /// <summary>
    /// 画面の部品（<see cref="System.Windows.FrameworkElement.Language"/>）に設定する、今の表示言語。
    /// WPF の既定は Windows の言語にかかわらず en-US で、漢字が中国語の字形で表示されることがあるため、
    /// ウィンドウとトレイのメニューに設定する。
    /// </summary>
    public static XmlLanguage CurrentXmlLanguage => GetXmlLanguage(CurrentLanguage);

    /// <summary>表示言語に当たる、画面の部品の言語。</summary>
    public static XmlLanguage GetXmlLanguage(AppLanguage language) =>
        XmlLanguage.GetLanguage(GetCulture(language).IetfLanguageTag);

    /// <summary>
    /// 表示言語を反映する。どのスレッドから取り出しても同じ言語になるよう、リソースのカルチャを明示する
    /// （スレッドのカルチャに任せると、既に動いているスレッドでは Windows の表示言語になるため）。
    /// </summary>
    public static void Apply(AppLanguage language)
    {
        CultureInfo culture = GetCulture(language);
        CurrentLanguage = Resolve(language);
        Strings.Culture = culture;
        InfrastructureLocalization.SetCulture(culture);
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    /// <summary>リソースの書式（{0} などを含む文言）に値を埋め込む。</summary>
    public static string Format(string format, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, format, args);

    /// <summary>指定の言語の文言を取り出す（言語を変えたときに、変えた先の言語で案内するため）。</summary>
    public static string Get(string name, AppLanguage language) =>
        Strings.ResourceManager.GetString(name, GetCulture(language)) ?? name;
}
