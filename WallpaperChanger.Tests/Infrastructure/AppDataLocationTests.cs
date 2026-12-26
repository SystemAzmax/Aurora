using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WallpaperChanger.Core.Interfaces;
using WallpaperChanger.Infrastructure;
using WallpaperChanger.Infrastructure.History;
using WallpaperChanger.Infrastructure.Imaging;
using WallpaperChanger.Infrastructure.Logging;
using WallpaperChanger.Infrastructure.Settings;
using WallpaperChanger.Infrastructure.Startup;

namespace WallpaperChanger.Tests.Infrastructure;

/// <summary>
/// <see cref="AppDataLocation"/> のテスト。テストはパッケージなしで実行されるため、パッケージなしの保存先になることを確かめる。
/// </summary>
public class AppDataLocationTests
{
    private static readonly string UnpackagedDataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WallpaperChanger");

    [Fact]
    public void パッケージなしで実行した場合はLocalAppDataのフォルダーに保存する()
    {
        Assert.False(AppDataLocation.IsPackaged);
        Assert.Equal(UnpackagedDataDirectory, AppDataLocation.Directory);
    }

    [Fact]
    public void 設定と履歴と合成画像とログは同じフォルダーに保存する()
    {
        Assert.Equal(Path.Combine(UnpackagedDataDirectory, "settings.json"), SettingsStorageOptions.DefaultFilePath);
        Assert.Equal(Path.Combine(UnpackagedDataDirectory, "history.json"), HistoryStorageOptions.DefaultFilePath);
        Assert.Equal(Path.Combine(UnpackagedDataDirectory, "Composites"), WallpaperCompositionOptions.DefaultOutputDirectory);
        Assert.Equal(Path.Combine(UnpackagedDataDirectory, "logs"), FileLoggerOptions.DefaultDirectory);
    }

    [Fact]
    public void パッケージなしで実行した場合は自動起動を無効として扱う()
    {
        ServiceCollection services = new();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
        services.AddWallpaperChangerInfrastructure();
        using ServiceProvider provider = services.BuildServiceProvider();

        IStartupRegistrationService startup = provider.GetRequiredService<IStartupRegistrationService>();

        Assert.IsType<PackagedStartupRegistrationService>(startup);
        Assert.False(startup.IsEnabled());
    }
}
