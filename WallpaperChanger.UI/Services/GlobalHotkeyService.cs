using System.Runtime.InteropServices;
using System.Windows.Interop;
using Microsoft.Extensions.Logging;
using WallpaperChanger.UI.Interop;

namespace WallpaperChanger.UI.Services;

/// <summary>
/// Ctrl+Alt+H を、Windows の RegisterHotKey で登録する。
/// キーの知らせを受けるため、画面に出ないメッセージ専用のウィンドウを作る。
/// </summary>
internal sealed partial class GlobalHotkeyService(ILogger<GlobalHotkeyService> logger) : IGlobalHotkeyService, IDisposable
{
    private const int HotkeyId = 1;
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModNoRepeat = 0x4000;
    private const uint VkH = 0x48;

    /// <summary>メッセージ専用のウィンドウの親（HWND_MESSAGE）。</summary>
    private static readonly IntPtr HwndMessage = new(-3);

    private readonly ILogger<GlobalHotkeyService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    private HwndSource? _source;

    public bool IsRegistered { get; private set; }

    public string GestureText => "Ctrl+Alt+H";

    public event EventHandler? Pressed;

    public bool Register()
    {
        if (IsRegistered)
        {
            return true;
        }

        _source ??= CreateSource();
        if (!NativeMethods.RegisterHotKey(_source.Handle, HotkeyId, ModControl | ModAlt | ModNoRepeat, VkH))
        {
            // ほかのアプリが同じキーを使っている。トレイのメニューからは操作できるため、記録だけ残す
            LogRegisterFailed(GestureText, Marshal.GetLastPInvokeError());
            return false;
        }

        IsRegistered = true;
        return true;
    }

    public void Unregister()
    {
        if (IsRegistered && _source is not null)
        {
            _ = NativeMethods.UnregisterHotKey(_source.Handle, HotkeyId);
        }

        IsRegistered = false;
    }

    public void Dispose()
    {
        Unregister();
        _source?.RemoveHook(WndProc);
        _source?.Dispose();
        _source = null;
    }

    private HwndSource CreateSource()
    {
        var source = new HwndSource(new HwndSourceParameters("WallpaperChanger.Hotkey") { ParentWindow = HwndMessage });
        source.AddHook(WndProc);
        return source;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            Pressed?.Invoke(this, EventArgs.Empty);
        }

        return IntPtr.Zero;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "ショートカットキー {Gesture} を登録できませんでした（エラー {Error}）。ほかのアプリが使っている可能性があります")]
    private partial void LogRegisterFailed(string gesture, int error);
}
