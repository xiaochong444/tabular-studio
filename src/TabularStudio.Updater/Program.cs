using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TabularStudio.Updater;

/// <summary>
/// Standalone zero-dependency Windows updater executable (~30 KB on OS-builtin .NET Framework 4.8).
/// Runs from a temporary copy inside &lt;AppDir&gt;\.update\ so it holds ZERO locks on any file
/// inside &lt;AppDir&gt; — enabling clean atomic replacement of TabularStudio.exe, all .NET 10 runtime
/// DLLs, WebView2 assets, wwwroot bundles, and TabularStudio.Updater.exe itself, with automatic
/// rollback on error and automatic relaunch on success.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var opts = UpdateOptions.Parse(args);

        if (string.IsNullOrWhiteSpace(opts.SourceDir) && string.IsNullOrWhiteSpace(opts.ZipPath))
        {
            if (!opts.Headless)
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                MessageBox.Show(
                    "TabularStudio 独立升级程序\n\n" +
                    "请直接启动 TabularStudio，点击右上角「更新」按钮自动检查并升级。\n" +
                    "如需手动覆盖升级，可通过命令行指定安装包：\n" +
                    "TabularStudio.Updater.exe --zip \"TabularStudio-vX.Y.Z-win-x64-portable.zip\" --target \"<安装目录>\"",
                    "TabularStudio Updater",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            return 0;
        }

        if (opts.Headless)
        {
            var runner = new UpdateRunner(opts, null);
            return runner.Execute() ? 0 : 1;
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using var form = new UpdaterProgressForm(opts);
        Application.Run(form);
        return form.Succeeded ? 0 : 1;
    }
}

internal sealed class UpdateOptions
{
    public int ParentPid { get; set; }
    public string SourceDir { get; set; } = "";
    public string ZipPath { get; set; } = "";
    public string TargetDir { get; set; } = "";
    public string ExeName { get; set; } = "TabularStudio.exe";
    public string TargetVersion { get; set; } = "";
    public string LogFile { get; set; } = "";
    public bool NoRelaunch { get; set; }
    public bool Headless { get; set; }

    public static UpdateOptions Parse(string[] args)
    {
        var o = new UpdateOptions();
        for (int i = 0; i < args.Length; i++)
        {
            var key = args[i];
            string NextVal() => (i + 1 < args.Length) ? args[++i] : "";

            if (key.Equals("--pid", StringComparison.OrdinalIgnoreCase) && int.TryParse(NextVal(), out int pid))
                o.ParentPid = pid;
            else if (key.Equals("--source", StringComparison.OrdinalIgnoreCase))
                o.SourceDir = NextVal().Trim('"');
            else if (key.Equals("--zip", StringComparison.OrdinalIgnoreCase))
                o.ZipPath = NextVal().Trim('"');
            else if (key.Equals("--target", StringComparison.OrdinalIgnoreCase))
                o.TargetDir = NextVal().Trim('"');
            else if (key.Equals("--exe", StringComparison.OrdinalIgnoreCase))
                o.ExeName = NextVal().Trim('"');
            else if (key.Equals("--version", StringComparison.OrdinalIgnoreCase))
                o.TargetVersion = NextVal().Trim('"');
            else if (key.Equals("--log", StringComparison.OrdinalIgnoreCase))
                o.LogFile = NextVal().Trim('"');
            else if (key.Equals("--no-relaunch", StringComparison.OrdinalIgnoreCase))
                o.NoRelaunch = true;
            else if (key.Equals("--headless", StringComparison.OrdinalIgnoreCase))
                o.Headless = true;
        }

        if (string.IsNullOrWhiteSpace(o.TargetDir))
            o.TargetDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');

        return o;
    }
}

internal sealed class UpdateRunner
{
    private readonly UpdateOptions _opts;
    private readonly Action<int, string, string>? _report;

    public string? ErrorMessage { get; private set; }

    public UpdateRunner(UpdateOptions opts, Action<int, string, string>? report)
    {
        _opts = opts;
        _report = report;
    }

    public bool Execute()
    {
        string? tempExtractDir = null;
        string? backupDir = null;
        var backedUpRelativePaths = new List<string>();
        var createdRelativePaths = new List<string>();

        try
        {
            Log("=== Starting TabularStudio.Updater ===");
            Log($"ParentPid={_opts.ParentPid} | Source={_opts.SourceDir} | Zip={_opts.ZipPath} | Target={_opts.TargetDir} | Version={_opts.TargetVersion}");

            // 1. Wait for parent TabularStudio.exe to exit cleanly
            if (_opts.ParentPid > 0)
            {
                Report(5, "正在等待 TabularStudio 主程序退出...", $"PID: {_opts.ParentPid}");
                WaitForParentExit(_opts.ParentPid);
            }

            // Extra grace period for WebView2 child handles / AV scanner to release file locks
            Thread.Sleep(500);

            // 2. Resolve source directory (supports direct --source staging dir or --zip archive)
            string sourceDir = _opts.SourceDir;
            if (string.IsNullOrWhiteSpace(sourceDir) && !string.IsNullOrWhiteSpace(_opts.ZipPath))
            {
                Report(12, "正在解压更新包...", Path.GetFileName(_opts.ZipPath));
                tempExtractDir = Path.Combine(Path.GetTempPath(), "TabularStudio_Update_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tempExtractDir);
                ZipFile.ExtractToDirectory(_opts.ZipPath, tempExtractDir);
                sourceDir = tempExtractDir;
            }

            if (string.IsNullOrWhiteSpace(sourceDir) || !Directory.Exists(sourceDir))
                throw new DirectoryNotFoundException($"更新源目录不存在：{sourceDir}");

            // Handle optional single nested top-level folder inside ZIP
            if (!File.Exists(Path.Combine(sourceDir, _opts.ExeName)))
            {
                var subDirs = Directory.GetDirectories(sourceDir);
                if (subDirs.Length == 1 && File.Exists(Path.Combine(subDirs[0], _opts.ExeName)))
                    sourceDir = subDirs[0];
            }

            if (!File.Exists(Path.Combine(sourceDir, _opts.ExeName)))
                throw new FileNotFoundException($"更新包中未找到主程序 {_opts.ExeName}。");

            var targetDir = Path.GetFullPath(_opts.TargetDir);
            Directory.CreateDirectory(targetDir);

            // Prepare rollback backup directory inside temp
            backupDir = Path.Combine(Path.GetTempPath(), "TabularStudio_Backup_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(backupDir);

            // 3. Back up & clean stale hashed frontend bundles (wwwroot\assets) so old JS/CSS do not linger
            var oldAssetsDir = Path.Combine(targetDir, "wwwroot", "assets");
            if (Directory.Exists(oldAssetsDir))
            {
                Report(18, "正在清理旧版前端静态资源...", "wwwroot\\assets");
                var assetsBackup = Path.Combine(backupDir, "wwwroot", "assets");
                CopyDirectorySimple(oldAssetsDir, assetsBackup);
                foreach (var oldAsset in Directory.GetFiles(oldAssetsDir, "*", SearchOption.AllDirectories))
                {
                    backedUpRelativePaths.Add(GetRelativePath(targetDir, oldAsset));
                }
                RetryIo(() => Directory.Delete(oldAssetsDir, true));
            }

            // 4. Enumerate & atomically replace all files with per-file retry & backup tracking
            var allSourceFiles = Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories);
            int total = Math.Max(1, allSourceFiles.Length);
            Log($"Copying {allSourceFiles.Length} file(s) from '{sourceDir}' to '{targetDir}'...");

            for (int i = 0; i < allSourceFiles.Length; i++)
            {
                var srcFile = allSourceFiles[i];
                var relPath = GetRelativePath(sourceDir, srcFile);

                // Never copy nested .update folder into target
                if (relPath.StartsWith(".update\\", StringComparison.OrdinalIgnoreCase)
                    || relPath.StartsWith(".update/", StringComparison.OrdinalIgnoreCase))
                    continue;

                var dstFile = Path.Combine(targetDir, relPath);
                var dstParent = Path.GetDirectoryName(dstFile);
                if (!string.IsNullOrEmpty(dstParent))
                    Directory.CreateDirectory(dstParent);

                if (File.Exists(dstFile))
                {
                    var bakFile = Path.Combine(backupDir, relPath);
                    var bakParent = Path.GetDirectoryName(bakFile);
                    if (!string.IsNullOrEmpty(bakParent))
                        Directory.CreateDirectory(bakParent);
                    if (!File.Exists(bakFile))
                    {
                        File.Copy(dstFile, bakFile, overwrite: true);
                        backedUpRelativePaths.Add(relPath);
                    }
                }
                else
                {
                    createdRelativePaths.Add(relPath);
                }

                RetryIo(() => File.Copy(srcFile, dstFile, overwrite: true));

                int pct = 20 + (int)((i + 1) * 72.0 / total);
                if (i % 4 == 0 || i == allSourceFiles.Length - 1)
                {
                    Report(pct, $"正在覆盖程序文件 ({i + 1} / {allSourceFiles.Length})...", relPath);
                }
            }

            // 5. Verify target executable is intact
            var finalExe = Path.Combine(targetDir, _opts.ExeName);
            if (!File.Exists(finalExe))
                throw new IOException($"覆盖后未检测到目标主程序：{finalExe}");

            // Write completion marker so newly launched TabularStudio.exe cleans up .update\ cleanly
            try
            {
                var updateMetaDir = Path.Combine(targetDir, ".update");
                if (Directory.Exists(updateMetaDir))
                {
                    File.WriteAllText(
                        Path.Combine(updateMetaDir, "update-completed.txt"),
                        $"updated_to={_opts.TargetVersion}\ncompleted_utc={DateTime.UtcNow:O}\n",
                        new UTF8Encoding(false));
                }
            }
            catch
            {
                // Non-fatal
            }

            Log($"All {allSourceFiles.Length} file(s) replaced successfully.");
            Report(96, string.IsNullOrWhiteSpace(_opts.TargetVersion)
                ? "更新完成，正在重新启动 TabularStudio..."
                : $"已升级至 v{_opts.TargetVersion}，正在重新启动...", _opts.ExeName);

            // 6. Relaunch updated TabularStudio.exe
            if (!_opts.NoRelaunch)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = finalExe,
                    WorkingDirectory = targetDir,
                    UseShellExecute = true
                });
            }

            Report(100, "更新完成！", "");
            Log("=== TabularStudio.Updater finished successfully ===");
            return true;
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
            Log($"ERROR: {ex}");
            Report(0, "更新失败，正在自动回滚至旧版本...", ex.Message);

            // Automatic rollback so the user's portable installation is never left corrupted
            if (!string.IsNullOrWhiteSpace(backupDir) && Directory.Exists(backupDir))
            {
                Rollback(_opts.TargetDir, backupDir!, backedUpRelativePaths, createdRelativePaths);
            }

            return false;
        }
        finally
        {
            TryDeleteDir(tempExtractDir);
            TryDeleteDir(backupDir);
        }
    }

    private void WaitForParentExit(int pid)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                using var proc = Process.GetProcessById(pid);
                if (proc.HasExited) return;
            }
            catch (ArgumentException)
            {
                return; // Process already gone
            }
            Thread.Sleep(250);
        }

        // Fallback force close only if still alive after 30s timeout
        try
        {
            using var proc = Process.GetProcessById(pid);
            if (!proc.HasExited)
            {
                Log($"Parent process {pid} still alive after 30s; forcing close.");
                proc.Kill();
                proc.WaitForExit(5000);
            }
        }
        catch
        {
            // Already exited
        }
    }

    private void Rollback(string targetDir, string backupDir, List<string> backedUp, List<string> created)
    {
        try
        {
            Log($"Rolling back {backedUp.Count} modified and {created.Count} new file(s)...");
            foreach (var rel in created)
            {
                var p = Path.Combine(targetDir, rel);
                try { if (File.Exists(p)) File.Delete(p); } catch { }
            }
            foreach (var rel in backedUp)
            {
                var bak = Path.Combine(backupDir, rel);
                var dst = Path.Combine(targetDir, rel);
                if (File.Exists(bak))
                {
                    var dir = Path.GetDirectoryName(dst);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    try { File.Copy(bak, dst, overwrite: true); } catch { }
                }
            }
            Log("Rollback completed.");
        }
        catch (Exception rbEx)
        {
            Log($"Rollback error: {rbEx.Message}");
        }
    }

    private static void RetryIo(Action action)
    {
        Exception? last = null;
        for (int attempt = 1; attempt <= 20; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                last = ex;
                Thread.Sleep(Math.Min(1000, 150 * attempt));
            }
        }
        throw last!;
    }

    private static void CopyDirectorySimple(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var file in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
        {
            var rel = GetRelativePath(src, file);
            var target = Path.Combine(dst, rel);
            var parent = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            File.Copy(file, target, overwrite: true);
        }
    }

    private static string GetRelativePath(string rootDir, string fullPath)
    {
        var root = Path.GetFullPath(rootDir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(fullPath);
        if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            return full.Substring(root.Length);
        return Path.GetFileName(full);
    }

    private void Report(int percent, string status, string detail) =>
        _report?.Invoke(Math.Max(0, Math.Min(100, percent)), status, detail);

    private void Log(string msg)
    {
        if (string.IsNullOrWhiteSpace(_opts.LogFile)) return;
        try
        {
            var dir = Path.GetDirectoryName(_opts.LogFile);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.AppendAllText(_opts.LogFile, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {msg}{Environment.NewLine}", new UTF8Encoding(false));
        }
        catch
        {
            // Never fail update due to logging
        }
    }

    private static void TryDeleteDir(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return;
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
    }
}

internal sealed class UpdaterProgressForm : Form
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly UpdateOptions _opts;
    private readonly Label _titleLabel;
    private readonly Label _statusLabel;
    private readonly Label _detailLabel;
    private readonly Panel _barTrack;
    private readonly Panel _barFill;
    private int _progress;

    public bool Succeeded { get; private set; }

    public UpdaterProgressForm(UpdateOptions opts)
    {
        _opts = opts;

        Text = string.IsNullOrWhiteSpace(opts.TargetVersion)
            ? "TabularStudio 更新程序"
            : $"TabularStudio 更新程序 — v{opts.TargetVersion}";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ControlBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(470, 152);
        BackColor = Color.FromArgb(21, 24, 33);
        ForeColor = Color.FromArgb(230, 237, 243);
        Font = new Font("Segoe UI", 9.5f);

        try
        {
            var icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (icon != null) Icon = icon;
        }
        catch { }

        _titleLabel = new Label
        {
            Text = string.IsNullOrWhiteSpace(opts.TargetVersion)
                ? "正在升级 TabularStudio 桌面版"
                : $"正在升级 TabularStudio 至 v{opts.TargetVersion}",
            Font = new Font("Segoe UI Semibold", 11.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(121, 192, 255),
            Location = new Point(22, 18),
            Size = new Size(426, 26)
        };

        _statusLabel = new Label
        {
            Text = "正在初始化更新...",
            ForeColor = Color.FromArgb(230, 237, 243),
            Location = new Point(22, 52),
            Size = new Size(426, 22)
        };

        _barTrack = new Panel
        {
            Location = new Point(22, 82),
            Size = new Size(426, 10),
            BackColor = Color.FromArgb(40, 46, 62)
        };

        _barFill = new Panel
        {
            Location = new Point(0, 0),
            Size = new Size(16, 10),
            BackColor = Color.FromArgb(46, 168, 255)
        };
        _barTrack.Controls.Add(_barFill);

        _detailLabel = new Label
        {
            Text = "",
            Font = new Font("Consolas", 8.5f),
            ForeColor = Color.FromArgb(139, 148, 158),
            Location = new Point(22, 104),
            Size = new Size(426, 24),
            AutoEllipsis = true
        };

        Controls.Add(_titleLabel);
        Controls.Add(_statusLabel);
        Controls.Add(_barTrack);
        Controls.Add(_detailLabel);

        HandleCreated += (_, _) =>
        {
            try
            {
                int dark = 1;
                if (DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref dark, sizeof(int));
            }
            catch { }
        };

        Shown += (_, _) => StartAsync();
    }

    private void StartAsync()
    {
        Task.Run(() =>
        {
            var runner = new UpdateRunner(_opts, (pct, status, detail) =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke((Action)(() =>
                {
                    _progress = pct;
                    _statusLabel.Text = status;
                    _detailLabel.Text = detail;
                    int fillW = Math.Max(12, (int)(_barTrack.Width * (_progress / 100.0)));
                    _barFill.Width = fillW;
                    if (pct >= 100)
                        _barFill.BackColor = Color.FromArgb(63, 185, 80);
                }));
            });

            bool ok = runner.Execute();
            Succeeded = ok;

            if (!IsDisposed && IsHandleCreated)
            {
                BeginInvoke((Action)(() =>
                {
                    if (!ok)
                    {
                        MessageBox.Show(
                            $"自动更新失败（已自动回滚至原版本）：\n{runner.ErrorMessage}\n\n日志文件：{_opts.LogFile}",
                            "TabularStudio 更新失败",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Error);
                    }
                    else
                    {
                        Thread.Sleep(350);
                    }
                    Close();
                }));
            }
        });
    }
}
