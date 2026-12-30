using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using WallpaperChanger.Core.Models;
using WallpaperChanger.Tests.Fakes;
using WallpaperChanger.UI.Interop;
using WallpaperChanger.UI.Services;
using WallpaperChanger.UI.ViewModels;
using WallpaperChanger.UI.Views;

namespace WallpaperChanger.Tests.UI;

/// <summary>
/// 設定画面が、画面の小さい PC や拡大率の大きい PC で、作業領域からはみ出さないことを確かめる。
/// </summary>
public sealed class WindowPlacementTests
{
    [Theory]
    // 収まっていれば変えない
    [InlineData(460, 170, 1460, 870, 0, 0, 1920, 1040, 460, 170, 1460, 870)]
    // フル HD の 150%: 1500 × 1050 のウィンドウが、上下に 21 px ずつはみ出す
    [InlineData(210, -21, 1710, 1029, 0, 0, 1920, 1008, 210, 0, 1710, 1008)]
    // 幅も高さも足りない
    [InlineData(-40, -200, 1960, 1200, 0, 0, 1920, 1000, 0, 0, 1920, 1000)]
    // タスクバーが上と左にあり、左側（座標が負）にあるモニター
    [InlineData(-2000, -10, -1000, 690, -1920, 40, 0, 1080, -1920, 40, -920, 740)]
    public void 作業領域より大きい辺は縮めはみ出していれば中に動かす(
        int left, int top, int right, int bottom,
        int areaLeft, int areaTop, int areaRight, int areaBottom,
        int expectedLeft, int expectedTop, int expectedRight, int expectedBottom)
    {
        MonitorBounds actual = WindowPlacement.Fit(new(left, top, right, bottom), new(areaLeft, areaTop, areaRight, areaBottom));

        Assert.Equal(new MonitorBounds(expectedLeft, expectedTop, expectedRight, expectedBottom), actual);
    }

    [Fact]
    public Task 設定画面は表示する前に作業領域に収まる() => WpfTestApplication.RunAsync(() =>
    {
        using SettingsViewModel viewModel = SettingsWindowAccessibilityTests.CreateSettingsViewModel();
        SettingsWindow window = SettingsWindowService.CreateWindow(viewModel);
        PlaceOverPrimaryScreen(window);
        AssertFitsWorkArea(window);
        return Task.CompletedTask;
    });

    [Fact]
    public Task 画面より大きいウィンドウは表示する前に作業領域に収まる() => WpfTestApplication.RunAsync(() =>
    {
        // 最小の大きさも作業領域より大きくしておく
        var window = new Window();
        PlaceOverPrimaryScreen(window);
        window.MinWidth = window.Width;
        window.MinHeight = window.Height;
        WindowPlacement.KeepInWorkArea(window);
        AssertFitsWorkArea(window);
        return Task.CompletedTask;
    });

    /// <summary>
    /// メイン モニターから上下左右に少しずつはみ出す大きさと位置にする。
    /// 画面の中央に開くと、マウス ポインターのあるモニターに置かれ、試すモニターが実行のたびに変わるため、場所を決めておく。
    /// </summary>
    private static void PlaceOverPrimaryScreen(Window window)
    {
        const double Overflow = 50;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -Overflow;
        window.Top = -Overflow;
        window.Width = SystemParameters.PrimaryScreenWidth + (Overflow * 2);
        window.Height = SystemParameters.PrimaryScreenHeight + (Overflow * 2);
    }

    /// <summary>ウィンドウハンドルだけを作り（画面には出さない）、作業領域と同じ大きさと位置になることを確かめる。</summary>
    private static void AssertFitsWorkArea(Window window)
    {
        try
        {
            IntPtr handle = new WindowInteropHelper(window).EnsureHandle();

            var areas = new NativeMethods.MonitorAreas { Size = Marshal.SizeOf<NativeMethods.MonitorAreas>() };
            Assert.True(NativeMethods.GetMonitorInfo(
                NativeMethods.MonitorFromWindow(handle, NativeMethods.MonitorDefaultToNearest), ref areas));
            Assert.Equal((0, 0), (areas.Monitor.Left, areas.Monitor.Top)); // メイン モニターは、いつも左上が原点
            Assert.True(NativeMethods.GetWindowRect(handle, out NativeMethods.Rect rect));
            Assert.Equal(areas.WorkArea, rect);
            Assert.False(window.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }
}
