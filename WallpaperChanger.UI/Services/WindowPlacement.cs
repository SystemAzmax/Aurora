using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using WallpaperChanger.Core.Models;
using WallpaperChanger.UI.Interop;

namespace WallpaperChanger.UI.Services;

/// <summary>
/// ウィンドウを、表示するモニターの作業領域（タスクバーを除いた範囲）に収める。
/// </summary>
/// <remarks>
/// WPF は、ウィンドウが作業領域より大きくても、そのままの大きさで中央に置く。
/// 画面の小さい PC や表示の拡大率が大きい PC では、上下が画面の外に出て、タイトル バーをつかめなくなることがある。
/// </remarks>
internal static class WindowPlacement
{
    /// <summary>ウィンドウが初めて表示される前に、作業領域に収まる大きさと位置に直す。</summary>
    public static void KeepInWorkArea(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);

        // ウィンドウハンドルの作成直後は、WPF が表示する場所を決め終えていて、まだ画面には出ていない
        window.SourceInitialized += (_, _) => FitToWorkArea(window);
    }

    /// <summary>作業領域より大きい辺は作業領域に合わせて縮め、はみ出していれば中に動かす。</summary>
    internal static MonitorBounds Fit(MonitorBounds window, MonitorBounds workArea)
    {
        int width = Math.Min(window.Width, workArea.Width);
        int height = Math.Min(window.Height, workArea.Height);
        int left = Math.Clamp(window.Left, workArea.Left, workArea.Right - width);
        int top = Math.Clamp(window.Top, workArea.Top, workArea.Bottom - height);
        return new MonitorBounds(left, top, left + width, top + height);
    }

    private static void FitToWorkArea(Window window)
    {
        // WPF の Left/Top/Width/Height は DIP 単位で、モニターごとに DPI が異なると位置がずれるため、物理ピクセルで計算する
        IntPtr handle = new WindowInteropHelper(window).Handle;
        var areas = new NativeMethods.MonitorAreas { Size = Marshal.SizeOf<NativeMethods.MonitorAreas>() };
        if (!NativeMethods.GetWindowRect(handle, out NativeMethods.Rect rect)
            || !NativeMethods.GetMonitorInfo(
                NativeMethods.MonitorFromWindow(handle, NativeMethods.MonitorDefaultToNearest), ref areas))
        {
            // 大きさを直せないだけで、画面は使えるため、そのまま表示する
            return;
        }

        MonitorBounds current = ToBounds(rect);
        MonitorBounds workArea = ToBounds(areas.WorkArea);
        MonitorBounds fitted = Fit(current, workArea);
        if (fitted == current)
        {
            return;
        }

        // 最小の大きさが作業領域より大きいと縮められないため、先に下げる
        DpiScale dpi = VisualTreeHelper.GetDpi(window);
        window.MinWidth = Math.Min(window.MinWidth, workArea.Width / dpi.DpiScaleX);
        window.MinHeight = Math.Min(window.MinHeight, workArea.Height / dpi.DpiScaleY);
        NativeMethods.SetWindowPos(
            handle, IntPtr.Zero, fitted.Left, fitted.Top, fitted.Width, fitted.Height,
            NativeMethods.SwpNoZOrder | NativeMethods.SwpNoActivate);
    }

    private static MonitorBounds ToBounds(NativeMethods.Rect rect) => new(rect.Left, rect.Top, rect.Right, rect.Bottom);
}
