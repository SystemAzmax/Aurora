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
        /// 使い方ガイド（docs/UserGuide.md、docs/UserGuide_ja.md）と
        /// リリースノート（docs/ReleaseNotes.md、docs/ReleaseNotes_ja.md）のあるフォルダーの URL。
        /// 配布済みのアプリもこの URL を開くため、これらのファイルの名前と場所は変えない。
        /// </summary>
        private const string DOCUMENTS_BASE_URL = "https://github.com/SystemAzmax/Aurora/blob/master/docs";

        /// <summary>
        /// 開発者のアプリを紹介するページ（日本語）の URL。Windows 以外のアプリも紹介している。
        /// 配布済みのアプリもこの URL を開くため、ページの場所は変えない。
        /// </summary>
        private const string APP_LIST_URL = "https://systemazmax.com/apps/";

        /// <summary>Microsoft Store の発行元の表示名（Package.appxmanifest の PublisherDisplayName と同じ）。</summary>
        internal const string STORE_PUBLISHER_NAME = "あずま屋";

        /// <summary>このアプリのストア ID。</summary>
        private const string STORE_ID = "9PNK3KC7PLXK";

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
            AppAboutInfo.CreateUserGuideUrl(DOCUMENTS_BASE_URL, DisplayCulture);

        /// <summary>
        /// 表示言語（日本語なら日本語版、それ以外なら英語版）のリリースノートの URL を取得します。
        /// </summary>
        public static string ReleaseNotesUrl =>
            AppAboutInfo.CreateReleaseNotesUrl(DOCUMENTS_BASE_URL, DisplayCulture);

        /// <summary>
        /// 開発者のほかのアプリを紹介するページの URL を取得します。
        /// 表示言語が日本語なら開発者のサイト、それ以外なら Microsoft Store の発行元のアプリの一覧です。
        /// </summary>
        public static string MoreAppsUrl =>
            AppAboutInfo.CreateMoreAppsUrl(APP_LIST_URL, STORE_PUBLISHER_NAME, DisplayCulture);

        /// <summary>
        /// Microsoft Store の、このアプリの評価とレビューを書く画面の URL を取得します。
        /// </summary>
        public static string StoreReviewUrl => AppAboutInfo.CreateStoreReviewUrl(STORE_ID);

        private static CultureInfo DisplayCulture => Strings.Culture ?? CultureInfo.CurrentUICulture;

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
