using System.Globalization;
using System.IO;
using System.Reflection;
using WallpaperChanger.Core.Services;
using WallpaperChanger.UI.Resources;

namespace WallpaperChanger.UI.Services
{
    /// <summary>
    /// 実行中のアプリのバージョンなどの情報を取得するクラス。
    /// </summary>
    /// <remarks>
    /// StoreReleaseKit のひな形（TargetFramework に Windows のバージョンが付いている WPF 用）をもとにしている。
    /// アプリ名は日本語（オーロラ壁紙チェンジャー）と英語（Aurora Wallpaper Changer）で違うため、
    /// アセンブリの Product ではなく、表示言語のアプリ名を使う。本文も表示言語の文言で作る。
    /// </remarks>
    public static class AppInfoProvider
    {
        /// <summary>使用しているソフトウェアのライセンス表示のファイル名。</summary>
        private const string THIRD_PARTY_NOTICES_FILE_NAME = "ThirdPartyNotices.txt";

        /// <summary>
        /// 使い方ガイド（docs/UserGuide.md、docs/UserGuide_ja.md）のあるフォルダーの URL。
        /// 配布済みのアプリもこの URL を開くため、ガイドのファイルの名前と場所は変えない。
        /// </summary>
        private const string USER_GUIDE_BASE_URL = "https://github.com/SystemAzmax/Aurora/blob/master/docs";

        /// <summary>
        /// 使用しているソフトウェアのライセンス表示のファイルのパスを取得します。
        /// ファイルはアプリと同じフォルダーに配置されます。
        /// </summary>
        public static string ThirdPartyNoticesPath =>
            Path.Combine(AppContext.BaseDirectory, THIRD_PARTY_NOTICES_FILE_NAME);

        /// <summary>
        /// 表示言語（日本語なら日本語版、英語なら英語版）の使い方ガイドの URL を取得します。
        /// 表示言語は、Windows の言語ではなく、アプリの設定の言語（<see cref="Localizer"/> が反映したもの）を使います。
        /// </summary>
        public static string UserGuideUrl =>
            AppAboutInfo.CreateUserGuideUrl(USER_GUIDE_BASE_URL, Strings.Culture ?? CultureInfo.CurrentUICulture);

        /// <summary>
        /// 表示言語のアプリ名を取得します。
        /// </summary>
        /// <returns>アプリ名。</returns>
        public static string GetProductName() => Strings.AppName;

        /// <summary>
        /// アプリのバージョンを取得します。
        /// Package.appxmanifest のバージョンを返します。パッケージなしで動くとき（開発中の実行とテスト）は、
        /// Directory.Build.props の Version から作られるアセンブリのバージョンを返します。
        /// </summary>
        /// <returns>アプリのバージョン。</returns>
        public static Version GetVersion()
        {
            try
            {
                var version = Windows.ApplicationModel.Package.Current.Id.Version;
                return new Version(version.Major, version.Minor, version.Build, version.Revision);
            }
            catch (Exception)
            {
                // パッケージなしで動くときは Package.Current を使えないため、
                // アセンブリのバージョンを使う
                return typeof(AppInfoProvider).Assembly.GetName().Version
                    ?? new Version(0, 0, 0, 0);
            }
        }

        /// <summary>
        /// 「このアプリについて」の本文を、表示言語で作成します。
        /// </summary>
        /// <returns>アプリ名・バージョン・著作権表記を含む本文。</returns>
        public static string CreateAboutMessage()
        {
            var copyright = typeof(AppInfoProvider).Assembly
                .GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright;

            return AppAboutInfo.CreateMessage(
                GetProductName(),
                GetVersion(),
                copyright,
                Strings.AboutVersionLineFormat);
        }
    }
}
