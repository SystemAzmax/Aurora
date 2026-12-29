using Microsoft.Extensions.Logging;
using WallpaperChanger.Core.Interfaces;
using WallpaperChanger.Core.Models;

namespace WallpaperChanger.Core.Services;

/// <summary>
/// モニターごとの設定と履歴に基づいて壁紙を切り替える。
/// 履歴を保持するため、アプリケーション内で 1 インスタンスとして登録する。
/// 履歴は最初の切り替えのときに <see cref="IWallpaperHistoryStore"/> から読み込み、切り替えで変わるたびに保存する。
/// </summary>
public sealed partial class WallpaperRotationService : IWallpaperRotationService, IDisposable
{
    /// <summary>
    /// スパン（複数モニターにまたがる 1 枚表示）の履歴のキー。スパンの履歴はモニターごとではなく、スパン全体で 1 つ持つ。
    /// モニターの ID（デバイスパス）とは重ならない値にする。
    /// </summary>
    internal const string SpanHistoryKey = "*span*";

    /// <summary>ログに使う、スパン全体の呼び方。</summary>
    private const string SpanName = "スパン";

    private readonly IMonitorService _monitorService;
    private readonly IWallpaperService _wallpaperService;
    private readonly IImageProvider _imageProvider;
    private readonly IWallpaperComposer _composer;
    private readonly ISettingsService _settingsService;
    private readonly IWallpaperHistoryStore _historyStore;
    private readonly Dictionary<ImageSelectionMode, IImageSelector> _selectors;
    private readonly IImageDimensionsReader _dimensionsReader;
    private readonly ILockScreenService _lockScreen;
    private readonly ILogger<WallpaperRotationService> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, WallpaperHistory> _histories = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 1 枚表示を、表示方法に合わせて作った画像で表示しているモニター（表示方法を Windows の設定のままに戻したときに表示し直すため）。
    /// _gate の内側でのみ読み書きする。
    /// </summary>
    private readonly HashSet<string> _fittedSingleImageMonitors = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 壁紙を隠している間に選んだ、モニターごとの壁紙のファイル。表示に戻すときに設定する。
    /// _gate の内側でのみ読み書きする。
    /// </summary>
    private readonly Dictionary<string, string> _deferredWallpapers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>向き・大きさの条件で候補を絞るときに、大きさを調べる画像の数の上限（1 回の切り替えで、フォルダの組ごと）。</summary>
    private const int MaxImagesToInspect = 48;

    /// <summary>
    /// 新しく選んだのに表示できなかった組（読めない画像を含むなど）。モニターの ID（スパンは <see cref="SpanHistoryKey"/>）ごと。
    /// 表示できなかった組は履歴に残らないため、これが無いと、順送りでは毎回同じ組を選び、先に進めなくなる。
    /// 次に選ぶときの基準にし、そのモニターで壁紙を表示できたら消す。_gate の内側でのみ読み書きする。
    /// </summary>
    private readonly Dictionary<string, WallpaperSelection> _failedSelections = new(StringComparer.OrdinalIgnoreCase);

    // 以下は _gate の内側でのみ読み書きする
    private bool _historiesLoaded;
    private int _savedHistoryVersion;

    public WallpaperRotationService(
        IMonitorService monitorService,
        IWallpaperService wallpaperService,
        IImageProvider imageProvider,
        IWallpaperComposer composer,
        ISettingsService settingsService,
        IWallpaperHistoryStore historyStore,
        IEnumerable<IImageSelector> selectors,
        IImageDimensionsReader dimensionsReader,
        ILockScreenService lockScreen,
        ILogger<WallpaperRotationService> logger)
    {
        ArgumentNullException.ThrowIfNull(selectors);

        _monitorService = monitorService ?? throw new ArgumentNullException(nameof(monitorService));
        _wallpaperService = wallpaperService ?? throw new ArgumentNullException(nameof(wallpaperService));
        _imageProvider = imageProvider ?? throw new ArgumentNullException(nameof(imageProvider));
        _composer = composer ?? throw new ArgumentNullException(nameof(composer));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _historyStore = historyStore ?? throw new ArgumentNullException(nameof(historyStore));
        _dimensionsReader = dimensionsReader ?? throw new ArgumentNullException(nameof(dimensionsReader));
        _lockScreen = lockScreen ?? throw new ArgumentNullException(nameof(lockScreen));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _selectors = selectors.ToDictionary(s => s.Mode);
    }

    public event EventHandler<WallpaperChangedEventArgs>? WallpaperChanged;

    public event EventHandler<WallpaperChangeProgressEventArgs>? ProgressChanged;

    public Task<WallpaperChangeResult> NextAsync(string? monitorId = null, CancellationToken cancellationToken = default) =>
        ExecuteForMonitorsAsync(
            monitorId, NextForMonitorAsync, (monitors, ct) => NextForSpanAsync(monitors, replayForward: true, ct), cancellationToken);

    public Task<WallpaperChangeResult> RefreshAsync(string? monitorId = null, CancellationToken cancellationToken = default)
    {
        // キャッシュに入っていない追加直後の画像も候補にする
        _imageProvider.Invalidate();
        return ExecuteForMonitorsAsync(
            monitorId,
            (monitor, ct) => NextForMonitorAsync(monitor, replayForward: false, ct),
            (monitors, ct) => NextForSpanAsync(monitors, replayForward: false, ct),
            cancellationToken);
    }

    public Task<WallpaperChangeResult> PreviousAsync(string? monitorId = null, CancellationToken cancellationToken = default) =>
        ExecuteForMonitorsAsync(monitorId, PreviousForMonitorAsync, PreviousForSpanAsync, cancellationToken);

    public Task<WallpaperChangeResult> ReapplyAsync(string monitorId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(monitorId);
        return ExecuteForMonitorsAsync(monitorId, ReapplyForMonitorAsync, ReapplyForSpanAsync, cancellationToken);
    }

    public Task<WallpaperChangeResult> ReplaceExcludedImagesAsync(CancellationToken cancellationToken = default) =>
        ExecuteForMonitorsAsync(monitorId: null, ReplaceExcludedForMonitorAsync, ReplaceExcludedForSpanAsync, cancellationToken);

    public async Task<IReadOnlyList<CurrentWallpaper>> GetCurrentWallpapersAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await LoadHistoriesAsync(cancellationToken).ConfigureAwait(false);
            IReadOnlyList<MonitorInfo> monitors = await _monitorService.GetMonitorsAsync(cancellationToken).ConfigureAwait(false);

            // スパンのモニターは、スパン全体の履歴の画像を表示している
            AppSettings settings = _settingsService.Current;
            WallpaperSelection? span = _histories.GetValueOrDefault(SpanHistoryKey)?.Current;
            return [.. monitors.Select(m => new CurrentWallpaper(
                m, IsSpanMonitor(settings, m) ? span : _histories.GetValueOrDefault(m.Id)?.Current))];
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task InheritHistoryAsync(string fromMonitorId, string toMonitorId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fromMonitorId);
        ArgumentException.ThrowIfNullOrWhiteSpace(toMonitorId);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await LoadHistoriesAsync(cancellationToken).ConfigureAwait(false);
            if (!_histories.TryGetValue(fromMonitorId, out WallpaperHistory? history)
                || history.IsEmpty
                || (_histories.TryGetValue(toMonitorId, out WallpaperHistory? existing) && !existing.IsEmpty))
            {
                return;
            }

            _histories.Remove(fromMonitorId);
            _histories[toMonitorId] = history;

            // 移しただけでは変更番号が変わらないため、変更の有無を見ずに保存する
            await SaveHistoriesAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SetWallpaperVisibleAsync(bool visible, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!visible)
            {
                await _wallpaperService.SetWallpaperEnabledAsync(false, cancellationToken).ConfigureAwait(false);
                LogWallpaperHidden();
                return;
            }

            await _wallpaperService.SetWallpaperEnabledAsync(true, cancellationToken).ConfigureAwait(false);

            // 画像の表示を戻しただけでは、隠す前の壁紙に戻らないことがあるため、モニターごとに設定し直す。
            // 隠している間に選んだ壁紙があれば、それを設定する
            IReadOnlyList<MonitorInfo> monitors = await _monitorService.GetMonitorsAsync(cancellationToken).ConfigureAwait(false);
            foreach (MonitorInfo monitor in monitors)
            {
                string? deferred = _deferredWallpapers.GetValueOrDefault(monitor.Id);
                string? path = deferred
                    ?? await _wallpaperService.GetWallpaperAsync(monitor.Id, cancellationToken).ConfigureAwait(false);
                if (path is null)
                {
                    continue;
                }

                try
                {
                    await _wallpaperService.SetWallpaperAsync(monitor.Id, path, cancellationToken).ConfigureAwait(false);

                    // 隠している間に選んだ壁紙は、ロック画面にもまだ設定していない
                    if (deferred is not null)
                    {
                        await UpdateLockScreenAsync(monitor, deferred, cancellationToken).ConfigureAwait(false);
                    }
                }
                catch (FileNotFoundException)
                {
                    // 隠す前の壁紙のファイルが消えている。次の切り替えで新しい壁紙になる
                    LogShownWallpaperMissing(monitor.DisplayName);
                }
            }

            _deferredWallpapers.Clear();
            LogWallpaperShown(monitors.Count);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    /// <summary>
    /// 設定で選んでいれば、メイン モニターの壁紙をロック画面にも設定する。壁紙を隠している間は設定しない（表示に戻すときに設定する）。
    /// ロック画面は付け足しの機能のため、設定できなくても壁紙の切り替えは失敗にせず、ログに残すだけにする。
    /// </summary>
    private async Task UpdateLockScreenAsync(MonitorInfo monitor, string wallpaperPath, CancellationToken cancellationToken)
    {
        AppSettings settings = _settingsService.Current;
        if (!monitor.IsPrimary || !settings.UseWallpaperForLockScreen || settings.IsWallpaperHidden || !_lockScreen.IsSupported)
        {
            return;
        }

        try
        {
            await _lockScreen.SetImageAsync(wallpaperPath, cancellationToken).ConfigureAwait(false);
            LogLockScreenChanged(wallpaperPath);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogLockScreenFailed(ex, wallpaperPath);
        }
    }

    /// <summary>
    /// 壁紙を Windows に設定する。壁紙を隠している間は設定せず、表示に戻すときのために覚えておく
    /// （設定すると、隠した壁紙が表示されてしまうため）。
    /// </summary>
    private Task SetOrDeferWallpaperAsync(string monitorId, string wallpaperPath, CancellationToken cancellationToken)
    {
        if (_settingsService.Current.IsWallpaperHidden)
        {
            _deferredWallpapers[monitorId] = wallpaperPath;
            return Task.CompletedTask;
        }

        _deferredWallpapers.Remove(monitorId);
        return _wallpaperService.SetWallpaperAsync(monitorId, wallpaperPath, cancellationToken);
    }

    /// <param name="action">スパンでないモニター 1 台ずつに行う処理。</param>
    /// <param name="spanAction">スパンに参加するモニター（接続中のすべて）にまとめて 1 回行う処理。</param>
    private async Task<WallpaperChangeResult> ExecuteForMonitorsAsync(
        string? monitorId,
        Func<MonitorInfo, CancellationToken, Task<WallpaperChangeStatus>> action,
        Func<IReadOnlyList<MonitorInfo>, CancellationToken, Task<WallpaperChangeStatus>> spanAction,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await LoadHistoriesAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await ExecuteForMonitorsCoreAsync(monitorId, action, spanAction, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                // 一部のモニターで失敗した場合やキャンセルされた場合も、それまでに変わった履歴は保存する
                await SaveHistoriesIfChangedAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary><see cref="ExecuteForMonitorsAsync"/> の本体。_gate の内側で呼ぶ。</summary>
    private async Task<WallpaperChangeResult> ExecuteForMonitorsCoreAsync(
        string? monitorId,
        Func<MonitorInfo, CancellationToken, Task<WallpaperChangeStatus>> action,
        Func<IReadOnlyList<MonitorInfo>, CancellationToken, Task<WallpaperChangeStatus>> spanAction,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<MonitorInfo> monitors = await _monitorService.GetMonitorsAsync(cancellationToken).ConfigureAwait(false);
        List<MonitorInfo> targets = monitorId is null
            ? [.. monitors]
            : [.. monitors.Where(m => string.Equals(m.Id, monitorId, StringComparison.OrdinalIgnoreCase))];

        if (targets.Count == 0)
        {
            LogNoTargetMonitor(monitorId ?? "(all)");
            return WallpaperChangeResult.Empty;
        }

        // スパンに参加するモニターは 1 枚の画像を分け合うため、対象に 1 台でも含まれていれば、接続中のすべてをまとめて 1 回で処理する
        AppSettings settings = _settingsService.Current;
        List<MonitorInfo> spanMonitors = [.. monitors.Where(m => IsSpanMonitor(settings, m))];
        List<ChangeUnit> units = [];
        foreach (MonitorInfo target in targets)
        {
            if (!spanMonitors.Contains(target))
            {
                units.Add(new ChangeUnit([target], IsSpan: false));
            }
            else if (!units.Any(u => u.IsSpan))
            {
                units.Add(new ChangeUnit(spanMonitors, IsSpan: true));
            }
        }

        // 1 台の失敗で他のモニターの切り替えを止めないよう、例外は集約して最後に送出する
        List<Exception> errors = [];
        List<MonitorChangeResult> results = [];
        try
        {
            for (int i = 0; i < units.Count; i++)
            {
                ChangeUnit unit = units[i];
                cancellationToken.ThrowIfCancellationRequested();
                ProgressChanged?.Invoke(this, new WallpaperChangeProgressEventArgs(i, units.Count, unit.Monitors[0]));
                try
                {
                    WallpaperChangeStatus status = unit.IsSpan
                        ? await spanAction(unit.Monitors, cancellationToken).ConfigureAwait(false)
                        : await action(unit.Monitors[0], cancellationToken).ConfigureAwait(false);
                    results.AddRange(unit.Monitors.Select(m => new MonitorChangeResult(m, status)));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    LogMonitorChangeFailed(ex, unit.IsSpan ? SpanName : unit.Monitors[0].DisplayName);
                    errors.Add(ex);
                }
            }
        }
        finally
        {
            // 失敗・キャンセルでも、進み具合の表示を終わらせる
            ProgressChanged?.Invoke(this, new WallpaperChangeProgressEventArgs(units.Count, units.Count, null));
        }

        // 接続されなくなったモニターの合成画像は、そのモニターでは合成されないため、ここで後片付けする
        _composer.DeleteDisconnectedMonitorFiles([.. monitors.Select(m => m.Id)]);

        if (errors.Count > 0)
        {
            throw new AggregateException("一部のモニターで壁紙の変更に失敗しました。", errors);
        }

        return new WallpaperChangeResult(results);
    }

    private Task<WallpaperChangeStatus> NextForMonitorAsync(MonitorInfo monitor, CancellationToken cancellationToken) =>
        NextForMonitorAsync(monitor, replayForward: true, cancellationToken);

    /// <param name="replayForward">「前へ」で戻った後に、進む履歴を表示するか。false なら新しく選び直す（進む履歴は破棄される）。</param>
    private async Task<WallpaperChangeStatus> NextForMonitorAsync(MonitorInfo monitor, bool replayForward, CancellationToken cancellationToken)
    {
        MonitorSettings settings = _settingsService.Current.GetMonitor(monitor.Id);
        if (!settings.HasAnyFolder())
        {
            LogNoFolders(monitor.DisplayName);
            return WallpaperChangeStatus.NoFolders;
        }

        WallpaperHistory history = GetHistory(monitor.Id);

        // 「前へ」で戻った後は、まず履歴を進める（レイアウトを変えた後は新しく選び直す）
        if (replayForward && history.Forward is { } forward && forward.Layout == settings.Layout && CanShow(forward))
        {
            history.TryMoveForward(out _);
            await ApplyAsync(monitor, forward, cancellationToken).ConfigureAwait(false);
            return WallpaperChangeStatus.Changed;
        }

        // 起動時の壁紙にも「前へ」で戻れるよう、最初の 1 件として記録する
        if (history.IsEmpty)
        {
            string? initial = await _wallpaperService.GetWallpaperAsync(monitor.Id, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(initial))
            {
                history.Push(WallpaperSelection.ForSingleImage(initial));
            }
        }

        IReadOnlyList<string?> current = GetSelectionBase(monitor.Id, history);
        IReadOnlyList<string?>? next = await SelectAvailableImagesAsync(
                monitor.DisplayName, settings, history, current, _ => true, CreateConditions(monitor, settings), cancellationToken)
            .ConfigureAwait(false);

        if (next is null)
        {
            LogNoImages(monitor.DisplayName);
            return WallpaperChangeStatus.NoImages;
        }

        var selection = new WallpaperSelection(settings.Layout, next);
        await ApplyNewSelectionAsync(monitor.Id, selection, () => ApplyAsync(monitor, selection, cancellationToken)).ConfigureAwait(false);
        history.Push(selection);
        return WallpaperChangeStatus.Changed;
    }

    /// <summary>
    /// 次の組を選ぶ基準にする組の画像。直前に表示できなかった組があればそれ、無ければ表示中の組。
    /// </summary>
    private IReadOnlyList<string?> GetSelectionBase(string key, WallpaperHistory history) =>
        _failedSelections.TryGetValue(key, out WallpaperSelection? failed) ? failed.Images : history.Current?.Images ?? [];

    /// <summary>
    /// 新しく選んだ組を表示する。表示できなければ、次に選ぶときの基準にするため覚えておき、例外はそのまま送出する。
    /// </summary>
    private async Task ApplyNewSelectionAsync(string key, WallpaperSelection selection, Func<Task> apply)
    {
        try
        {
            await apply().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _failedSelections[key] = selection;
            LogSelectionSkipped(selection.Images);
            throw;
        }
    }

    /// <summary>表示中の組のうち、表示しない画像に指定されたマスだけを選び直す。</summary>
    private async Task<WallpaperChangeStatus> ReplaceExcludedForMonitorAsync(MonitorInfo monitor, CancellationToken cancellationToken)
    {
        AppSettings appSettings = _settingsService.Current;
        WallpaperHistory history = GetHistory(monitor.Id);
        if (history.Current is not { } current || !current.ShownImages.Any(appSettings.IsExcluded))
        {
            return WallpaperChangeStatus.NotRequired;
        }

        MonitorSettings settings = appSettings.GetMonitor(monitor.Id);
        if (!settings.HasAnyFolder())
        {
            LogNoFolders(monitor.DisplayName);
            return WallpaperChangeStatus.NoFolders;
        }

        // レイアウトを変えた後の組は、マスの並びが今の設定と合わないため、すべて選び直す
        if (current.Layout != settings.Layout)
        {
            return await NextForMonitorAsync(monitor, replayForward: false, cancellationToken).ConfigureAwait(false);
        }

        IReadOnlyList<string?> images = current.Images;
        IReadOnlyList<string?>? next = await SelectAvailableImagesAsync(
                monitor.DisplayName,
                settings,
                history,
                images,
                i => i < images.Count && images[i] is { } image && appSettings.IsExcluded(image),
                CreateConditions(monitor, settings),
                cancellationToken)
            .ConfigureAwait(false);

        if (next is null)
        {
            // 選び直せる画像が無ければ、黒にせず今の表示を残す
            LogNoImages(monitor.DisplayName);
            return WallpaperChangeStatus.NoImages;
        }

        var selection = new WallpaperSelection(settings.Layout, next);
        await ApplyAsync(monitor, selection, cancellationToken).ConfigureAwait(false);
        history.Push(selection);
        return WallpaperChangeStatus.Changed;
    }

    /// <summary>
    /// <see cref="SelectImagesAsync"/> で選ぶ。キャッシュされた候補が、その後に削除・移動されていた場合は列挙し直して選び直す。
    /// </summary>
    /// <param name="name">ログに使う、表示先（モニター・スパン）の名前。</param>
    private async Task<IReadOnlyList<string?>?> SelectAvailableImagesAsync(
        string name,
        MonitorSettings settings,
        WallpaperHistory history,
        IReadOnlyList<string?> current,
        Func<int, bool> shouldSelect,
        ImageConditions? conditions,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<string?>? next = await SelectImagesAsync(settings, history, current, shouldSelect, conditions, cancellationToken).ConfigureAwait(false);

        // 選び直したマスの画像だけを確かめる（選び直さなかったマスは、ここでは差し替えないため）
        if (next is not null && !Enumerable.Range(0, next.Count).Where(shouldSelect).Select(i => next[i]).OfType<string>().All(_imageProvider.Exists))
        {
            LogStaleImageList(name);
            _imageProvider.Invalidate();
            next = await SelectImagesAsync(settings, history, current, shouldSelect, conditions, cancellationToken).ConfigureAwait(false);
        }

        return next;
    }

    /// <summary>
    /// 表示する画像を選ぶ。null の要素は画像を置かないマス（黒）を表す。表示しない画像に指定された画像は選ばない。
    /// 設定済みのフォルダに対応画像が 1 枚も無い場合は null を返し、今の表示を残す。
    /// </summary>
    /// <param name="history">ランダムの周の状態を読み書きする履歴。</param>
    /// <param name="current">今表示している組の画像。</param>
    /// <param name="shouldSelect">マス（の番号）を選び直すか。選び直さないマスは <paramref name="current"/> の画像のままにする。</param>
    /// <param name="conditions">候補を絞る条件（向き・大きさ）。null なら絞らない。</param>
    /// <remarks>
    /// 分割表示では、どの区画にも専用フォルダが無ければ全マスを 1 枚表示のフォルダから選ぶ。
    /// 1 つでも専用フォルダがあれば、専用フォルダの無い区画のマスは黒にする。
    /// 同じフォルダを使うマス（16 分割の同じ区画の 4 マスなど）はまとめて選び、マス同士で同じ画像が並ばないようにする。
    /// </remarks>
    private async Task<IReadOnlyList<string?>?> SelectImagesAsync(
        MonitorSettings settings,
        WallpaperHistory history,
        IReadOnlyList<string?> current,
        Func<int, bool> shouldSelect,
        ImageConditions? conditions,
        CancellationToken cancellationToken)
    {
        IImageSelector selector = GetSelector(settings.SelectionMode);
        IReadOnlyList<string>[] tileFolders = GetTileFolders(settings);
        var excluded = new HashSet<string>(_settingsService.Current.ExcludedImages, StringComparer.OrdinalIgnoreCase);

        // 1. 選び直すマスの取得元（フォルダの組）ごとに、表示しない画像を除いて列挙する
        var pools = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (IReadOnlyList<string> folders in Enumerable.Range(0, tileFolders.Length)
                     .Where(shouldSelect).Select(i => tileFolders[i]).Where(f => f.Count > 0))
        {
            string key = GetPoolKey(folders);
            if (!pools.ContainsKey(key))
            {
                IReadOnlyList<string> images = await _imageProvider
                    .GetImagesAsync(folders, settings.IncludeSubfolders, cancellationToken)
                    .ConfigureAwait(false);
                pools[key] = excluded.Count == 0 ? images : [.. images.Where(i => !excluded.Contains(i))];
            }
        }

        // フォルダの移動・ドライブの切断などで画像が見つからない場合は、黒にせず今の表示を残す
        if (pools.Values.Any(p => p.Count == 0))
        {
            return null;
        }

        // 2. 同じ取得元のマスをまとめて選ぶ（フォルダの無いマスは null = 黒のまま）
        string?[] result =
        [
            .. Enumerable.Range(0, tileFolders.Length).Select(i => shouldSelect(i) || i >= current.Count ? null : current[i]),
        ];
        IEnumerable<IGrouping<string, int>> groups = Enumerable.Range(0, tileFolders.Length)
            .Where(i => tileFolders[i].Count > 0)
            .GroupBy(i => GetPoolKey(tileFolders[i]), StringComparer.OrdinalIgnoreCase)
            .Where(g => pools.ContainsKey(g.Key));

        history.KeepRandomCycles(tileFolders.Select(GetPoolKey).ToHashSet(StringComparer.OrdinalIgnoreCase));
        foreach (IGrouping<string, int> group in groups)
        {
            // 選び直さないマスの画像も今の表示として渡し、残るマスと同じ画像を選ばない（順送りでは続きから選ぶ）ようにする
            int[] tiles = [.. group.Where(shouldSelect)];
            string[] groupCurrent = [.. group.Where(i => i < current.Count).Select(i => current[i]).OfType<string>()];
            RandomCycle? cycle = history.GetRandomCycle(group.Key);
            IReadOnlyList<ImagePick> picked = conditions is null
                ? selector.SelectNext(pools[group.Key], groupCurrent, tiles.Length, cycle)
                : await SelectMatchingAsync(selector, pools[group.Key], groupCurrent, tiles.Length, cycle, conditions, cancellationToken)
                    .ConfigureAwait(false);

            // 表示できなかった画像をすぐに選び直さないよう、表示できたかを待たずに進める
            if (picked[^1].Cycle is { } nextCycle)
            {
                history.SetRandomCycle(group.Key, nextCycle);
            }

            for (int j = 0; j < tiles.Length; j++)
            {
                result[tiles[j]] = picked[j].Path;
            }
        }

        // 1 枚も置けない組は表示できない（設定を変えて、選び直すマスのフォルダが無くなった場合など）
        return result.Any(r => r is not null) ? result : null;
    }

    /// <summary>
    /// 向き・大きさの条件に合う画像を count 枚選ぶ。
    /// フォルダの画像は数千枚になることがあるため、すべてを先に調べず、選び方の順（ランダムなら無作為な順、順送りなら続きから）で
    /// 候補を出し、前から順に大きさを調べる。調べるのは <see cref="MaxImagesToInspect"/> 枚まで。
    /// </summary>
    /// <remarks>
    /// 条件に合う画像が 1 枚も無ければ、条件を使わずに選ぶ（壁紙が変わらなくならないように）。
    /// 分割表示で合う画像が足りなければ、合わなかった候補で補う。どちらも候補の順を保つため、順送りでは続きから進む。
    /// </remarks>
    private async Task<IReadOnlyList<ImagePick>> SelectMatchingAsync(
        IImageSelector selector,
        IReadOnlyList<string> pool,
        IReadOnlyList<string> current,
        int count,
        RandomCycle? cycle,
        ImageConditions conditions,
        CancellationToken cancellationToken)
    {
        int candidateCount = Math.Max(count, Math.Min(pool.Count, Math.Max(MaxImagesToInspect, count * 3)));
        ImagePick[] candidates =
        [
            .. selector.SelectNext(pool, current, candidateCount, cycle).DistinctBy(c => c.Path, StringComparer.OrdinalIgnoreCase),
        ];

        var accepted = new List<int>(count);
        for (int i = 0; i < candidates.Length && accepted.Count < count; i++)
        {
            if (await ReadDimensionsAsync(candidates[i].Path, cancellationToken).ConfigureAwait(false) is { } dimensions
                && conditions.Accepts(dimensions))
            {
                accepted.Add(i);
            }
        }

        if (accepted.Count == 0)
        {
            LogNoMatchingImages(conditions.MatchOrientation, conditions.SkipSmallImages);
        }

        // 足りない分は、合わなかった候補のうち前のものから補う（候補の順のまま並べる。合う画像が無ければ、すべて前のものになる）
        var chosen = new SortedSet<int>(accepted);
        for (int i = 0; i < candidates.Length && chosen.Count < count; i++)
        {
            chosen.Add(i);
        }

        List<ImagePick> picked = [.. chosen.Select(i => candidates[i])];

        // 候補が count 枚に満たない（フォルダの画像が少ない）場合は、選んだ画像を繰り返す
        for (int i = 0; picked.Count < count; i++)
        {
            picked.Add(picked[i]);
        }

        // 合う画像が足りず、まだ調べていない画像が残っていれば、次は調べた候補の続きから探す
        // （選んだ画像の続きからにすると、ランダムで同じ候補を調べ続け、合う画像になかなか届かないため）
        if (accepted.Count < count && candidates.Length < pool.Count)
        {
            picked[^1] = picked[^1] with { Cycle = candidates[^1].Cycle };
        }

        return picked;
    }

    /// <summary>
    /// 画像の大きさを調べる。読み取りで例外が出た画像も、読めない画像（null）として扱う。
    /// </summary>
    /// <remarks>
    /// 選んでいる途中の例外は、表示できなかった組（<see cref="_failedSelections"/>）として記録されないため、
    /// 外へ出すと、順送りでは毎回同じ候補を読み、先に進めなくなる。キャンセルだけはそのまま投げる。
    /// </remarks>
    private async Task<ImageDimensions?> ReadDimensionsAsync(string imagePath, CancellationToken cancellationToken)
    {
        try
        {
            return await _dimensionsReader.ReadAsync(imagePath, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogDimensionsReadFailed(ex, imagePath);
            return null;
        }
    }

    /// <summary>
    /// 向き・大きさの条件を使う場合の、条件の内容。1 枚表示はモニター、分割表示はマスの大きさと比べる。
    /// どちらの条件も使わない場合と、スパンでは null。
    /// </summary>
    private static ImageConditions? CreateConditions(MonitorInfo monitor, MonitorSettings settings)
    {
        if (!settings.MatchOrientation && !settings.SkipSmallImages)
        {
            return null;
        }

        (int columns, int rows) = settings.Layout.GetGridSize();
        return settings.Layout switch
        {
            WallpaperLayout.SingleImage => new ImageConditions(
                monitor.Width, monitor.Height, settings.SingleImageFit ?? ImageFit.Fill, settings.MatchOrientation, settings.SkipSmallImages),
            WallpaperLayout.Span => null,
            _ => new ImageConditions(
                Math.Max(1, monitor.Width / columns),
                Math.Max(1, monitor.Height / rows),
                settings.TileStyle.Fit,
                settings.MatchOrientation,
                settings.SkipSmallImages),
        };
    }

    /// <summary>マスごとの画像の取得元。空のリストはそのマスに画像を置かないことを表す。</summary>
    private static IReadOnlyList<string>[] GetTileFolders(MonitorSettings settings)
    {
        if (settings.Layout == WallpaperLayout.SingleImage)
        {
            return [settings.Folders];
        }

        return [.. Enumerable.Range(0, settings.Layout.GetTileCount()).Select(settings.GetEffectiveTileFolders)];
    }

    private static string GetPoolKey(IReadOnlyList<string> folders) => string.Join('|', folders);

    private async Task<WallpaperChangeStatus> ReapplyForMonitorAsync(MonitorInfo monitor, CancellationToken cancellationToken)
    {
        MonitorSettings settings = _settingsService.Current.GetMonitor(monitor.Id);

        // 1 枚表示を Windows の設定のまま表示している場合は、OS が新しい解像度に合わせて拡大縮小するため、作り直す必要がない
        // （表示方法に合わせて作った画像を表示している場合は、表示方法を Windows の設定に戻したところなので、元の画像に戻す）
        if (settings.Layout == WallpaperLayout.SingleImage
            && settings.SingleImageFit is null
            && !_fittedSingleImageMonitors.Contains(monitor.Id))
        {
            return WallpaperChangeStatus.NotRequired;
        }

        WallpaperHistory history = GetHistory(monitor.Id);
        if (history.Current is { } current && current.Layout == settings.Layout && CanShow(current))
        {
            // 同じ画像の組を、新しい解像度・表示方法で表示し直す（履歴は進めない）
            await ApplyAsync(monitor, current, cancellationToken).ConfigureAwait(false);
            return WallpaperChangeStatus.Changed;
        }

        return await NextForMonitorAsync(monitor, cancellationToken).ConfigureAwait(false);
    }

    private async Task<WallpaperChangeStatus> PreviousForMonitorAsync(MonitorInfo monitor, CancellationToken cancellationToken)
    {
        WallpaperHistory history = GetHistory(monitor.Id);

        while (history.TryMoveBack(out WallpaperSelection? previous))
        {
            if (CanShow(previous))
            {
                await ApplyAsync(monitor, previous, cancellationToken).ConfigureAwait(false);
                return WallpaperChangeStatus.Changed;
            }

            LogHistoryImageUnavailable(previous.Images);
        }

        LogNoPreviousWallpaper(monitor.DisplayName);
        return WallpaperChangeStatus.NoPreviousWallpaper;
    }

    private async Task ApplyAsync(MonitorInfo monitor, WallpaperSelection selection, CancellationToken cancellationToken)
    {
        // 1 枚表示は、表示方法を指定していなければ画像をそのまま渡し、Windows の「調整方法」で表示させる。
        // Windows の設定は全モニター共通のため、指定していればモニターの解像度に合わせた画像を作る
        MonitorSettings settings = _settingsService.Current.GetMonitor(monitor.Id);
        ImageFit? singleImageFit = selection.IsSingleImage ? settings.SingleImageFit : null;

        // Windows の壁紙がそのまま表示できるか分からない形式（HEIC・AVIF）は、Windows の調整方法に合わせて作った画像にする
        if (selection.IsSingleImage && singleImageFit is null && SupportedImageFormats.RequiresConversion(selection.Images[0]!))
        {
            singleImageFit = await _wallpaperService.GetWindowsFitAsync(cancellationToken).ConfigureAwait(false);
        }

        string wallpaperPath = selection.IsSingleImage && singleImageFit is null
            ? selection.Images[0]!
            : await ComposeAsync(monitor, selection, settings, singleImageFit, cancellationToken).ConfigureAwait(false);

        await SetOrDeferWallpaperAsync(monitor.Id, wallpaperPath, cancellationToken).ConfigureAwait(false);
        await UpdateLockScreenAsync(monitor, wallpaperPath, cancellationToken).ConfigureAwait(false);
        if (singleImageFit is null)
        {
            _fittedSingleImageMonitors.Remove(monitor.Id);
        }
        else
        {
            _fittedSingleImageMonitors.Add(monitor.Id);
        }

        _failedSelections.Remove(monitor.Id);
        LogWallpaperChanged(monitor.DisplayName, selection.Layout, selection.Images);
        WallpaperChanged?.Invoke(this, new WallpaperChangedEventArgs(monitor.Id, wallpaperPath, selection));
    }

    /// <summary>
    /// 組の画像を、モニターの解像度の 1 枚に合成する。
    /// 1 枚表示は表示方法に合わせて（余白は黒か、ぼかした画像）、分割表示はモニターの設定の収め方・間隔・色で合成する。
    /// </summary>
    /// <param name="singleImageFit">1 枚表示の表示方法（1 枚表示のときだけ使う）。</param>
    private Task<string> ComposeAsync(
        MonitorInfo monitor,
        WallpaperSelection selection,
        MonitorSettings settings,
        ImageFit? singleImageFit,
        CancellationToken cancellationToken)
    {
        (int columns, int rows) = selection.Layout.GetGridSize();
        WallpaperCompositionRequest request = selection.IsSingleImage
            ? new(monitor.Id, selection.Images, columns, rows, monitor.Width, monitor.Height,
                Fit: singleImageFit ?? ImageFit.Fill)
            : new(monitor.Id, selection.Images, columns, rows, monitor.Width, monitor.Height,
                Fit: settings.TileStyle.Fit, Gap: settings.TileStyle.Gap, GapColor: settings.TileStyle.GapColor,
                EmptyColor: settings.TileStyle.EmptyColor);
        return _composer.ComposeAsync(request, cancellationToken);
    }

    // ---- スパン（複数モニターにまたがる 1 枚表示） ----

    /// <param name="monitors">スパンに参加する接続中のモニター。</param>
    /// <param name="replayForward">「前へ」で戻った後に、進む履歴を表示するか。false なら新しく選び直す（進む履歴は破棄される）。</param>
    private async Task<WallpaperChangeStatus> NextForSpanAsync(
        IReadOnlyList<MonitorInfo> monitors, bool replayForward, CancellationToken cancellationToken)
    {
        SpanSettings span = _settingsService.Current.Span;
        if (span.Folders.Count == 0)
        {
            LogNoFolders(SpanName);
            return WallpaperChangeStatus.NoFolders;
        }

        WallpaperHistory history = GetHistory(SpanHistoryKey);
        if (replayForward && history.Forward is { } forward && CanShow(forward))
        {
            history.TryMoveForward(out _);
            await ApplySpanAsync(monitors, forward, cancellationToken).ConfigureAwait(false);
            return WallpaperChangeStatus.Changed;
        }

        // スパンの設定を、1 枚表示のモニターの設定と同じ形にして選ぶ
        MonitorSettings source = MonitorSettings.CreateDefault(SpanHistoryKey) with
        {
            Folders = span.Folders,
            IncludeSubfolders = span.IncludeSubfolders,
            SelectionMode = span.SelectionMode,
        };
        IReadOnlyList<string?>? next = await SelectAvailableImagesAsync(
                SpanName, source, history, GetSelectionBase(SpanHistoryKey, history), _ => true, conditions: null, cancellationToken)
            .ConfigureAwait(false);

        if (next is null)
        {
            LogNoImages(SpanName);
            return WallpaperChangeStatus.NoImages;
        }

        var selection = new WallpaperSelection(WallpaperLayout.Span, next);
        await ApplyNewSelectionAsync(SpanHistoryKey, selection, () => ApplySpanAsync(monitors, selection, cancellationToken))
            .ConfigureAwait(false);
        history.Push(selection);
        return WallpaperChangeStatus.Changed;
    }

    private async Task<WallpaperChangeStatus> PreviousForSpanAsync(IReadOnlyList<MonitorInfo> monitors, CancellationToken cancellationToken)
    {
        WallpaperHistory history = GetHistory(SpanHistoryKey);
        while (history.TryMoveBack(out WallpaperSelection? previous))
        {
            if (CanShow(previous))
            {
                await ApplySpanAsync(monitors, previous, cancellationToken).ConfigureAwait(false);
                return WallpaperChangeStatus.Changed;
            }

            LogHistoryImageUnavailable(previous.Images);
        }

        LogNoPreviousWallpaper(SpanName);
        return WallpaperChangeStatus.NoPreviousWallpaper;
    }

    /// <summary>
    /// 参加するモニターの接続・切断・配置・解像度や、収め方が変わると切り分ける位置が変わるため、同じ画像で作り直す。
    /// 表示中の画像が無ければ次の壁紙を表示する。
    /// </summary>
    private async Task<WallpaperChangeStatus> ReapplyForSpanAsync(IReadOnlyList<MonitorInfo> monitors, CancellationToken cancellationToken)
    {
        if (GetHistory(SpanHistoryKey).Current is { } current && CanShow(current))
        {
            await ApplySpanAsync(monitors, current, cancellationToken).ConfigureAwait(false);
            return WallpaperChangeStatus.Changed;
        }

        return await NextForSpanAsync(monitors, replayForward: true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>表示中の画像が表示しない画像に指定されていれば、選び直す。</summary>
    private Task<WallpaperChangeStatus> ReplaceExcludedForSpanAsync(IReadOnlyList<MonitorInfo> monitors, CancellationToken cancellationToken)
    {
        AppSettings settings = _settingsService.Current;
        return GetHistory(SpanHistoryKey).Current is { } current && current.ShownImages.Any(settings.IsExcluded)
            ? NextForSpanAsync(monitors, replayForward: false, cancellationToken)
            : Task.FromResult(WallpaperChangeStatus.NotRequired);
    }

    /// <summary>画像を参加するモニターの位置に合わせて切り分け、それぞれの壁紙に設定する。</summary>
    private async Task ApplySpanAsync(IReadOnlyList<MonitorInfo> monitors, WallpaperSelection selection, CancellationToken cancellationToken)
    {
        var request = new SpanCompositionRequest(
            selection.ShownImages.First(),
            [.. monitors.Select(m => new SpanMonitor(m.Id, m.Bounds, m.Width, m.Height))],
            _settingsService.Current.Span.Fit);
        IReadOnlyDictionary<string, string> paths = await _composer.ComposeSpanAsync(request, cancellationToken).ConfigureAwait(false);

        foreach (MonitorInfo monitor in monitors)
        {
            string wallpaperPath = paths[monitor.Id];
            await SetOrDeferWallpaperAsync(monitor.Id, wallpaperPath, cancellationToken).ConfigureAwait(false);
            await UpdateLockScreenAsync(monitor, wallpaperPath, cancellationToken).ConfigureAwait(false);
            _fittedSingleImageMonitors.Remove(monitor.Id);
            WallpaperChanged?.Invoke(this, new WallpaperChangedEventArgs(monitor.Id, wallpaperPath, selection));
        }

        _failedSelections.Remove(SpanHistoryKey);
        LogSpanChanged(monitors.Count, selection.Images);
    }

    private static bool IsSpanMonitor(AppSettings settings, MonitorInfo monitor) =>
        settings.GetMonitor(monitor.Id).Layout == WallpaperLayout.Span;

    /// <summary>1 回の処理の単位。スパンでないモニターは 1 台ずつ、スパンのモニターはまとめて 1 つ。</summary>
    private sealed record ChangeUnit(IReadOnlyList<MonitorInfo> Monitors, bool IsSpan);

    /// <summary>組の画像がすべて存在し、どれも表示しない画像に指定されていないか。</summary>
    private bool CanShow(WallpaperSelection selection)
    {
        AppSettings settings = _settingsService.Current;
        return selection.ShownImages.All(i => _imageProvider.Exists(i) && !settings.IsExcluded(i));
    }

    private WallpaperHistory GetHistory(string monitorId)
    {
        if (!_histories.TryGetValue(monitorId, out WallpaperHistory? history))
        {
            history = new WallpaperHistory();
            _histories[monitorId] = history;
        }

        return history;
    }

    /// <summary>保存した履歴を、最初の切り替えのときに 1 回だけ読み込む。_gate の内側で呼ぶ。</summary>
    private async Task LoadHistoriesAsync(CancellationToken cancellationToken)
    {
        if (_historiesLoaded)
        {
            return;
        }

        IReadOnlyList<WallpaperHistorySnapshot> snapshots = await _historyStore.LoadAsync(cancellationToken).ConfigureAwait(false);
        foreach (WallpaperHistorySnapshot snapshot in snapshots)
        {
            if (string.IsNullOrWhiteSpace(snapshot?.MonitorId))
            {
                continue;
            }

            WallpaperHistory history = WallpaperHistory.Restore(snapshot);
            if (!history.IsEmpty)
            {
                _histories[snapshot.MonitorId] = history;
            }
        }

        _historiesLoaded = true;
        _savedHistoryVersion = GetHistoryVersion();
    }

    /// <summary>前回の読み込み・保存から履歴が変わっていれば保存する。_gate の内側で呼ぶ。</summary>
    private async Task SaveHistoriesIfChangedAsync()
    {
        if (GetHistoryVersion() != _savedHistoryVersion)
        {
            await SaveHistoriesAsync().ConfigureAwait(false);
        }
    }

    /// <summary>全モニターの履歴を保存する。_gate の内側で呼ぶ。</summary>
    private async Task SaveHistoriesAsync()
    {
        int version = GetHistoryVersion();
        WallpaperHistorySnapshot[] snapshots = [.. _histories
            .Where(pair => !pair.Value.IsEmpty)
            .Select(pair => pair.Value.ToSnapshot(pair.Key))];

        // アプリの終了でキャンセルされた切り替えでも、そこまでの履歴は残す
        await _historyStore.SaveAsync(snapshots, CancellationToken.None).ConfigureAwait(false);
        _savedHistoryVersion = version;
    }

    /// <summary>全モニターの履歴の変更番号の合計。どれかの履歴が変わると増える（番号は減らないため）。</summary>
    private int GetHistoryVersion() => _histories.Values.Sum(h => h.Version);

    private IImageSelector GetSelector(ImageSelectionMode mode) =>
        _selectors.TryGetValue(mode, out IImageSelector? selector)
            ? selector
            : throw new InvalidOperationException($"選択モード '{mode}' に対応する IImageSelector が登録されていません。");

    [LoggerMessage(Level = LogLevel.Information, Message = "壁紙を変更しました: {Monitor} ({Layout}) -> {Images}")]
    private partial void LogWallpaperChanged(string monitor, WallpaperLayout layout, IReadOnlyList<string?> images);

    [LoggerMessage(Level = LogLevel.Information, Message = "スパンの壁紙を変更しました ({Count} 台): {Images}")]
    private partial void LogSpanChanged(int count, IReadOnlyList<string?> images);

    [LoggerMessage(Level = LogLevel.Warning, Message = "対象のモニターが見つかりません: {MonitorId}")]
    private partial void LogNoTargetMonitor(string monitorId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "壁紙フォルダが登録されていないためスキップします: {Monitor}")]
    private partial void LogNoFolders(string monitor);

    [LoggerMessage(Level = LogLevel.Warning, Message = "壁紙フォルダに対応画像がありません: {Monitor}")]
    private partial void LogNoImages(string monitor);

    [LoggerMessage(Level = LogLevel.Information, Message = "選んだ画像が見つからないため、壁紙フォルダを列挙し直して選び直します: {Monitor}")]
    private partial void LogStaleImageList(string monitor);

    [LoggerMessage(Level = LogLevel.Information, Message = "ロック画面の画像を変更しました: {Path}")]
    private partial void LogLockScreenChanged(string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "ロック画面の画像を変更できませんでした: {Path}")]
    private partial void LogLockScreenFailed(Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Information, Message = "向き・大きさの条件に合う画像が見つからないため、条件を使わずに選びます（向き: {MatchOrientation}、小さすぎる画像: {SkipSmallImages}）")]
    private partial void LogNoMatchingImages(bool matchOrientation, bool skipSmallImages);

    [LoggerMessage(Level = LogLevel.Warning, Message = "画像の大きさを調べられなかったため、条件に合わない画像として扱います: {Path}")]
    private partial void LogDimensionsReadFailed(Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Information, Message = "選んだ画像を表示できなかったため、次はこの画像の次から選びます: {Images}")]
    private partial void LogSelectionSkipped(IReadOnlyList<string?> images);

    [LoggerMessage(Level = LogLevel.Information, Message = "これ以上前の壁紙はありません: {Monitor}")]
    private partial void LogNoPreviousWallpaper(string monitor);

    [LoggerMessage(Level = LogLevel.Debug, Message = "履歴の画像が見つからない、または表示しない画像に指定されたためスキップします: {Images}")]
    private partial void LogHistoryImageUnavailable(IReadOnlyList<string?> images);

    [LoggerMessage(Level = LogLevel.Information, Message = "壁紙を隠しました")]
    private partial void LogWallpaperHidden();

    [LoggerMessage(Level = LogLevel.Warning, Message = "表示に戻す壁紙のファイルが見つかりません: {Monitor}")]
    private partial void LogShownWallpaperMissing(string monitor);

    [LoggerMessage(Level = LogLevel.Information, Message = "壁紙を表示に戻しました（モニター {Count} 台）")]
    private partial void LogWallpaperShown(int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "壁紙の変更に失敗しました: {Monitor}")]
    private partial void LogMonitorChangeFailed(Exception exception, string monitor);
}
