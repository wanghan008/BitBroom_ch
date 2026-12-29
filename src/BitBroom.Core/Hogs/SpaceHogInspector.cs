using BitBroom.Core.Special;
using BitBroom.Core.Util;
using Microsoft.Win32;

namespace BitBroom.Core.Hogs;

public enum HogSeverity
{
    Info,
    Notable,
    Critical,
}

public sealed record HogItem(
    string Id,
    string Title,
    long? SizeBytes,
    string Detail,
    string Guidance,
    HogSeverity Severity,
    string? Path = null);

/// <summary>
/// Report-only detector for the big, hidden disk consumers that classic cleaners miss —
/// the things behind most "my C: drive filled up for no reason" threads:
/// hibernation/page files, WSL & Docker virtual disks, System Restore, the search index,
/// the component store, driver store, Windows Installer folder, browser profiles, OSTs,
/// and the 2026 CapabilityAccessManager.db-wal Windows bug. Nothing here deletes anything;
/// every item explains the safe, supported remediation instead.
/// </summary>
public sealed class SpaceHogInspector
{
    public async Task<List<HogItem>> InspectAsync(CancellationToken cancellationToken = default)
    {
        var tasks = new List<Task<HogItem?>>
        {
            Task.Run(InspectHibernationFile, cancellationToken),
            Task.Run(InspectPageFiles, cancellationToken),
            Task.Run(InspectCapabilityAccessManager, cancellationToken),
            Task.Run(InspectSearchIndex, cancellationToken),
            Task.Run(InspectComponentStore, cancellationToken),
            Task.Run(InspectDriverStore, cancellationToken),
            Task.Run(InspectInstallerFolder, cancellationToken),
            Task.Run(InspectEventLogStore, cancellationToken),
            Task.Run(InspectOutlookDataFiles, cancellationToken),
            Task.Run(InspectDownloadsFolder, cancellationToken),
            InspectRestorePointsAsync(cancellationToken),
        };

        tasks.AddRange(InspectWslDisks(cancellationToken));

        HogItem?[] results = await Task.WhenAll(tasks).ConfigureAwait(false);
        return [.. results.Where(r => r is not null).Cast<HogItem>().OrderByDescending(r => r.SizeBytes ?? 0)];
    }

    // -------------------------------------------------------------------------

    private static string SystemDrive =>
        Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? @"C:\";

    private static long? FileSize(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? info.Length : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static long DirectorySize(string path, CancellationToken cancellationToken = default)
    {
        long total = 0;
        try
        {
            foreach (FileInfo file in new DirectoryInfo(path).EnumerateFiles("*", new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                RecurseSubdirectories = true,
            }))
            {
                cancellationToken.ThrowIfCancellationRequested();
                total += file.Length;
            }
        }
        catch (Exception)
        {
            // Partial totals are fine for reporting.
        }

        return total;
    }

    private HogItem? InspectHibernationFile()
    {
        long? size = FileSize(Path.Combine(SystemDrive, "hiberfil.sys"));
        if (size is null or 0)
        {
            return null;
        }

        return new HogItem(
            "hiberfil",
            "休眠文件（hiberfil.sys）",
            size,
            "用于保存休眠和快速启动所需的内存内容。默认大小约为已安装内存容量的 40%。",
            "如果你从不使用休眠：可在“工具”中选择“关闭休眠”（powercfg /h off），彻底移除此文件。 " +
            "如果希望保留快速启动并缩小文件：运行 powercfg /h /type reduced。",
            HogSeverity.Notable,
            Path.Combine(SystemDrive, "hiberfil.sys"));
    }

    private HogItem? InspectPageFiles()
    {
        long total = 0;
        var paths = new List<string>();
        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType != DriveType.Fixed)
            {
                continue;
            }

            foreach (string name in new[] { "pagefile.sys", "swapfile.sys" })
            {
                long? size = FileSize(Path.Combine(drive.RootDirectory.FullName, name));
                if (size is > 0)
                {
                    total += size.Value;
                    paths.Add(Path.Combine(drive.RootDirectory.FullName, name));
                }
            }
        }

        if (total == 0)
        {
            return null;
        }

        return new HogItem(
            "pagefile",
            "分页文件与交换文件",
            total,
            $"Virtual-memory backing files ({string.Join(", ", paths)}). Windows manages their size automatically.",
            "除非你明确了解影响，否则建议保持系统自动管理。缩小或禁用分页文件可能导致内存不足崩溃；如果磁盘空间非常紧张，可通过“系统 → 高级系统设置 → 性能 → 虚拟内存”将其移到其他磁盘。",
            HogSeverity.Info);
    }

    private HogItem? InspectCapabilityAccessManager()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Microsoft", "Windows", "CapabilityAccessManager");
        long total = 0;
        try
        {
            if (Directory.Exists(dir))
            {
                foreach (FileInfo file in new DirectoryInfo(dir).EnumerateFiles("*.db*", new EnumerationOptions
                {
                    IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.None,
                }))
                {
                    total += file.Length;
                }
            }
        }
        catch (Exception)
        {
            return null;
        }

        // Normal size is a few MB; only surface it when it's clearly wrong.
        if (total < 512L * 1024 * 1024)
        {
            return null;
        }

        return new HogItem(
            "camsvc-wal",
            "CapabilityAccessManager 数据库（已知 Windows 问题）",
            total,
            "Windows 11 24H2/25H2 存在一个问题，可能导致 CapabilityAccessManager.db-wal 增长到数百 GB。Microsoft 已在 2026 年 6 月的 KB5095093 更新中修复此问题。",
            "安装 2026 年 6 月可选更新 KB5095093（或 2026 年 7 月的常规累积更新）。如果磁盘已经被占满：进入安全模式，停止 camsvc 服务，并且只删除 .db-wal 文件，绝不要删除主 .db 文件。关闭“设置 → 隐私 → 位置”也可以阻止该文件继续异常增长。",
            HogSeverity.Critical,
            dir);
    }

    private HogItem? InspectSearchIndex()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Microsoft", "Search", "Data", "Applications", "Windows");
        long total = 0;
        try
        {
            if (!Directory.Exists(dir))
            {
                return null;
            }

            foreach (FileInfo file in new DirectoryInfo(dir).EnumerateFiles("Windows.*db*", new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.None,
            }))
            {
                total += file.Length;
            }
        }
        catch (Exception)
        {
            return null;
        }

        if (total < 1L * 1024 * 1024 * 1024)
        {
            return null;
        }

        return new HogItem(
            "search-index",
            "Windows 搜索索引（Windows.db / Windows.edb）",
            total,
            "搜索索引会随着被索引的内容增长。Outlook PST/OST 文件索引是导致索引膨胀到数 GB 的常见原因。",
            "重建方法：打开“设置 → 隐私和安全性 → 搜索 Windows → 高级索引选项 → 高级 → 重建”。也可以在此排除部分文件夹或 Outlook 数据，以控制索引大小。",
            HogSeverity.Notable,
            dir);
    }

    private HogItem? InspectComponentStore()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "WinSxS");
        if (!Directory.Exists(dir))
        {
            return null;
        }

        long size = DirectorySize(dir);
        return new HogItem(
            "winsxs",
            "Windows 组件存储（WinSxS）",
            size,
            "存放 Windows 组件以及为更新回退而保留的旧版本。显示的大小可能高于实际占用，因为许多文件通过硬链接与 System32 共享。",
            "切勿手动删除其中的文件，否则可能破坏 Windows 维护功能。请使用“工具 → 清理组件存储”（DISM /StartComponentCleanup），这是 Microsoft 支持的方法。BitBroom 不会替你运行 /ResetBase，因为该参数会永久移除卸载当前更新的能力。",
            HogSeverity.Info,
            dir);
    }

    private HogItem? InspectDriverStore()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "System32", "DriverStore", "FileRepository");
        if (!Directory.Exists(dir))
        {
            return null;
        }

        long size = DirectorySize(dir);
        if (size < 2L * 1024 * 1024 * 1024)
        {
            return null;
        }

        return new HogItem(
            "driverstore",
            "驱动程序存储（FileRepository）",
            size,
            "此处存放已暂存的驱动程序包。显卡厂商每次更新驱动都可能留下 1 GB 以上的旧文件，而 Windows 不会自动清理这些旧版本。",
            "BitBroom 可以处理此项：“工具 → 移除旧版驱动程序”会通过 pnputil 删除已被替代的版本，并保留每个驱动系列的最新版本（需要管理员权限）。请勿直接删除此文件夹中的文件。",
            HogSeverity.Notable,
            dir);
    }

    private HogItem? InspectInstallerFolder()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Installer");
        if (!Directory.Exists(dir))
        {
            return null;
        }

        long size = DirectorySize(dir);
        if (size < 2L * 1024 * 1024 * 1024)
        {
            return null;
        }

        return new HogItem(
            "msi-installer",
            @"Windows Installer cache (C:\Windows\Installer)",
            size,
            "此处缓存 MSI/MSP 安装包，已安装的软件在修复、更新和卸载时都可能需要它们。",
            "绝对不要删除 — 否则应用程序可能无法卸载（BitBroom 从设计上就拒绝触碰此目录）。要减少此处占用，请卸载不再使用的软件。",
            HogSeverity.Info,
            dir);
    }

    private HogItem? InspectEventLogStore()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "System32", "winevt", "Logs");
        if (!Directory.Exists(dir))
        {
            return null;
        }

        long size = DirectorySize(dir);
        if (size < 1L * 1024 * 1024 * 1024)
        {
            return null;
        }

        return new HogItem(
            "event-log-store",
            "Windows 事件日志存储",
            size,
            "此处累积保存 .evtx 事件日志文件。",
            "如果不需要诊断历史记录，可使用“清理”页面中的“Windows 事件日志”（高级）分类进行清理。",
            HogSeverity.Info,
            dir);
    }

    private HogItem? InspectOutlookDataFiles()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "Outlook");
        if (!Directory.Exists(dir))
        {
            return null;
        }

        long total = 0;
        try
        {
            foreach (FileInfo file in new DirectoryInfo(dir).EnumerateFiles("*.ost", new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.None,
            }))
            {
                total += file.Length;
            }
        }
        catch (Exception)
        {
            return null;
        }

        if (total < 5L * 1024 * 1024 * 1024)
        {
            return null;
        }

        return new HogItem(
            "outlook-ost",
            "Outlook 离线邮箱文件（.ost）",
            total,
            "邮箱内容在本地保存的缓存副本。",
            "Outlook 仍在配置使用时，切勿手动删除 OST 文件。建议缩小缓存：打开 Outlook → 账户设置，将“脱机邮件保留时间”调整为 3–12 个月；OST 文件会逐渐缩小。",
            HogSeverity.Notable,
            dir);
    }

    private HogItem? InspectDownloadsFolder()
    {
        string? downloads = Native.NativeMethods.GetDownloadsFolderPath();
        if (downloads is null || !Directory.Exists(downloads))
        {
            return null;
        }

        long size = DirectorySize(downloads);
        if (size < 5L * 1024 * 1024 * 1024)
        {
            return null;
        }

        return new HogItem(
            "downloads",
            "下载文件夹",
            size,
            "你的“下载”文件夹 — 旧安装程序、ISO 镜像和压缩包可能长期堆积。BitBroom 永远不会自动清理此目录，因为其中属于用户个人文件。",
            "请在“磁盘分析”页面按大小排序后自行检查，或使用 Windows 存储感知按文件保留时间清理：设置 → 系统 → 存储 → 存储感知。",
            HogSeverity.Notable,
            downloads);
    }

    private IEnumerable<Task<HogItem?>> InspectWslDisks(CancellationToken cancellationToken)
    {
        yield return Task.Run<HogItem?>(() =>
        {
            var disks = new List<(string Path, long Size)>();
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            void Probe(string root, string pattern, bool recurse)
            {
                try
                {
                    if (!Directory.Exists(root))
                    {
                        return;
                    }

                    foreach (string file in Directory.EnumerateFiles(root, pattern, new EnumerationOptions
                    {
                        IgnoreInaccessible = true,
                        RecurseSubdirectories = recurse,
                        AttributesToSkip = FileAttributes.ReparsePoint,
                        MaxRecursionDepth = 4,
                    }))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        long? size = FileSize(file);
                        if (size is > 0)
                        {
                            disks.Add((file, size.Value));
                        }
                    }
                }
                catch (Exception)
                {
                    // Probe failures are fine.
                }
            }

            // Distro disks (Store distros), shared WSL data, Docker Desktop's data disk.
            Probe(Path.Combine(localAppData, "Packages"), "ext4.vhdx", recurse: true);
            Probe(Path.Combine(localAppData, "wsl"), "*.vhdx", recurse: true);
            Probe(Path.Combine(localAppData, "Docker", "wsl"), "*.vhdx", recurse: true);

            if (disks.Count == 0)
            {
                return null;
            }

            long total = disks.Sum(d => d.Size);
            string detail = string.Join("\n", disks.OrderByDescending(d => d.Size)
                .Select(d => $"{ByteFormatter.Format(d.Size),10}  {d.Path}"));

            return new HogItem(
                "wsl-vhdx",
                "WSL / Docker 虚拟磁盘（.vhdx）",
                total,
                $"Dynamically-growing virtual disks that never shrink on their own:\n{detail}",
                "BitBroom 可以压缩这些磁盘：“工具 → 压缩 WSL / Docker 虚拟磁盘”会执行完整流程 " +
                "（在各个发行版中运行 fstrim、执行 wsl --shutdown，再通过 diskpart compact 压缩 — 需要管理员权限，并请先退出 Docker Desktop）。 " +
                "如需获得最大收益，建议先在虚拟磁盘内部清理（运行 docker system prune -a，或删除发行版中不需要的文件）。 " +
                "较新版本的 WSL 还支持运行 wsl --manage <distro> --set-sparse true，以启用自动缩小。",
                total > 20L * 1024 * 1024 * 1024 ? HogSeverity.Critical : HogSeverity.Notable);
        }, cancellationToken);
    }

    private async Task<HogItem?> InspectRestorePointsAsync(CancellationToken cancellationToken)
    {
        if (!ElevationInfo.IsElevated)
        {
            return new HogItem(
                "restore-points",
                "系统还原点 / 卷影副本",
                null,
                "系统还原点保存在隐藏的“System Volume Information”文件夹中，可能悄悄占用磁盘 10% 甚至更多的空间。",
                "以管理员身份运行 BitBroom 查看占用，或在管理员终端中执行 vssadmin list shadowstorage。 " +
                "可在“系统属性 → 系统保护 → 配置”中限制占用上限。",
                HogSeverity.Info);
        }

        ProcessResult result = await ProcessRunner.RunAsync("vssadmin.exe", "list shadowstorage",
            TimeSpan.FromSeconds(30), null, cancellationToken).ConfigureAwait(false);
        if (!result.Success)
        {
            return null;
        }

        // Parse "Used Shadow Copy Storage space: 12.5 GB (...)" lines (locale: English sizes).
        long totalBytes = 0;
        foreach (string line in result.Output.Split('\n'))
        {
            string trimmed = line.Trim();
            if (!trimmed.StartsWith("Used Shadow Copy Storage space:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            totalBytes += ParseVssSize(trimmed);
        }

        if (totalBytes < 512L * 1024 * 1024)
        {
            return null;
        }

        return new HogItem(
            "restore-points",
            "系统还原点 / 卷影副本",
            totalBytes,
            "系统还原点和卷影副本所占用的空间（隐藏在 System Volume Information 中）。",
            "可通过“系统属性 → 系统保护 → 配置”限制或清理空间，也可执行 vssadmin resize shadowstorage /for=C: /on=C: /maxsize=5%。 " +
            "删除所有系统还原点会失去系统回退保障 — 建议限制占用，而不是完全禁用。",
            HogSeverity.Notable);
    }

    private static long ParseVssSize(string line)
    {
        try
        {
            int colon = line.IndexOf(':');
            string value = line[(colon + 1)..].Trim();
            int space = value.IndexOf(' ');
            if (space < 0)
            {
                return 0;
            }

            string number = value[..space].Trim();
            string unit = value[(space + 1)..].Trim().Split(' ')[0].ToUpperInvariant();

            if (!double.TryParse(number, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double parsed))
            {
                return 0;
            }

            double multiplier = unit switch
            {
                "B" or "BYTES" => 1,
                "KB" => 1024d,
                "MB" => 1024d * 1024,
                "GB" => 1024d * 1024 * 1024,
                "TB" => 1024d * 1024 * 1024 * 1024,
                _ => 0,
            };

            return (long)(parsed * multiplier);
        }
        catch (Exception)
        {
            return 0;
        }
    }
}
