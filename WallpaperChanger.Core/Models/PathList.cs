namespace WallpaperChanger.Core.Models;

/// <summary>
/// フォルダ・画像のパス一覧の追加・削除（正規化と重複排除）と、読み込んだ一覧の補正。
/// </summary>
internal static class PathList
{
    public static IReadOnlyList<string> Add(IReadOnlyList<string> paths, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        string normalized = Normalize(path);
        return paths.Contains(normalized, StringComparer.OrdinalIgnoreCase) ? paths : [.. paths, normalized];
    }

    public static IReadOnlyList<string> Remove(IReadOnlyList<string> paths, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        string normalized = Normalize(path);
        return [.. paths.Where(p => !string.Equals(p, normalized, StringComparison.OrdinalIgnoreCase))];
    }

    /// <summary>読み込んだ一覧から、null と空の値を除く。一覧そのものが無ければ空の一覧にする。</summary>
    public static IReadOnlyList<string> RemoveBlank(IReadOnlyList<string>? paths) => paths switch
    {
        null => [],
        _ when paths.Any(string.IsNullOrWhiteSpace) => [.. paths.Where(p => !string.IsNullOrWhiteSpace(p))],
        _ => paths,
    };

    private static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}
