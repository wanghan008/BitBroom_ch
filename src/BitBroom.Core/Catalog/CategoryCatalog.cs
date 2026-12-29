using BitBroom.Core.Engine;
using BitBroom.Core.Settings;
using BitBroom.Core.Special;
using Microsoft.Win32;

namespace BitBroom.Core.Catalog;

/// <summary>
/// The complete set of cleaning categories BitBroom knows about.
/// Every path here is grounded in vendor documentation, Microsoft guidance, or the
/// community Winapp2/BleachBit databases — see docs/CATEGORIES.md for the per-category
/// rationale and sources, and docs/SAFETY.md for what BitBroom deliberately never touches.
/// </summary>
public static class CategoryCatalog
{
    /// <summary>Builds the catalog; pass settings to include the user's custom folders category.</summary>
    public static IReadOnlyList<CleanCategory> Build(AppSettings? settings = null)
    {
        var categories = new List<CleanCategory>();

        // =====================================================================
        // SYSTEM
        // =====================================================================

        categories.Add(new CleanCategory
        {
            Id = "user-temp",
            Name = "用户临时文件",
            Description = "用户账户的 %TEMP% 文件夹。应用程序会在此存放临时文件，但通常不会主动清理。修改时间短于最低保留期限的文件会被保留，以免影响正在运行的安装程序。",
            Group = CategoryGroup.System,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = "Temp" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "windows-temp",
            Name = "Windows 临时文件",
            Description = @"系统级 C:\\Windows\\Temp 文件夹，供以 SYSTEM 身份运行的服务和安装程序使用。",
            Group = CategoryGroup.System,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            RequiresAdmin = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.SystemRoot, RelativePattern = "Temp" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "windows-update-cache",
            Name = "Windows 更新下载缓存",
            Description = @"C:\\Windows\\SoftwareDistribution\\Download 中已下载的更新文件。更新安装完成后通常可以安全清理；Windows 需要时会重新下载。正在被更新进程使用的文件会自动跳过。",
            Group = CategoryGroup.System,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            RequiresAdmin = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.SystemRoot, RelativePattern = @"SoftwareDistribution\Download" }.Validate(),
            ],
        });

        categories.Add(DeliveryOptimizationCategory.Create());

        categories.Add(new CleanCategory
        {
            Id = "crash-dumps",
            Name = "系统崩溃转储与内核报告",
            Description = @"系统崩溃或驱动程序超时产生的内存转储文件，位置包括 %LocalAppData%\\CrashDumps、C:\\Windows\\Minidump、C:\\Windows\\memory.dmp 和 C:\\Windows\\LiveKernelReports（WATCHDOG 转储可能占用数 GB）。只有在排查崩溃问题时才需要保留。",
            Group = CategoryGroup.System,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            RequiresAdmin = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = "CrashDumps" }.Validate(),
                new CleanRule { Base = KnownBase.SystemRoot, RelativePattern = "Minidump", FilePatterns = ["*.dmp"] }.Validate(),
                new CleanRule { Base = KnownBase.SystemRoot, RelativePattern = "LiveKernelReports", FilePatterns = ["*.dmp"] }.Validate(),
                new CleanRule { Base = KnownBase.SystemRoot, RelativePattern = "", Kind = RuleKind.FixedFiles, FilePatterns = ["memory.dmp"] }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "windows-error-reporting",
            Name = "Windows 错误报告",
            Description = @"ProgramData 和用户配置文件中的 Windows 错误报告（WER）队列及归档文件。这些诊断信息通常已发送给 Microsoft，属于遗留文件。",
            Group = CategoryGroup.System,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            RequiresAdmin = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.ProgramData, RelativePattern = @"Microsoft\Windows\WER\ReportQueue" }.Validate(),
                new CleanRule { Base = KnownBase.ProgramData, RelativePattern = @"Microsoft\Windows\WER\ReportArchive" }.Validate(),
                new CleanRule { Base = KnownBase.ProgramData, RelativePattern = @"Microsoft\Windows\WER\Temp" }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Microsoft\Windows\WER\ReportQueue" }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Microsoft\Windows\WER\ReportArchive" }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Microsoft\Windows\WER\Temp" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "windows-logs",
            Name = "Windows 日志文件",
            Description = @"安装、系统维护和诊断日志，包括 C:\\Windows\\Logs（CBS、DISM、MoSetup、waasmedic 等）、C:\\Windows\\Panther、C:\\Windows\\Debug 和更新服务日志。仅 CBS 日志就可能增长到数 GB。最近 7 天的日志会保留。",
            Group = CategoryGroup.System,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            RequiresAdmin = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.SystemRoot, RelativePattern = "Logs", MinAgeHoursOverride = 168, FilePatterns = ["*.log", "*.cab", "*.etl", "*.txt", "*.xml"] }.Validate(),
                new CleanRule { Base = KnownBase.SystemRoot, RelativePattern = "Panther", MinAgeHoursOverride = 168, FilePatterns = ["*.log", "*.xml", "*.etl"] }.Validate(),
                new CleanRule { Base = KnownBase.SystemRoot, RelativePattern = "Debug", MinAgeHoursOverride = 168, FilePatterns = ["*.log"] }.Validate(),
                new CleanRule { Base = KnownBase.ProgramData, RelativePattern = @"USOShared\Logs", MinAgeHoursOverride = 168 }.Validate(),
                new CleanRule { Base = KnownBase.SystemRoot, RelativePattern = "", Kind = RuleKind.FixedFiles, MinAgeHoursOverride = 168, FilePatterns = ["WindowsUpdate.log", "setupact.log", "setuperr.log", "PFRO.log"] }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "defender-logs",
            Name = "Microsoft Defender 日志",
            Description = @"ProgramData\\Microsoft\\Windows Defender\\Support 中 Defender 的纯文本诊断日志（如 MPLog），有时会占用数 GB。服务正在使用的日志会自动跳过。不会触碰威胁检测历史记录或隔离区。",
            Group = CategoryGroup.System,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            RequiresAdmin = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.ProgramData, RelativePattern = @"Microsoft\Windows Defender\Support", MinAgeHoursOverride = 168, FilePatterns = ["*.log"] }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "thumbnail-cache",
            Name = "缩略图与图标缓存",
            Description = @"资源管理器的缩略图和图标缓存数据库。Windows 会自动重建；清理后首次打开文件夹时会重新生成缩略图。被资源管理器占用的文件会跳过（可使用“工具 → 重启资源管理器”释放）。",
            Group = CategoryGroup.System,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Microsoft\Windows\Explorer", FilePatterns = ["thumbcache_*.db", "iconcache_*.db"], MinAgeHoursOverride = 0, Recurse = false }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "directx-shader-cache",
            Name = "DirectX 着色器缓存",
            Description = @"Windows 自带的编译着色器缓存（%LocalAppData%\\D3DSCache）。系统会自动重建；清理此缓存也是 Microsoft 针对驱动更新后卡顿问题提供的常见处理方法。",
            Group = CategoryGroup.System,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = "D3DSCache", MinAgeHoursOverride = 0 }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "inet-cache",
            Name = "Windows Internet 缓存（INetCache）",
            Description = @"旧版 WinINET 缓存，Office、资源管理器和许多桌面应用仍会用它存放下载内容及网页数据。",
            Group = CategoryGroup.System,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Microsoft\Windows\INetCache\IE" }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Microsoft\Windows\INetCache\Content.Outlook" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "store-apps-temp",
            Name = "Microsoft Store 应用临时文件",
            Description = @"Microsoft Store/UWP 应用的 TempState 临时目录。Windows 平台允许随时清理这些目录，因此应用必须能够应对。不会触碰应用设置和数据（LocalState）。",
            Group = CategoryGroup.System,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Packages\*\TempState" }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Packages\*\AC\Temp" }.Validate(),
            ],
        });

        categories.Add(RecycleBinCategory.Create());

        // =====================================================================
        // BROWSERS — caches only. Cookies, history, passwords, sessions and
        // IndexedDB/site data are never touched (see docs/SAFETY.md).
        // =====================================================================

        AddChromiumBrowser(categories, "chrome-cache", "Google Chrome 缓存", @"Google\Chrome\User Data");
        AddChromiumBrowser(categories, "edge-cache", "Microsoft Edge 缓存", @"Microsoft\Edge\User Data");
        AddChromiumBrowser(categories, "brave-cache", "Brave 缓存", @"BraveSoftware\Brave-Browser\User Data");
        AddChromiumBrowser(categories, "vivaldi-cache", "Vivaldi 缓存", @"Vivaldi\User Data");
        AddChromiumBrowser(categories, "opera-cache", "Opera 缓存", @"Opera Software\Opera Stable", profilesAreFlat: true);
        AddChromiumBrowser(categories, "opera-gx-cache", "Opera GX 缓存", @"Opera Software\Opera GX Stable", profilesAreFlat: true);
        AddChromiumBrowser(categories, "chromium-cache", "Chromium 缓存", @"Chromium\User Data");

        categories.Add(new CleanCategory
        {
            Id = "firefox-cache",
            Name = "Firefox 缓存",
            Description = "所有 Firefox 配置文件的 HTTP 缓存、启动缓存和着色器缓存。不会触碰书签、历史记录、Cookie 或登录会话。",
            Group = CategoryGroup.Browsers,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Mozilla\Firefox\Profiles\*\cache2", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Mozilla\Firefox\Profiles\*\startupCache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Mozilla\Firefox\Profiles\*\shader-cache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Mozilla\Firefox\Profiles\*\jumpListCache", MinAgeHoursOverride = 0 }.Validate(),
            ],
        });

        // =====================================================================
        // APPLICATIONS
        // =====================================================================

        AddElectronApp(categories, "discord-cache", "Discord 缓存", KnownBase.RoamingAppData, "discord",
            "Media, code and GPU caches. Routinely 1–10 GB for active users. Login and servers unaffected.");
        AddElectronApp(categories, "slack-cache", "Slack 缓存", KnownBase.RoamingAppData, "Slack",
            "Slack 的 Electron 缓存。不会影响工作区和登录状态。");

        categories.Add(new CleanCategory
        {
            Id = "teams-cache",
            Name = "Microsoft Teams 缓存",
            Description = "新版 Teams（打包应用）和经典版 Teams 的缓存目录。下次启动时聊天记录会从云端重新同步，登录状态会保留。",
            Group = CategoryGroup.Applications,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                // New Teams (MSTeams package) — official cache location per Microsoft Learn.
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Packages\MSTeams_*\LocalCache\Microsoft\MSTeams\EBWebView\Default\Cache" }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Packages\MSTeams_*\LocalCache\Microsoft\MSTeams\EBWebView\Default\Code Cache" }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Packages\MSTeams_*\LocalCache\Microsoft\MSTeams\EBWebView\Default\GPUCache" }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Packages\MSTeams_*\LocalCache\Microsoft\MSTeams\Logs" }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Packages\MSTeams_*\LocalCache\Microsoft\MSTeams\PerfLogs" }.Validate(),
                // Classic Teams (EOL but still installed in many places).
                new CleanRule { Base = KnownBase.RoamingAppData, RelativePattern = @"Microsoft\Teams\Cache" }.Validate(),
                new CleanRule { Base = KnownBase.RoamingAppData, RelativePattern = @"Microsoft\Teams\Code Cache" }.Validate(),
                new CleanRule { Base = KnownBase.RoamingAppData, RelativePattern = @"Microsoft\Teams\GPUCache" }.Validate(),
                new CleanRule { Base = KnownBase.RoamingAppData, RelativePattern = @"Microsoft\Teams\Service Worker\CacheStorage" }.Validate(),
                new CleanRule { Base = KnownBase.RoamingAppData, RelativePattern = @"Microsoft\Teams\tmp" }.Validate(),
                new CleanRule { Base = KnownBase.RoamingAppData, RelativePattern = @"Microsoft\Teams\logs" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "spotify-cache",
            Name = "Spotify 缓存",
            Description = "Spotify 的流媒体缓存（重度用户每隔几周可能增长约 10 GB）。不会触碰已下载/离线歌曲（LocalState\\\\Spotify\\\\Storage）或登录状态。",
            Group = CategoryGroup.Applications,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                // Store version — cache only; offline songs live under LocalState and are excluded.
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Packages\SpotifyAB.SpotifyMusic_*\LocalCache\Spotify\Data" }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Packages\SpotifyAB.SpotifyMusic_*\LocalCache\Spotify\Browser" }.Validate(),
                // Desktop-installer version.
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Spotify\Data" }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Spotify\Browser" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "adobe-media-cache",
            Name = "Adobe 媒体缓存",
            Description = "Premiere Pro、After Effects 和 Media Encoder 生成的音频匹配及峰值文件（Media Cache、Media Cache Files、Peak Files），可能占用 10–100 GB 甚至更多。重新打开项目时会按需生成；如需彻底清理，请先关闭 Adobe 应用。",
            Group = CategoryGroup.Applications,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.RoamingAppData, RelativePattern = @"Adobe\Common\Media Cache Files" }.Validate(),
                new CleanRule { Base = KnownBase.RoamingAppData, RelativePattern = @"Adobe\Common\Media Cache" }.Validate(),
                new CleanRule { Base = KnownBase.RoamingAppData, RelativePattern = @"Adobe\Common\Peak Files" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "whatsapp-cache",
            Name = "WhatsApp 桌面版缓存",
            Description = "打包版 WhatsApp 的临时数据和缓存。聊天记录保存在手机或云端，并会重新同步。",
            Group = CategoryGroup.Applications,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Packages\5319275A.WhatsAppDesktop_*\LocalCache" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "office-cache",
            Name = "Office 网页与文档缓存",
            Description = "Office WEF（网页加载项）缓存和 Outlook 附件临时文件。不会触碰 Office 文档缓存，以免影响尚未同步的云端编辑内容。",
            Group = CategoryGroup.Applications,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Microsoft\Office\16.0\Wef" }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Microsoft\Office\16.0\WebServiceCache" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "zoom-logs",
            Name = "Zoom 日志",
            Description = "Zoom 诊断日志目录（%AppData%\\\\Zoom\\\\logs）。不会影响会议、聊天记录或登录状态。",
            Group = CategoryGroup.Applications,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.RoamingAppData, RelativePattern = @"Zoom\logs", MinAgeHoursOverride = 168 }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "apple-device-updates",
            Name = "Apple 设备更新安装包（IPSW）",
            Description = "iTunes 更新 iPhone/iPad 后保留的固件安装包（%AppData%\\\\Apple Computer\\\\iTunes\\\\* Software Updates），每个可能占用 5–10 GB。根据 Apple 的说明，这些文件可以安全删除，iTunes 需要时会重新下载。绝不会触碰设备备份（MobileSync）。",
            Group = CategoryGroup.Applications,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.RoamingAppData, RelativePattern = @"Apple Computer\iTunes\iPhone Software Updates" }.Validate(),
                new CleanRule { Base = KnownBase.RoamingAppData, RelativePattern = @"Apple Computer\iTunes\iPad Software Updates" }.Validate(),
                new CleanRule { Base = KnownBase.RoamingAppData, RelativePattern = @"Apple Computer\iTunes\iPod Software Updates" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "onedrive-logs",
            Name = "OneDrive 日志",
            Description = "OneDrive 诊断日志（%LocalAppData%\\\\Microsoft\\\\OneDrive\\\\logs）。只清理日志目录，不会触碰已同步文件或同步状态。",
            Group = CategoryGroup.Applications,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Microsoft\OneDrive\logs", MinAgeHoursOverride = 168 }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "obs-logs",
            Name = "OBS Studio 日志与崩溃转储",
            Description = "OBS 的日志和崩溃报告目录（%AppData%\\\\obs-studio\\\\logs、crashes）。不会触碰场景、配置文件或录制内容。",
            Group = CategoryGroup.Applications,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.RoamingAppData, RelativePattern = @"obs-studio\logs", MinAgeHoursOverride = 168 }.Validate(),
                new CleanRule { Base = KnownBase.RoamingAppData, RelativePattern = @"obs-studio\crashes", MinAgeHoursOverride = 168 }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "docker-desktop-logs",
            Name = "Docker Desktop 日志",
            Description = "Docker Desktop 日志目录（%LocalAppData%\\\\Docker\\\\log）。镜像、容器和卷存储在 WSL vhdx 中（参见“空间占用”），不会触碰这些数据。",
            Group = CategoryGroup.Applications,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Docker\log", MinAgeHoursOverride = 168 }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "java-deployment-cache",
            Name = "Java 部署缓存",
            Description = "旧版 Java Web Start/小程序缓存（%LocalAppData%Low\\\\Sun\\\\Java\\\\Deployment\\\\cache）。该技术已过时；如果仍有程序使用，会在需要时重新获取。",
            Group = CategoryGroup.Applications,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalLow, RelativePattern = @"Sun\Java\Deployment\cache" }.Validate(),
            ],
        });

        // =====================================================================
        // GAMING & GPU
        // =====================================================================

        categories.Add(new CleanCategory
        {
            Id = "nvidia-caches",
            Name = "NVIDIA 着色器与安装程序缓存",
            Description = @"DXCache、GLCache、OptixCache、ComputeCache、NV_Cache、驱动下载缓存及 C:\\NVIDIA 安装文件解压残留。根据 NVIDIA 自身说明，这些内容可以安全删除；驱动程序会在下次启动应用时重建缓存。",
            Group = CategoryGroup.GamingAndGpu,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"NVIDIA\DXCache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"NVIDIA\GLCache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"NVIDIA\OptixCache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = KnownBase.RoamingAppData, RelativePattern = @"NVIDIA\ComputeCache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"NVIDIA Corporation\NV_Cache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = KnownBase.ProgramData, RelativePattern = @"NVIDIA Corporation\Downloader" }.Validate(),
                new CleanRule { Base = KnownBase.SystemDrive, RelativePattern = "NVIDIA" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "amd-caches",
            Name = "AMD 着色器与安装程序缓存",
            Description = @"AMD 的 DxCache、DxcCache、GLCache、VkCache 着色器缓存，以及 C:\\AMD 安装文件残留。",
            Group = CategoryGroup.GamingAndGpu,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"AMD\DxCache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"AMD\DxcCache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"AMD\GLCache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"AMD\VkCache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = KnownBase.SystemDrive, RelativePattern = "AMD" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "intel-shader-cache",
            Name = "Intel 着色器缓存",
            Description = "Intel 显卡着色器缓存目录。",
            Group = CategoryGroup.GamingAndGpu,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Intel\ShaderCache", MinAgeHoursOverride = 0 }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "steam-caches",
            Name = "Steam 缓存",
            Description = "Steam 各游戏的着色器缓存、中断下载的临时文件（steamapps\\\\downloading）、客户端临时文件和网页缓存。不会触碰已安装游戏、存档或创意工坊内容。",
            Group = CategoryGroup.GamingAndGpu,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Steam\htmlcache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule
                {
                    Base = KnownBase.Custom,
                    CustomBaseProvider = GetSteamPath,
                    RelativePattern = @"steamapps\shadercache",
                    MinAgeHoursOverride = 0,
                }.Validate(),
                new CleanRule
                {
                    Base = KnownBase.Custom,
                    CustomBaseProvider = GetSteamPath,
                    RelativePattern = @"steamapps\downloading",
                }.Validate(),
                new CleanRule
                {
                    Base = KnownBase.Custom,
                    CustomBaseProvider = GetSteamPath,
                    RelativePattern = @"steamapps\temp",
                }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "epic-cache",
            Name = "Epic Games Launcher 缓存",
            Description = "Epic Games Launcher 网页缓存和日志。不会触碰游戏或存档。",
            Group = CategoryGroup.GamingAndGpu,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"EpicGamesLauncher\Saved\webcache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"EpicGamesLauncher\Saved\webcache_4430", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"EpicGamesLauncher\Saved\Logs", MinAgeHoursOverride = 168 }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "battlenet-cache",
            Name = "Battle.net 缓存与日志",
            Description = "Battle.net 启动器缓存和日志（%LocalAppData%\\\\Battle.net）。不会触碰已安装游戏、账户或设置；启动器会在下次运行时重建缓存。",
            Group = CategoryGroup.GamingAndGpu,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Battle.net\Cache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Battle.net\Logs", MinAgeHoursOverride = 168 }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Battle.net\BrowserCache", MinAgeHoursOverride = 0 }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "ubisoft-cache",
            Name = "Ubisoft Connect 缓存与日志",
            Description = "Ubisoft Connect 网页缓存、缩略图和日志（%LocalAppData%\\\\Ubisoft Game Launcher）。不会触碰游戏安装文件、存档或云同步数据。",
            Group = CategoryGroup.GamingAndGpu,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Ubisoft Game Launcher\cache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Ubisoft Game Launcher\logs", MinAgeHoursOverride = 168 }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "unity-caches",
            Name = "Unity 编辑器缓存",
            Description = "Unity 全局 GI/着色器缓存（%LocalAppData%\\\\Unity\\\\cache）。会在项目需要时重新生成，不会触碰项目或资源文件。",
            Group = CategoryGroup.GamingAndGpu,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Unity\cache" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "unreal-ddc",
            Name = "Unreal Engine 派生数据缓存",
            Description = "Unreal 共用的 DerivedDataCache（%LocalAppData%\\\\UnrealEngine\\\\Common\\\\DerivedDataCache），通常可能占用数十 GB。内容可完全重新生成，但每个项目首次打开编辑器时都要重新编译着色器，大型项目可能耗时较长。",
            Group = CategoryGroup.GamingAndGpu,
            Risk = RiskLevel.Moderate,
            EnabledByDefault = false,
            Warning = "大型 Unreal 项目重新生成派生数据可能需要较长时间。",
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"UnrealEngine\Common\DerivedDataCache" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "ea-cache",
            Name = "EA app 缓存",
            Description = "EA Desktop 应用程序缓存和日志。",
            Group = CategoryGroup.GamingAndGpu,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Electronic Arts\EA Desktop\cache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Electronic Arts\EA Desktop\Logs", MinAgeHoursOverride = 168 }.Validate(),
            ],
        });

        // =====================================================================
        // DEVELOPMENT
        // =====================================================================

        categories.Add(new CleanCategory
        {
            Id = "npm-yarn-cache",
            Name = "npm / Yarn 缓存",
            Description = "软件包下载缓存（%LocalAppData%\\\\npm-cache、Yarn\\\\Cache）。需要时会重新下载，不会触碰项目中的 node_modules 目录。",
            Group = CategoryGroup.Development,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = "npm-cache" }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Yarn\Cache" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "pip-uv-cache",
            Name = "pip / uv 缓存",
            Description = "Python 软件包缓存（%LocalAppData%\\\\pip\\\\cache、%LocalAppData%\\\\uv\\\\cache）。不会触碰已安装的 Python 环境。",
            Group = CategoryGroup.Development,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"pip\cache" }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"uv\cache" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "nuget-http-cache",
            Name = "NuGet HTTP 与临时缓存",
            Description = "NuGet HTTP 响应缓存和插件缓存。全局软件包目录（已还原的软件包）属于单独分类，默认关闭。",
            Group = CategoryGroup.Development,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"NuGet\v3-cache" }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"NuGet\http-cache" }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"NuGet\plugins-cache" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "nuget-global-packages",
            Name = "NuGet 全局包缓存",
            Description = "所有已还原的 NuGet 软件包（%UserProfile%\\\\.nuget\\\\packages）。清理通常安全，但占用较大；下次构建时项目需要重新还原依赖。需要释放大量空间时再启用。",
            Group = CategoryGroup.Development,
            Risk = RiskLevel.Moderate,
            EnabledByDefault = false,
            Rules =
            [
                new CleanRule { Base = KnownBase.UserProfile, RelativePattern = @".nuget\packages" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "cargo-cache",
            Name = "Rust Cargo 注册表缓存",
            Description = "下载的 .crate 压缩包和解压源码（%UserProfile%\\\\.cargo\\\\registry\\\\cache、src）。根据 Rust 项目说明，这些内容可以安全删除，并会在下次构建时重新下载。不会触碰已安装的二进制文件（.cargo\\\\bin）。",
            Group = CategoryGroup.Development,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.UserProfile, RelativePattern = @".cargo\registry\cache" }.Validate(),
                new CleanRule { Base = KnownBase.UserProfile, RelativePattern = @".cargo\registry\src" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "go-build-cache",
            Name = "Go 编译缓存",
            Description = "Go 编译对象缓存（%LocalAppData%\\\\go-build），相当于执行 go clean -cache。不会触碰模块下载缓存（~\\\\go\\\\pkg\\\\mod）。",
            Group = CategoryGroup.Development,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = "go-build" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "vs-code-cache",
            Name = "VS Code / Cursor 缓存",
            Description = "VS Code、VS Code Insiders、Cursor 和 VSCodium 的编辑器缓存（Cache、CachedData、Code Cache、GPUCache）及旧日志。不会触碰设置或扩展。",
            Group = CategoryGroup.Development,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules = BuildVsCodeRules(),
        });

        categories.Add(new CleanCategory
        {
            Id = "visual-studio-cache",
            Name = "Visual Studio 缓存",
            Description = "ComponentModelCache（MEF 缓存，Visual Studio 启动时会重建，常用于解决 VS 异常问题）及过期的 WebsiteCache。",
            Group = CategoryGroup.Development,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Microsoft\VisualStudio\1*\ComponentModelCache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Microsoft\WebsiteCache" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "jetbrains-logs",
            Name = "JetBrains IDE 日志",
            Description = "基于 IntelliJ 平台的 IDE 日志目录（%LocalAppData%\\\\JetBrains\\\\<product>\\\\log）。不会触碰 IDE 设置或当前版本的缓存。",
            Group = CategoryGroup.Development,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"JetBrains\*\log", MinAgeHoursOverride = 168 }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "gradle-cache",
            Name = "Gradle 缓存",
            Description = "Gradle 依赖和构建缓存（%UserProfile%\\\\.gradle\\\\caches）。项目下次构建时会重新下载依赖。",
            Group = CategoryGroup.Development,
            Risk = RiskLevel.Moderate,
            EnabledByDefault = false,
            Rules =
            [
                new CleanRule { Base = KnownBase.UserProfile, RelativePattern = @".gradle\caches" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "maven-repository",
            Name = "Maven 本地仓库",
            Description = "Maven 本地仓库（%UserProfile%\\\\.m2\\\\repository）。需要时会重新下载；只有在需要释放大量空间时才建议启用。",
            Group = CategoryGroup.Development,
            Risk = RiskLevel.Moderate,
            EnabledByDefault = false,
            Rules =
            [
                new CleanRule { Base = KnownBase.UserProfile, RelativePattern = @".m2\repository" }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "symbol-caches",
            Name = "调试器符号缓存",
            Description = "下载的 PDB 符号缓存（SymbolCache/SymCache）。调试时会从符号服务器重新获取。",
            Group = CategoryGroup.Development,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Temp\SymbolCache" }.Validate(),
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = "SymCache" }.Validate(),
            ],
        });

        // =====================================================================
        // ADVANCED (all off by default)
        // =====================================================================

        categories.Add(new CleanCategory
        {
            Id = "store-apps-localcache",
            Name = "Store 应用 LocalCache（高级清理）",
            Description = "所有打包应用的 LocalCache 目录。根据平台约定，这些目录可被清理，但部分应用会在其中保存会话令牌，清理后可能需要重新登录。建议优先使用上方针对单个应用的分类。",
            Group = CategoryGroup.Advanced,
            Risk = RiskLevel.Moderate,
            EnabledByDefault = false,
            Warning = "部分 Store 应用可能需要重新登录或丢失窗口布局。不会触碰应用数据和设置（LocalState）。",
            Rules =
            [
                new CleanRule { Base = KnownBase.LocalAppData, RelativePattern = @"Packages\*\LocalCache", MinAgeHoursOverride = 168 }.Validate(),
            ],
        });

        categories.Add(new CleanCategory
        {
            Id = "upgrade-leftovers",
            Name = "Windows 升级残留",
            Description = @"功能更新和系统重置留下的暂存目录：$Windows.~BT、$Windows.~WS、$GetCurrent、$SysReset 和 C:\\ESD。通常只在升级后出现；确认不需要回退系统后即可清理。",
            Group = CategoryGroup.Advanced,
            Risk = RiskLevel.Moderate,
            EnabledByDefault = false,
            RequiresAdmin = true,
            Warning = "Windows 功能更新正在下载或等待重启时，请勿清理此项目。",
            Rules =
            [
                new CleanRule { Base = KnownBase.SystemDrive, RelativePattern = "$Windows.~BT" }.Validate(),
                new CleanRule { Base = KnownBase.SystemDrive, RelativePattern = "$Windows.~WS" }.Validate(),
                new CleanRule { Base = KnownBase.SystemDrive, RelativePattern = "$GetCurrent" }.Validate(),
                new CleanRule { Base = KnownBase.SystemDrive, RelativePattern = "$SysReset" }.Validate(),
                new CleanRule { Base = KnownBase.SystemDrive, RelativePattern = "ESD" }.Validate(),
            ],
        });

        categories.Add(WindowsOldCategory.Create());
        categories.Add(EventLogsCategory.Create());

        if (settings is { CustomCleanFolders.Count: > 0 })
        {
            categories.Add(CustomFoldersCategory.Create(settings.CustomCleanFolders));
        }

        return categories;
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    /// <summary>Chromium cache dirs cleaned per profile. Cookies/History/Login Data are never listed here.</summary>
    private static readonly string[] ChromiumProfileCacheDirs =
    [
        @"Cache\Cache_Data",
        @"Code Cache\js",
        @"Code Cache\wasm",
        "GPUCache",
        "ShaderCache",
        "GrShaderCache",
        "GraphiteDawnCache",
        "DawnGraphiteCache",
        "DawnWebGPUCache",
        "DawnCache",
        @"Service Worker\CacheStorage",
        @"Service Worker\ScriptCache",
        @"Media Cache",
    ];

    /// <summary>Chromium cache dirs at the User Data level (shared across profiles).</summary>
    private static readonly string[] ChromiumTopLevelCacheDirs =
    [
        "ShaderCache",
        "GrShaderCache",
        "GraphiteDawnCache",
        @"Crashpad\reports",
    ];

    private static void AddChromiumBrowser(
        List<CleanCategory> categories,
        string id,
        string name,
        string userDataRelative,
        bool profilesAreFlat = false)
    {
        var rules = new List<CleanRule>();

        if (profilesAreFlat)
        {
            // Opera keeps a single profile directly in the root.
            foreach (string cacheDir in ChromiumProfileCacheDirs)
            {
                rules.Add(new CleanRule
                {
                    Base = KnownBase.RoamingAppData,
                    RelativePattern = $@"{userDataRelative}\{cacheDir}",
                    MinAgeHoursOverride = 0,
                }.Validate());
            }

            // Opera's actual disk cache lives under Local AppData.
            string productName = userDataRelative[(userDataRelative.LastIndexOf('\\') + 1)..];
            rules.Add(new CleanRule
            {
                Base = KnownBase.LocalAppData,
                RelativePattern = $@"Opera Software\{productName}\Cache",
                MinAgeHoursOverride = 0,
            }.Validate());
        }
        else
        {
            foreach (string cacheDir in ChromiumProfileCacheDirs)
            {
                // "Default" and numbered profiles ("Profile 1", …). The wildcard also catches
                // Guest/System profiles; harmless because only cache subdirs are targeted.
                rules.Add(new CleanRule
                {
                    Base = KnownBase.LocalAppData,
                    RelativePattern = $@"{userDataRelative}\Default\{cacheDir}",
                    MinAgeHoursOverride = 0,
                }.Validate());
                rules.Add(new CleanRule
                {
                    Base = KnownBase.LocalAppData,
                    RelativePattern = $@"{userDataRelative}\Profile *\{cacheDir}",
                    MinAgeHoursOverride = 0,
                }.Validate());
            }

            foreach (string cacheDir in ChromiumTopLevelCacheDirs)
            {
                rules.Add(new CleanRule
                {
                    Base = KnownBase.LocalAppData,
                    RelativePattern = $@"{userDataRelative}\{cacheDir}",
                    MinAgeHoursOverride = 0,
                }.Validate());
            }
        }

        categories.Add(new CleanCategory
        {
            Id = id,
            Name = name,
            Description = "磁盘缓存、编译代码缓存、GPU/着色器缓存和 Service Worker 缓存。不会触碰 Cookie、历史记录、密码、会话或网站数据。浏览器运行时被占用的文件会自动跳过。",
            Group = CategoryGroup.Browsers,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules = rules,
        });
    }

    private static void AddElectronApp(
        List<CleanCategory> categories,
        string id,
        string name,
        KnownBase @base,
        string appFolder,
        string description)
    {
        categories.Add(new CleanCategory
        {
            Id = id,
            Name = name,
            Description = description,
            Group = CategoryGroup.Applications,
            Risk = RiskLevel.Safe,
            EnabledByDefault = true,
            Rules =
            [
                new CleanRule { Base = @base, RelativePattern = $@"{appFolder}\Cache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = @base, RelativePattern = $@"{appFolder}\Code Cache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = @base, RelativePattern = $@"{appFolder}\GPUCache", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = @base, RelativePattern = $@"{appFolder}\blob_storage", MinAgeHoursOverride = 0 }.Validate(),
                new CleanRule { Base = @base, RelativePattern = $@"{appFolder}\Service Worker\CacheStorage", MinAgeHoursOverride = 0 }.Validate(),
            ],
        });
    }

    private static List<CleanRule> BuildVsCodeRules()
    {
        var rules = new List<CleanRule>();
        string[] editors = ["Code", "Code - Insiders", "Cursor", "VSCodium"];
        string[] cacheDirs = ["Cache", "CachedData", "Code Cache", "GPUCache", "CachedExtensionVSIXs", @"Service Worker\CacheStorage"];

        foreach (string editor in editors)
        {
            foreach (string cacheDir in cacheDirs)
            {
                rules.Add(new CleanRule
                {
                    Base = KnownBase.RoamingAppData,
                    RelativePattern = $@"{editor}\{cacheDir}",
                    MinAgeHoursOverride = 0,
                }.Validate());
            }

            rules.Add(new CleanRule
            {
                Base = KnownBase.RoamingAppData,
                RelativePattern = $@"{editor}\logs",
                MinAgeHoursOverride = 168,
            }.Validate());
        }

        return rules;
    }

    private static string? GetSteamPath()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            string? path = key?.GetValue("SteamPath") as string;
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            path = path.Replace('/', '\\');
            return Directory.Exists(path) ? path : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
