using WallpaperChanger.Core.Models;

namespace WallpaperChanger.Core.Interfaces;

/// <summary>
/// アプリケーション設定の読み込み・保存を行う。
/// 設定は不変オブジェクトで、変更は <see cref="UpdateAsync"/> を通じてのみ行う。
/// </summary>
public interface ISettingsService
{
    /// <summary>現在の設定。<see cref="LoadAsync"/> 前は既定値。</summary>
    AppSettings Current { get; }

    /// <summary>
    /// 直前の <see cref="LoadAsync"/> で設定ファイルを読めず既定値を使った場合の、ユーザー向けの説明。問題が無ければ null。
    /// </summary>
    string? LoadWarning { get; }

    /// <summary>
    /// 設定が変更された（保存された）ときに、保存した順に発生する。受け取る処理が終わるまで次の保存を始めないため、
    /// その中で <see cref="UpdateAsync"/> の完了を待って止まってはいけない。
    /// </summary>
    event EventHandler<AppSettings>? SettingsChanged;

    /// <summary>
    /// 保存先から設定を読み込む。ファイルが無い・読めない・壊れている場合は既定値を使用する
    /// （読めない・壊れている場合は <see cref="LoadWarning"/> に理由を設定する）。
    /// </summary>
    Task LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>設定を変更して保存する。</summary>
    Task UpdateAsync(Func<AppSettings, AppSettings> update, CancellationToken cancellationToken = default);

    /// <summary>今の設定を、指定したファイルに書き出す（設定ファイルと同じ形式）。ほかの PC や入れ直したあとに読み込むためのもの。</summary>
    /// <param name="filePath">書き出し先のファイル。あれば上書きする。</param>
    Task ExportAsync(string filePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// <see cref="ExportAsync"/> で書き出したファイルを読む。今の設定は変えない（置き換えるのは <see cref="ImportAsync"/>）。
    /// 読み込む前に、中身（ネットワーク上のフォルダなど）を利用者に確かめてもらうために分けている。
    /// ファイルがこのアプリの設定ファイルでない・壊れている場合は <see cref="InvalidDataException"/> を投げる。
    /// </summary>
    /// <param name="filePath">読み込むファイル。</param>
    Task<AppSettings> ReadImportFileAsync(string filePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// <see cref="ReadImportFileAsync"/> で読んだ設定で、今の設定をすべて置き換えて保存する。
    /// ただし、ロック画面にも壁紙を使うかは今の設定のままにする（元のロック画面に戻せないため、オンにするときは利用者に確かめる）。
    /// </summary>
    Task ImportAsync(AppSettings imported, CancellationToken cancellationToken = default);
}
