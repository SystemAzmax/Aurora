namespace WallpaperChanger.Core.Models;

/// <summary>
/// 画像の幅と高さ（ピクセル）。撮影時の向き（EXIF）を反映した、表示するときの縦横。
/// </summary>
public readonly record struct ImageDimensions(int Width, int Height);
