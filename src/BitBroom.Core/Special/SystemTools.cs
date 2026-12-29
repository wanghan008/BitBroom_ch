using BitBroom.Core.Util;

namespace BitBroom.Core.Special;

/// <summary>
/// One-shot maintenance actions surfaced in the Tools tab. Every action uses the
/// documented, supported mechanism (DISM, powercfg, ipconfig, vssadmin) and streams
/// its console output back to the UI.
/// </summary>
public static class SystemTools
{
    public static Task<ProcessResult> FlushDnsAsync(Action<string>? onLine, CancellationToken ct = default)
        => ProcessRunner.RunAsync("ipconfig.exe", "/flushdns", TimeSpan.FromSeconds(30), onLine, ct);

    public static Task<ProcessResult> AnalyzeComponentStoreAsync(Action<string>? onLine, CancellationToken ct = default)
        => ProcessRunner.RunAsync("dism.exe", "/Online /Cleanup-Image /AnalyzeComponentStore", TimeSpan.FromMinutes(15), onLine, ct);

    /// <summary>
    /// Microsoft's supported WinSxS cleanup. Deliberately WITHOUT /ResetBase — that switch
    /// permanently removes the ability to uninstall current updates and is not worth the
    /// extra space for most users (see docs/RESEARCH.md).
    /// </summary>
    public static Task<ProcessResult> ComponentStoreCleanupAsync(Action<string>? onLine, CancellationToken ct = default)
        => ProcessRunner.RunAsync("dism.exe", "/Online /Cleanup-Image /StartComponentCleanup", TimeSpan.FromMinutes(60), onLine, ct);

    public static Task<ProcessResult> DisableHibernationAsync(Action<string>? onLine, CancellationToken ct = default)
        => ProcessRunner.RunAsync("powercfg.exe", "/hibernate off", TimeSpan.FromSeconds(30), onLine, ct);

    public static Task<ProcessResult> EnableHibernationAsync(Action<string>? onLine, CancellationToken ct = default)
        => ProcessRunner.RunAsync("powercfg.exe", "/hibernate on", TimeSpan.FromSeconds(30), onLine, ct);

    /// <summary>Keeps Fast Startup but shrinks hiberfil.sys to ~20% of RAM.</summary>
    public static async Task<ProcessResult> ReduceHibernationFileAsync(Action<string>? onLine, CancellationToken ct = default)
    {
        ProcessResult size = await ProcessRunner.RunAsync("powercfg.exe", "/hibernate /size 0", TimeSpan.FromSeconds(30), onLine, ct)
            .ConfigureAwait(false);
        if (!size.Success)
        {
            return size;
        }

        return await ProcessRunner.RunAsync("powercfg.exe", "/hibernate /type reduced", TimeSpan.FromSeconds(30), onLine, ct)
            .ConfigureAwait(false);
    }

    public static Task<ProcessResult> ListShadowStorageAsync(Action<string>? onLine, CancellationToken ct = default)
        => ProcessRunner.RunAsync("vssadmin.exe", "list shadowstorage", TimeSpan.FromSeconds(60), onLine, ct);

    // -------------------------------------------------------------------------
    // WSL / Docker virtual-disk compaction (reclaims empty blocks; non-destructive)
    // -------------------------------------------------------------------------

    /// <summary>Locates every WSL/Docker ext4/vhdx virtual disk under the current profile.</summary>
    public static List<string> FindVirtualDisks()
    {
        var disks = new List<string>();
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        void Probe(string root, string pattern)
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
                    RecurseSubdirectories = true,
                    AttributesToSkip = FileAttributes.None,
                }))
                {
                    if (!disks.Contains(file, StringComparer.OrdinalIgnoreCase))
                    {
                        disks.Add(file);
                    }
                }
            }
            catch (Exception)
            {
                // Probe failures are fine.
            }
        }

        Probe(Path.Combine(localAppData, "Packages"), "ext4.vhdx");
        Probe(Path.Combine(localAppData, "wsl"), "*.vhdx");
        Probe(Path.Combine(localAppData, "Docker", "wsl"), "*.vhdx");
        return disks;
    }

    /// <summary>
    /// True when the vhdx belongs to Docker Desktop (lives under a "Docker" directory).
    /// Docker Desktop holds its disks open for as long as it runs — it re-attaches them
    /// moments after a WSL shutdown — so diskpart can never compact them while it's up.
    /// </summary>
    public static bool IsDockerDiskPath(string path)
    {
        foreach (string segment in path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            if (segment.Equals("Docker", StringComparison.OrdinalIgnoreCase) ||
                segment.StartsWith("DockerDesktop", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Detects a running Docker Desktop (the app or its backend service processes).</summary>
    public static bool IsDockerDesktopRunning()
    {
        foreach (string name in new[] { "Docker Desktop", "com.docker.backend", "com.docker.service", "com.docker.build" })
        {
            System.Diagnostics.Process[] found = System.Diagnostics.Process.GetProcessesByName(name);
            foreach (System.Diagnostics.Process p in found)
            {
                p.Dispose();
            }

            if (found.Length > 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// diskpart repaints its progress line in place; captured as a pipe, that becomes the
    /// same "NN percent completed" line dozens of times. This wrapper forwards a progress
    /// line only when the percentage actually changed (other lines pass through untouched).
    /// </summary>
    public static Action<string>? FilterDiskpartProgress(Action<string>? onLine)
    {
        if (onLine is null)
        {
            return null;
        }

        string? lastProgress = null;
        return line =>
        {
            string trimmed = line.Trim();
            if (trimmed.EndsWith("percent completed", StringComparison.OrdinalIgnoreCase))
            {
                if (trimmed == lastProgress)
                {
                    return; // same percentage repainted — drop it
                }

                lastProgress = trimmed;
            }
            else if (trimmed.Length > 0)
            {
                lastProgress = null;
            }

            onLine(line);
        };
    }

    /// <summary>WSL distro names from the registry (avoids wsl.exe's UTF-16 output entirely).</summary>
    public static List<string> ListWslDistros()
    {
        var names = new List<string>();
        try
        {
            using Microsoft.Win32.RegistryKey? lxss = Microsoft.Win32.Registry.CurrentUser
                .OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss");
            if (lxss is null)
            {
                return names;
            }

            foreach (string subKeyName in lxss.GetSubKeyNames())
            {
                using Microsoft.Win32.RegistryKey? sub = lxss.OpenSubKey(subKeyName);
                if (sub?.GetValue("DistributionName") is string name && !string.IsNullOrWhiteSpace(name))
                {
                    names.Add(name);
                }
            }
        }
        catch (Exception)
        {
            // No WSL or no access — fine.
        }

        return names;
    }

    /// <summary>
    /// Compacts WSL/Docker virtual disks to reclaim empty space. This only shrinks the file
    /// by removing already-free blocks — it never changes the Linux filesystem contents, so
    /// no container, image, or file is lost. Sequence per the documented recipe: best-effort
    /// 'fstrim' inside each distro (tells ext4 to release deleted blocks back to the disk),
    /// then 'wsl --shutdown' (releases the file locks; the user is told to quit Docker
    /// Desktop beforehand), then diskpart's 'compact vdisk', which is built into every
    /// Windows edition (no Hyper-V needed).
    /// </summary>
    public static async Task<ProcessResult> CompactVirtualDisksAsync(Action<string>? onLine, CancellationToken ct = default)
    {
        List<string> disks = FindVirtualDisks();
        if (disks.Count == 0)
        {
            onLine?.Invoke("未找到 WSL 或 Docker 虚拟磁盘，无需压缩。");
            return new ProcessResult(0, string.Empty, string.Empty);
        }

        onLine?.Invoke($"找到 {disks.Count} 个虚拟磁盘。");

        // Docker Desktop re-attaches its disks seconds after a WSL shutdown — and with WSL
        // integration enabled it restarts integrated distros (e.g. Ubuntu) just as fast —
        // so diskpart loses the "file in use" race on those disks. Detect it up front,
        // skip what's locked honestly, and tell the user exactly how to include them.
        bool dockerRunning = IsDockerDesktopRunning();
        if (dockerRunning)
        {
            onLine?.Invoke("Docker Desktop 正在运行 — 它会锁定自己的虚拟磁盘（以及集成到 Docker 的 WSL 发行版）；本次将跳过被锁定的磁盘。");
        }

        foreach (string distro in ListWslDistros())
        {
            ct.ThrowIfCancellationRequested();

            // wsl.exe treats a quoted distro name as containing literal quotes, so the name
            // must be passed unquoted — and therefore a name with whitespace can't be passed
            // safely. Registered names are normally space-free; skip any exotic exception.
            if (distro.Any(char.IsWhiteSpace))
            {
                onLine?.Invoke($"  已跳过“{distro}”的空间整理（发行版名称包含空格）。");
                continue;
            }

            onLine?.Invoke($"正在整理“{distro}”内部的空闲空间（fstrim）…");
            ProcessResult trim = await ProcessRunner.RunAsync(
                "wsl.exe", $"-d {distro} -u root fstrim -a", TimeSpan.FromMinutes(5), null, ct)
                .ConfigureAwait(false);
            onLine?.Invoke(trim.Success
                ? $"  已整理“{distro}”。"
                : $"  已跳过“{distro}”的空间整理（此发行版不支持该操作，但仍可继续压缩，只是效果可能稍弱）。");
        }

        onLine?.Invoke("正在关闭 WSL 以释放文件锁…" );
        await ProcessRunner.RunAsync("wsl.exe", "--shutdown", TimeSpan.FromMinutes(1), onLine, ct).ConfigureAwait(false);
        await Task.Delay(5000, ct).ConfigureAwait(false); // WSL takes a moment to release the vhdx locks

        long totalBefore = 0, totalAfter = 0;
        int compacted = 0, skipped = 0, failures = 0;

        foreach (string disk in disks)
        {
            ct.ThrowIfCancellationRequested();

            if (dockerRunning && IsDockerDiskPath(disk))
            {
                skipped++;
                onLine?.Invoke($"\n跳过 {disk} — 该磁盘被 Docker Desktop 锁定。");
                continue;
            }

            long before = SafeFileSize(disk);
            totalBefore += before;

            (bool ok, long after) = await CompactSingleVhdxAsync(disk, onLine, ct).ConfigureAwait(false);

            if (!ok)
            {
                // Most common cause: something re-attached the disk after our shutdown —
                // Docker Desktop's watchdog restarts WSL within seconds (locking even
                // non-Docker distros), or a background wsl.exe session respawned. One
                // fresh shutdown immediately before a retry usually wins the race.
                onLine?.Invoke("  磁盘仍被锁定 — 再次关闭 WSL 并重试一次…" );
                await ProcessRunner.RunAsync("wsl.exe", "--shutdown", TimeSpan.FromMinutes(1), null, ct).ConfigureAwait(false);
                await Task.Delay(3000, ct).ConfigureAwait(false);
                (ok, after) = await CompactSingleVhdxAsync(disk, onLine, ct).ConfigureAwait(false);
            }

            if (ok)
            {
                compacted++;
            }
            else if (dockerRunning)
            {
                // Not a failure: Docker Desktop's watchdog re-locks WSL faster than we can
                // compact. The user gets exact instructions; the run itself did all it could.
                skipped++;
                onLine?.Invoke("  仍被锁定 — Docker Desktop 会在 WSL 关闭后立即重新启动它。本次跳过该磁盘。");
            }
            else
            {
                failures++;
                onLine?.Invoke("  仍被锁定。其他进程正在占用此磁盘 — 重启电脑可以释放锁定。");
            }

            totalAfter += after;
        }

        long reclaimed = Math.Max(0, totalBefore - totalAfter);
        string summary = $"\n完成。已压缩 {compacted} 个磁盘，预计回收 {ByteFormatter.Format(reclaimed)}。";
        if (skipped > 0)
        {
            summary += $" 已跳过 {skipped} 个被锁定的磁盘。";
        }

        if (failures > 0)
        {
            summary += $" {failures} 个磁盘处理失败。";
        }

        onLine?.Invoke(summary);
        if (skipped > 0)
        {
            onLine?.Invoke(
                "如需压缩被跳过的磁盘：请退出 Docker Desktop（系统托盘中的鲸鱼图标 → 退出 Docker Desktop），" +
                "然后再次运行此工具。提示：docker system prune 可释放 Docker 虚拟磁盘内部的空间；" +
                "压缩操作则会缩小虚拟磁盘文件本身。");
        }

        // Intentional skips are not failures — the run did everything that was possible.
        return new ProcessResult(failures == 0 ? 0 : 2, string.Empty, string.Empty);
    }

    /// <summary>
    /// Compacts one dynamically-expanding vhdx via diskpart. The disk is attached
    /// READ-ONLY first because that is what enables diskpart's zero-block scan — without
    /// it 'compact vdisk' only drops blocks already unallocated in the block table and
    /// reclaims nothing (this is also exactly what Optimize-VHD -Mode Full does).
    /// Read-only attach cannot modify the guest filesystem. If anything fails, a
    /// separate detach pass always runs so the disk is never left attached.
    /// </summary>
    public static async Task<(bool Success, long SizeAfter)> CompactSingleVhdxAsync(
        string diskPath, Action<string>? onLine, CancellationToken ct = default)
    {
        long before = SafeFileSize(diskPath);
        onLine?.Invoke($"\n正在压缩 {diskPath}（{ByteFormatter.Format(before)}）…");

        // diskpart reads its commands from a script file (it has no inline-command switch).
        string script = Path.Combine(Path.GetTempPath(), $"bitbroom-compact-{Guid.NewGuid():N}.txt");
        bool success;
        try
        {
            await File.WriteAllTextAsync(script,
                $"select vdisk file=\"{diskPath}\"\r\nattach vdisk readonly\r\ncompact vdisk\r\ndetach vdisk\r\nexit\r\n", ct)
                .ConfigureAwait(false);

            // diskpart repaints its progress line; deduplicate so the console shows each
            // percentage once instead of dozens of identical "NN percent completed" lines.
            ProcessResult r = await ProcessRunner.RunAsync(
                "diskpart.exe", $"/s \"{script}\"", TimeSpan.FromMinutes(20), FilterDiskpartProgress(onLine), ct)
                .ConfigureAwait(false);
            success = r.Success;

            if (!success)
            {
                // The script aborts at the first failing command, which can leave the
                // read-only attach in place. Always run a best-effort detach pass.
                await File.WriteAllTextAsync(script,
                    $"select vdisk file=\"{diskPath}\"\r\ndetach vdisk\r\nexit\r\n", ct)
                    .ConfigureAwait(false);
                await ProcessRunner.RunAsync("diskpart.exe", $"/s \"{script}\"", TimeSpan.FromMinutes(5), null, CancellationToken.None)
                    .ConfigureAwait(false);
            }
        }
        finally
        {
            try
            {
                File.Delete(script);
            }
            catch (Exception)
            {
                // best-effort
            }
        }

        long after = SafeFileSize(diskPath);
        onLine?.Invoke($"  → 当前大小 {ByteFormatter.Format(after)}（回收 {ByteFormatter.Format(Math.Max(0, before - after))}）");
        return (success, after);
    }

    // -------------------------------------------------------------------------
    // OneDrive dehydration (make files online-only; reversible, cloud copy kept)
    // -------------------------------------------------------------------------

    /// <summary>OneDrive folder roots discovered from the standard environment variables.</summary>
    public static List<string> FindOneDriveFolders()
    {
        var roots = new List<string>();
        foreach (string var in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
        {
            string? path = Environment.GetEnvironmentVariable(var);
            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path) &&
                !roots.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                roots.Add(path);
            }
        }

        return roots;
    }

    /// <summary>
    /// Makes locally-cached OneDrive files "online-only" to reclaim disk space, the
    /// programmatic equivalent of right-click → "Free up space". This deletes NOTHING: the
    /// cloud copy is authoritative and the file re-downloads on next open. Implemented with
    /// the documented pinned/unpinned file attributes (+U unpins to online-only, -P clears
    /// the always-available pin). Files you explicitly marked "Always keep on this device"
    /// are re-pinned by OneDrive as needed; this simply changes the default state.
    /// </summary>
    public static async Task<ProcessResult> FreeUpOneDriveSpaceAsync(Action<string>? onLine, CancellationToken ct = default)
    {
        List<string> roots = FindOneDriveFolders();
        if (roots.Count == 0)
        {
            onLine?.Invoke("此账户未检测到 OneDrive 文件夹。");
            return new ProcessResult(0, string.Empty, string.Empty);
        }

        int failures = 0;
        foreach (string root in roots)
        {
            ct.ThrowIfCancellationRequested();
            onLine?.Invoke($"正在将 {root} 下的文件设为仅联机…");

            // attrib +U -P /s /d : unpin (online-only) + clear always-available, recursively.
            ProcessResult r = await ProcessRunner.RunAsync(
                "attrib.exe", $"+U -P \"{root}\\*\" /s /d", TimeSpan.FromMinutes(10), onLine, ct)
                .ConfigureAwait(false);
            if (!r.Success)
            {
                failures++;
            }
        }

        onLine?.Invoke("\n完成。文件现已设为仅联机，云端副本会保留，并在打开时重新下载。");
        return new ProcessResult(failures == 0 ? 0 : 2, string.Empty, string.Empty);
    }

    private static long SafeFileSize(string path)
    {
        try
        {
            return new FileInfo(path).Length;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    // -------------------------------------------------------------------------
    // Superseded driver removal (keep newest of each family; pnputil refuses in-use)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Removes superseded duplicate driver packages from the DriverStore, keeping the newest
    /// version of every driver family. Enumerates via pnputil, prints the plan, then removes
    /// only strictly-older duplicates (pnputil itself refuses any package still bound to a
    /// device). Reports the reclaimed DriverStore size. Requires administrator.
    /// </summary>
    public static async Task<ProcessResult> RemoveOldDriversAsync(Action<string>? onLine, CancellationToken ct = default)
    {
        List<StagedDriver> drivers = await DriverCleanup.EnumerateAsync(onLine, ct).ConfigureAwait(false);
        List<SupersededDriver> superseded = DriverCleanup.FindSuperseded(drivers);

        if (superseded.Count == 0)
        {
            onLine?.Invoke("未发现已被替代的旧版驱动程序，无需移除。");
            return new ProcessResult(0, string.Empty, string.Empty);
        }

        onLine?.Invoke($"\n将移除 {superseded.Count} 个已被替代的旧版驱动程序（每个系列均保留最新版本）：");
        foreach (SupersededDriver s in superseded)
        {
            onLine?.Invoke($"  移除 {s.Driver.PublishedName}  {s.Driver.Provider} {s.Driver.OriginalName} {s.Driver.Version}" +
                           $"   （保留 {s.KeptInstead.Version}）");
        }

        string repo = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "DriverStore", "FileRepository");
        long before = SafeDirectorySize(repo);

        int removed = 0, refused = 0;
        onLine?.Invoke(string.Empty);
        foreach (SupersededDriver s in superseded)
        {
            ct.ThrowIfCancellationRequested();
            (bool ok, string message) = await DriverCleanup.DeleteAsync(s.Driver, null, ct).ConfigureAwait(false);
            onLine?.Invoke(message);
            if (ok)
            {
                removed++;
            }
            else
            {
                refused++;
            }
        }

        long after = SafeDirectorySize(repo);
        onLine?.Invoke($"\n完成。已移除 {removed} 个旧版驱动程序{(refused > 0 ? $", skipped {refused} still in use" : string.Empty)}. " +
                       $"DriverStore：{ByteFormatter.Format(before)} → {ByteFormatter.Format(after)} " +
                       $"（回收 {ByteFormatter.Format(Math.Max(0, before - after))}）。");
        return new ProcessResult(removed > 0 || refused == 0 ? 0 : 2, string.Empty, string.Empty);
    }

    private static long SafeDirectorySize(string dir)
    {
        try
        {
            if (!Directory.Exists(dir))
            {
                return 0;
            }

            long total = 0;
            foreach (string file in Directory.EnumerateFiles(dir, "*", new EnumerationOptions
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.None,
            }))
            {
                total += SafeFileSize(file);
            }

            return total;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    /// <summary>Restarts Explorer to release thumbnail/icon cache locks.</summary>
    public static async Task<ProcessResult> RestartExplorerAsync(Action<string>? onLine, CancellationToken ct = default)
    {
        onLine?.Invoke("正在停止资源管理器…");
        ProcessResult kill = await ProcessRunner.RunAsync("taskkill.exe", "/f /im explorer.exe", TimeSpan.FromSeconds(30), onLine, ct)
            .ConfigureAwait(false);

        await Task.Delay(500, ct).ConfigureAwait(false);
        onLine?.Invoke("正在启动资源管理器…" );
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            return new ProcessResult(-1, kill.Output, $"重启资源管理器失败：{ex.Message}");
        }

        onLine?.Invoke("资源管理器已重新启动。");
        return new ProcessResult(0, kill.Output, string.Empty);
    }

    /// <summary>
    /// Best-effort restore point creation via PowerShell Checkpoint-Computer.
    /// Windows rate-limits creation (default: one per 24h) — a skip is not an error.
    /// </summary>
    public static async Task<(bool Created, string Message)> TryCreateRestorePointAsync(CancellationToken ct = default)
    {
        if (!ElevationInfo.IsElevated)
        {
            return (false, "已跳过创建还原点：需要管理员权限。");
        }

        ProcessResult result = await ProcessRunner.RunPowerShellAsync(
            "Checkpoint-Computer -Description 'BitBroom before clean' -RestorePointType MODIFY_SETTINGS",
            TimeSpan.FromMinutes(3),
            null,
            ct).ConfigureAwait(false);

        if (result.Success && string.IsNullOrWhiteSpace(result.Error))
        {
            return (true, "系统还原点已创建。");
        }

        string message = result.Error.Trim();
        if (message.Contains("1440", StringComparison.Ordinal) || message.Contains("frequently", StringComparison.OrdinalIgnoreCase))
        {
            return (false, "已跳过创建还原点：Windows 在过去 24 小时内已经创建过还原点。");
        }

        if (message.Contains("disabled", StringComparison.OrdinalIgnoreCase))
        {
            return (false, "已跳过创建还原点：此电脑未启用系统保护。");
        }

        return (false, $"未能创建系统还原点：{(message.Length > 0 ? message : "unknown error")}");
    }
}
