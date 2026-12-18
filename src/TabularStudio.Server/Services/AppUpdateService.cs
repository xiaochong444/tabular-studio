using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Hosting;

namespace TabularStudio.Server.Services;

public enum UpdateState
{
    Idle,
    Checking,
    UpToDate,
    UpdateAvailable,
    Downloading,
    Verifying,
    ReadyToInstall,
    Applying,
    Error
}

public sealed record AppUpdateStatus(
    string CurrentVersion,
    string Repository,
    UpdateState State,
    bool UpdateAvailable,
    bool CanAutoApply,
    string? InstallDirectory,
    string? LatestVersion,
    string? ReleaseTag,
    string? ReleaseName,
    string? ReleaseUrl,
    string? ReleaseNotes,
    DateTimeOffset? PublishedAt,
    bool IsPrerelease,
    string? AssetName,
    long AssetSizeBytes,
    string? DownloadUrl,
    long DownloadedBytes,
    long TotalBytes,
    double ProgressPercent,
    double SpeedBytesPerSec,
    bool Sha256Verified,
    string? ExpectedSha256,
    string? ActualSha256,
    string? DownloadedZipPath,
    string? StagingDirectory,
    DateTimeOffset? LastCheckedUtc,
    string? ErrorMessage);

/// <summary>
/// Discovers new TabularStudio releases from GitHub Releases, downloads portable win-x64 packages
/// with live progress & mandatory SHA256 verification, extracts them to staging, and performs
/// atomic self-replacement + automatic relaunch for packaged Windows desktop builds.
/// </summary>
public sealed partial class AppUpdateService : IDisposable
{
    private const string DefaultRepository = "xiaochong444/tabular-studio";

    private readonly IHostApplicationLifetime _lifetime;
    private readonly HttpClient _http;
    private readonly object _gate = new();

    private Action? _shutdownHandler;
    private CancellationTokenSource? _downloadCts;

    private UpdateState _state = UpdateState.Idle;
    private bool _updateAvailable;
    private string? _latestVersion;
    private string? _releaseTag;
    private string? _releaseName;
    private string? _releaseUrl;
    private string? _releaseNotes;
    private DateTimeOffset? _publishedAt;
    private bool _isPrerelease;
    private string? _assetName;
    private long _assetSizeBytes;
    private string? _downloadUrl;
    private string? _sha256Url;
    private long _downloadedBytes;
    private long _totalBytes;
    private double _speedBytesPerSec;
    private bool _sha256Verified;
    private string? _expectedSha256;
    private string? _actualSha256;
    private string? _downloadedZipPath;
    private string? _stagingDirectory;
    private DateTimeOffset? _lastCheckedUtc;
    private string? _errorMessage;

    public AppUpdateService(IHostApplicationLifetime lifetime)
    {
        _lifetime = lifetime;
        var envRepo = Environment.GetEnvironmentVariable("TABULARSTUDIO_UPDATE_REPO")?.Trim();
        Repository = string.IsNullOrWhiteSpace(envRepo) ? DefaultRepository : envRepo;

        CurrentVersion = DetectCurrentVersion();
        (CanAutoApply, InstallDirectory) = DetectInstallEnvironment();

        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate
        };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(15) };
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("TabularStudio", SanitizeUaVersion(CurrentVersion)));
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
    }

    public string CurrentVersion { get; }
    public string Repository { get; }
    public bool CanAutoApply { get; }
    public string? InstallDirectory { get; }

    public string UpdatesRootDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TabularStudio",
        "Updates");

    public void RegisterShutdownHandler(Action handler)
    {
        lock (_gate) _shutdownHandler = handler;
    }

    public AppUpdateStatus GetStatus()
    {
        lock (_gate)
        {
            double pct = _totalBytes > 0
                ? Math.Min(100.0, Math.Round(_downloadedBytes * 100.0 / _totalBytes, 1))
                : (_state is UpdateState.Verifying or UpdateState.ReadyToInstall or UpdateState.Applying ? 100.0 : 0.0);

            return new AppUpdateStatus(
                CurrentVersion,
                Repository,
                _state,
                _updateAvailable,
                CanAutoApply,
                InstallDirectory,
                _latestVersion,
                _releaseTag,
                _releaseName,
                _releaseUrl,
                _releaseNotes,
                _publishedAt,
                _isPrerelease,
                _assetName,
                _assetSizeBytes,
                _downloadUrl,
                _downloadedBytes,
                _totalBytes,
                pct,
                _speedBytesPerSec,
                _sha256Verified,
                _expectedSha256,
                _actualSha256,
                _downloadedZipPath,
                _stagingDirectory,
                _lastCheckedUtc,
                _errorMessage);
        }
    }

    public async Task<AppUpdateStatus> CheckForUpdatesAsync(bool includePrerelease = false, CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (_state is UpdateState.Downloading or UpdateState.Verifying or UpdateState.Applying)
                return GetStatus();
            _state = UpdateState.Checking;
            _errorMessage = null;
        }

        try
        {
            using var checkCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            checkCts.CancelAfter(TimeSpan.FromSeconds(20));

            JsonElement? chosenRelease = null;

            if (!includePrerelease)
            {
                var latestUrl = $"https://api.github.com/repos/{Repository}/releases/latest";
                using var resp = await _http.GetAsync(latestUrl, checkCts.Token);
                if (resp.IsSuccessStatusCode)
                {
                    var json = await resp.Content.ReadAsStringAsync(checkCts.Token);
                    using var doc = JsonDocument.Parse(json);
                    chosenRelease = doc.RootElement.Clone();
                }
                else if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    // Repository has no non-prerelease release yet
                    chosenRelease = null;
                }
                else
                {
                    throw new HttpRequestException(BuildGitHubErrorMessage((int)resp.StatusCode, resp.ReasonPhrase));
                }
            }
            else
            {
                var listUrl = $"https://api.github.com/repos/{Repository}/releases?per_page=15";
                using var resp = await _http.GetAsync(listUrl, checkCts.Token);
                if (!resp.IsSuccessStatusCode)
                    throw new HttpRequestException(BuildGitHubErrorMessage((int)resp.StatusCode, resp.ReasonPhrase));

                var json = await resp.Content.ReadAsStringAsync(checkCts.Token);
                using var doc = JsonDocument.Parse(json);
                JsonElement? best = null;
                string? bestVer = null;

                foreach (var item in doc.RootElement.EnumerateArray())
                {
                    if (item.TryGetProperty("draft", out var draft) && draft.GetBoolean())
                        continue;
                    var tag = item.TryGetProperty("tag_name", out var tProp) ? tProp.GetString() : null;
                    if (string.IsNullOrWhiteSpace(tag)) continue;
                    var ver = NormalizeVersion(tag);
                    if (best is null || CompareVersions(ver, bestVer!) > 0)
                    {
                        best = item.Clone();
                        bestVer = ver;
                    }
                }
                chosenRelease = best;
            }

            if (chosenRelease is null)
            {
                lock (_gate)
                {
                    _updateAvailable = false;
                    _latestVersion = CurrentVersion;
                    _lastCheckedUtc = DateTimeOffset.UtcNow;
                    _state = UpdateState.UpToDate;
                    _errorMessage = null;
                }
                return GetStatus();
            }

            var rel = chosenRelease.Value;
            var releaseTag = rel.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? "" : "";
            var latestVersion = NormalizeVersion(releaseTag);
            var releaseName = rel.TryGetProperty("name", out var nameProp) ? nameProp.GetString() : releaseTag;
            var releaseUrl = rel.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() : $"https://github.com/{Repository}/releases";
            var releaseNotes = rel.TryGetProperty("body", out var bodyProp) ? bodyProp.GetString() : "";
            var isPre = rel.TryGetProperty("prerelease", out var preProp) && preProp.GetBoolean();
            DateTimeOffset? pubAt = rel.TryGetProperty("published_at", out var pubProp) && DateTimeOffset.TryParse(pubProp.GetString(), out var parsedPub)
                ? parsedPub
                : null;

            string? zipName = null;
            string? zipUrl = null;
            long zipSize = 0;
            string? shaUrl = null;

            if (rel.TryGetProperty("assets", out var assetsProp) && assetsProp.ValueKind == JsonValueKind.Array)
            {
                var assets = assetsProp.EnumerateArray().ToList();
                var preferredZip = assets.FirstOrDefault(a =>
                {
                    var n = a.TryGetProperty("name", out var np) ? np.GetString() ?? "" : "";
                    return n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                        && n.Contains("win-x64", StringComparison.OrdinalIgnoreCase);
                });
                if (preferredZip.ValueKind == JsonValueKind.Undefined)
                {
                    preferredZip = assets.FirstOrDefault(a =>
                    {
                        var n = a.TryGetProperty("name", out var np) ? np.GetString() ?? "" : "";
                        return n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
                    });
                }

                if (preferredZip.ValueKind != JsonValueKind.Undefined)
                {
                    zipName = preferredZip.TryGetProperty("name", out var np) ? np.GetString() : null;
                    zipUrl = preferredZip.TryGetProperty("browser_download_url", out var up) ? up.GetString() : null;
                    zipSize = preferredZip.TryGetProperty("size", out var sp) ? sp.GetInt64() : 0;

                    var shaAsset = assets.FirstOrDefault(a =>
                    {
                        var n = a.TryGetProperty("name", out var np2) ? np2.GetString() ?? "" : "";
                        return !string.IsNullOrWhiteSpace(zipName)
                            && n.Equals($"{zipName}.sha256", StringComparison.OrdinalIgnoreCase);
                    });
                    if (shaAsset.ValueKind == JsonValueKind.Undefined)
                    {
                        shaAsset = assets.FirstOrDefault(a =>
                        {
                            var n = a.TryGetProperty("name", out var np2) ? np2.GetString() ?? "" : "";
                            return n.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase);
                        });
                    }
                    if (shaAsset.ValueKind != JsonValueKind.Undefined)
                        shaUrl = shaAsset.TryGetProperty("browser_download_url", out var su) ? su.GetString() : null;
                }
            }

            bool isNewer = CompareVersions(latestVersion, CurrentVersion) > 0;
            var expectedStaging = Path.Combine(UpdatesRootDirectory, $"v{latestVersion}", "staging");
            var expectedZipPath = !string.IsNullOrWhiteSpace(zipName)
                ? Path.Combine(UpdatesRootDirectory, $"v{latestVersion}", zipName)
                : null;
            bool alreadyStaged = isNewer
                && File.Exists(Path.Combine(expectedStaging, "TabularStudio.exe"))
                && File.Exists(Path.Combine(expectedStaging, "wwwroot", "index.html"))
                && !string.IsNullOrWhiteSpace(expectedZipPath)
                && File.Exists(expectedZipPath);

            lock (_gate)
            {
                _releaseTag = releaseTag;
                _latestVersion = latestVersion;
                _releaseName = releaseName;
                _releaseUrl = releaseUrl;
                _releaseNotes = releaseNotes;
                _publishedAt = pubAt;
                _isPrerelease = isPre;
                _assetName = zipName;
                _assetSizeBytes = zipSize;
                _downloadUrl = zipUrl;
                _sha256Url = shaUrl;
                _updateAvailable = isNewer;
                _lastCheckedUtc = DateTimeOffset.UtcNow;
                _errorMessage = null;

                if (alreadyStaged)
                {
                    _downloadedZipPath = expectedZipPath;
                    _stagingDirectory = expectedStaging;
                    _downloadedBytes = zipSize;
                    _totalBytes = zipSize;
                    _sha256Verified = true;
                    _state = UpdateState.ReadyToInstall;
                }
                else
                {
                    _downloadedBytes = 0;
                    _totalBytes = zipSize;
                    _speedBytesPerSec = 0;
                    _sha256Verified = false;
                    _expectedSha256 = null;
                    _actualSha256 = null;
                    _downloadedZipPath = null;
                    _stagingDirectory = null;
                    _state = isNewer ? UpdateState.UpdateAvailable : UpdateState.UpToDate;
                }
            }

            return GetStatus();
        }
        catch (Exception ex)
        {
            lock (_gate)
            {
                _state = UpdateState.Error;
                _lastCheckedUtc = DateTimeOffset.UtcNow;
                _errorMessage = ex is TaskCanceledException
                    ? "连接 GitHub Releases 超时，请检查网络连接或代理设置。"
                    : ex.Message;
            }
            return GetStatus();
        }
    }

    public AppUpdateStatus StartDownload()
    {
        string? downloadUrl;
        string? sha256Url;
        string? assetName;
        string? latestVersion;
        long assetSize;

        lock (_gate)
        {
            if (_state is UpdateState.Downloading or UpdateState.Verifying or UpdateState.Applying)
                return GetStatus();

            if (string.IsNullOrWhiteSpace(_downloadUrl) || string.IsNullOrWhiteSpace(_assetName) || string.IsNullOrWhiteSpace(_latestVersion))
                throw new InvalidOperationException("当前未检测到可下载的更新包，请先检查更新。");

            downloadUrl = _downloadUrl;
            sha256Url = _sha256Url;
            assetName = _assetName;
            latestVersion = _latestVersion;
            assetSize = _assetSizeBytes;

            _downloadCts?.Cancel();
            _downloadCts?.Dispose();
            _downloadCts = new CancellationTokenSource();

            _state = UpdateState.Downloading;
            _downloadedBytes = 0;
            _totalBytes = assetSize;
            _speedBytesPerSec = 0;
            _sha256Verified = false;
            _expectedSha256 = null;
            _actualSha256 = null;
            _errorMessage = null;
        }

        var token = _downloadCts.Token;
        _ = Task.Run(() => DownloadVerifyAndStageAsync(latestVersion, assetName, downloadUrl, sha256Url, assetSize, token), CancellationToken.None);

        return GetStatus();
    }

    public AppUpdateStatus CancelDownload()
    {
        lock (_gate)
        {
            _downloadCts?.Cancel();
            if (_state is UpdateState.Downloading or UpdateState.Verifying)
            {
                _state = _updateAvailable ? UpdateState.UpdateAvailable : UpdateState.Idle;
                _speedBytesPerSec = 0;
                _errorMessage = "已取消下载。";
            }
        }
        return GetStatus();
    }

    public (bool Started, string Message, string? LogPath) ApplyUpdateAndRestart()
    {
        string? stagingDir;
        string? targetVersion;

        lock (_gate)
        {
            if (_state != UpdateState.ReadyToInstall || string.IsNullOrWhiteSpace(_stagingDirectory))
                throw new InvalidOperationException("更新包尚未下载或未通过校验，请先下载更新。");

            if (!CanAutoApply || string.IsNullOrWhiteSpace(InstallDirectory))
                throw new InvalidOperationException("当前运行于开发/Web 服务端模式，无法原地替换主程序。请使用已解压的桌面版 TabularStudio.exe 进行自动更新，或直接打开已下载的更新包目录手动解压。");

            stagingDir = _stagingDirectory;
            targetVersion = _latestVersion;
            _state = UpdateState.Applying;
            _errorMessage = null;
        }

        if (!File.Exists(Path.Combine(stagingDir, "TabularStudio.exe")))
            throw new InvalidOperationException("暂存目录中缺少 TabularStudio.exe，更新包不完整。");

        Directory.CreateDirectory(UpdatesRootDirectory);
        var scriptPath = Path.Combine(UpdatesRootDirectory, "apply-update.ps1");
        var logPath = Path.Combine(UpdatesRootDirectory, "last-update.log");
        WriteUpdaterScript(scriptPath);

        bool needsElevation = !HasDirectoryWriteAccess(InstallDirectory!);
        var pid = Environment.ProcessId;
        var psArgs = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\" -ParentPid {pid} -SourceDir \"{stagingDir}\" -TargetDir \"{InstallDirectory}\" -ExeName \"TabularStudio.exe\" -TargetVersion \"{targetVersion}\" -LogFile \"{logPath}\"";

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = psArgs,
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        if (needsElevation)
            psi.Verb = "runas";

        try
        {
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            lock (_gate)
            {
                _state = UpdateState.ReadyToInstall;
                _errorMessage = $"启动更新程序失败：{ex.Message}";
            }
            throw new InvalidOperationException($"启动更新程序失败：{ex.Message}", ex);
        }

        // Allow HTTP 200 response to flush cleanly to the UI before exiting the desktop shell
        _ = Task.Run(async () =>
        {
            await Task.Delay(400);
            Action? handler;
            lock (_gate) handler = _shutdownHandler;
            if (handler is not null)
                handler();
            else
                _lifetime.StopApplication();
        });

        return (true, $"正在应用 v{targetVersion} 更新并自动重启 TabularStudio...", logPath);
    }

    public string OpenDownloadDirectory()
    {
        string targetDir;
        lock (_gate)
        {
            targetDir = !string.IsNullOrWhiteSpace(_downloadedZipPath) && File.Exists(_downloadedZipPath)
                ? Path.GetDirectoryName(_downloadedZipPath)!
                : UpdatesRootDirectory;
        }
        Directory.CreateDirectory(targetDir);
        if (OperatingSystem.IsWindows())
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{targetDir}\"") { UseShellExecute = true });
        }
        return targetDir;
    }

    private async Task DownloadVerifyAndStageAsync(
        string targetVersion,
        string assetName,
        string downloadUrl,
        string? sha256Url,
        long fallbackSize,
        CancellationToken ct)
    {
        var versionDir = Path.Combine(UpdatesRootDirectory, $"v{targetVersion}");
        var partialPath = Path.Combine(versionDir, $"{assetName}.partial");
        var zipPath = Path.Combine(versionDir, assetName);
        var stagingDir = Path.Combine(versionDir, "staging");

        try
        {
            Directory.CreateDirectory(versionDir);
            if (File.Exists(partialPath)) File.Delete(partialPath);

            using (var resp = await _http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                var contentLen = resp.Content.Headers.ContentLength ?? fallbackSize;
                lock (_gate) _totalBytes = contentLen;

                await using var netStream = await resp.Content.ReadAsStreamAsync(ct);
                await using var fileStream = new FileStream(partialPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

                var buffer = new byte[81920];
                long totalRead = 0;
                var sw = Stopwatch.StartNew();
                long lastTickBytes = 0;
                double lastTickSec = 0;

                int read;
                while ((read = await netStream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, read), ct);
                    totalRead += read;

                    var elapsed = sw.Elapsed.TotalSeconds;
                    if (elapsed - lastTickSec >= 0.2 || totalRead == contentLen)
                    {
                        var dt = Math.Max(0.05, elapsed - lastTickSec);
                        var speed = (totalRead - lastTickBytes) / dt;
                        lastTickSec = elapsed;
                        lastTickBytes = totalRead;

                        lock (_gate)
                        {
                            _downloadedBytes = totalRead;
                            if (contentLen > 0) _totalBytes = contentLen;
                            _speedBytesPerSec = speed;
                        }
                    }
                }
            }

            ct.ThrowIfCancellationRequested();

            if (File.Exists(zipPath)) File.Delete(zipPath);
            File.Move(partialPath, zipPath);

            lock (_gate)
            {
                _state = UpdateState.Verifying;
                _speedBytesPerSec = 0;
                _downloadedBytes = _totalBytes > 0 ? _totalBytes : new FileInfo(zipPath).Length;
            }

            // Compute SHA256
            string actualHash;
            await using (var fs = File.OpenRead(zipPath))
            {
                var hashBytes = await SHA256.HashDataAsync(fs, ct);
                actualHash = Convert.ToHexString(hashBytes).ToLowerInvariant();
            }

            string? expectedHash = null;
            if (!string.IsNullOrWhiteSpace(sha256Url))
            {
                var shaText = await _http.GetStringAsync(sha256Url, ct);
                expectedHash = ParseSha256ForAsset(shaText, assetName);
                if (!string.IsNullOrWhiteSpace(expectedHash)
                    && !expectedHash.Equals(actualHash, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(zipPath);
                    throw new InvalidOperationException(
                        $"SHA256 完整性校验失败（预期 {expectedHash[..12]}...，实际 {actualHash[..12]}...），已删除损坏安装包，请重试。");
                }
            }

            // Extract verified package into clean staging directory
            if (Directory.Exists(stagingDir))
                Directory.Delete(stagingDir, recursive: true);
            Directory.CreateDirectory(stagingDir);
            ZipFile.ExtractToDirectory(zipPath, stagingDir, overwriteFiles: true);

            // Handle optional single nested top-level folder inside ZIP
            var effectiveStaging = stagingDir;
            if (!File.Exists(Path.Combine(effectiveStaging, "TabularStudio.exe")))
            {
                var subDirs = Directory.GetDirectories(stagingDir);
                if (subDirs.Length == 1 && File.Exists(Path.Combine(subDirs[0], "TabularStudio.exe")))
                    effectiveStaging = subDirs[0];
            }

            if (!File.Exists(Path.Combine(effectiveStaging, "TabularStudio.exe")))
                throw new InvalidOperationException("解压后的更新包中未找到 TabularStudio.exe，已中止更新。");

            lock (_gate)
            {
                _actualSha256 = actualHash;
                _expectedSha256 = expectedHash;
                _sha256Verified = string.IsNullOrWhiteSpace(expectedHash) || expectedHash.Equals(actualHash, StringComparison.OrdinalIgnoreCase);
                _downloadedZipPath = zipPath;
                _stagingDirectory = effectiveStaging;
                _state = UpdateState.ReadyToInstall;
                _errorMessage = null;
            }
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(partialPath);
            lock (_gate)
            {
                _state = _updateAvailable ? UpdateState.UpdateAvailable : UpdateState.Idle;
                _speedBytesPerSec = 0;
                _errorMessage = "已取消下载。";
            }
        }
        catch (Exception ex)
        {
            TryDeleteFile(partialPath);
            lock (_gate)
            {
                _state = UpdateState.Error;
                _speedBytesPerSec = 0;
                _errorMessage = ex.Message;
            }
        }
    }

    public static string NormalizeVersion(string raw)
    {
        var s = (raw ?? "").Trim();
        if (s.StartsWith('v') || s.StartsWith('V'))
            s = s[1..];
        int plus = s.IndexOf('+');
        if (plus >= 0) s = s[..plus];
        return string.IsNullOrWhiteSpace(s) ? "0.0.0" : s;
    }

    public static int CompareVersions(string leftRaw, string rightRaw)
    {
        var (lCore, lPre) = SplitVersion(NormalizeVersion(leftRaw));
        var (rCore, rPre) = SplitVersion(NormalizeVersion(rightRaw));

        int len = Math.Max(lCore.Length, rCore.Length);
        for (int i = 0; i < len; i++)
        {
            int lv = i < lCore.Length ? lCore[i] : 0;
            int rv = i < rCore.Length ? rCore[i] : 0;
            if (lv != rv) return lv.CompareTo(rv);
        }

        if (string.IsNullOrEmpty(lPre) && string.IsNullOrEmpty(rPre)) return 0;
        if (string.IsNullOrEmpty(lPre)) return 1;  // Stable > Pre-release
        if (string.IsNullOrEmpty(rPre)) return -1; // Pre-release < Stable

        var lp = lPre.Split('.');
        var rp = rPre.Split('.');
        int pLen = Math.Max(lp.Length, rp.Length);
        for (int i = 0; i < pLen; i++)
        {
            if (i >= lp.Length) return -1;
            if (i >= rp.Length) return 1;
            bool lNum = int.TryParse(lp[i], out int li);
            bool rNum = int.TryParse(rp[i], out int ri);
            if (lNum && rNum)
            {
                if (li != ri) return li.CompareTo(ri);
            }
            else
            {
                int cmp = StringComparer.OrdinalIgnoreCase.Compare(lp[i], rp[i]);
                if (cmp != 0) return cmp;
            }
        }
        return 0;
    }

    public static string? ParseSha256ForAsset(string content, string assetName)
    {
        if (string.IsNullOrWhiteSpace(content)) return null;
        string? firstHash = null;

        foreach (var rawLine in content.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            var m = Sha256LineRegex().Match(line);
            if (!m.Success) continue;

            var hash = m.Groups["hash"].Value.ToLowerInvariant();
            firstHash ??= hash;

            var file = m.Groups["file"].Value.Trim().TrimStart('*');
            if (!string.IsNullOrWhiteSpace(file)
                && (file.Equals(assetName, StringComparison.OrdinalIgnoreCase)
                    || Path.GetFileName(file).Equals(assetName, StringComparison.OrdinalIgnoreCase)))
            {
                return hash;
            }
        }

        return firstHash;
    }

    private static (int[] Core, string Prerelease) SplitVersion(string ver)
    {
        int dash = ver.IndexOf('-');
        string corePart = dash >= 0 ? ver[..dash] : ver;
        string prePart = dash >= 0 ? ver[(dash + 1)..] : "";

        var parts = corePart.Split('.', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => int.TryParse(p, out int n) ? n : 0)
            .ToArray();
        return (parts, prePart);
    }

    private static string DetectCurrentVersion()
    {
        var envOverride = Environment.GetEnvironmentVariable("TABULARSTUDIO_CURRENT_VERSION");
        if (!string.IsNullOrWhiteSpace(envOverride))
            return NormalizeVersion(envOverride);

        var entryAsm = Assembly.GetEntryAssembly();
        var serverAsm = typeof(AppUpdateService).Assembly;

        var infoVer = entryAsm?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? serverAsm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(infoVer))
            return NormalizeVersion(infoVer);

        var ver = entryAsm?.GetName().Version ?? serverAsm.GetName().Version;
        return ver is not null ? $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}" : "1.0.0";
    }

    private static (bool CanAutoApply, string? InstallDir) DetectInstallEnvironment()
    {
        if (!OperatingSystem.IsWindows())
            return (false, null);

        var exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
            return (false, null);

        var fileName = Path.GetFileName(exePath);
        var dir = Path.GetDirectoryName(exePath);
        if (string.IsNullOrWhiteSpace(dir))
            return (false, null);

        bool isDesktopExe = fileName.Equals("TabularStudio.exe", StringComparison.OrdinalIgnoreCase);
        bool isDevBuildDir = dir.Contains(@"\bin\Debug\", StringComparison.OrdinalIgnoreCase)
            || dir.Contains(@"\bin\Release\", StringComparison.OrdinalIgnoreCase)
            || dir.EndsWith(@"\bin\Debug", StringComparison.OrdinalIgnoreCase)
            || dir.EndsWith(@"\bin\Release", StringComparison.OrdinalIgnoreCase);

        return (isDesktopExe && !isDevBuildDir, dir);
    }

    private static bool HasDirectoryWriteAccess(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, $".update_probe_{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void WriteUpdaterScript(string scriptPath)
    {
        const string ps = """
param(
    [int]$ParentPid,
    [string]$SourceDir,
    [string]$TargetDir,
    [string]$ExeName = "TabularStudio.exe",
    [string]$TargetVersion = "",
    [string]$LogFile = ""
)

$ErrorActionPreference = "Stop"

function Write-Log([string]$msg) {
    $line = "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] $msg"
    if (-not [string]::IsNullOrWhiteSpace($LogFile)) {
        Add-Content -Path $LogFile -Value $line -Encoding UTF8
    }
}

try {
    Write-Log "=== Starting TabularStudio Auto-Update to v$TargetVersion ==="
    Write-Log "ParentPid=$ParentPid | SourceDir=$SourceDir | TargetDir=$TargetDir"

    if ($ParentPid -gt 0) {
        $deadline = (Get-Date).AddSeconds(30)
        while ((Get-Date) -lt $deadline) {
            $proc = Get-Process -Id $ParentPid -ErrorAction SilentlyContinue
            if (-not $proc) { break }
            Start-Sleep -Milliseconds 300
        }
        $stillRunning = Get-Process -Id $ParentPid -ErrorAction SilentlyContinue
        if ($stillRunning) {
            Write-Log "Process $ParentPid still running after timeout, stopping gracefully..."
            Stop-Process -Id $ParentPid -Force -ErrorAction SilentlyContinue
            Start-Sleep -Milliseconds 800
        }
    }

    # Extra grace period for WebView2 child handles to detach cleanly
    Start-Sleep -Milliseconds 700

    # Clean old hashed frontend bundles so obsolete JS/CSS files do not accumulate
    $oldAssets = Join-Path $TargetDir "wwwroot\assets"
    if (Test-Path $oldAssets) {
        Remove-Item -Path $oldAssets -Recurse -Force -ErrorAction SilentlyContinue
    }

    Write-Log "Copying updated files via robocopy..."
    & robocopy "$SourceDir" "$TargetDir" /E /R:10 /W:1 /NP /NFL /NDL | Out-Null
    $rc = $LASTEXITCODE
    Write-Log "Robocopy finished with exit code $rc"
    if ($rc -ge 8) {
        throw "Robocopy failed with exit code $rc"
    }

    $targetExe = Join-Path $TargetDir $ExeName
    if (-not (Test-Path $targetExe)) {
        throw "Updated executable missing at $targetExe"
    }

    Write-Log "Relaunching $targetExe..."
    Start-Process -FilePath $targetExe -WorkingDirectory $TargetDir
    Write-Log "=== Update completed successfully ==="
}
catch {
    Write-Log "ERROR: $($_.Exception.Message)"
    try {
        Add-Type -AssemblyName PresentationFramework -ErrorAction SilentlyContinue
        [System.Windows.MessageBox]::Show(
            "TabularStudio 自动更新失败：$($_.Exception.Message)`n日志路径：$LogFile",
            "TabularStudio Updater",
            "OK",
            "Error") | Out-Null
    } catch {}
    exit 1
}
""";
        File.WriteAllText(scriptPath, ps, new UTF8Encoding(false));
    }

    private static string BuildGitHubErrorMessage(int statusCode, string? reason) => statusCode switch
    {
        403 => "GitHub API 访问频率受限（HTTP 403），请稍后重试或直接前往 GitHub Releases 页面下载。",
        404 => "未找到 GitHub Release 发布记录（HTTP 404）。",
        _ => $"检查 GitHub 更新失败（HTTP {statusCode} {reason}）。"
    };

    private static string SanitizeUaVersion(string ver) =>
        Regex.Replace(ver, @"[^0-9A-Za-z.\-_]", "");

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    public void Dispose()
    {
        _downloadCts?.Cancel();
        _downloadCts?.Dispose();
        _http.Dispose();
    }

    [GeneratedRegex(@"^(?<hash>[0-9a-fA-F]{64})(?:\s+(?<file>.+))?$")]
    private static partial Regex Sha256LineRegex();
}
