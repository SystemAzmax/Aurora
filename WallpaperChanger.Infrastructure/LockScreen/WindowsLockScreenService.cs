using System.Globalization;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.Logging;
using WallpaperChanger.Core.Interfaces;
using WallpaperChanger.Infrastructure.Imaging;
using Windows.Storage;
using Windows.System.UserProfile;

namespace WallpaperChanger.Infrastructure.LockScreen;

/// <summary>
/// Windows の <see cref="UserProfilePersonalizationSettings"/> で、ロック画面の画像を設定する。
/// </summary>
/// <remarks>
/// <para>
/// 壁紙の画像をそのまま渡さず、アプリのデータ フォルダーに毎回別名でコピーしてから設定する。
/// 同じ名前のファイルを続けて設定すると失敗するため。また、壁紙フォルダの画像を利用者が消したり動かしたりしても、
/// ロック画面の設定に関わらないようにするため。
/// </para>
/// <para>
/// ロック画面が JPEG・PNG・BMP 以外（WebP など）を表示できるとは限らないため、それ以外の形式は JPEG に変換する。
/// パッケージ（MSIX）で動くときだけ使う。パッケージなしで動くとき（開発中の実行）は、ロック画面を変えない。
/// </para>
/// </remarks>
internal sealed partial class WindowsLockScreenService : ILockScreenService
{
    /// <summary>残しておくコピーの数（今の画像を含む）。Windows が読み終える前に消さないよう、直前のものも残す。</summary>
    internal const int FilesToKeep = 3;

    private const string FilePrefix = "lockscreen_";

    private static readonly HashSet<string> CopyableExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".bmp" };

    private readonly string _directory;
    private readonly Lazy<bool> _isSupported;
    private readonly Func<string, Task<bool>> _apply;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<WindowsLockScreenService> _logger;

    public WindowsLockScreenService(TimeProvider timeProvider, ILogger<WindowsLockScreenService> logger)
        : this(
            Path.Combine(AppDataLocation.Directory, "LockScreen"),
            () => AppDataLocation.IsPackaged && UserProfilePersonalizationSettings.IsSupported(),
            ApplyAsync,
            timeProvider,
            logger)
    {
    }

    /// <summary>テスト用。保存先、対応しているかの判定、ロック画面への設定を差し替える。</summary>
    internal WindowsLockScreenService(
        string directory,
        Func<bool> isSupported,
        Func<string, Task<bool>> apply,
        TimeProvider timeProvider,
        ILogger<WindowsLockScreenService> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(isSupported);
        _directory = directory;
        _apply = apply ?? throw new ArgumentNullException(nameof(apply));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _isSupported = new Lazy<bool>(() =>
        {
            try
            {
                return isSupported();
            }
            catch (Exception ex)
            {
                // Windows の版や構成によっては、問い合わせ自体が失敗することがある。そのときは使わない
                LogSupportCheckFailed(ex);
                return false;
            }
        });
    }

    public bool IsSupported => _isSupported.Value;

    public async Task SetImageAsync(string imagePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);
        if (!IsSupported)
        {
            throw new NotSupportedException("Changing the lock screen image is not supported.");
        }

        string copyPath = await Task.Run(() => CreateCopy(imagePath), cancellationToken).ConfigureAwait(false);
        bool applied;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            applied = await _apply(copyPath).ConfigureAwait(false);
        }
        catch
        {
            DeleteFile(copyPath);
            throw;
        }

        if (!applied)
        {
            DeleteFile(copyPath);
            throw new InvalidOperationException("Windows did not accept the lock screen image.");
        }

        DeleteOldFiles(copyPath);
    }

    private static async Task<bool> ApplyAsync(string path)
    {
        StorageFile file = await StorageFile.GetFileFromPathAsync(path);
        return await UserProfilePersonalizationSettings.Current.TrySetLockScreenImageAsync(file);
    }

    /// <summary>画像をデータ フォルダーに別名でコピーする。JPEG・PNG・BMP 以外は JPEG に変換する。</summary>
    private string CreateCopy(string imagePath)
    {
        Directory.CreateDirectory(_directory);

        string extension = Path.GetExtension(imagePath);
        bool copyAsIs = CopyableExtensions.Contains(extension);
        // 古いものは名前の順で消すため、UTC で名前を付ける（地方時では、夏時間の終わりなどで時計が戻ると順番が逆になる）
        string timestamp = _timeProvider.GetUtcNow().ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        string baseName = FilePrefix + timestamp;
        string outputExtension = copyAsIs ? extension.ToLowerInvariant() : ".jpg";

        // 同じ時刻（ミリ秒まで）に続けて設定しても、前と同じ名前にならないようにする
        string outputPath = Path.Combine(_directory, baseName + outputExtension);
        for (int i = 1; File.Exists(outputPath); i++)
        {
            outputPath = Path.Combine(_directory, $"{baseName}_{i}{outputExtension}");
        }

        string tempPath = outputPath + ".tmp";
        try
        {
            if (copyAsIs)
            {
                File.Copy(imagePath, tempPath, overwrite: true);
            }
            else
            {
                ConvertToJpeg(imagePath, tempPath);
            }

            File.Move(tempPath, outputPath);
        }
        catch
        {
            DeleteFile(tempPath);
            throw;
        }

        return outputPath;
    }

    /// <summary>
    /// JPEG に変換する。メタデータは引き継がないため、撮影時の向き（EXIF）は、ここで回転・反転して画素に反映しておく。
    /// </summary>
    private static void ConvertToJpeg(string sourcePath, string outputPath)
    {
        BitmapSource image;
        using (var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            // OnLoad で読み終えてからファイルを閉じる。向きもファイルを開いている間に読む
            BitmapFrame frame = BitmapDecoder.Create(source, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            image = ExifOrientation.Apply(frame, ExifOrientation.Read(frame));
        }

        var encoder = new JpegBitmapEncoder { QualityLevel = 95 };
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var output = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
        encoder.Save(output);
    }

    /// <summary>古いコピーを消す。新しいものから <see cref="FilesToKeep"/> 個を残す。</summary>
    private void DeleteOldFiles(string currentPath)
    {
        try
        {
            IEnumerable<FileInfo> oldFiles = new DirectoryInfo(_directory)
                .EnumerateFiles(FilePrefix + "*")
                .Where(f => !string.Equals(f.FullName, currentPath, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.Name, StringComparer.Ordinal) // 名前の時刻の順（コピーは元の画像の更新日時を引き継ぐため、日時では比べない）
                .Skip(FilesToKeep - 1);

            foreach (FileInfo file in oldFiles)
            {
                DeleteFile(file.FullName);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogDeleteFailed(ex, _directory);
        }
    }

    /// <summary>ファイルを消す。後片付けに過ぎないため、消せなくても投げずにログに残す（次の設定のときに消し直す）。</summary>
    private void DeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogDeleteFailed(ex, path);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "ロック画面の画像を変えられるかを確かめられませんでした")]
    private partial void LogSupportCheckFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "ロック画面用の古い画像を削除できませんでした: {Path}")]
    private partial void LogDeleteFailed(Exception exception, string path);
}
