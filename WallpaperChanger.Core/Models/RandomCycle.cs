namespace WallpaperChanger.Core.Models;

/// <summary>
/// 「ランダム」で、フォルダの画像をひと通り表示し終えるまで同じ画像を選ばないための、今の周の状態。
/// </summary>
/// <remarks>
/// 表示した画像の一覧は持たない。画像の順番は、乱数の種と画像のパスから計算した番号の順に決まるため、
/// 種と「どの番号まで進んだか」だけで続きが分かる。画像が何万枚あっても、保存する大きさは変わらない。
/// 画像を足したり消したりしても、ほかの画像の順番は変わらない。
/// </remarks>
/// <param name="Seed">この周の順番を決める乱数の種。</param>
/// <param name="Position">最後に選んだ画像の番号。これより大きい番号の画像が、この周でまだ選んでいない画像。</param>
public sealed record RandomCycle(long Seed, ulong Position);
