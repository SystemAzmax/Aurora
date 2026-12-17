using WallpaperChanger.Infrastructure.Imaging;

namespace WallpaperChanger.Tests.Infrastructure;

public class LengthLimitedStreamTests
{
    [Fact]
    public void 指定した長さより先は読ませない()
    {
        using var inner = new MemoryStream([1, 2, 3, 4, 5, 6]);
        using var sut = new LengthLimitedStream(inner, 4);
        byte[] buffer = new byte[10];

        int read = sut.Read(buffer, 0, buffer.Length);

        Assert.Equal(4, read);
        Assert.Equal([1, 2, 3, 4], buffer[..4]);
        Assert.Equal(0, sut.Read(buffer, 0, buffer.Length));
        Assert.Equal(4, sut.Length);
    }

    [Fact]
    public void 検査のあとで大きくなったストリームも指定した長さまでしか読ませない()
    {
        using var inner = new MemoryStream();
        inner.Write([1, 2, 3]);
        inner.Position = 0;
        using var sut = new LengthLimitedStream(inner, inner.Length);

        // ほかのプロセスが書き足した状態
        inner.Position = inner.Length;
        inner.Write([4, 5, 6]);
        inner.Position = 0;

        using var copy = new MemoryStream();
        sut.CopyTo(copy);
        Assert.Equal([1, 2, 3], copy.ToArray());
    }

    [Fact]
    public void 末尾からのシークは指定した長さを基準にする()
    {
        using var inner = new MemoryStream([1, 2, 3, 4, 5, 6]);
        using var sut = new LengthLimitedStream(inner, 4);

        Assert.Equal(3, sut.Seek(-1, SeekOrigin.End));
        Assert.Equal(4, sut.ReadByte());
        Assert.Equal(-1, sut.ReadByte());
    }

    [Fact]
    public void 包んだストリームは閉じない()
    {
        using var inner = new MemoryStream([1, 2, 3]);

        new LengthLimitedStream(inner, 3).Dispose();

        Assert.True(inner.CanRead);
    }

    [Fact]
    public void 書き込みはできない()
    {
        using var inner = new MemoryStream([1, 2, 3]);
        using var sut = new LengthLimitedStream(inner, 3);

        Assert.False(sut.CanWrite);
        Assert.Throws<NotSupportedException>(() => sut.Write([1], 0, 1));
        Assert.Throws<NotSupportedException>(() => sut.SetLength(1));
    }
}
