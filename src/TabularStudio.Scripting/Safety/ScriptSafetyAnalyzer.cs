using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TabularStudio.Scripting.Safety;

public sealed record ScriptSafetyResult(bool IsSafe, IReadOnlyList<string> Violations);

/// <summary>
/// Roslyn AST static security analyzer enforcing the enterprise BlockUnsafeScripts policy:
/// restricts scripts and macros to semantic-model-only operations (blocks filesystem I/O,
/// networking, process launching, reflection/dynamic loading, and P/Invoke).
/// </summary>
public static class ScriptSafetyAnalyzer
{
    private static readonly string[] ForbiddenNamespaces =
    [
        "System.IO",
        "System.Net",
        "System.Diagnostics.Process",
        "System.Reflection",
        "System.Runtime.InteropServices",
        "Microsoft.Win32"
    ];

    private static readonly HashSet<string> ForbiddenIdentifiers = new(StringComparer.Ordinal)
    {
        "File", "Directory", "FileStream", "StreamWriter", "StreamReader", "FileInfo", "DirectoryInfo",
        "Process", "ProcessStartInfo", "HttpClient", "WebClient", "Socket", "TcpClient", "UdpClient",
        "Assembly", "DllImport", "Registry", "ReadFile", "SaveFile", "ExecuteCommand"
    };

    public static ScriptSafetyResult Analyze(string code)
    {
        var violations = new List<string>();
        var tree = CSharpSyntaxTree.ParseText(code);
        var root = tree.GetRoot();

        foreach (var directive in root.DescendantNodes().OfType<UsingDirectiveSyntax>())
        {
            var ns = directive.Name?.ToString() ?? string.Empty;
            if (ForbiddenNamespaces.Any(f => ns.StartsWith(f, StringComparison.Ordinal)))
                violations.Add($"Blocked namespace import '{ns}' under BlockUnsafeScripts policy.");
        }

        foreach (var qn in root.DescendantNodes().OfType<QualifiedNameSyntax>())
        {
            var text = qn.ToString();
            if (ForbiddenNamespaces.Any(f => text.StartsWith(f, StringComparison.Ordinal)))
                violations.Add($"Blocked qualified type access '{text}' under BlockUnsafeScripts policy.");
        }

        foreach (var ma in root.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
        {
            var expr = ma.Expression.ToString();
            if (ForbiddenNamespaces.Any(f => expr.StartsWith(f, StringComparison.Ordinal)) ||
                ForbiddenIdentifiers.Contains(expr) ||
                (expr == "Environment" && ma.Name.Identifier.Text is "Exit" or "FailFast" or "SetEnvironmentVariable"))
            {
                violations.Add($"Blocked unsafe operation '{ma}' under BlockUnsafeScripts policy.");
            }
        }

        foreach (var id in root.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (ForbiddenIdentifiers.Contains(id.Identifier.Text))
                violations.Add($"Blocked unsafe API identifier '{id.Identifier.Text}' under BlockUnsafeScripts policy.");
        }

        foreach (var attr in root.DescendantNodes().OfType<AttributeSyntax>())
        {
            if (attr.Name.ToString().Contains("DllImport", StringComparison.Ordinal))
                violations.Add("Blocked P/Invoke [DllImport] attribute under BlockUnsafeScripts policy.");
        }

        return new ScriptSafetyResult(violations.Count == 0, violations.Distinct().ToList());
    }
}
