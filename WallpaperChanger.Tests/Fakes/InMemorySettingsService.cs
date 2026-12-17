using WallpaperChanger.Core.Interfaces;
using WallpaperChanger.Core.Models;

namespace WallpaperChanger.Tests.Fakes;

/// <summary>
/// メモリ上だけで動作する ISettingsService。
/// </summary>
internal sealed class InMemorySettingsService(AppSettings? initial = null) : ISettingsService
{
    public AppSettings Current { get; private set; } = initial ?? new AppSettings();

    public int UpdateCount { get; private set; }

    public string? LoadWarning { get; set; }

    /// <summary>設定すると、<see cref="UpdateAsync"/> がこの例外で失敗し、設定は変わらない（保存の失敗を試すため）。</summary>
    public Exception? UpdateException { get; set; }

    public event EventHandler<AppSettings>? SettingsChanged;

    public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <summary>
    /// 設定すると、<see cref="UpdateAsync"/> は設定を変える前にこれが返す Task を待つ。Task が失敗すると、設定は変わらない
    /// （保存が終わる順番や、途中の失敗を試すため）。
    /// </summary>
    public Func<Task>? BeforeUpdate { get; set; }

    public async Task UpdateAsync(Func<AppSettings, AppSettings> update, CancellationToken cancellationToken = default)
    {
        if (UpdateException is { } exception)
        {
            throw exception;
        }

        if (BeforeUpdate is { } beforeUpdate)
        {
            await beforeUpdate();
        }

        Current = update(Current);
        UpdateCount++;
        SettingsChanged?.Invoke(this, Current);
    }

    /// <summary><see cref="ExportAsync"/> で書き出したファイルと、そのときの設定。</summary>
    public List<(string FilePath, AppSettings Settings)> Exported { get; } = [];

    /// <summary><see cref="ReadImportFileAsync"/> で読むファイルの設定（ファイルのパスごと）。無いパスは <see cref="InvalidDataException"/> にする。</summary>
    public Dictionary<string, AppSettings> ImportFiles { get; } = [];

    public Task ExportAsync(string filePath, CancellationToken cancellationToken = default)
    {
        Exported.Add((filePath, Current));
        return Task.CompletedTask;
    }

    public Task<AppSettings> ReadImportFileAsync(string filePath, CancellationToken cancellationToken = default) =>
        ImportFiles.TryGetValue(filePath, out AppSettings? imported)
            ? Task.FromResult(imported)
            : throw new InvalidDataException($"設定ファイルではありません: {filePath}");

    public Task ImportAsync(AppSettings imported, CancellationToken cancellationToken = default) =>
        UpdateAsync(_ => imported, cancellationToken);
}
