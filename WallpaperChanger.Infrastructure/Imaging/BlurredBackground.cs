using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WallpaperChanger.Core.Models;

namespace WallpaperChanger.Infrastructure.Imaging;

/// <summary>
/// 画像が枠を覆わないときに余白へ敷く、同じ画像を枠いっぱいに広げてぼかした背景を作る。
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>ぼかすと細部は消えるため、小さく縮めてからぼかし、枠の大きさに補間しながら広げる（4K でも計算とメモリが増えないように）。</item>
/// <item>ぼかしの計算（<see cref="BoxRadius"/>・<see cref="BoxPass"/>）は、CoverCropper リポジトリの
///   WebDeza.Imaging/Filters/BlurFilter.cs（ガウスぼかしを箱形ぼかし 3 回で近似する）から移した。</item>
/// <item>手前の画像が見分けられるよう、背景は少し暗くする。</item>
/// </list>
/// </remarks>
internal static class BlurredBackground
{
    private const int BytesPerPixel = 4; // Bgr32

    /// <summary>ぼかすときの画像の、長い辺の長さ（ピクセル）。</summary>
    private const int WorkLongSide = 160;

    /// <summary>ガウスぼかしの標準偏差（縮めた画像の長い辺に対する割合）。</summary>
    private const double SigmaRatio = 0.035;

    /// <summary>背景の明るさ（元の画像に対する割合）。</summary>
    internal const float Brightness = 0.7f;

    /// <summary>箱形ぼかしをかける回数（縦・横それぞれ）。</summary>
    private const int Passes = 3;

    /// <summary>枠の範囲に、画像を広げてぼかした背景を書き込む。</summary>
    /// <param name="image">画像全体（切り抜いていないもの）。</param>
    /// <param name="pixels">書き込み先（Bgr32）。</param>
    /// <param name="stride">書き込み先の 1 行のバイト数。</param>
    /// <param name="tile">書き込む範囲。</param>
    public static void Draw(BitmapSource image, byte[] pixels, int stride, PixelRect tile)
    {
        (float[] work, int workWidth, int workHeight) = CreateWorkImage(image, tile.Width, tile.Height);
        Blur(work, workWidth, workHeight, SigmaRatio * Math.Max(workWidth, workHeight));
        DrawScaled(work, workWidth, workHeight, pixels, stride, tile);
    }

    /// <summary>枠を覆うように中央を切り抜き、小さく縮めた画像を実数で返す。</summary>
    private static (float[] Pixels, int Width, int Height) CreateWorkImage(BitmapSource image, int tileWidth, int tileHeight)
    {
        double workScale = Math.Min(1.0, (double)WorkLongSide / Math.Max(tileWidth, tileHeight));
        int width = Math.Max(1, (int)Math.Round(tileWidth * workScale));
        int height = Math.Max(1, (int)Math.Round(tileHeight * workScale));

        // 枠と同じ縦横比になるように、画像の中央を切り抜く
        double cover = Math.Max((double)tileWidth / image.PixelWidth, (double)tileHeight / image.PixelHeight);
        int cropWidth = Math.Clamp((int)Math.Round(tileWidth / cover), 1, image.PixelWidth);
        int cropHeight = Math.Clamp((int)Math.Round(tileHeight / cover), 1, image.PixelHeight);
        BitmapSource cropped = new CroppedBitmap(image, new Int32Rect(
            (image.PixelWidth - cropWidth) / 2, (image.PixelHeight - cropHeight) / 2, cropWidth, cropHeight));
        BitmapSource scaled = new FormatConvertedBitmap(
            new TransformedBitmap(cropped, new ScaleTransform((double)width / cropWidth, (double)height / cropHeight)),
            PixelFormats.Bgr32, null, 0);

        // 拡大縮小の丸めで計算と 1 ピクセルずれることがあるため、実際の大きさを使う
        width = scaled.PixelWidth;
        height = scaled.PixelHeight;
        byte[] bytes = new byte[width * height * BytesPerPixel];
        scaled.CopyPixels(bytes, width * BytesPerPixel, 0);
        return (Array.ConvertAll(bytes, b => (float)b), width, height);
    }

    /// <summary>ガウスぼかし（箱形ぼかし 3 回の近似）を、横と縦にかける。</summary>
    internal static void Blur(float[] pixels, int width, int height, double sigma)
    {
        (int whole, float fraction) = BoxRadius(sigma);

        var a = new float[Math.Max(width, height) * BytesPerPixel];
        var b = new float[a.Length];
        for (int y = 0; y < height; y++)
        {
            int rowStart = y * width * BytesPerPixel;
            Array.Copy(pixels, rowStart, a, 0, width * BytesPerPixel);
            Array.Copy(BlurLine(a, b, width, whole, fraction), 0, pixels, rowStart, width * BytesPerPixel);
        }

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                Array.Copy(pixels, ((y * width) + x) * BytesPerPixel, a, y * BytesPerPixel, BytesPerPixel);
            }

            float[] result = BlurLine(a, b, height, whole, fraction);
            for (int y = 0; y < height; y++)
            {
                Array.Copy(result, y * BytesPerPixel, pixels, ((y * width) + x) * BytesPerPixel, BytesPerPixel);
            }
        }
    }

    /// <summary>
    /// 1 回の分散が σ² ÷ 3 になる箱の半径を、整数の部分 l と端数の重み a で返す。
    /// 箱の重みは、−l〜l が 1、±(l + 1) が a（0 ≦ a ＜ 1）。
    /// </summary>
    internal static (int Whole, float Fraction) BoxRadius(double sigma)
    {
        double v = sigma * sigma / Passes;

        // 端数なしの箱（幅 2l + 1）の分散は l(l + 1) ÷ 3。それが v 以下になるいちばん大きい l
        int l = (int)Math.Floor((Math.Sqrt(1 + (12 * v)) - 1) / 2);

        // 分散 = (l(l + 1)(2l + 1) ÷ 3 + 2a(l + 1)²) ÷ (2l + 1 + 2a) を v にする a
        double numerator = (v * ((2 * l) + 1)) - (l * (l + 1.0) * ((2 * l) + 1) / 3);
        double denominator = (2 * (l + 1.0) * (l + 1)) - (2 * v);
        double a = denominator > 0 ? numerator / denominator : 0;
        return (l, (float)Math.Clamp(a, 0, 1));
    }

    /// <summary>4 チャンネルが並んだ n 画素の線に、箱形ぼかしを 3 回かける。結果は a か b のどちらかで、それを返す。</summary>
    private static float[] BlurLine(float[] a, float[] b, int n, int whole, float fraction)
    {
        for (int pass = 0; pass < Passes; pass++)
        {
            BoxPass(a, b, n, whole, fraction);
            (a, b) = (b, a);
        }

        return a;
    }

    /// <summary>
    /// 1 回の箱形ぼかし。画像の外は端の画素を使う。内側の合計は、1 画素ずらすたびに足し引きして求める。
    /// </summary>
    private static void BoxPass(float[] src, float[] dst, int n, int l, float a)
    {
        double weight = (2 * l) + 1 + (2 * a);
        double s0 = 0, s1 = 0, s2 = 0;
        for (int k = -l; k <= l; k++)
        {
            int i = Math.Clamp(k, 0, n - 1) * BytesPerPixel;
            s0 += src[i];
            s1 += src[i + 1];
            s2 += src[i + 2];
        }

        for (int x = 0; x < n; x++)
        {
            int left = Math.Clamp(x - l - 1, 0, n - 1) * BytesPerPixel;
            int right = Math.Clamp(x + l + 1, 0, n - 1) * BytesPerPixel;
            int o = x * BytesPerPixel;
            dst[o] = (float)((s0 + (a * (src[left] + src[right]))) / weight);
            dst[o + 1] = (float)((s1 + (a * (src[left + 1] + src[right + 1]))) / weight);
            dst[o + 2] = (float)((s2 + (a * (src[left + 2] + src[right + 2]))) / weight);

            // 次の x の内側の合計: x − l の画素を抜き、x + l + 1 の画素を足す
            int drop = Math.Clamp(x - l, 0, n - 1) * BytesPerPixel;
            s0 += src[right] - src[drop];
            s1 += src[right + 1] - src[drop + 1];
            s2 += src[right + 2] - src[drop + 2];
        }
    }

    /// <summary>ぼかした画像を、隣り合う 4 画素で補間しながら枠の大きさに広げ、少し暗くして書き込む。</summary>
    private static void DrawScaled(float[] source, int width, int height, byte[] pixels, int stride, PixelRect tile)
    {
        for (int y = 0; y < tile.Height; y++)
        {
            (int y0, int y1, float fy) = Sample(y, tile.Height, height);
            int o = ((tile.Y + y) * stride) + (tile.X * BytesPerPixel);
            for (int x = 0; x < tile.Width; x++, o += BytesPerPixel)
            {
                (int x0, int x1, float fx) = Sample(x, tile.Width, width);
                int topLeft = ((y0 * width) + x0) * BytesPerPixel;
                int topRight = ((y0 * width) + x1) * BytesPerPixel;
                int bottomLeft = ((y1 * width) + x0) * BytesPerPixel;
                int bottomRight = ((y1 * width) + x1) * BytesPerPixel;
                for (int c = 0; c < 3; c++)
                {
                    float top = source[topLeft + c] + ((source[topRight + c] - source[topLeft + c]) * fx);
                    float bottom = source[bottomLeft + c] + ((source[bottomRight + c] - source[bottomLeft + c]) * fx);
                    pixels[o + c] = (byte)Math.Clamp(((top + ((bottom - top) * fy)) * Brightness) + 0.5f, 0f, 255f);
                }

                pixels[o + 3] = 0xFF;
            }
        }
    }

    /// <summary>広げた先の画素の中心に当たる、元の画像の隣り合う 2 画素と、その間の割合。</summary>
    private static (int First, int Second, float Fraction) Sample(int position, int targetLength, int sourceLength)
    {
        float center = Math.Clamp(((position + 0.5f) * sourceLength / targetLength) - 0.5f, 0f, sourceLength - 1);
        int first = (int)center;
        return (first, Math.Min(first + 1, sourceLength - 1), center - first);
    }
}
