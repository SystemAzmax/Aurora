using WallpaperChanger.Core.Models;

namespace WallpaperChanger.Tests.Core;

public class NetworkPathTests
{
    [Theory]
    [InlineData(@"\\server\share")]
    [InlineData(@"\\server\share\photos")]
    [InlineData(@"//server/share")]
    [InlineData(@"\\?\UNC\server\share")]
    [InlineData(@"\\.\UNC\server\share")]
    [InlineData(@"\\.\pipe\name")]
    [InlineData(@"\??\UNC\server\share")]
    [InlineData(@"/??/UNC/server/share")]
    [InlineData(@"\??\GLOBALROOT\Device\Mup\server\share")]
    [InlineData(@"\\?\GLOBALROOT\Device\Mup\server\share")]
    [InlineData(@"\??\Z:\photos")]
    [InlineData(@"Z:\photos")]
    [InlineData(@"z:\photos")]
    [InlineData(@"\\?\Z:\photos")]
    public void UNCパスとネットワークドライブはネットワーク上とみなす(string path) =>
        Assert.True(NetworkPath.IsNetwork(path, IsZNetworkDrive));

    [Theory]
    [InlineData(@"C:\Users\me\Pictures")]
    [InlineData(@"D:\")]
    [InlineData(@"\\?\C:\photos")]
    [InlineData(@"\??\C:\photos")]
    [InlineData(@"\\.\C:\photos")]
    [InlineData(@"relative\photos")]
    [InlineData("")]
    [InlineData("   ")]
    public void ローカルのパスはネットワーク上とみなさない(string path) =>
        Assert.False(NetworkPath.IsNetwork(path, IsZNetworkDrive));

    private static bool IsZNetworkDrive(string root) => root == @"Z:\";
}
