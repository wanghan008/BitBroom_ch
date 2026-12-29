using System.Diagnostics;
using BitBroom.Core.Engine;

namespace BitBroom.Core.Special;

/// <summary>
/// Clears the Delivery Optimization download cache using the official
/// Delete-DeliveryOptimizationCache cmdlet (with file-measurement for the scan phase).
/// Cache path: %WinDir%\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache
/// </summary>
public sealed class DeliveryOptimizationCategory : CleanCategory
{
    public const string CategoryId = "delivery-optimization";

    public static DeliveryOptimizationCategory Create() => new()
    {
        Id = CategoryId,
        Name = "传递优化缓存",
        Description = "Windows 更新的点对点下载缓存。Windows 最终会自动清理，但此缓存可能长期占用数 GB。通过 Microsoft 官方命令清理；需要时会重新下载内容。",
        Group = CategoryGroup.System,
        Risk = RiskLevel.Safe,
        EnabledByDefault = true,
        RequiresAdmin = true,
    };

    private static string CachePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        "ServiceProfiles", "NetworkService", "AppData", "Local",
        "Microsoft", "Windows", "DeliveryOptimization", "Cache");

    public override Task<CategoryScanResult> ScanAsync(ScanContext context, CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            var result = new CategoryScanResult { CategoryId = Id };
            var stopwatch = Stopwatch.StartNew();
            string dir = CachePath;

            if (!Directory.Exists(dir))
            {
                result.NotDetected = true;
                result.Duration = stopwatch.Elapsed;
                return result;
            }

            try
            {
                foreach (FileInfo file in new DirectoryInfo(dir).EnumerateFiles("*", new EnumerationOptions
                {
                    IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.None,
                    RecurseSubdirectories = true,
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
                result.Errors.Add($"无法统计传递优化缓存：{ex.Message}");
                result.Inaccessible++;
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

        if (scan.Items.Count == 0)
        {
            result.Duration = stopwatch.Elapsed;
            return result;
        }

        if (context.SkipAtomicCategory(Id, scan.TotalBytes, CachePath))
        {
            result.Duration = stopwatch.Elapsed;
            return result;
        }

        if (context.Simulate)
        {
            context.Logger.Deleted("传递优化缓存", scan.TotalBytes, simulated: true);
            result.Deleted = scan.Items.Count;
            result.BytesFreed = scan.TotalBytes;
            context.NoteGoalFreed(scan.TotalBytes);
            result.Duration = stopwatch.Elapsed;
            return result;
        }

        ProcessResult run = await ProcessRunner.RunPowerShellAsync(
            "Delete-DeliveryOptimizationCache -Force",
            TimeSpan.FromMinutes(5),
            null,
            cancellationToken).ConfigureAwait(false);

        if (run.Success)
        {
            long after = MeasureRemaining();
            result.BytesFreed = Math.Max(0, scan.TotalBytes - after);
            result.Deleted = scan.Items.Count;
            context.Logger.Deleted("传递优化缓存", result.BytesFreed, simulated: false);
            context.NoteGoalFreed(result.BytesFreed);
        }
        else
        {
            result.Errors.Add($"清理传递优化缓存失败：{run.Error.Trim()}");
            context.Logger.Error($"清理传递优化缓存失败：{run.Error.Trim()}");
        }

        result.Duration = stopwatch.Elapsed;
        return result;
    }

    private static long MeasureRemaining()
    {
        try
        {
            if (!Directory.Exists(CachePath))
            {
                return 0;
            }

            return new DirectoryInfo(CachePath)
                .EnumerateFiles("*", new EnumerationOptions
                {
                    IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.None,
                    RecurseSubdirectories = true,
                })
                .Sum(f => f.Length);
        }
        catch (Exception)
        {
            return 0;
        }
    }
}
