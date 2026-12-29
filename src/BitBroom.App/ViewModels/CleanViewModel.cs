using System.Collections.ObjectModel;
using System.Windows.Data;
using BitBroom.App.Mvvm;
using BitBroom.Core.Catalog;
using BitBroom.Core.Engine;
using BitBroom.Core.Logging;
using BitBroom.Core.Settings;
using BitBroom.Core.Special;
using BitBroom.Core.Util;

namespace BitBroom.App.ViewModels;

public sealed class CategoryItemViewModel : ObservableObject
{
    private bool _isSelected;
    private long _sizeBytes = -1;
    private int _fileCount;
    private bool _notDetected;
    private bool _scanned;
    private string? _scanNote;

    public required CleanCategory Category { get; init; }

    public string Name => Category.Name;
    public string Description => Category.Description;
    public string GroupName => Category.Group switch
    {
        CategoryGroup.System => "系统",
        CategoryGroup.Browsers => "浏览器",
        CategoryGroup.Applications => "应用程序",
        CategoryGroup.GamingAndGpu => "游戏与显卡",
        CategoryGroup.Development => "开发工具",
        _ => "高级项目",
    };

    public RiskLevel Risk => Category.Risk;
    public string RiskLabel => Category.Risk switch
    {
        RiskLevel.Safe => "安全",
        RiskLevel.Moderate => "中等风险",
        _ => "高级风险",
    };

    public bool RequiresAdmin => Category.RequiresAdmin;
    public bool AdminLocked => Category.RequiresAdmin && !ElevationInfo.IsElevated;
    public string? Warning => Category.Warning;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public long SizeBytes
    {
        get => _sizeBytes;
        set
        {
            if (SetProperty(ref _sizeBytes, value))
            {
                OnPropertyChanged(nameof(SizeText));
            }
        }
    }

    public string SizeText => !_scanned
        ? ""
        : _notDetected
            ? AdminLocked ? "需要管理员权限" : "未安装"
            : ByteFormatter.Format(Math.Max(0, _sizeBytes));

    public int FileCount
    {
        get => _fileCount;
        set => SetProperty(ref _fileCount, value);
    }

    public bool NotDetected
    {
        get => _notDetected;
        set
        {
            if (SetProperty(ref _notDetected, value))
            {
                OnPropertyChanged(nameof(SizeText));
            }
        }
    }

    public bool Scanned
    {
        get => _scanned;
        set
        {
            if (SetProperty(ref _scanned, value))
            {
                OnPropertyChanged(nameof(SizeText));
            }
        }
    }

    public string? ScanNote
    {
        get => _scanNote;
        set => SetProperty(ref _scanNote, value);
    }
}

public sealed class CleanViewModel : ObservableObject
{
    private readonly CleaningEngine _engine = new();
    private readonly AppSettings _settings;
    private readonly Action<string> _setStatus;

    private CancellationTokenSource? _cts;
    private Dictionary<string, CategoryScanResult>? _lastScan;

    private bool _isBusy;
    private bool _hasScanned;
    private string _progressText = string.Empty;
    private long _selectedBytes;
    private string? _resultSummary;
    private string? _resultLogPath;
    private bool _confirmVisible;
    private string _confirmText = string.Empty;

    public ObservableCollection<CategoryItemViewModel> Categories { get; } = [];
    public ListCollectionView GroupedCategories { get; }

    public AsyncRelayCommand ScanCommand { get; }
    public AsyncRelayCommand CleanCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand SelectDefaultsCommand { get; }
    public RelayCommand SelectNoneCommand { get; }
    public RelayCommand ConfirmCleanCommand { get; }
    public RelayCommand CancelConfirmCommand { get; }
    public RelayCommand OpenLogCommand { get; }

    /// <summary>Invoked after a real (non-simulated) clean so the shell can refresh drive stats.</summary>
    public Action? OnCleanCompleted { get; init; }

    public CleanViewModel(AppSettings settings, Action<string> setStatus)
    {
        _settings = settings;
        _setStatus = setStatus;

        RebuildCategories();

        GroupedCategories = new ListCollectionView(Categories);
        GroupedCategories.GroupDescriptions.Add(new PropertyGroupDescription(nameof(CategoryItemViewModel.GroupName)));

        ScanCommand = new AsyncRelayCommand(ScanAsync, () => !_isBusy);
        CleanCommand = new AsyncRelayCommand(RequestCleanAsync, () => !_isBusy && _hasScanned && SelectedBytes > 0);
        CancelCommand = new RelayCommand(() => _cts?.Cancel(), () => _isBusy);
        SelectDefaultsCommand = new RelayCommand(() => ApplySelection(c => c.Category.EnabledByDefault));
        SelectNoneCommand = new RelayCommand(() => ApplySelection(_ => false));
        ConfirmCleanCommand = new RelayCommand(() => { ConfirmVisible = false; _ = RunCleanGuardedAsync(); });
        CancelConfirmCommand = new RelayCommand(() => ConfirmVisible = false);
        OpenLogCommand = new RelayCommand(() =>
        {
            if (_resultLogPath is not null && System.IO.File.Exists(_resultLogPath))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_resultLogPath) { UseShellExecute = true });
            }
        });

        RecomputeSelectedBytes();
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                ScanCommand.RaiseCanExecuteChanged();
                CleanCommand.RaiseCanExecuteChanged();
                CancelCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasScanned
    {
        get => _hasScanned;
        private set
        {
            if (SetProperty(ref _hasScanned, value))
            {
                CleanCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    public long SelectedBytes
    {
        get => _selectedBytes;
        private set
        {
            if (SetProperty(ref _selectedBytes, value))
            {
                OnPropertyChanged(nameof(SelectedBytesText));
                CleanCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string SelectedBytesText => ByteFormatter.Format(SelectedBytes);

    public string? ResultSummary
    {
        get => _resultSummary;
        private set => SetProperty(ref _resultSummary, value);
    }

    public string? ResultLogPath
    {
        get => _resultLogPath;
        private set => SetProperty(ref _resultLogPath, value);
    }

    public bool ConfirmVisible
    {
        get => _confirmVisible;
        private set => SetProperty(ref _confirmVisible, value);
    }

    public string ConfirmText
    {
        get => _confirmText;
        private set => SetProperty(ref _confirmText, value);
    }

    public bool SimulateOnly => _settings.SimulateOnly;

    /// <summary>Re-reads settings-derived state (called when the user changes Settings elsewhere).</summary>
    public void NotifySettingsChanged()
    {
        OnPropertyChanged(nameof(SimulateOnly));

        // The custom-folders category is settings-defined: rebuild the list when its
        // configuration changed (but never mid-scan/clean; the next rebuild catches up).
        bool hasCustomCategory = Categories.Any(c => c.Category.Id == BitBroom.Core.Special.CustomFoldersCategory.CategoryId);
        bool wantsCustomCategory = _settings.CustomCleanFolders.Count > 0;
        if (hasCustomCategory != wantsCustomCategory && !_isBusy)
        {
            RebuildCategories();
            HasScanned = false;
            RecomputeSelectedBytes();
        }
    }

    private void RebuildCategories()
    {
        Categories.Clear();
        foreach (CleanCategory category in CategoryCatalog.Build(_settings))
        {
            var item = new CategoryItemViewModel { Category = category };
            item.IsSelected = _settings.CategorySelections.TryGetValue(category.Id, out bool remembered)
                ? remembered && !item.AdminLocked
                : category.EnabledByDefault && !item.AdminLocked;
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(CategoryItemViewModel.IsSelected))
                {
                    OnSelectionChanged(item);
                }
            };
            Categories.Add(item);
        }
    }

    // -------------------------------------------------------------------------

    private void OnSelectionChanged(CategoryItemViewModel item)
    {
        _settings.CategorySelections[item.Category.Id] = item.IsSelected;
        _settings.Save();
        RecomputeSelectedBytes();
    }

    private void ApplySelection(Func<CategoryItemViewModel, bool> selector)
    {
        foreach (CategoryItemViewModel item in Categories)
        {
            item.IsSelected = selector(item) && !item.AdminLocked;
        }
    }

    private void RecomputeSelectedBytes()
    {
        SelectedBytes = Categories
            .Where(c => c.IsSelected && c.Scanned && !c.NotDetected && c.SizeBytes > 0)
            .Sum(c => c.SizeBytes);
    }

    private Task ScanAsync() => ScanAsync(clearResult: true);

    /// <param name="clearResult">False for the automatic rescan after a clean, so the
    /// "Freed …" result strip (and its audit-log button) stays visible.</param>
    private async Task ScanAsync(bool clearResult)
    {
        var cts = new CancellationTokenSource();
        _cts = cts;
        IsBusy = true;
        if (clearResult)
        {
            ResultSummary = null;
        }

        _setStatus("正在扫描…");

        try
        {
            foreach (CategoryItemViewModel item in Categories)
            {
                item.Scanned = false;
                item.SizeBytes = -1;
                item.ScanNote = null;
            }

            List<CleanCategory> toScan = [.. Categories.Select(c => c.Category)];
            var progress = new Progress<ScanProgress>(p =>
                ProgressText = $"已扫描 {p.CategoriesDone}/{p.CategoriesTotal} 项 — 发现 {ByteFormatter.Format(p.BytesFoundSoFar)} 可清理空间");

            Dictionary<string, CategoryScanResult> scans = await _engine.ScanAsync(toScan, _settings, progress, cancellationToken: cts.Token);
            _lastScan = scans;

            foreach (CategoryItemViewModel item in Categories)
            {
                if (!scans.TryGetValue(item.Category.Id, out CategoryScanResult? scan))
                {
                    continue;
                }

                item.Scanned = true;
                item.SizeBytes = scan.TotalBytes;
                item.FileCount = scan.FileCount;
                item.NotDetected = scan.NotDetected;

                var notes = new List<string>();
                if (scan.SkippedTooNew > 0)
                {
                    notes.Add($"保留近期文件 {scan.SkippedTooNew:N0} 个");
                }

                if (scan.SkippedReparsePoints > 0)
                {
                    notes.Add($"跳过目录联接/链接 {scan.SkippedReparsePoints} 个");
                }

                if (scan.SkippedExcluded > 0)
                {
                    notes.Add($"按你的设置排除 {scan.SkippedExcluded:N0} 个");
                }

                if (scan.Inaccessible > 0)
                {
                    notes.Add($"无法访问 {scan.Inaccessible} 个");
                }

                item.ScanNote = notes.Count > 0 ? string.Join(" · ", notes) : null;
            }

            HasScanned = true;
            RecomputeSelectedBytes();
            long total = scans.Values.Sum(s => s.TotalBytes);
            ProgressText = string.Empty;
            _setStatus($"扫描完成 — 共发现 {ByteFormatter.Format(total)} 可清理空间");
        }
        catch (OperationCanceledException)
        {
            // Items were reset at the start of the scan; keep the footer/Clean button honest.
            HasScanned = Categories.Any(c => c.Scanned && !c.NotDetected);
            RecomputeSelectedBytes();
            ProgressText = string.Empty;
            _setStatus("扫描已取消");
        }
        finally
        {
            IsBusy = false;
            if (ReferenceEquals(_cts, cts))
            {
                _cts = null;
            }

            cts.Dispose();
        }
    }

    private Task RequestCleanAsync()
    {
        List<CategoryItemViewModel> selected = [.. Categories.Where(c => c.IsSelected && c.Scanned && !c.NotDetected && c.SizeBytes > 0)];
        if (selected.Count == 0)
        {
            return Task.CompletedTask;
        }

        var moderatePlus = selected.Where(c => c.Risk != RiskLevel.Safe).ToList();
        string warningBlock = moderatePlus.Count == 0
            ? string.Empty
            : "\n\n以下项目存在一定风险，请确认：\n" + string.Join("\n", moderatePlus.Select(c => $"  • {c.Name}：{c.Warning ?? "可重新生成，但可能需要重新下载或配置"}"));

        ConfirmText =
            $"将清理 {selected.Count} 个分类，共 {ByteFormatter.Format(SelectedBytes)}。是否继续？" +
            (_settings.SimulateOnly ? "\n\n当前已开启模拟模式 — BitBroom 只会记录模拟删除结果，不会实际删除文件。" : string.Empty) +
            warningBlock +
            "\n\n所有删除操作都会记录在审计日志中。正在使用的文件，以及修改时间不足 " +
            $"{_settings.MinAgeHours} 小时的临时文件会自动跳过。";

        if (_settings.ConfirmBeforeClean)
        {
            ConfirmVisible = true;
            return Task.CompletedTask;
        }

        return RunCleanGuardedAsync();
    }

    /// <summary>Wraps the clean so exceptions on the confirm (fire-and-forget) path still surface to the user.</summary>
    private async Task RunCleanGuardedAsync()
    {
        try
        {
            await ExecuteCleanAsync();
        }
        catch (OperationCanceledException)
        {
            // Already handled inside ExecuteCleanAsync.
        }
        catch (Exception ex)
        {
            _setStatus($"清理失败：{ex.Message}");
            System.Windows.MessageBox.Show(
                $"清理失败：{ex.Message}", "BitBroom",
                System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }
    }

    private async Task ExecuteCleanAsync()
    {
        if (_lastScan is null)
        {
            return;
        }

        var cts = new CancellationTokenSource();
        _cts = cts;
        IsBusy = true;
        _setStatus(_settings.SimulateOnly ? "正在模拟清理…" : "正在清理…");

        try
        {
            List<CleanCategory> selected = [.. Categories
                .Where(c => c.IsSelected && c.Scanned && !c.NotDetected && c.SizeBytes > 0)
                .Select(c => c.Category)];

            if (_settings.CreateRestorePointBeforeClean && !_settings.SimulateOnly)
            {
                ProgressText = "正在创建系统还原点…";
                (_, string message) = await SystemTools.TryCreateRestorePointAsync(cts.Token);
                _setStatus(message);
            }

            using var logger = new RunLogger(AppSettings.LogsDirectory, _settings.SimulateOnly ? "dryrun" : "clean");
            var progress = new Progress<CleanProgress>(p =>
                ProgressText = $"{p.CategoryName}：{p.ItemsDone:N0}/{p.ItemsTotal:N0} — 已释放 {ByteFormatter.Format(p.BytesFreedSoFar)}");

            Dictionary<string, CategoryCleanResult> results = await _engine.CleanAsync(
                selected, _lastScan, _settings, logger, progress, cancellationToken: cts.Token);

            long freed = results.Values.Sum(r => r.BytesFreed);
            int deleted = results.Values.Sum(r => r.Deleted);
            int locked = results.Values.Sum(r => r.Locked);
            int denied = results.Values.Sum(r => r.AccessDenied);

            if (!_settings.SimulateOnly)
            {
                _settings.LifetimeBytesFreed += freed;
                _settings.LifetimeItemsDeleted += deleted;
                _settings.LastCleanUtc = DateTime.UtcNow;
                _settings.Save();
            }

            ResultSummary =
                $"{(_settings.SimulateOnly ? "预计可释放" : "已释放")} {ByteFormatter.Format(freed)} · {deleted:N0} 个项目" +
                (locked > 0 ? $" · {locked:N0} 个正在使用（已跳过）" : string.Empty) +
                (denied > 0 ? $" · {denied:N0} 个访问被拒绝" : string.Empty);
            ResultLogPath = logger.LogFilePath;
            ProgressText = string.Empty;
            _setStatus(ResultSummary);

            // Refresh sizes and drive stats after a real clean (keep the result strip visible).
            if (!_settings.SimulateOnly)
            {
                OnCleanCompleted?.Invoke();
                await ScanAsync(clearResult: false);
            }
        }
        catch (OperationCanceledException)
        {
            ProgressText = string.Empty;
            _setStatus("清理已取消");
        }
        finally
        {
            IsBusy = false;
            if (ReferenceEquals(_cts, cts))
            {
                _cts = null;
            }

            cts.Dispose();
        }
    }
}
