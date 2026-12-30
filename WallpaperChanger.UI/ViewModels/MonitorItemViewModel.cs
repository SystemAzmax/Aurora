using WallpaperChanger.Core.Models;
using WallpaperChanger.UI.Resources;

namespace WallpaperChanger.UI.ViewModels;

/// <summary>
/// モニター一覧の 1 行分。
/// </summary>
public sealed class MonitorItemViewModel(MonitorInfo monitor, int number)
{
    public MonitorInfo Monitor { get; } = monitor ?? throw new ArgumentNullException(nameof(monitor));

    public string Id => Monitor.Id;

    /// <summary>画面配置順（左から 1, 2, ...）の番号。</summary>
    public int Number { get; } = number;

    public string DisplayName => Monitor.DisplayName;

    public string ResolutionText => Monitor.ResolutionText;

    public bool IsPrimary => Monitor.IsPrimary;

    public string Details => IsPrimary ? Localizer.Format(Strings.MonitorPrimaryDetailsFormat, ResolutionText) : ResolutionText;

    /// <summary>スクリーン リーダーが読み上げる、項目の名前。</summary>
    public override string ToString() => $"{Number}. {DisplayName}, {Details}";
}
