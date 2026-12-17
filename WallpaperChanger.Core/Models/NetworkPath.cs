namespace WallpaperChanger.Core.Models;

/// <summary>
/// パスがネットワーク上（UNC パスやネットワークドライブ）かを判定する。
/// ネットワーク上のフォルダにアクセスすると、Windows の認証情報が相手のサーバーに送られることがあるため、
/// 人から受け取った設定を読み込むときに確かめる。
/// </summary>
public static class NetworkPath
{
    /// <summary>
    /// ネットワーク上のパスか。<c>\\server\share</c>、<c>\\?\UNC\...</c> などの UNC パスと、
    /// ネットワークドライブに割り当てたドライブ文字のパスを、ネットワーク上とみなす。
    /// <c>\\?\</c>、<c>\\.\</c>、<c>\??\</c> で始まるパスは、<c>\\?\C:\</c> のようにドライブ文字が続く場合だけ、そのドライブで判定し、
    /// それ以外（<c>\??\UNC\server\share</c> など）はすべてネットワーク上とみなす。
    /// </summary>
    public static bool IsNetwork(string path) => IsNetwork(path, IsNetworkDrive);

    /// <param name="path">判定するパス。</param>
    /// <param name="isNetworkDrive">ドライブのルート（<c>X:\</c>）がネットワークドライブか（テストで差し替えるためのもの）。</param>
    internal static bool IsNetwork(string path, Func<string, bool> isNetworkDrive)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        string normalized = path.Trim().Replace('/', '\\');

        // \\?\ と \\.\ は Win32 のデバイスパス、\??\ は NT のオブジェクト名前空間のパス。どれも UNC を指せる
        if (normalized.StartsWith(@"\\?\", StringComparison.Ordinal)
            || normalized.StartsWith(@"\\.\", StringComparison.Ordinal)
            || normalized.StartsWith(@"\??\", StringComparison.Ordinal))
        {
            string rest = normalized[4..];
            if (!HasDriveLetter(rest))
            {
                // \\?\UNC\server\share や、\\.\pipe などのデバイスのパス
                return true;
            }

            normalized = rest;
        }
        else if (normalized.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return true;
        }

        return HasDriveLetter(normalized) && isNetworkDrive($@"{char.ToUpperInvariant(normalized[0])}:\");
    }

    private static bool HasDriveLetter(string path) =>
        path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':';

    private static bool IsNetworkDrive(string root)
    {
        try
        {
            return new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
