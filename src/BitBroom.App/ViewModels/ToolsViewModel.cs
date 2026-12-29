using System.Text;
using BitBroom.App.Mvvm;
using BitBroom.Core.Special;
using BitBroom.Core.Util;

namespace BitBroom.App.ViewModels;

/// <summary>One tool as shown on the Tools page: what it is, what it does, how it runs.</summary>
public sealed record ToolInfo(
    string Title,
    string Description,
    string Symbol,
    bool RequiresAdmin,
    AsyncRelayCommand Command);

/// <summary>A titled group of related tools.</summary>
public sealed record ToolGroup(string Header, IReadOnlyList<ToolInfo> Tools);

public sealed class ToolsViewModel : ObservableObject
{
    private readonly Action<string> _setStatus;
    private readonly StringBuilder _console = new();
    private bool _isBusy;
    private string _consoleText = "工具执行输出将显示在这里。\n";

    public AsyncRelayCommand FlushDnsCommand { get; }
    public AsyncRelayCommand RestartExplorerCommand { get; }
    public AsyncRelayCommand AnalyzeWinSxSCommand { get; }
    public AsyncRelayCommand CleanWinSxSCommand { get; }
    public AsyncRelayCommand DisableHibernationCommand { get; }
    public AsyncRelayCommand ReduceHibernationCommand { get; }
    public AsyncRelayCommand EnableHibernationCommand { get; }
    public AsyncRelayCommand ListShadowStorageCommand { get; }
    public AsyncRelayCommand CompactVirtualDisksCommand { get; }
    public AsyncRelayCommand FreeUpOneDriveCommand { get; }
    public AsyncRelayCommand RemoveOldDriversCommand { get; }

    /// <summary>Everything the page renders: grouped tools with descriptions and admin flags.</summary>
    public IReadOnlyList<ToolGroup> Groups { get; }

    public ToolsViewModel(Action<string> setStatus)
    {
        _setStatus = setStatus;

        FlushDnsCommand = Make("刷新 DNS 缓存", ct => SystemTools.FlushDnsAsync(AppendLine, ct), requiresAdmin: false);
        RestartExplorerCommand = Make("重启资源管理器", ct => SystemTools.RestartExplorerAsync(AppendLine, ct), requiresAdmin: false,
            confirm: "现在重启 Windows 资源管理器吗？已打开的资源管理器窗口会关闭（其他应用继续运行）。此操作可以释放缩略图缓存占用。" );
        AnalyzeWinSxSCommand = Make("分析组件存储", ct => SystemTools.AnalyzeComponentStoreAsync(AppendLine, ct), requiresAdmin: true);
        CleanWinSxSCommand = Make("清理组件存储", ct => SystemTools.ComponentStoreCleanupAsync(AppendLine, ct), requiresAdmin: true,
            confirm: "运行 DISM /StartComponentCleanup 吗？这是 Microsoft 支持的 WinSxS 清理方式，可能需要 10–30 分钟。 " +
                     "BitBroom 不会使用 /ResetBase，因为这会永久阻止卸载当前更新。");
        DisableHibernationCommand = Make("关闭休眠", ct => SystemTools.DisableHibernationAsync(AppendLine, ct), requiresAdmin: true,
            confirm: "要关闭休眠吗？此操作会删除 hiberfil.sys（大小约为内存容量的 40%），并同时关闭快速启动。 " +
                     "之后可以随时点击“启用休眠”恢复。");
        ReduceHibernationCommand = Make("缩小休眠文件（保留快速启动）", ct => SystemTools.ReduceHibernationFileAsync(AppendLine, ct), requiresAdmin: true,
            confirm: "将 hiberfil.sys 缩小到约为内存容量的 20% 吗？快速启动仍可使用，但电源菜单中的完整休眠选项将消失。");
        EnableHibernationCommand = Make("启用休眠", ct => SystemTools.EnableHibernationAsync(AppendLine, ct), requiresAdmin: true);
        ListShadowStorageCommand = Make("查看系统还原空间占用", ct => SystemTools.ListShadowStorageAsync(AppendLine, ct), requiresAdmin: true);
        CompactVirtualDisksCommand = Make("压缩 WSL / Docker 虚拟磁盘", ct => SystemTools.CompactVirtualDisksAsync(AppendLine, ct), requiresAdmin: true,
            confirm: "压缩 WSL/Docker 虚拟磁盘以回收空闲空间吗？\n\n此操作只回收已经空闲的磁盘块，不会删除容器、镜像或文件。 " +
                     "首先会关闭 WSL。如果 Docker Desktop 正在运行，其虚拟磁盘会因被占用而跳过；请先退出 Docker Desktop，再执行压缩。 " +
                     "每个虚拟磁盘可能需要几分钟。");
        FreeUpOneDriveCommand = Make("释放 OneDrive 本地空间", ct => SystemTools.FreeUpOneDriveSpaceAsync(AppendLine, ct), requiresAdmin: false,
            confirm: "将 OneDrive 文件设为仅联机以释放本地空间吗？\n\n不会删除文件，云端副本会保留；下次打开文件时会自动重新下载。 " +
                     "这与右键点击文件夹并选择“释放空间”的效果相同。");
        RemoveOldDriversCommand = Make("移除旧版驱动程序", ct => SystemTools.RemoveOldDriversAsync(AppendLine, ct), requiresAdmin: true,
            confirm: "从 DriverStore 中移除已被替代的旧版驱动程序吗？\n\nBitBroom 会保留每个驱动系列的最新版本，只移除较旧的重复版本。 " +
                     "Windows 会拒绝移除仍在使用的驱动程序，因此当前硬件不会受到影响。此操作可能释放数 GB 空间。建议先创建系统还原点。");

        Groups =
        [
            new ToolGroup("存储与磁盘",
            [
                new ToolInfo("压缩 WSL / Docker 虚拟磁盘",
                    "WSL 和 Docker 的 .vhdx 虚拟磁盘只会增长，不会自动缩小。此工具会整理各个发行版、关闭 WSL，再压缩虚拟磁盘；不会触碰文件、镜像或容器。Docker Desktop 运行时磁盘会被锁定，请先退出以便一并压缩。",
                    "Box24", true, CompactVirtualDisksCommand),
                new ToolInfo("释放 OneDrive 本地空间",
                    "将已同步的 OneDrive 文件设为仅联机，减少本地磁盘占用。不会删除文件，云端副本会保留，并在打开时重新下载。",
                    "Cloud24", false, FreeUpOneDriveCommand),
                new ToolInfo("移除旧版驱动程序",
                    "Windows 会保留安装过的各个驱动版本。此工具通过 pnputil 移除已被替代的版本，并始终保留每个驱动系列的最新版本；仍在使用的驱动由 Windows 自动拒绝删除。",
                    "DeveloperBoard24", true, RemoveOldDriversCommand),
                new ToolInfo("分析组件存储",
                    "通过 DISM 检查 WinSxS 组件存储的实际大小和可回收空间。此操作仅生成报告，不会修改系统。",
                    "DocumentSearch24", true, AnalyzeWinSxSCommand),
                new ToolInfo("清理组件存储",
                    "运行 DISM StartComponentCleanup，这是 Microsoft 支持的 WinSxS 清理方式。大型更新后可能释放数 GB，通常需要 10–30 分钟。",
                    "Broom24", true, CleanWinSxSCommand),
                new ToolInfo("System Restore usage",
                    "显示各磁盘上的系统还原点占用空间。此操作仅生成报告；空间管理请前往“系统保护”。",
                    "History24", true, ListShadowStorageCommand),
            ]),
            new ToolGroup("休眠与电源",
            [
                new ToolInfo("关闭休眠",
                    "删除 hiberfil.sys（大小约为内存容量的 40%），并关闭快速启动。可立即释放空间，之后可以随时重新启用。",
                    "WeatherMoon24", true, DisableHibernationCommand),
                new ToolInfo("Shrink hiberfil (keep Fast Startup)",
                    "将 hiberfil.sys 限制在约为内存容量的 20%。快速启动仍可使用，但电源菜单中的完整休眠选项将消失。",
                    "ArrowMinimize24", true, ReduceHibernationCommand),
                new ToolInfo("启用休眠",
                    "恢复完整休眠和快速启动（以默认大小重新创建 hiberfil.sys）。",
                    "Flash24", true, EnableHibernationCommand),
            ]),
            new ToolGroup("快速修复",
            [
                new ToolInfo("刷新 DNS 缓存",
                    "清除过期的域名解析记录。当网站能在手机打开、却无法在此电脑打开时，这是一种常见的修复方法，通常瞬间完成。",
                    "Globe24", false, FlushDnsCommand),
                new ToolInfo("重启资源管理器",
                    "重新启动桌面外壳，以释放缩略图缓存占用，并修复任务栏或文件资源管理器卡顿。已打开的资源管理器窗口会关闭，其他应用继续运行。",
                    "ArrowClockwise24", false, RestartExplorerCommand),
            ]),
        ];
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                foreach (AsyncRelayCommand command in new[]
                {
                    FlushDnsCommand, RestartExplorerCommand, AnalyzeWinSxSCommand, CleanWinSxSCommand,
                    DisableHibernationCommand, ReduceHibernationCommand, EnableHibernationCommand, ListShadowStorageCommand,
                    CompactVirtualDisksCommand, FreeUpOneDriveCommand, RemoveOldDriversCommand,
                })
                {
                    command.RaiseCanExecuteChanged();
                }
            }
        }
    }

    public string ConsoleText
    {
        get => _consoleText;
        private set => SetProperty(ref _consoleText, value);
    }

    private AsyncRelayCommand Make(
        string title,
        Func<CancellationToken, Task<ProcessResult>> action,
        bool requiresAdmin,
        string? confirm = null)
    {
        return new AsyncRelayCommand(async () =>
        {
            if (requiresAdmin && !ElevationInfo.IsElevated)
            {
                AppendLine($"“{title}”需要管理员权限 — 请点击顶部提示中的“以管理员身份重新启动”。");
                return;
            }

            if (confirm is not null)
            {
                var result = System.Windows.MessageBox.Show(confirm, $"BitBroom — {title}",
                    System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question);
                if (result != System.Windows.MessageBoxResult.Yes)
                {
                    return;
                }
            }

            IsBusy = true;
            AppendLine($"── {title} ──");
            _setStatus($"{title}…");
            try
            {
                ProcessResult processResult = await action(CancellationToken.None);
                if (!string.IsNullOrWhiteSpace(processResult.Error))
                {
                    AppendLine(processResult.Error.Trim());
                }

                AppendLine(processResult.Success ? "已完成。" : $"进程已退出，退出代码：{processResult.ExitCode}。");
                _setStatus(processResult.Success ? $"{title}：已完成" : $"{title}：执行失败（退出代码 {processResult.ExitCode}）");
            }
            finally
            {
                IsBusy = false;
            }
        }, () => !_isBusy);
    }

    private void AppendLine(string line)
    {
        // Snapshot inside the lock: ToString() must not run while a worker thread mutates
        // the builder (StringBuilder is not thread-safe).
        string snapshot;
        lock (_console)
        {
            _console.AppendLine(line);
            if (_console.Length > 200_000)
            {
                _console.Remove(0, _console.Length - 150_000);
            }

            snapshot = _console.ToString();
        }

        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => ConsoleText = snapshot);
    }
}
