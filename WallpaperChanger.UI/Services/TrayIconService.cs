using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Hardcodet.Wpf.TaskbarNotification;
using WallpaperChanger.Core.Interfaces;
using WallpaperChanger.UI.Resources;
using WallpaperChanger.UI.ViewModels;

namespace WallpaperChanger.UI.Services;

/// <summary>
/// Resources/TrayIcon.xaml に定義した TaskbarIcon を表示し、TrayIconViewModel と結び付ける。
/// 通知は、ストア版ではトースト、パッケージなしで動くとき（トーストを使えないとき）ではバルーンで表示する。
/// </summary>
internal sealed class TrayIconService : ITrayIconService
{
    private const string TrayIconResourceKey = "TrayIcon";
    private const string ContextMenuResourceKey = "TrayContextMenu";
    private const string ProgressPopupResourceKey = "TrayProgressPopup";

    private readonly TrayIconViewModel _viewModel;
    private readonly IToastNotificationService _toastNotificationService;
    private readonly Action<string, string, BalloonIcon> _showBalloon;
    private TaskbarIcon? _taskbarIcon;
    private bool _disposed;

    public TrayIconService(TrayIconViewModel viewModel, IToastNotificationService toastNotificationService)
        : this(viewModel, toastNotificationService, showBalloon: null)
    {
    }

    /// <summary>テスト用。バルーン通知の表示を差し替える（null ならトレイのアイコンに表示する）。</summary>
    internal TrayIconService(
        TrayIconViewModel viewModel,
        IToastNotificationService toastNotificationService,
        Action<string, string, BalloonIcon>? showBalloon)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _toastNotificationService = toastNotificationService ?? throw new ArgumentNullException(nameof(toastNotificationService));
        _showBalloon = showBalloon ?? ((title, message, icon) => _taskbarIcon?.ShowBalloonTip(title, message, icon));
    }

    public void Show()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_taskbarIcon is not null)
        {
            return;
        }

        var icon = (TaskbarIcon)Application.Current.FindResource(TrayIconResourceKey);
        icon.DataContext = _viewModel;

        // メニューやツールチップの漢字を、表示言語の字形で出す（メニューは別のウィンドウに出るため、メニューにも設定する）
        icon.Language = Localizer.CurrentXmlLanguage;

        // メニューは DataContext 設定後に取り付ける。メニュー自身にも先に設定しておくことで、
        // バインディングが一度も TaskbarIcon を参照しないようにする。
        var menu = (ContextMenu)Application.Current.FindResource(ContextMenuResourceKey);
        menu.DataContext = _viewModel;
        menu.Language = Localizer.CurrentXmlLanguage;
        menu.Opened += OnContextMenuOpened;
        icon.ContextMenu = menu;

        _viewModel.NotificationRequested += OnNotificationRequested;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _taskbarIcon = icon;
    }

    public void ShowNotification(string title, string message) => Notify(title, message, BalloonIcon.Info);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _viewModel.NotificationRequested -= OnNotificationRequested;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        if (_taskbarIcon?.ContextMenu is { } menu)
        {
            menu.Opened -= OnContextMenuOpened;
        }

        _taskbarIcon?.Dispose();
        _taskbarIcon = null;
    }

    /// <summary>表示中の画像は自動切り替えでも変わるため、メニューを開くたびに一覧を作り直す。</summary>
    private void OnContextMenuOpened(object sender, RoutedEventArgs e) => _viewModel.RefreshShownImagesCommand.Execute(null);

    private void OnNotificationRequested(object? sender, TrayNotificationEventArgs e) =>
        Notify(e.Title, e.Message, e.IsError ? BalloonIcon.Error : BalloonIcon.Info);

    /// <summary>トーストを使えなければ、バルーン通知にする（トーストには、エラーかどうかのアイコンの違いは無い）。</summary>
    private void Notify(string title, string message, BalloonIcon balloonIcon)
    {
        if (_disposed || _toastNotificationService.TryShow(title, message))
        {
            return;
        }

        _showBalloon(title, message, balloonIcon);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(TrayIconViewModel.IsProgressPopupOpen) || _taskbarIcon is not { } icon)
        {
            return;
        }

        if (!_viewModel.IsProgressPopupOpen)
        {
            icon.CloseBalloon();
            return;
        }

        // 表示するたびに新しく作る（リソースは x:Shared="False"）
        var popup = (FrameworkElement)Application.Current.FindResource(ProgressPopupResourceKey);
        popup.DataContext = _viewModel;

        // ポップアップがアイコンの Language を受け継ぐかは Hardcodet の作りによるため、直接設定する
        popup.Language = Localizer.CurrentXmlLanguage;
        icon.ShowCustomBalloon(popup, PopupAnimation.Fade, timeout: null);
    }
}
