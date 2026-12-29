using WallpaperChanger.Core.Interfaces;
using WallpaperChanger.Core.Models;

namespace WallpaperChanger.Core.Services;

/// <summary>
/// 候補の中からランダムに count 枚を重複なく選ぶ。候補をひと通り選び終えるまでは、同じ画像を選ばない（<see cref="RandomCycle"/>）。
/// 可能な限り現在表示している画像以外を選び、足りない場合のみ現在の画像や重複で補う。
/// </summary>
public sealed class RandomImageSelector : IImageSelector
{
    /// <summary>新しい周の先頭が現在の画像と重なるときに、種を選び直す回数の上限。</summary>
    private const int MaxSeedAttempts = 16;

    private readonly Random _random;

    public RandomImageSelector()
        : this(Random.Shared)
    {
    }

    /// <summary>テスト用にシード固定の乱数を差し込むためのコンストラクタ。</summary>
    internal RandomImageSelector(Random random)
    {
        _random = random ?? throw new ArgumentNullException(nameof(random));
    }

    public ImageSelectionMode Mode => ImageSelectionMode.Random;

    public IReadOnlyList<ImagePick> SelectNext(
        IReadOnlyList<string> images, IReadOnlyList<string> currentImages, int count, RandomCycle? cycle = null)
    {
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(currentImages);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

        if (images.Count == 0)
        {
            return [];
        }

        var current = new HashSet<string>(currentImages, StringComparer.OrdinalIgnoreCase);
        var selected = new List<ImagePick>(count);
        cycle ??= new RandomCycle(_random.NextInt64(), 0);

        // 1. この周でまだ選んでいない画像から選ぶ
        Take(images, current, count, cycle, selected);

        // 2. 足りなければ次の周を始め、現在の画像と、上で選んだ画像以外から選ぶ
        if (selected.Count < count)
        {
            var used = new HashSet<string>(current, StringComparer.OrdinalIgnoreCase);
            used.UnionWith(selected.Select(s => s.Path));
            cycle = StartCycle(images, used, count - selected.Count);
            Take(images, used, count - selected.Count, cycle, selected);
            cycle = selected.LastOrDefault(s => s.Cycle!.Seed == cycle.Seed)?.Cycle ?? cycle;
        }

        // 3. それでも足りなければ、現在表示している画像から補う
        if (selected.Count < count)
        {
            string[] shown = [.. images.Where(current.Contains)];
            _random.Shuffle(shown);
            selected.AddRange(shown.Take(count - selected.Count).Select(i => new ImagePick(i, cycle)));
        }

        // 4. 候補が count 枚未満の場合は重複を許して補う
        while (selected.Count < count)
        {
            selected.Add(new ImagePick(images[_random.Next(images.Count)], cycle));
        }

        return selected;
    }

    /// <summary>周の続きから、除く画像を飛ばして count 枚までを加える。</summary>
    private static void Take(
        IReadOnlyList<string> images, HashSet<string> skipped, int count, RandomCycle cycle, List<ImagePick> selected) =>
        selected.AddRange(images
            .Select(i => (Path: i, Order: GetOrder(cycle.Seed, i)))
            .Where(i => i.Order > cycle.Position && !skipped.Contains(i.Path))
            .OrderBy(i => i.Order)
            .Take(count)
            .Select(i => new ImagePick(i.Path, cycle with { Position = i.Order })));

    /// <summary>
    /// 新しい周を始める。飛ばした画像はその周では選ばれなくなるため、先頭に直前の画像が来ない種を探す。
    /// </summary>
    private RandomCycle StartCycle(IReadOnlyList<string> images, HashSet<string> used, int count)
    {
        // 候補がすべて使用中なら、どの種でも避けられない
        bool canAvoid = used.Count > 0 && !images.All(used.Contains);
        int leading = Math.Min(count, used.Count);
        var cycle = new RandomCycle(_random.NextInt64(), 0);
        for (int i = 1; canAvoid && i < MaxSeedAttempts; i++)
        {
            long seed = cycle.Seed;
            if (!images.OrderBy(image => GetOrder(seed, image)).Take(leading).Any(used.Contains))
            {
                break;
            }

            cycle = new RandomCycle(_random.NextInt64(), 0);
        }

        return cycle;
    }

    /// <summary>
    /// 周の中での画像の順番を決める番号（大文字と小文字は区別しない）。
    /// 再起動のあとも同じ番号になる必要があるため、起動ごとに変わる string.GetHashCode は使わない。
    /// </summary>
    private static ulong GetOrder(long seed, string path)
    {
        unchecked
        {
            // FNV-1a で文字を混ぜたあと、種の違いが順番全体に行き渡るよう、SplitMix64 の仕上げで混ぜる
            ulong hash = 14695981039346656037;
            foreach (char c in path)
            {
                hash = (hash ^ char.ToUpperInvariant(c)) * 1099511628211;
            }

            hash += (ulong)seed;
            hash = (hash ^ (hash >> 30)) * 0xBF58476D1CE4E5B9;
            hash = (hash ^ (hash >> 27)) * 0x94D049BB133111EB;
            return hash ^ (hash >> 31);
        }
    }
}
