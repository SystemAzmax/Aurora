namespace WallpaperChanger.Infrastructure.Imaging;

/// <summary>
/// 指定した長さより先を読ませない、読み取り専用のストリーム。
/// 画像のファイルサイズは開いたときに検査するが、ほかのプロセスの書き込みを妨げないよう共有して開くため、
/// 検査のあとでファイルが大きくなることがある。デコーダーにはこのストリームを渡し、検査した長さまでしか読ませない。
/// </summary>
/// <remarks>包んだストリームは閉じない（開いた側が閉じる）。</remarks>
public sealed class LengthLimitedStream : Stream
{
    private readonly Stream _inner;
    private readonly long _length;

    /// <param name="inner">読み取るストリーム。シークできること。</param>
    /// <param name="length">読ませる長さ（検査したファイルサイズ）。</param>
    public LengthLimitedStream(Stream inner, long length)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        if (!inner.CanRead || !inner.CanSeek)
        {
            throw new ArgumentException("読み取りとシークができるストリームを指定してください。", nameof(inner));
        }

        _inner = inner;
        _length = length;
    }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => _length;

    public override long Position
    {
        get => _inner.Position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _inner.Position = value;
        }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        long remaining = _length - _inner.Position;
        if (remaining <= 0)
        {
            return 0;
        }

        return _inner.Read(buffer[..(int)Math.Min(buffer.Length, remaining)]);
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        long position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _inner.Position + offset,
            SeekOrigin.End => _length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin), origin, null),
        };

        Position = position;
        return position;
    }

    public override void Flush()
    {
        // 読み取り専用のため、書き出すものは無い
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
