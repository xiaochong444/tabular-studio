using System.Text.RegularExpressions;
using TabularStudio.Core.Model;

namespace TabularStudio.Connectivity.Abstractions;

/// <summary>
/// Detects whether a source database Table or View already exists in a <see cref="TabularModel"/>,
/// checking both direct model table names and underlying SQL / Power Query M / Entity partition
/// references (so tables renamed inside SSAS/Power BI cannot be accidentally imported twice).
/// </summary>
public static partial class SourceImportMatcher
{
    public static TabularTable? FindExistingTable(
        TabularModel model,
        string? schema,
        string objectName,
        string? targetDatabase = null,
        string? targetDataSourceName = null)
    {
        if (string.IsNullOrWhiteSpace(objectName))
            return null;

        var cleanName = objectName.Trim();
        var cleanSchema = (schema ?? "").Trim();
        var qualified = string.IsNullOrWhiteSpace(cleanSchema) ? cleanName : $"{cleanSchema}.{cleanName}";

        // 1. Direct table name match (TOM prohibits duplicate table names in the same model)
        foreach (var table in model.Tables)
        {
            if (table.Name.Equals(cleanName, StringComparison.OrdinalIgnoreCase)
                || table.Name.Equals(qualified, StringComparison.OrdinalIgnoreCase))
            {
                return table;
            }
        }

        // 2. Partition source match (catches source tables/views imported and later renamed in SSAS/PBI)
        foreach (var table in model.Tables)
        {
            if (table.IsCalculationGroup || table.IsCalculated)
                continue;

            foreach (var part in table.Partitions)
            {
                if (PartitionReferencesSource(model, part, cleanSchema, cleanName, targetDatabase, targetDataSourceName))
                    return table;
            }
        }

        return null;
    }

    public static TabularTable? FindExistingTable(
        TabularModel model,
        SourceObjectSchema sourceObj,
        IReadOnlyDictionary<string, string>? settings = null,
        string? targetDataSourceName = null)
    {
        string? db = null;
        if (settings is not null)
        {
            if (!settings.TryGetValue("database", out db) || string.IsNullOrWhiteSpace(db))
                settings.TryGetValue("initialCatalog", out db);
        }
        return FindExistingTable(model, sourceObj.Schema, sourceObj.Name, db, targetDataSourceName);
    }

    private static bool PartitionReferencesSource(
        TabularModel model,
        TabularPartition part,
        string schema,
        string objectName,
        string? targetDatabase,
        string? targetDataSourceName)
    {
        if (string.IsNullOrWhiteSpace(part.Expression))
            return false;

        // Scope check: if both target database and partition's DataSource database are known and different, do not collide
        if (!string.IsNullOrWhiteSpace(targetDatabase) && !string.IsNullOrWhiteSpace(part.DataSourceName))
        {
            var ds = model.DataSources.FirstOrDefault(d =>
                d.Name.Equals(part.DataSourceName, StringComparison.OrdinalIgnoreCase));
            if (ds is not null && !string.IsNullOrWhiteSpace(ds.ConnectionString))
            {
                var dsDb = ExtractDatabaseFromConnectionString(ds.ConnectionString);
                if (!string.IsNullOrWhiteSpace(dsDb)
                    && !dsDb.Equals(targetDatabase.Trim(), StringComparison.OrdinalIgnoreCase)
                    && (string.IsNullOrWhiteSpace(targetDataSourceName)
                        || !ds.Name.Equals(targetDataSourceName.Trim(), StringComparison.OrdinalIgnoreCase)))
                {
                    return false;
                }
            }
        }

        if (part.SourceType == PartitionSourceType.Query)
        {
            return SqlPrimaryFromMatches(part.Expression, schema, objectName, targetDatabase);
        }

        if (part.SourceType == PartitionSourceType.M)
        {
            return MExpressionMatches(part.Expression, schema, objectName, targetDatabase);
        }

        if (part.SourceType == PartitionSourceType.Entity)
        {
            var expr = part.Expression.Trim();
            return expr.Equals(objectName, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrWhiteSpace(schema) && expr.Equals($"{schema}.{objectName}", StringComparison.OrdinalIgnoreCase));
        }

        return false;
    }

    internal static bool SqlPrimaryFromMatches(string sql, string schema, string objectName, string? targetDatabase)
    {
        if (string.IsNullOrWhiteSpace(sql)) return false;

        // Strip block comments and line comments before matching FROM
        var cleaned = BlockCommentRegex().Replace(sql, " ");
        cleaned = LineCommentRegex().Replace(cleaned, " ");

        var m = SqlFromRegex().Match(cleaned);
        if (!m.Success) return false;

        var identRaw = m.Groups["ident"].Value;
        var parts = ParseSqlIdentifierParts(identRaw);
        if (parts.Count == 0) return false;

        string? parsedDb = null;
        string? parsedSchema = null;
        string parsedObj;

        if (parts.Count >= 3)
        {
            parsedDb = parts[^3];
            parsedSchema = parts[^2];
            parsedObj = parts[^1];
        }
        else if (parts.Count == 2)
        {
            parsedSchema = parts[0];
            parsedObj = parts[1];
        }
        else
        {
            parsedObj = parts[0];
        }

        if (!parsedObj.Equals(objectName, StringComparison.OrdinalIgnoreCase))
            return false;

        if (!string.IsNullOrWhiteSpace(parsedSchema) && !string.IsNullOrWhiteSpace(schema)
            && !parsedSchema.Equals(schema, StringComparison.OrdinalIgnoreCase))
            return false;

        if (!string.IsNullOrWhiteSpace(parsedDb) && !string.IsNullOrWhiteSpace(targetDatabase)
            && !parsedDb.Equals(targetDatabase.Trim(), StringComparison.OrdinalIgnoreCase))
            return false;

        return true;
    }

    internal static bool MExpressionMatches(string mExpr, string schema, string objectName, string? targetDatabase)
    {
        if (string.IsNullOrWhiteSpace(mExpr)) return false;

        // If M specifies Sql.Database("server", "db") for a different database, skip
        if (!string.IsNullOrWhiteSpace(targetDatabase))
        {
            var sqlDbMatch = MDatabaseCallRegex().Match(mExpr);
            if (sqlDbMatch.Success)
            {
                var mDb = sqlDbMatch.Groups["db"].Value.Trim();
                if (!string.IsNullOrWhiteSpace(mDb) && !mDb.Equals(targetDatabase.Trim(), StringComparison.OrdinalIgnoreCase))
                    return false;
            }
        }

        // Match {[Schema="dbo", Item="FactSales"]} or {[Item="FactSales", Schema="dbo"]}
        foreach (Match m in MSchemaItemRegex().Matches(mExpr))
        {
            var s = m.Groups["s"].Success ? m.Groups["s"].Value : m.Groups["s2"].Value;
            var n = m.Groups["n"].Success ? m.Groups["n"].Value : m.Groups["n2"].Value;
            if (n.Equals(objectName, StringComparison.OrdinalIgnoreCase)
                && (string.IsNullOrWhiteSpace(schema) || string.IsNullOrWhiteSpace(s) || s.Equals(schema, StringComparison.OrdinalIgnoreCase)))
                return true;
        }

        // Match {[Name="FactSales", Kind="Table"]} / Kind="View"
        foreach (Match m in MNameKindRegex().Matches(mExpr))
        {
            var n = m.Groups["n"].Success ? m.Groups["n"].Value : m.Groups["n2"].Value;
            if (n.Equals(objectName, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        // Match embedded SQL inside Query="..." or Value.NativeQuery(..., "SELECT ... FROM ...")
        if (mExpr.Contains("FROM", StringComparison.OrdinalIgnoreCase))
        {
            if (SqlPrimaryFromMatches(mExpr, schema, objectName, targetDatabase))
                return true;
        }

        return false;
    }

    private static List<string> ParseSqlIdentifierParts(string identRaw)
    {
        var result = new List<string>(3);
        foreach (Match m in SqlPartRegex().Matches(identRaw))
        {
            var val = m.Value.Trim();
            if ((val.StartsWith('[') && val.EndsWith(']'))
                || (val.StartsWith('"') && val.EndsWith('"'))
                || (val.StartsWith('`') && val.EndsWith('`')))
            {
                val = val[1..^1];
            }
            if (!string.IsNullOrWhiteSpace(val))
                result.Add(val);
        }
        return result;
    }

    private static string? ExtractDatabaseFromConnectionString(string connStr)
    {
        var m = ConnStrDbRegex().Match(connStr);
        return m.Success ? m.Groups["db"].Value.Trim().Trim('"', '\'') : null;
    }

    [GeneratedRegex(@"/\*[\s\S]*?\*/", RegexOptions.Compiled)]
    private static partial Regex BlockCommentRegex();

    [GeneratedRegex(@"--[^\r\n]*", RegexOptions.Compiled)]
    private static partial Regex LineCommentRegex();

    [GeneratedRegex(@"\bFROM\s+(?!\()(?<ident>(?:\[[^\]]+\]|""[^""]+""|`[^`]+`|[\w\u4e00-\u9fa5$#@]+)(?:\s*\.\s*(?:\[[^\]]+\]|""[^""]+""|`[^`]+`|[\w\u4e00-\u9fa5$#@]+)){0,2})", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex SqlFromRegex();

    [GeneratedRegex(@"\[[^\]]+\]|""[^""]+""|`[^`]+`|[\w\u4e00-\u9fa5$#@]+", RegexOptions.Compiled)]
    private static partial Regex SqlPartRegex();

    [GeneratedRegex(@"(?:Initial\s+Catalog|Database)\s*=\s*(?<db>[^;]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex ConnStrDbRegex();

    [GeneratedRegex(@"Sql\.Database\s*\(\s*""[^""]*""\s*,\s*""(?<db>[^""]+)""", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex MDatabaseCallRegex();

    [GeneratedRegex(@"\[\s*(?:Schema\s*=\s*""(?<s>[^""]+)""\s*,\s*Item\s*=\s*""(?<n>[^""]+)""|Item\s*=\s*""(?<n2>[^""]+)""\s*,\s*Schema\s*=\s*""(?<s2>[^""]+)"")\s*\]", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex MSchemaItemRegex();

    [GeneratedRegex(@"\[\s*(?:Name\s*=\s*""(?<n>[^""]+)""\s*,\s*Kind\s*=\s*""(?:Table|View)""|Kind\s*=\s*""(?:Table|View)""\s*,\s*Name\s*=\s*""(?<n2>[^""]+)"")\s*\]", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex MNameKindRegex();
}
