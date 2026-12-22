using Hardcodet.Wpf.TaskbarNotification;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using WallpaperChanger.Core.Interfaces;
using WallpaperChanger.Tests.Fakes;
using WallpaperChanger.UI.Services;
using WallpaperChanger.UI.ViewModels;

namespace WallpaperChanger.Tests.UI;

/// <summary>
/// 通知をトーストで出すか、バルーン通知に切り替えるかを確かめる。トレイのアイコンは表示せず、バルーンの表示を差し替える。
/// </summary>
public sealed class TrayIconServiceTests : IDisposable
{
    private readonly IToastNotificationService _toast = Substitute.For<IToastNotificationService>();
    private readonly List<(string Title, string Message, BalloonIcon Icon)> _balloons = [];
    private readonly TrayIconViewModel _viewModel;
    private readonly TrayIconService _sut;

    public TrayIconServiceTests()
    {
        var scheduler = Substitute.For<IWallpaperScheduler>();
        scheduler.Interval.Returns(TimeSpan.FromMinutes(30));
        _viewModel = new TrayIconViewModel(
            Substitute.For<IWallpaperRotationService>(), scheduler, new InMemorySettingsService(), Substitute.For<ISettingsWindowService>(),
            Substitute.For<IFolderLauncher>(), Substitute.For<IHostApplicationLifetime>(), Substitute.For<IGlobalHotkeyService>(),
            new InlineUiDispatcher(), TimeProvider.System, NullLogger<TrayIconViewModel>.Instance);
        _sut = new TrayIconService(_viewModel, _toast, (title, message, icon) => _balloons.Add((title, message, icon)));
    }

    public void Dispose()
    {
        _sut.Dispose();
        _viewModel.Dispose();
    }

    [Fact]
    public void トーストが通知を扱ったときはバルーン通知を出さない()
    {
        // 表示したときと、利用者が Windows の設定で通知を止めているときは true が返る
        _toast.TryShow("見出し", "本文").Returns(true);

        _sut.ShowNotification("見出し", "本文");

        _toast.Received(1).TryShow("見出し", "本文");
        Assert.Empty(_balloons);
    }

    [Fact]
    public void トーストを使えないときはバルーン通知にする()
    {
        _toast.TryShow(Arg.Any<string>(), Arg.Any<string>()).Returns(false);

        _sut.ShowNotification("見出し", "本文");

        Assert.Equal([("見出し", "本文", BalloonIcon.Info)], _balloons);
    }

    [Fact]
    public void 破棄したあとは通知しない()
    {
        _sut.Dispose();

        _sut.ShowNotification("見出し", "本文");

        _toast.DidNotReceive().TryShow(Arg.Any<string>(), Arg.Any<string>());
        Assert.Empty(_balloons);
    }
}
