using System.ComponentModel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WallpaperChanger.Core.Interfaces;
using WallpaperChanger.Core.Models;
using WallpaperChanger.Infrastructure.DesktopWallpaper.Interop;
using WallpaperChanger.Infrastructure.Resources;

namespace WallpaperChanger.Infrastructure.DesktopWallpaper;

/// <summary>
/// IDesktopWallpaper でモニターを列挙し、Display Configuration API の情報で名前と解像度を補完する。
/// </summary>
internal sealed partial class DesktopWallpaperMonitorService(
    DesktopWallpaperComHost comHost,
    IDisplayDeviceInfoProvider displayDeviceInfoProvider,
    IOptions<DesktopWallpaperOptions> options,
    ILogger<DesktopWallpaperMonitorService> logger) : IMonitorService
{
    /// <summary>モニターの ID が空で返る間に、一覧を取る回数の上限（最初の 1 回を含む）。</summary>
    internal const int MaxAttempts = 5;

    private readonly DesktopWallpaperComHost _comHost = comHost ?? throw new ArgumentNullException(nameof(comHost));
    private readonly IDisplayDeviceInfoProvider _displayDeviceInfoProvider =
        displayDeviceInfoProvider ?? throw new ArgumentNullException(nameof(displayDeviceInfoProvider));
    private readonly TimeSpan _retryDelay = (options ?? throw new ArgumentNullException(nameof(options))).Value.MonitorIdRetryDelay;
    private readonly ILogger<DesktopWallpaperMonitorService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<IReadOnlyList<MonitorInfo>> GetMonitorsAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<(uint Index, string Id, NativeRect Rect)> attached = await GetAttachedMonitorsAsync(cancellationToken).ConfigureAwait(false);

        IReadOnlyDictionary<string, DisplayDeviceInfo> displays = GetDisplayDevicesOrEmpty();

        // 画面の配置どおり（左→右、上→下）に並べる
        return
        [
            .. attached
                .OrderBy(m => m.Rect.Left)
                .ThenBy(m => m.Rect.Top)
                .Select((m, order) => CreateMonitorInfo(m.Index, m.Id, m.Rect, order + 1, displays)),
        ];
    }

    /// <summary>
    /// デスクトップに割り当てられているモニターを取得する。ID が空のモニターがあれば、少し待って取り直す。
    /// 取り直しても空のままのモニターは、一覧から除く（設定も壁紙も ID で扱うため、どのモニターか分からないと何もできない）。
    /// </summary>
    private async Task<IReadOnlyList<(uint Index, string Id, NativeRect Rect)>> GetAttachedMonitorsAsync(CancellationToken cancellationToken)
    {
        for (int attempt = 1; ; attempt++)
        {
            (List<(uint Index, string Id, NativeRect Rect)> monitors, int withoutId) =
                await _comHost.InvokeAsync(EnumerateAttachedMonitors, cancellationToken).ConfigureAwait(false);
            if (withoutId == 0)
            {
                return monitors;
            }

            if (attempt == MaxAttempts)
            {
                LogMonitorsWithoutIdExcluded(withoutId, attempt);
                return monitors;
            }

            await Task.Delay(_retryDelay, cancellationToken).ConfigureAwait(false);
        }
    }

    private (List<(uint Index, string Id, NativeRect Rect)> Monitors, int WithoutId) EnumerateAttachedMonitors(IDesktopWallpaper wallpaper)
    {
        uint count = wallpaper.GetMonitorDevicePathCount();
        var monitors = new List<(uint, string, NativeRect)>((int)count);
        int withoutId = 0;

        for (uint i = 0; i < count; i++)
        {
            string id = wallpaper.GetMonitorDevicePathAt(i);

            // 過去に接続されていたがデスクトップに割り当てられていないモニターも列挙されるため除外する
            int hr = wallpaper.GetMonitorRECT(id, out NativeRect rect);
            if (hr != 0)
            {
                LogMonitorNotAttached(id, hr);
                continue;
            }

            if (string.IsNullOrWhiteSpace(id))
            {
                withoutId++;
                continue;
            }

            monitors.Add((i, id, rect));
        }

        return (monitors, withoutId);
    }

    private IReadOnlyDictionary<string, DisplayDeviceInfo> GetDisplayDevicesOrEmpty()
    {
        try
        {
            return _displayDeviceInfoProvider.GetActiveDisplays();
        }
        catch (Win32Exception ex)
        {
            // 名前と解像度は補助情報のため、取得できなくても既定の表示名と領域サイズで継続する
            LogDisplayInfoFailed(ex);
            return new Dictionary<string, DisplayDeviceInfo>();
        }
    }

    private static MonitorInfo CreateMonitorInfo(
        uint index,
        string id,
        NativeRect rect,
        int number,
        IReadOnlyDictionary<string, DisplayDeviceInfo> displays)
    {
        var bounds = new MonitorBounds(rect.Left, rect.Top, rect.Right, rect.Bottom);
        displays.TryGetValue(id, out DisplayDeviceInfo? display);

        // 内蔵パネルは EDID にモデル名を持たないことが多い
        string name = display switch
        {
            { FriendlyName.Length: > 0 } => display.FriendlyName,
            { IsInternal: true } => Strings.InternalDisplayName,
            _ => InfrastructureLocalization.Format(Strings.DisplayNameWithNumber, number),
        };

        int width = display is { Width: > 0 } ? display.Width : bounds.Width;
        int height = display is { Height: > 0 } ? display.Height : bounds.Height;

        return new MonitorInfo(id, (int)index, name, bounds, width, height);
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "デスクトップに割り当てられていないモニターを除外しました: {MonitorId} (HRESULT: 0x{HResult:X8})")]
    private partial void LogMonitorNotAttached(string monitorId, int hresult);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Windows が ID を返さないモニターを除外しました ({Count} 台、{Attempts} 回取得)")]
    private partial void LogMonitorsWithoutIdExcluded(int count, int attempts);

    [LoggerMessage(Level = LogLevel.Warning, Message = "モニター名・解像度の取得に失敗したため既定の表示名を使用します")]
    private partial void LogDisplayInfoFailed(Exception exception);
}
