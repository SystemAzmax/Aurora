using System.IO;
using System.Reflection;
using WallpaperChanger.UI.Services;

namespace WallpaperChanger.Tests.UI;

/// <summary>
/// <see cref="AppInfoProvider"/> のテスト。
/// テストはパッケージなしで実行されるため、パッケージなしのときの動きを検証します（StoreReleaseKit のひな形のテストをもとにしている）。
/// </summary>
public class AppInfoProviderTests
{
    /// <summary>
    /// パッケージなしで実行した場合は、例外にならず、
    /// アセンブリのバージョンを返すことを検証します。
    /// </summary>
    [Fact]
    public void GetVersion_パッケージなしで実行した場合_アセンブリのバージョンを返す()
    {
        // Act
        var version = AppInfoProvider.GetVersion();

        // Assert
        Assert.Equal(typeof(AppInfoProvider).Assembly.GetName().Version, version);
    }

    /// <summary>
    /// 本文が、表示言語（テストでは日本語）のアプリ名、バージョン、著作権表記だけになることを検証します。
    /// </summary>
    [Fact]
    public void CreateAboutMessage_パッケージなしで実行した場合_アプリ名とバージョンと著作権表記を表示する()
    {
        // Arrange
        var copyright = typeof(AppInfoProvider).Assembly
            .GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright;

        // Act
        var message = AppInfoProvider.CreateAboutMessage();

        // Assert
        Assert.Equal("© 2026 SystemAzmax", copyright);
        Assert.Equal($"オーロラ壁紙チェンジャー\nバージョン 1.3.0\n\n{copyright}", message);
    }

    /// <summary>
    /// ライセンス表示のファイルが、アプリと同じフォルダーに出力されていることを検証します。
    /// </summary>
    [Fact]
    public void ThirdPartyNoticesPath_ビルド出力_ライセンス表示のファイルがある()
    {
        // Act
        var path = AppInfoProvider.ThirdPartyNoticesPath;

        // Assert
        Assert.True(File.Exists(path), $"ファイルがありません: {path}");
        Assert.Contains(
            "オーロラ壁紙チェンジャー サードパーティ ソフトウェアのライセンス情報",
            File.ReadAllText(path),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// 使い方ガイドの URL が、表示言語（テストでは日本語）の、このリポジトリの既定のブランチのガイドを指すことを検証します。
    /// 配布済みのアプリもこの URL を開くため、ガイドのファイルの名前と場所を変えるとこのテストが失敗します。
    /// </summary>
    [Fact]
    public void UserGuideUrl_表示言語が日本語の場合_日本語版のガイドを指す()
    {
        // Act
        var url = AppInfoProvider.UserGuideUrl;

        // Assert
        Assert.Equal("https://github.com/SystemAzmax/Aurora/blob/master/docs/UserGuide_ja.md", url);
    }

    /// <summary>
    /// リリースノートの URL が、表示言語（テストでは日本語）の、このリポジトリの既定のブランチのファイルを指すことを検証します。
    /// </summary>
    [Fact]
    public void ReleaseNotesUrl_表示言語が日本語の場合_日本語版のリリースノートを指す()
    {
        // Act
        var url = AppInfoProvider.ReleaseNotesUrl;

        // Assert
        Assert.Equal("https://github.com/SystemAzmax/Aurora/blob/master/docs/ReleaseNotes_ja.md", url);
    }

    /// <summary>
    /// ほかのアプリの URL が、表示言語（テストでは日本語）の紹介のページを指すことを検証します。
    /// </summary>
    [Fact]
    public void MoreAppsUrl_表示言語が日本語の場合_開発者のサイトを指す()
    {
        // Act
        var url = AppInfoProvider.MoreAppsUrl;

        // Assert
        Assert.Equal("https://systemazmax.com/apps/", url);
    }

    /// <summary>
    /// 日本語以外で開くストアの一覧の発行元の名前が、パッケージの発行元の表示名と同じことを検証します。
    /// 違っていると、一覧が空になります。
    /// </summary>
    [Fact]
    public void MoreAppsUrl_発行元の名前_パッケージの発行元の表示名と同じ()
    {
        // Arrange
        var manifest = System.Xml.Linq.XDocument.Load(
            Path.Combine(FindRepositoryRoot(), "WallpaperChanger.Package", "Package.appxmanifest"));

        // Act
        var publisher = manifest.Descendants().Single(e => e.Name.LocalName == "PublisherDisplayName").Value;

        // Assert
        Assert.Equal(AppInfoProvider.STORE_PUBLISHER_NAME, publisher);
    }

    /// <summary>
    /// 評価の画面の URL が、このアプリのストア ID を指すことを検証します。
    /// ストア ID は、ストアと関連付けたときに作られたファイルのものと比べます。
    /// </summary>
    [Fact]
    public void StoreReviewUrl_ストアとの関連付け_このアプリのストアIDを指す()
    {
        // Arrange
        var association = File.ReadAllText(
            Path.Combine(FindRepositoryRoot(), "WallpaperChanger.Package", "Package.StoreAssociation.xml"));

        // Act
        var url = AppInfoProvider.StoreReviewUrl;

        // Assert
        Assert.Equal("ms-windows-store://review/?ProductId=9PNK3KC7PLXK", url);
        Assert.Contains("appId=9PNK3KC7PLXK", association, StringComparison.Ordinal);
    }

    /// <summary>
    /// URL が指すガイドとリリースノートのファイルが、リポジトリの docs フォルダーにあることを検証します。
    /// </summary>
    /// <param name="fileName">ファイル名。</param>
    [Theory]
    [InlineData("UserGuide.md")]
    [InlineData("UserGuide_ja.md")]
    [InlineData("ReleaseNotes.md")]
    [InlineData("ReleaseNotes_ja.md")]
    public void UserGuideUrlとReleaseNotesUrl_リポジトリ_ファイルがある(string fileName)
    {
        // Arrange
        var repositoryRoot = FindRepositoryRoot();

        // Assert
        Assert.True(
            File.Exists(Path.Combine(repositoryRoot, "docs", fileName)),
            $"docs/{fileName} がありません");
    }

    /// <summary>テストの出力フォルダーから上にたどって、リポジトリのフォルダー（Aurora.slnx のあるフォルダー）を探します。</summary>
    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Aurora.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("Aurora.slnx のあるフォルダーが見つかりません。");
    }
}
