using WallpaperChanger.Core.Interfaces;
using WallpaperChanger.Core.Models;
using WallpaperChanger.Core.Services;

namespace WallpaperChanger.Tests.Core;

public class ImageSelectorTests
{
    private static readonly string[] Images = [@"C:\w\1.jpg", @"C:\w\2.png", @"C:\w\3.webp"];
    private static readonly string[] SixImages = [.. Enumerable.Range(1, 6).Select(i => $@"C:\w\{i}.jpg")];

    [Theory]
    [InlineData(null, @"C:\w\1.jpg")]
    [InlineData(@"C:\w\1.jpg", @"C:\w\2.png")]
    [InlineData(@"c:\W\2.PNG", @"C:\w\3.webp")]
    [InlineData(@"C:\w\3.webp", @"C:\w\1.jpg")]
    [InlineData(@"C:\other\x.jpg", @"C:\w\1.jpg")]
    public void 順送りは現在の次を選び末尾の次は先頭に戻る(string? current, string expected)
    {
        var selector = new SequentialImageSelector();

        Assert.Equal([expected], Select(selector, Images, current is null ? [] : [current], 1));
    }

    [Theory]
    [InlineData(@"C:\w\1a.jpg", @"C:\w\2.png")]
    [InlineData(@"C:\w\0.jpg", @"C:\w\1.jpg")]
    [InlineData(@"C:\w\9.jpg", @"C:\w\1.jpg")]
    public void 順送りで現在の画像が候補に無ければパス順でその次の画像を選ぶ(string current, string expected)
    {
        var selector = new SequentialImageSelector();

        Assert.Equal([expected], Select(selector, Images, [current], 1));
    }

    [Fact]
    public void 順送りの4枚は現在の組の最後の次から連続して選ぶ()
    {
        var selector = new SequentialImageSelector();

        Assert.Equal(SixImages[..4], Select(selector, SixImages, [], 4));
        Assert.Equal([SixImages[4], SixImages[5], SixImages[0], SixImages[1]],
            Select(selector, SixImages, SixImages[..4], 4));
    }

    [Fact]
    public void 候補が必要枚数より少なければ繰り返して埋める()
    {
        Assert.Equal([Images[0], Images[1], Images[2], Images[0]], Select(new SequentialImageSelector(), Images, [], 4));

        var random = Select(new RandomImageSelector(new Random(1)), Images, [], 4);
        Assert.Equal(4, random.Count);
        Assert.Equal(Images.Length, random.Distinct().Count());
    }

    [Fact]
    public void 候補が空なら空を返す()
    {
        Assert.Empty(Select(new SequentialImageSelector(), [], [], 4));
        Assert.Empty(Select(new RandomImageSelector(), [], [], 1));
    }

    [Fact]
    public void ランダムは候補が複数あれば現在の画像を選ばない()
    {
        var selector = new RandomImageSelector(new Random(1234));

        for (int i = 0; i < 200; i++)
        {
            string next = Assert.Single(Select(selector, Images, [Images[1]], 1));
            Assert.NotEqual(Images[1], next);
            Assert.Contains(next, Images);
        }
    }

    [Fact]
    public void ランダムの4枚は重複せず可能な限り現在の組以外から選ぶ()
    {
        var selector = new RandomImageSelector(new Random(7));
        string[] current = SixImages[..4];

        for (int i = 0; i < 100; i++)
        {
            IReadOnlyList<string> next = Select(selector, SixImages, current, 4);

            Assert.Equal(4, next.Distinct().Count());
            // 現在の組以外は 2 枚しかないので、その 2 枚は必ず含まれる
            Assert.Contains(SixImages[4], next);
            Assert.Contains(SixImages[5], next);
        }
    }

    [Fact]
    public void ランダムは全候補を選びうる()
    {
        var selector = new RandomImageSelector(new Random(42));

        var selected = Enumerable.Range(0, 200).Select(_ => Select(selector, Images, [], 1)[0]).ToHashSet();

        Assert.Equal(Images.Length, selected.Count);
    }

    [Fact]
    public void ランダムは候補が1件ならその画像を返す()
    {
        Assert.Equal(["only.jpg"], Select(new RandomImageSelector(), ["only.jpg"], ["only.jpg"], 1));
    }

    [Fact]
    public void ランダムはひと通り選ぶまで同じ画像を選ばず周の境目でも続けて選ばない()
    {
        string[] images = [.. Enumerable.Range(1, 7).Select(i => $@"C:\w\{i}.jpg")];
        var selector = new RandomImageSelector(new Random(5));
        RandomCycle? cycle = null;
        string[] current = [];
        var orders = new HashSet<string>();

        for (int round = 0; round < 50; round++)
        {
            var shown = new List<string>();
            for (int i = 0; i < images.Length; i++)
            {
                ImagePick pick = Assert.Single(selector.SelectNext(images, current, 1, cycle));
                Assert.DoesNotContain(pick.Path, current);
                shown.Add(pick.Path);
                current = [pick.Path];
                cycle = pick.Cycle;
            }

            Assert.Equal(images, shown.Order());
            orders.Add(string.Join('|', shown));
        }

        // 周ごとに順番が変わる
        Assert.True(orders.Count > 40);
    }

    [Fact]
    public void ランダムの4枚はひと通り選ぶまで前の組の画像を選ばない()
    {
        string[] images = [.. Enumerable.Range(1, 12).Select(i => $@"C:\w\{i}.jpg")];
        var selector = new RandomImageSelector(new Random(3));
        RandomCycle? cycle = null;
        var shown = new List<string>();

        for (int i = 0; i < 3; i++)
        {
            IReadOnlyList<ImagePick> picks = selector.SelectNext(images, [.. shown.TakeLast(4)], 4, cycle);
            shown.AddRange(picks.Select(p => p.Path));
            cycle = picks[^1].Cycle;
        }

        Assert.Equal(images.Order(), shown.Order());
    }

    [Fact]
    public void ランダムの周の途中で足した画像もその周か次の周で選ぶ()
    {
        string[] images = [.. Enumerable.Range(1, 10).Select(i => $@"C:\w\{i}.jpg")];
        var selector = new RandomImageSelector(new Random(9));
        RandomCycle? cycle = null;
        var shown = new List<string>();

        for (int i = 0; i < 22; i++)
        {
            // 5 枚目から画像が 1 枚増える
            ImagePick pick = selector.SelectNext(i < 5 ? images : [.. images, @"C:\w\new.jpg"], [.. shown.TakeLast(1)], 1, cycle)[0];
            shown.Add(pick.Path);
            cycle = pick.Cycle;
        }

        // 途中で足しても、最初の 10 枚はどれも重複しない
        Assert.Equal(10, shown.Take(10).Distinct().Count());
        Assert.Contains(@"C:\w\new.jpg", shown);
    }

    private static IReadOnlyList<string> Select(IImageSelector selector, string[] images, string[] current, int count) =>
        [.. selector.SelectNext(images, current, count).Select(p => p.Path)];
}
