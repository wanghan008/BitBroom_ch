using System.Diagnostics;
using BitBroom.Core.Engine;

namespace BitBroom.Core.Special;

/// <summary>
/// Clears Windows event logs via wevtutil. Off by default and marked Advanced:
/// event logs are valuable for troubleshooting and (in managed environments) auditing.
/// Scan measures the .evtx store under System32\winevt\Logs.
/// </summary>
public sealed class EventLogsCategory : CleanCategory
{
    public const string CategoryId = "event-logs";

    public static EventLogsCategory Create() => new()
    {
        Id = CategoryId,
        Name = "Windows 事件日志",
        Description = "清理所有 Windows 事件日志（应用程序、系统、安装程序以及数百个服务通道）。日志属于诊断历史记录，并非垃圾文件 — 只有在确实需要释放空间或清空历史记录时才清理。",
        Group = CategoryGroup.Advanced,
        Risk = RiskLevel.Advanced,
        EnabledByDefault = false,
        RequiresAdmin = true,
        Warning = "清理事件日志会删除用于排查程序崩溃、蓝屏和安全事件的诊断历史记录。",
    };

    private static string LogsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "winevt", "Logs");

    public override Task<CategoryScanResult> ScanAsync(ScanContext context, CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            var result = new CategoryScanResult { CategoryId = Id };
            var stopwatch = Stopwatch.StartNew();
            string dir = LogsDirectory;

            if (!Directory.Exists(dir))
            {
                result.NotDetected = true;
                result.Duration = stopwatch.Elapsed;
                return result;
            }

            try
            {
                foreach (FileInfo file in new DirectoryInfo(dir).EnumerateFiles("*.evtx", new EnumerationOptions
                {
                    IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.None,
                }))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    result.Items.Add(new ScanItem(file.FullName, file.Length, file.LastWriteTimeUtc, dir, ScanItemFlags.Virtual));
                    result.TotalBytes += file.Length;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                result.Errors.Add($"无法统计事件日志：{ex.Message}");
            }

            result.Duration = stopwatch.Elapsed;
            return result;
        }, cancellationToken);
    }

    public override async Task<CategoryCleanResult> CleanAsync(
        CleanContext context,
        CategoryScanResult scan,
        IProgress<CleanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var result = new CategoryCleanResult { CategoryId = Id, Simulated = context.Simulate };
        var stopwatch = Stopwatch.StartNew();

        if (context.SkipAtomicCategory(Id, scan.TotalBytes, LogsDirectory))
        {
            result.Duration = stopwatch.Elapsed;
            return result;
        }

        if (context.Simulate)
        {
            context.Logger.Deleted($"事件日志（{scan.Items.Count} 个通道）", scan.TotalBytes, simulated: true);
            result.Deleted = scan.Items.Count;
            result.BytesFreed = scan.TotalBytes;
            context.NoteGoalFreed(scan.TotalBytes);
            result.Duration = stopwatch.Elapsed;
            return result;
        }

        // Enumerate channels via wevtutil (authoritative names, unlike .evtx file names).
        ProcessResult enumerate = await ProcessRunner.RunAsync("wevtutil.exe", "el", TimeSpan.FromMinutes(2), null, cancellationToken)
            .ConfigureAwait(false);
        if (!enumerate.Success)
        {
            result.Errors.Add($"wevtutil el failed: {enumerate.Error.Trim()}");
            result.Duration = stopwatch.Elapsed;
            return result;
        }

        string[] channels = enumerate.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        int done = 0;
        foreach (string channel in channels)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ProcessResult clear = await ProcessRunner.RunAsync("wevtutil.exe", $"cl \"{channel}\"", TimeSpan.FromSeconds(30), null, cancellationToken)
                .ConfigureAwait(false);
            if (clear.Success)
            {
                result.Deleted++;
            }
            else
            {
                // Many channels legitimately refuse clearing (in use / access denied); count, don't fail.
                result.Locked++;
            }

            done++;
            if (done % 50 == 0 || done == channels.Length)
            {
                progress?.Report(new CleanProgress(Id, Name, done, channels.Length, result.BytesFreed));
            }
        }

        // Space freed = size drop of the .evtx store.
        try
        {
            long after = new DirectoryInfo(LogsDirectory)
                .EnumerateFiles("*.evtx", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.None })
                .Sum(f => f.Length);
            result.BytesFreed = Math.Max(0, scan.TotalBytes - after);
        }
        catch (Exception)
        {
            result.BytesFreed = 0;
        }

        context.NoteGoalFreed(result.BytesFreed);
        context.Logger.Info($"已清理 {result.Deleted} 个事件日志通道（{result.Locked} 个被拒绝），释放 {result.BytesFreed} 字节。");
        result.Duration = stopwatch.Elapsed;
        return result;
    }
}
