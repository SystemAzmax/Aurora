namespace WallpaperChanger.Core.Models;

/// <summary>選んだ画像。</summary>
/// <param name="Path">画像のパス。</param>
/// <param name="Cycle">ランダムで、この画像まで選んだあとの周の状態。順送りでは null。</param>
public sealed record ImagePick(string Path, RandomCycle? Cycle = null);
