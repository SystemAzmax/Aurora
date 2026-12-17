using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using Microsoft.Extensions.Hosting;
using WallpaperChanger.Core.Services;
using WallpaperChanger.UI.ViewModels;

namespace WallpaperChanger.UI.Services;

/// <summary>
/// テーマは WPF の <see cref="Application.ThemeMode"/>（Fluent）で切り替える。
/// ウィンドウの中身とタイトルバーが、開いているウィンドウも含めてすぐに切り替わる。
/// </summary>
/// <remarks>
/// <see cref="Application.ThemeMode"/> は試験段階の機能（WPF0001 の警告）のため、警告を抑えて使う。
/// App.xaml で Fluent.xaml を読み込んでいると、WPF が ThemeMode を System とみなし、ここで変えると辞書を入れ替える。
/// メッセージ ボックス（<see cref="MessageBox"/>）は Windows の部品のため、アプリのテーマには従わない。
/// </remarks>
internal sealed class AppearanceService(IHostApplicationLifetime applicationLifetime) : IAppearanceService
{
    private readonly IHostApplicationLifetime _applicationLifetime =
        applicationLifetime ?? throw new ArgumentNullException(nameof(applicationLifetime));

    public void ApplyTheme(AppTheme theme)
    {
        if (Application.Current is not { } app)
        {
            return;
        }

#pragma warning disable WPF0001 // ThemeMode は試験段階の機能
        ThemeMode mode = theme switch
        {
            AppTheme.Light => ThemeMode.Light,
            AppTheme.Dark => ThemeMode.Dark,
            _ => ThemeMode.System,
        };

        // WPF は同じ値を入れてもテーマの辞書を作り直し、画面全体が作り直されるため、変わったときだけ入れる。
        // 設定はどれを保存しても変更が通知されるので、テーマ以外の保存のたびに作り直さないようにする
        if (app.ThemeMode == mode)
        {
            return;
        }

        app.ThemeMode = mode;
#pragma warning restore WPF0001
    }

    public string? Restart()
    {
        if (Environment.ProcessPath is not { } path)
        {
            return nameof(Environment.ProcessPath);
        }

        try
        {
            // 新しいプロセスは、このプロセスが終わって多重起動の防止が解けるまで待ってから起動する（Program.RestartArgument）。
            // ストア版（パッケージ）でも、パッケージのアプリから起動したプロセスは、同じパッケージのアプリとして動く
            var startInfo = new ProcessStartInfo(path) { UseShellExecute = false };
            startInfo.ArgumentList.Add(Program.RestartArgument);
            using Process? process = Process.Start(startInfo);
            if (process is null)
            {
                return path;
            }
        }
        catch (Win32Exception ex)
        {
            return ErrorMessages.Describe(ex);
        }

        // トレイの「終了」と同じ手順で終了する（設定の保存・自動切り替えの停止などを済ませる）
        _applicationLifetime.StopApplication();
        return null;
    }
}
