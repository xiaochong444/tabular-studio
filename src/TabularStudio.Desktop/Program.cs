using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using TabularStudio.Core.Serialization;
using TabularStudio.Core.TomBridge;
using TabularStudio.Server;
using TabularStudio.Server.Services;

namespace TabularStudio.Desktop;

/// <summary>
/// Windows native WebView2 Desktop shell hosting TabularStudio.Server in-process on a
/// dynamic loopback port with a unified VS Code-style frameless titlebar (no duplicate OS header).
/// Supports Power BI Desktop External Tool arguments ("%server%" "%database%")
/// as well as opening .bim / TMDL / .pbip paths directly from Explorer or command line.
/// </summary>
internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        int port = FindAvailablePort(5280);
        var url = $"http://127.0.0.1:{port}";

        // Pass empty web-host CLI args so arbitrary model file paths / server names never break ASP.NET configuration parsing
        var webApp = ServerHostFactory.CreateApp(Array.Empty<string>(), url);

        // Handle startup args (Power BI External Tool "%server%" "%database%" or local .bim / TMDL / .pbip path)
        if (args.Length >= 1 && !string.IsNullOrWhiteSpace(args[0]))
        {
            var session = webApp.Services.GetRequiredService<WorkspaceSession>();
            try
            {
                if (File.Exists(args[0]) || Directory.Exists(args[0]))
                {
                    var loaded = TmdlSerializer.LoadFromPath(args[0]);
                    session.SetModel(loaded);
                }
                else if (args.Length >= 2 && !string.IsNullOrWhiteSpace(args[1]))
                {
                    var loaded = OfficialTomBridge.LoadFromServer(args[0], args[1]);
                    session.SetModel(loaded, args[0]);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not open startup target '{args[0]}':\n{ex.Message}",
                    "TabularStudio", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // Start embedded Kestrel synchronously before creating UI so WebView2 never hits ERR_CONNECTION_REFUSED
        try
        {
            webApp.StartAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to start embedded TabularStudio backend on {url}:\n{ex.Message}",
                "TabularStudio", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        try
        {
            using var form = new MainShellForm(url, webApp);
            Application.Run(form);
        }
        finally
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                webApp.StopAsync(cts.Token).GetAwaiter().GetResult();
            }
            catch
            {
                // Ignore shutdown timeout during app exit
            }
            webApp.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static int FindAvailablePort(int preferred)
    {
        try
        {
            using var l = new TcpListener(IPAddress.Loopback, preferred);
            l.Start();
            return preferred;
        }
        catch
        {
            using var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            return ((IPEndPoint)l.LocalEndpoint).Port;
        }
    }
}

internal sealed class MainShellForm : Form
{
    private const int WM_NCCALCSIZE = 0x0083;
    private const int WM_NCHITTEST = 0x0084;
    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int HTCAPTION = 2;
    private const int HTLEFT = 10;
    private const int HTRIGHT = 11;
    private const int HTTOP = 12;
    private const int HTTOPLEFT = 13;
    private const int HTTOPRIGHT = 14;
    private const int HTBOTTOM = 15;
    private const int HTBOTTOMLEFT = 16;
    private const int HTBOTTOMRIGHT = 17;

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NCCALCSIZE_PARAMS
    {
        public RECT rgrc0;
        public RECT rgrc1;
        public RECT rgrc2;
        public IntPtr lppos;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS
    {
        public int Left;
        public int Right;
        public int Top;
        public int Bottom;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS pMarInset);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    private readonly WebView2 _webView = new()
    {
        Dock = DockStyle.Fill,
        DefaultBackgroundColor = Color.FromArgb(15, 17, 23)
    };
    private readonly Microsoft.AspNetCore.Builder.WebApplication _webApp;
    private readonly string _url;
    private bool _webViewReady;

    public MainShellForm(string url, Microsoft.AspNetCore.Builder.WebApplication webApp)
    {
        _url = url;
        _webApp = webApp;

        Text = "TabularStudio — Semantic Model IDE";
        FormBorderStyle = FormBorderStyle.Sizable;
        Width = 1480;
        Height = 920;
        MinimumSize = new Size(1024, 640);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(21, 24, 33);
        Padding = new Padding(4, 2, 4, 4);

        try
        {
            var exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (exeIcon is not null) Icon = exeIcon;
        }
        catch
        {
            // Keep default icon if extraction fails
        }

        Controls.Add(_webView);
        HandleCreated += (_, _) => ConfigureWindowChrome();
        SizeChanged += (_, _) => OnWindowStateUpdated();
        Load += OnLoadAsync;

        var updater = webApp.Services.GetRequiredService<AppUpdateService>();
        updater.RegisterShutdownHandler(() =>
        {
            try
            {
                if (!IsDisposed && IsHandleCreated)
                    BeginInvoke(() => Close());
                else
                    Application.Exit();
            }
            catch
            {
                Application.Exit();
            }
        });
    }

    private void ConfigureWindowChrome()
    {
        try
        {
            int useDark = 1;
            if (DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int)) != 0)
                DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref useDark, sizeof(int));

            // Preserve native Windows 11 drop shadow & rounded corners on frameless window
            var margins = new MARGINS { Left = 0, Right = 0, Top = 1, Bottom = 0 };
            DwmExtendFrameIntoClientArea(Handle, ref margins);

            int cornerPref = DWMWCP_ROUND;
            DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));
        }
        catch
        {
            // Safe fallback on older Windows versions
        }
    }

    private void OnWindowStateUpdated()
    {
        bool maximized = WindowState == FormWindowState.Maximized;
        var desiredPadding = maximized ? Padding.Empty : new Padding(4, 2, 4, 4);
        if (Padding != desiredPadding)
            Padding = desiredPadding;

        NotifyWindowStateToWeb(maximized);
    }

    private void NotifyWindowStateToWeb(bool maximized)
    {
        if (!_webViewReady || _webView.CoreWebView2 is null) return;
        try
        {
            var payload = JsonSerializer.Serialize(new { type = "window-state", maximized });
            _webView.CoreWebView2.PostWebMessageAsJson(payload);
        }
        catch
        {
            // Ignore during shutdown
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCCALCSIZE && m.WParam != IntPtr.Zero)
        {
            // Remove native OS titlebar while keeping Aero Snap, taskbar animation, shadow, and exact maximized work area
            if (WindowState == FormWindowState.Maximized)
            {
                var nccsp = Marshal.PtrToStructure<NCCALCSIZE_PARAMS>(m.LParam);
                var wa = Screen.FromHandle(Handle).WorkingArea;
                nccsp.rgrc0.Left = wa.Left;
                nccsp.rgrc0.Top = wa.Top;
                nccsp.rgrc0.Right = wa.Right;
                nccsp.rgrc0.Bottom = wa.Bottom;
                Marshal.StructureToPtr(nccsp, m.LParam, false);
            }
            m.Result = IntPtr.Zero;
            return;
        }

        if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal)
        {
            base.WndProc(ref m);
            int lparam = m.LParam.ToInt32();
            int x = (short)(lparam & 0xFFFF);
            int y = (short)((lparam >> 16) & 0xFFFF);
            var pt = PointToClient(new Point(x, y));

            const int grip = 6;
            bool left = pt.X <= grip;
            bool right = pt.X >= ClientSize.Width - grip;
            bool top = pt.Y <= grip;
            bool bottom = pt.Y >= ClientSize.Height - grip;

            if (top && left) { m.Result = (IntPtr)HTTOPLEFT; return; }
            if (top && right) { m.Result = (IntPtr)HTTOPRIGHT; return; }
            if (bottom && left) { m.Result = (IntPtr)HTBOTTOMLEFT; return; }
            if (bottom && right) { m.Result = (IntPtr)HTBOTTOMRIGHT; return; }
            if (left) { m.Result = (IntPtr)HTLEFT; return; }
            if (right) { m.Result = (IntPtr)HTRIGHT; return; }
            if (top) { m.Result = (IntPtr)HTTOP; return; }
            if (bottom) { m.Result = (IntPtr)HTBOTTOM; return; }
            return;
        }

        base.WndProc(ref m);
    }

    private async void OnLoadAsync(object? sender, EventArgs e)
    {
        try
        {
            // Store WebView2 profile under %LocalAppData% so the app works even when placed in read-only Program Files
            var userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "TabularStudio",
                "WebView2");
            Directory.CreateDirectory(userDataFolder);

            var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
            await _webView.EnsureCoreWebView2Async(env);

            _webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            _webView.CoreWebView2.Settings.AreDevToolsEnabled = true;
            _webView.CoreWebView2.Settings.IsStatusBarEnabled = false;

            // Tell the React IDE it is running inside the unified frameless desktop window
            await _webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
                "window.__TABULARSTUDIO_DESKTOP__ = true;");

            _webView.CoreWebView2.WebMessageReceived += (_, args) =>
            {
                string? raw = null;
                try { raw = args.TryGetWebMessageAsString(); } catch { return; }
                if (string.IsNullOrEmpty(raw)) return;

                // Structured JSON bridge messages (e.g. native Windows file / folder picker dialogs)
                if (raw.StartsWith('{'))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(raw);
                        var root = doc.RootElement;
                        if (root.TryGetProperty("type", out var typeProp) && typeProp.GetString() == "dialog:pick")
                        {
                            var requestId = root.TryGetProperty("requestId", out var rId) ? rId.GetString() ?? "" : "";
                            var mode = root.TryGetProperty("mode", out var mProp) ? mProp.GetString() ?? "open-file" : "open-file";
                            var format = root.TryGetProperty("format", out var fProp) ? fProp.GetString() ?? "" : "";
                            var initialPath = root.TryGetProperty("initialPath", out var ipProp) ? ipProp.GetString() ?? "" : "";
                            var defaultFileName = root.TryGetProperty("defaultFileName", out var fnProp) ? fnProp.GetString() ?? "" : "";

                            BeginInvoke(() => HandleNativePathPick(requestId, mode, format, initialPath, defaultFileName));
                            return;
                        }
                    }
                    catch
                    {
                        return;
                    }
                }

                BeginInvoke(() =>
                {
                    switch (raw)
                    {
                        case "window:drag":
                            ReleaseCapture();
                            SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
                            break;
                        case "window:minimize":
                            WindowState = FormWindowState.Minimized;
                            break;
                        case "window:toggle-maximize":
                            WindowState = WindowState == FormWindowState.Maximized
                                ? FormWindowState.Normal
                                : FormWindowState.Maximized;
                            break;
                        case "window:close":
                            Close();
                            break;
                        case "window:query-state":
                            NotifyWindowStateToWeb(WindowState == FormWindowState.Maximized);
                            break;
                    }
                });
            };

            _webView.CoreWebView2.DocumentTitleChanged += (_, _) =>
            {
                if (!string.IsNullOrWhiteSpace(_webView.CoreWebView2.DocumentTitle))
                    Text = _webView.CoreWebView2.DocumentTitle;
            };

            _webView.CoreWebView2.NewWindowRequested += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Uri) &&
                    (e.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                     e.Uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
                {
                    e.Handled = true;
                    try
                    {
                        Process.Start(new ProcessStartInfo(e.Uri) { UseShellExecute = true });
                    }
                    catch
                    {
                        // Ignore shell launch errors
                    }
                }
            };

            _webViewReady = true;
            _webView.Source = new Uri(_url);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            var res = MessageBox.Show(
                "未检测到 Microsoft Edge WebView2 Runtime。\n是否改用系统默认浏览器打开 TabularStudio？\n\n" +
                "Microsoft Edge WebView2 Runtime was not found.\nOpen TabularStudio in your default web browser instead?",
                "TabularStudio",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);
            if (res == DialogResult.Yes)
            {
                Process.Start(new ProcessStartInfo(_url) { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"WebView2 initialization failed:\n{ex.Message}",
                "TabularStudio", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void HandleNativePathPick(string requestId, string mode, string format, string initialPath, string defaultFileName)
    {
        string? selectedPath = null;
        try
        {
            string? initialDir = null;
            if (!string.IsNullOrWhiteSpace(initialPath))
            {
                if (Directory.Exists(initialPath))
                    initialDir = initialPath;
                else if (File.Exists(initialPath))
                    initialDir = Path.GetDirectoryName(initialPath);
                else
                {
                    var parent = Path.GetDirectoryName(initialPath);
                    if (!string.IsNullOrWhiteSpace(parent) && Directory.Exists(parent))
                        initialDir = parent;
                }
            }
            initialDir ??= Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

            if (mode == "open-file")
            {
                using var dlg = new OpenFileDialog
                {
                    Title = "打开语义模型文件 (.bim / .pbip / .pbit)",
                    Filter = "Tabular Models (*.bim;*.pbip;*.pbit)|*.bim;*.pbip;*.pbit|BIM JSON (*.bim;*.json)|*.bim;*.json|All Files (*.*)|*.*",
                    InitialDirectory = initialDir,
                    CheckFileExists = true
                };
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    selectedPath = dlg.FileName;
            }
            else if (mode == "open-folder")
            {
                using var dlg = new FolderBrowserDialog
                {
                    Description = "选择 TMDL / PBIP / 多文件模型目录",
                    UseDescriptionForTitle = true,
                    InitialDirectory = initialDir,
                    ShowNewFolderButton = false
                };
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    selectedPath = dlg.SelectedPath;
            }
            else if (mode == "save-file")
            {
                bool isPbit = format.Equals("Pbit", StringComparison.OrdinalIgnoreCase);
                string ext = isPbit ? "pbit" : "bim";
                string fileName = string.IsNullOrWhiteSpace(defaultFileName) ? $"model.{ext}" : defaultFileName;
                if (!fileName.EndsWith($".{ext}", StringComparison.OrdinalIgnoreCase))
                    fileName += $".{ext}";

                using var dlg = new SaveFileDialog
                {
                    Title = isPbit ? "另存为 Power BI 模板 (.pbit)" : "另存为 Tabular 模型 (.bim)",
                    DefaultExt = ext,
                    AddExtension = true,
                    OverwritePrompt = true,
                    FileName = fileName,
                    Filter = isPbit
                        ? "Power BI Template (*.pbit)|*.pbit|All Files (*.*)|*.*"
                        : "Tabular Model (*.bim)|*.bim|JSON (*.json)|*.json|All Files (*.*)|*.*",
                    InitialDirectory = initialDir
                };
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    selectedPath = dlg.FileName;
            }
            else if (mode == "save-folder")
            {
                using var dlg = new FolderBrowserDialog
                {
                    Description = "选择保存模型的目标目录",
                    UseDescriptionForTitle = true,
                    InitialDirectory = initialDir,
                    ShowNewFolderButton = true
                };
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    selectedPath = dlg.SelectedPath;
            }
        }
        catch
        {
            selectedPath = null;
        }

        if (_webViewReady && _webView.CoreWebView2 is not null)
        {
            var payload = JsonSerializer.Serialize(new
            {
                type = "dialog:result",
                requestId,
                path = selectedPath,
                cancelled = selectedPath is null
            });
            _webView.CoreWebView2.PostWebMessageAsJson(payload);
        }
    }
}
