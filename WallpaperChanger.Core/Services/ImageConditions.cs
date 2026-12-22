using WallpaperChanger.Core.Models;

namespace WallpaperChanger.Core.Services;

/// <summary>
/// 壁紙の候補を、表示する先（1 枚表示ではモニター、分割表示ではマス）の向きと大きさで絞る条件。
/// </summary>
/// <param name="TargetWidth">表示する先の幅（ピクセル）。</param>
/// <param name="TargetHeight">表示する先の高さ（ピクセル）。</param>
/// <param name="Fit">表示する先への収め方（小さすぎるかの判断に使う）。</param>
/// <param name="MatchOrientation">表示する先と向き（横長・縦長）が合う画像だけを選ぶか。</param>
/// <param name="SkipSmallImages">小さすぎる画像を選ばないか。</param>
internal sealed record ImageConditions(int TargetWidth, int TargetHeight, ImageFit Fit, bool MatchOrientation, bool SkipSmallImages)
{
    /// <summary>
    /// 小さすぎるとみなす拡大の倍率。表示する先に収めるのに、これより大きく拡大する必要がある画像は選ばない。
    /// 細かく選べるようにすると設定が煩雑になるため、固定にする。
    /// </summary>
    internal const double MaxUpscale = 2.0;

    /// <summary>条件を満たすか。</summary>
    public bool Accepts(ImageDimensions image)
    {
        if (image.Width <= 0 || image.Height <= 0)
        {
            return false;
        }

        return (!MatchOrientation || HasMatchingOrientation(image))
               && (!SkipSmallImages || GetRequiredScale(image) <= MaxUpscale);
    }

    /// <summary>
    /// 向きが合うか。正方形の画像と、正方形の表示先は、どちらの向きにも合うとみなす。
    /// </summary>
    private bool HasMatchingOrientation(ImageDimensions image) =>
        image.Width == image.Height
        || TargetWidth == TargetHeight
        || (image.Width > image.Height) == (TargetWidth > TargetHeight);

    /// <summary>
    /// 表示する先に収めるのに要る拡大の倍率。画面を埋める・引き伸ばすでは長いほうに合わせ（大きいほうの倍率）、
    /// 全体を表示・中央に表示では画像全体を見せるため短いほうに合わせる（小さいほうの倍率）。
    /// </summary>
    private double GetRequiredScale(ImageDimensions image)
    {
        double scaleX = (double)TargetWidth / image.Width;
        double scaleY = (double)TargetHeight / image.Height;
        return Fit is ImageFit.Fill or ImageFit.Stretch ? Math.Max(scaleX, scaleY) : Math.Min(scaleX, scaleY);
    }
}
