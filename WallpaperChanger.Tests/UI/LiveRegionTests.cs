using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using WallpaperChanger.Tests.Fakes;
using WallpaperChanger.UI.Views;

namespace WallpaperChanger.Tests.UI;

/// <summary>
/// 文字が変わったことが、スクリーン リーダーと同じ UI Automation のイベントで届くことを確かめる。
/// </summary>
public sealed class LiveRegionTests
{
    [Fact]
    public async Task 文字が変わると変わったことを知らせる()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var text = await RunOnUiAsync(() => new TextBlock());

        // 画面に出さないウィンドウ（WS_VISIBLE を付けない）に置く
        HwndSource source = await RunOnUiAsync(() => new HwndSource(new HwndSourceParameters("LiveRegionTests", 200, 50)
        {
            WindowStyle = unchecked((int)0x80000000), // WS_POPUP
        })
        { RootVisual = text });
        try
        {
            var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            AutomationEventHandler handler = (sender, _) => received.TrySetResult(((AutomationElement)sender).Current.Name);
            AutomationElement window = AutomationElement.FromHandle(source.Handle);
            Automation.AddAutomationEventHandler(AutomationElementIdentifiers.LiveRegionChangedEvent, window, TreeScope.Subtree, handler);
            try
            {
                await RunOnUiAsync(() =>
                {
                    text.Text = "結果";
                    LiveRegion.SetText(text, text.Text);
                    return true;
                });

                Assert.Equal("結果", await received.Task.WaitAsync(TimeSpan.FromSeconds(10), ct));
            }
            finally
            {
                Automation.RemoveAutomationEventHandler(AutomationElementIdentifiers.LiveRegionChangedEvent, window, handler);
            }
        }
        finally
        {
            await RunOnUiAsync(() =>
            {
                source.Dispose();
                return true;
            });
        }
    }

    private static async Task<T> RunOnUiAsync<T>(Func<T> func)
    {
        T result = default!;
        await WpfTestApplication.RunAsync(() =>
        {
            result = func();
            return Task.CompletedTask;
        });
        return result;
    }
}
