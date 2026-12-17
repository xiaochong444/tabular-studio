using Microsoft.Win32;

namespace TabularStudio.AI.Governance;

public sealed record EffectivePolicySource(string PolicyName, string Value, string Source);

/// <summary>
/// Enterprise Group Policy loader (Windows Registry HKLM > HKCU precedence, fail-closed)
/// and ADMX/ADML policy definition generator for IT administrators.
/// </summary>
public static class EnterprisePolicyService
{
    public const string PolicySubKey = @"Software\Policies\TabularStudio";

    public static IReadOnlyList<EffectivePolicySource> ApplyRegistryOverrides(GovernancePolicy policy)
    {
        var applied = new List<EffectivePolicySource>();
        if (!OperatingSystem.IsWindows()) return applied;

        bool? ReadBool(string valueName, out string source)
        {
            foreach (var (hive, label) in new[] { (Registry.LocalMachine, "HKLM"), (Registry.CurrentUser, "HKCU") })
            {
                try
                {
                    using var key = hive.OpenSubKey(PolicySubKey, writable: false);
                    var raw = key?.GetValue(valueName);
                    if (raw is not null)
                    {
                        source = $@"{label}\{PolicySubKey}\{valueName}";
                        if (raw is int i) return i != 0;
                        if (int.TryParse(raw.ToString(), out var parsed)) return parsed != 0;
                        return true; // Fail-closed on uninterpretable value
                    }
                }
                catch { /* ignore registry access restrictions */ }
            }
            source = "Default";
            return null;
        }

        if (ReadBool("DisableAi", out var s1) is { } disableAi) { policy.DisableAi = disableAi; applied.Add(new("DisableAi", disableAi.ToString(), s1)); }
        if (ReadBool("DisableMcpServer", out var s2) is { } disableMcp) { policy.DisableMcpServer = disableMcp; applied.Add(new("DisableMcpServer", disableMcp.ToString(), s2)); }
        if (ReadBool("RequireMcpAccessToken", out var s3) is { } reqTok) { policy.RequireMcpAccessToken = reqTok; applied.Add(new("RequireMcpAccessToken", reqTok.ToString(), s3)); }
        if (ReadBool("BlockUnsafeScripts", out var s4) is { } blockUnsafe) { policy.BlockUnsafeScripts = blockUnsafe; applied.Add(new("BlockUnsafeScripts", blockUnsafe.ToString(), s4)); }

        return applied;
    }

    public static string GenerateAdmxTemplate() => """
        <?xml version="1.0" encoding="utf-8"?>
        <policyDefinitions xmlns:xsd="http://www.w3.org/2001/XMLSchema"
                           xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
                           revision="1.0" schemaVersion="1.0"
                           xmlns="http://schemas.microsoft.com/GroupPolicy/2006/07/PolicyDefinitions">
          <policyNamespaces>
            <target prefix="tabularstudio" namespace="TabularStudio.Policies" />
          </policyNamespaces>
          <resources minRequiredRevision="1.0" />
          <categories>
            <category name="TabularStudio" displayName="$(string.Cat_TabularStudio)" />
            <category name="AiAndMcp" displayName="$(string.Cat_AiAndMcp)">
              <parentCategory ref="TabularStudio" />
            </category>
          </categories>
          <policies>
            <policy name="BlockUnsafeScripts" class="Both" displayName="$(string.BlockUnsafeScripts)" explainText="$(string.BlockUnsafeScripts_Help)" key="Software\Policies\TabularStudio" valueName="BlockUnsafeScripts">
              <parentCategory ref="TabularStudio" />
              <enabledValue><decimal value="1" /></enabledValue>
              <disabledValue><decimal value="0" /></disabledValue>
            </policy>
            <policy name="DisableAi" class="Both" displayName="$(string.DisableAi)" explainText="$(string.DisableAi_Help)" key="Software\Policies\TabularStudio" valueName="DisableAi">
              <parentCategory ref="AiAndMcp" />
              <enabledValue><decimal value="1" /></enabledValue>
              <disabledValue><decimal value="0" /></disabledValue>
            </policy>
            <policy name="DisableMcpServer" class="Both" displayName="$(string.DisableMcpServer)" explainText="$(string.DisableMcpServer_Help)" key="Software\Policies\TabularStudio" valueName="DisableMcpServer">
              <parentCategory ref="AiAndMcp" />
              <enabledValue><decimal value="1" /></enabledValue>
              <disabledValue><decimal value="0" /></disabledValue>
            </policy>
            <policy name="RequireMcpAccessToken" class="Both" displayName="$(string.RequireMcpAccessToken)" explainText="$(string.RequireMcpAccessToken_Help)" key="Software\Policies\TabularStudio" valueName="RequireMcpAccessToken">
              <parentCategory ref="AiAndMcp" />
              <enabledValue><decimal value="1" /></enabledValue>
              <disabledValue><decimal value="0" /></disabledValue>
            </policy>
          </policies>
        </policyDefinitions>
        """;

    public static string GenerateAdmlTemplate() => """
        <?xml version="1.0" encoding="utf-8"?>
        <policyDefinitionResources revision="1.0" schemaVersion="1.0"
                                   xmlns="http://schemas.microsoft.com/GroupPolicy/2006/07/PolicyDefinitions">
          <displayName>TabularStudio Enterprise Policies</displayName>
          <description>Central Group Policy settings for TabularStudio semantic model IDE, Roslyn script sandbox, AI Assistant, and MCP Server.</description>
          <resources>
            <stringTable>
              <string id="Cat_TabularStudio">TabularStudio</string>
              <string id="Cat_AiAndMcp">AI Assistant and MCP Server</string>
              <string id="BlockUnsafeScripts">Only allow C# scripts and macros that stay within the semantic model</string>
              <string id="BlockUnsafeScripts_Help">Blocks System.IO, System.Net, Process.Start, Reflection, and P/Invoke in Roslyn C# scripts, macros, BPA fixes, AI, and MCP calls.</string>
              <string id="DisableAi">Disable all AI functionality</string>
              <string id="DisableAi_Help">Turns off the AI Assistant chat and MCP Server completely.</string>
              <string id="DisableMcpServer">Disable the built-in MCP Server</string>
              <string id="DisableMcpServer_Help">Prevents external AI agents from connecting over Streamable HTTP (/mcp).</string>
              <string id="RequireMcpAccessToken">Require Bearer access token for MCP clients</string>
              <string id="RequireMcpAccessToken_Help">Enforces mandatory access token authentication on /mcp.</string>
            </stringTable>
          </resources>
        </policyDefinitionResources>
        """;
}
