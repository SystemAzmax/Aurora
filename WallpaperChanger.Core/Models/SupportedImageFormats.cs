namespace WallpaperChanger.Core.Models;

/// <summary>
/// 壁紙として扱う画像形式。
/// </summary>
/// <remarks>
/// WEBP・HEIC・AVIF は、Windows にその形式のコーデック（Microsoft Store の拡張機能）が入っていないと読めない。
/// </remarks>
public static class SupportedImageFormats
{
    public static IReadOnlySet<string> Extensions { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".bmp", ".webp", ".heic", ".heif", ".avif" };

    /// <summary>
    /// Windows の壁紙にそのまま渡すと表示されるか分からない形式（HEIC・AVIF）。
    /// 1 枚表示でも、JPEG に変換してから壁紙にする。
    /// </summary>
    private static readonly HashSet<string> ConversionRequiredExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".heic", ".heif", ".avif" };

    public static bool IsSupported(string path) =>
        Extensions.Contains(Path.GetExtension(path));

    /// <summary>壁紙にする前に、JPEG に変換する必要がある形式か。</summary>
    public static bool RequiresConversion(string path) =>
        ConversionRequiredExtensions.Contains(Path.GetExtension(path));
}
