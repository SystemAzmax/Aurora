using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WallpaperChanger.Core.Interfaces;
using WallpaperChanger.Infrastructure.DesktopWallpaper;
using WallpaperChanger.Infrastructure.FileSystem;
using WallpaperChanger.Infrastructure.History;
using WallpaperChanger.Infrastructure.LockScreen;
using WallpaperChanger.Infrastructure.Imaging;
using WallpaperChanger.Infrastructure.Settings;
using WallpaperChanger.Infrastructure.Startup;
using WallpaperChanger.Infrastructure.SystemState;

namespace WallpaperChanger.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// Infrastructure 層のサービスを登録する。
    /// STA スレッドを所有する COM ホスト、現在の設定を保持する設定サービス、
    /// 列挙結果をキャッシュする画像の取得元のみ Singleton とする。
    /// </summary>
    public static IServiceCollection AddWallpaperChangerInfrastructure(
        this IServiceCollection services,
        Action<SettingsStorageOptions>? configureSettingsStorage = null,
        Action<WallpaperCompositionOptions>? configureComposition = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var optionsBuilder = services.AddOptions<SettingsStorageOptions>();
        if (configureSettingsStorage is not null)
        {
            optionsBuilder.Configure(configureSettingsStorage);
        }

        services.AddOptions<HistoryStorageOptions>();
        services.AddOptions<ImageSourceLimits>();
        services.AddOptions<DesktopWallpaperOptions>();
        services.AddOptions<ImageProviderOptions>();

        var compositionOptions = services.AddOptions<WallpaperCompositionOptions>();
        if (configureComposition is not null)
        {
            compositionOptions.Configure(configureComposition);
        }

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<DesktopWallpaperComHost>();
        services.AddSingleton<ISettingsService, JsonSettingsService>();
        services.AddSingleton<IImageProvider, FileSystemImageProvider>(); // 列挙結果のキャッシュとフォルダの監視を保持する
        services.AddSingleton<IImageDimensionsReader, WicImageDimensionsReader>(); // 調べた画像の大きさを覚えておく
        services.AddSingleton<ILockScreenService, WindowsLockScreenService>(); // 対応しているかの判定を覚えておく

        services.AddTransient<IDisplayDeviceInfoProvider, DisplayConfigDeviceInfoProvider>();
        services.AddTransient<IMonitorService, DesktopWallpaperMonitorService>();
        services.AddTransient<IDisplayChangeNotifier, SystemEventsDisplayChangeNotifier>();
        services.AddTransient<IWallpaperService, DesktopWallpaperService>();
        services.AddTransient<IWallpaperComposer, WicWallpaperComposer>();
        services.AddTransient<IStartupRegistrationService, PackagedStartupRegistrationService>();
        services.AddTransient<IWallpaperHistoryStore, JsonWallpaperHistoryStore>();
        services.AddTransient<ISystemStateProvider, WindowsSystemStateProvider>();

        return services;
    }
}
