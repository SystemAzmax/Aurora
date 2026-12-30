using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using WallpaperChanger.Tests.Fakes;
using WallpaperChanger.UI.Views;

namespace WallpaperChanger.Tests.UI;

/// <summary>
/// 知らせる文が、スクリーン リーダーが受け取るのと同じ UI Automation の通知で届くことを確かめる。
/// </summary>
public sealed class LiveRegionTests
{
    [Fact]
    public async Task 画面の文字がすぐに変わっても知らせる文そのものが届く()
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
            AutomationEventHandler handler = (_, e) => received.TrySetResult((e as NotificationEventArgs)?.DisplayString ?? e.GetType().FullName!);
            AutomationElement window = AutomationElement.FromHandle(source.Handle);
            Automation.AddAutomationEventHandler(AutomationElementIdentifiers.NotificationEvent, window, TreeScope.Subtree, handler);
            try
            {
                await RunOnUiAsync(() =>
                {
                    text.Text = "結果";
                    LiveRegion.SetText(text, text.Text);

                    // 受け取る側が読みに来る前に、画面の文字が切り替えの進み具合に変わる
                    text.Text = "進み具合";
                    return true;
                });

                Assert.Equal("結果", await received.Task.WaitAsync(TimeSpan.FromSeconds(10), ct));
            }
            finally
            {
                Automation.RemoveAutomationEventHandler(AutomationElementIdentifiers.NotificationEvent, window, handler);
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
