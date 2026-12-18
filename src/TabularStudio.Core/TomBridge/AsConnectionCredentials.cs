using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace TabularStudio.Core.TomBridge;

public enum AsAuthMode
{
    /// <summary>Current Windows logged-in user (SSPI / Integrated Security).</summary>
    WindowsIntegrated,
    /// <summary>Explicit Windows domain\username + password via Win32 LogonUser + WindowsIdentity.RunImpersonated (supports cross-machine / non-domain TCP 2383 SSAS).</summary>
    WindowsCredentials,
    /// <summary>Explicit User ID + Password in MSOLAP connection string (for HTTP msmdpump.dll, Azure AS, Power BI / Fabric XMLA).</summary>
    UsernamePassword,
    /// <summary>Raw custom connection string passed verbatim to TOM / ADOMD.</summary>
    ConnectionString
}

public sealed record AsConnectionInfo(
    string Server,
    AsAuthMode AuthMode = AsAuthMode.WindowsIntegrated,
    string? Username = null,
    string? Password = null)
{
    public static AsConnectionInfo FromInput(
        string serverOrConnStr,
        string? authMode = null,
        string? username = null,
        string? password = null)
    {
        var trimmed = (serverOrConnStr ?? "").Trim();
        if (Enum.TryParse<AsAuthMode>(authMode, true, out var parsed))
            return new AsConnectionInfo(trimmed, parsed, username?.Trim(), password);

        if (trimmed.Contains('=', StringComparison.Ordinal))
            return new AsConnectionInfo(trimmed, AsAuthMode.ConnectionString);

        if (!string.IsNullOrWhiteSpace(username))
        {
            bool isHttpOrCloud = trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("powerbi://", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("pbiazure://", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("asazure://", StringComparison.OrdinalIgnoreCase);
            return new AsConnectionInfo(
                trimmed,
                isHttpOrCloud ? AsAuthMode.UsernamePassword : AsAuthMode.WindowsCredentials,
                username.Trim(),
                password);
        }

        return new AsConnectionInfo(trimmed, AsAuthMode.WindowsIntegrated);
    }

    public bool IsPowerBiOrCloud =>
        Server.Contains("powerbi://", StringComparison.OrdinalIgnoreCase)
        || Server.Contains("pbiazure://", StringComparison.OrdinalIgnoreCase)
        || Server.Contains("asazure://", StringComparison.OrdinalIgnoreCase);

    public bool IsLocalTarget
    {
        get
        {
            var host = ExtractHostName(Server);
            return string.IsNullOrEmpty(host)
                || host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                || host.Equals("127.0.0.1", StringComparison.Ordinal)
                || host.Equals(".", StringComparison.Ordinal)
                || host.Equals("(local)", StringComparison.OrdinalIgnoreCase)
                || host.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Builds the effective TOM / ADOMD connection string (never returned to the UI).
    /// </summary>
    public string BuildConnectionString(string? databaseName = null, bool includeProvider = true)
    {
        string cs;
        if (AuthMode == AsAuthMode.ConnectionString || Server.Contains('=', StringComparison.Ordinal))
        {
            cs = Server.Trim();
        }
        else if (AuthMode == AsAuthMode.UsernamePassword)
        {
            if (string.IsNullOrWhiteSpace(Username))
                throw new ArgumentException("请输入登录用户名。");
            var prefix = includeProvider ? "Provider=MSOLAP;" : "";
            var escapedUser = EscapeConnValue(Username.Trim());
            var escapedPwd = EscapeConnValue(Password ?? "");
            cs = $"{prefix}Data Source={Server};User ID={escapedUser};Password={escapedPwd};";
        }
        else
        {
            var prefix = includeProvider ? "Provider=MSOLAP;" : "";
            cs = $"{prefix}Data Source={Server};Integrated Security=SSPI;";
        }

        if (!string.IsNullOrWhiteSpace(databaseName)
            && !cs.Contains("Initial Catalog", StringComparison.OrdinalIgnoreCase))
        {
            cs = cs.TrimEnd(';') + $";Initial Catalog={databaseName};";
        }

        return cs;
    }

    /// <summary>
    /// Safe display string for UI status bar, logs, and API responses — NEVER exposes plaintext passwords.
    /// </summary>
    public string ToSafeDisplayString()
    {
        if (AuthMode == AsAuthMode.WindowsCredentials && !string.IsNullOrWhiteSpace(Username))
            return $"{Server} (Windows: {Username})";
        if (AuthMode == AsAuthMode.UsernamePassword && !string.IsNullOrWhiteSpace(Username))
            return $"{Server} ({Username})";
        if (Server.Contains('=', StringComparison.Ordinal))
            return MaskPasswordInConnectionString(Server);
        return Server;
    }

    public static string MaskPasswordInConnectionString(string connStr) =>
        Regex.Replace(connStr, @"(?i)(Password|Pwd)\s*=\s*[^;]*", "$1=***");

    public static string ExtractHostName(string server)
    {
        var s = (server ?? "").Trim();
        if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate(s, UriKind.Absolute, out var uri)) return uri.Host;
        }
        int slash = s.IndexOf('\\');
        if (slash > 0) s = s[..slash];
        int colon = s.IndexOf(':');
        if (colon > 0) s = s[..colon];
        return s.Trim();
    }

    private static string EscapeConnValue(string val) =>
        val.Contains(';') || val.Contains('"') ? $"\"{val.Replace("\"", "\"\"")}\"" : val;
}

/// <summary>
/// Executes Analysis Services TOM / ADOMD operations under explicit Windows credentials when
/// <see cref="AsAuthMode.WindowsCredentials"/> is selected:
/// - Remote servers use LOGON32_LOGON_NEW_CREDENTIALS (equivalent to `runas /netonly`), allowing
///   cross-machine / non-domain Windows username & password authentication to remote SSAS TCP 2383.
/// - Localhost uses LOGON32_LOGON_NETWORK so Windows validates the local account & password immediately.
/// </summary>
public static class AsConnectionCredentials
{
    private const int LOGON32_LOGON_NETWORK = 3;
    private const int LOGON32_LOGON_NEW_CREDENTIALS = 9;
    private const int LOGON32_PROVIDER_DEFAULT = 0;
    private const int LOGON32_PROVIDER_WINNT50 = 3;

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LogonUserW(
        string lpszUsername,
        string? lpszDomain,
        string lpszPassword,
        int dwLogonType,
        int dwLogonProvider,
        out SafeAccessTokenHandle phToken);

    public static T RunWithCredentials<T>(AsConnectionInfo conn, Func<T> action)
    {
        if (conn.AuthMode != AsAuthMode.WindowsCredentials)
            return action();

        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Windows credential impersonation is only supported on Windows.");

        if (string.IsNullOrWhiteSpace(conn.Username))
            throw new ArgumentException("请输入 Windows 用户名（例如 DOMAIN\\User 或 服务器名\\Administrator）。");
        if (string.IsNullOrEmpty(conn.Password))
            throw new ArgumentException("请输入 Windows 密码。");

        var (domain, user) = ParseWindowsAccount(conn.Username, conn.Server, conn.IsLocalTarget);

        int logonType = conn.IsLocalTarget ? LOGON32_LOGON_NETWORK : LOGON32_LOGON_NEW_CREDENTIALS;
        int provider = conn.IsLocalTarget ? LOGON32_PROVIDER_DEFAULT : LOGON32_PROVIDER_WINNT50;

        bool ok = LogonUserW(user, domain, conn.Password, logonType, provider, out var tokenHandle);
        if (!ok)
        {
            int errCode = Marshal.GetLastWin32Error();
            var winMsg = new Win32Exception(errCode).Message;
            throw new UnauthorizedAccessException(
                $"Windows 账号登录失败 ({conn.Username})：{winMsg} (Win32 Error {errCode})。请检查域/用户名格式与密码是否正确。");
        }

        using (tokenHandle)
        {
            return WindowsIdentity.RunImpersonated(tokenHandle, action);
        }
    }

    public static void RunWithCredentials(AsConnectionInfo conn, Action action)
    {
        RunWithCredentials<object?>(conn, () => { action(); return null; });
    }

    public static (string? Domain, string User) ParseWindowsAccount(string rawUsername, string server, bool isLocal)
    {
        var trimmed = rawUsername.Trim();
        int slash = trimmed.IndexOf('\\');
        if (slash > 0)
            return (trimmed[..slash].Trim(), trimmed[(slash + 1)..].Trim());

        // UPN format (user@domain.com) passes domain = null to LogonUserW
        if (trimmed.Contains('@'))
            return (null, trimmed);

        // Plain username without domain: use "." for localhost or remote host name for workgroup remote server
        var fallbackDomain = isLocal ? "." : AsConnectionInfo.ExtractHostName(server);
        if (string.IsNullOrWhiteSpace(fallbackDomain)) fallbackDomain = ".";
        return (fallbackDomain, trimmed);
    }
}
