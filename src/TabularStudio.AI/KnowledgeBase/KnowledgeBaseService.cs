using Microsoft.Data.Sqlite;

namespace TabularStudio.AI.KnowledgeBase;

public sealed record KnowledgeArticle(
    string Id,
    string Category,
    string Title,
    string Summary,
    string Body,
    string Tags);

public sealed record KnowledgeSearchHit(
    string Id,
    string Category,
    string Title,
    string Snippet,
    string Tags);

/// <summary>
/// Built-in local SQLite FTS5 semantic modeling knowledge base powering offline
/// documentation lookup for both the UI search and AI/MCP search_knowledge_base tool.
/// </summary>
public sealed class KnowledgeBaseService
{
    private readonly string _dbPath;
    private readonly object _initLock = new();
    private bool _initialized;

    public KnowledgeBaseService(string? dbPath = null)
    {
        _dbPath = dbPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TabularStudio", "kb.sqlite");
    }

    public string DatabasePath => _dbPath;

    private void EnsureInitialized()
    {
        if (_initialized) return;
        lock (_initLock)
        {
            if (_initialized) return;
            var dir = Path.GetDirectoryName(_dbPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            using var conn = new SqliteConnection($"Data Source={_dbPath}");
            conn.Open();

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    CREATE TABLE IF NOT EXISTS articles (
                        id TEXT PRIMARY KEY,
                        category TEXT NOT NULL,
                        title TEXT NOT NULL,
                        summary TEXT NOT NULL,
                        body TEXT NOT NULL,
                        tags TEXT NOT NULL
                    );
                    CREATE VIRTUAL TABLE IF NOT EXISTS articles_fts USING fts5(
                        id UNINDEXED,
                        category,
                        title,
                        body,
                        tags,
                        tokenize='unicode61'
                    );
                    """;
                cmd.ExecuteNonQuery();
            }

            long count;
            using (var countCmd = conn.CreateCommand())
            {
                countCmd.CommandText = "SELECT COUNT(*) FROM articles;";
                count = (long)(countCmd.ExecuteScalar() ?? 0L);
            }

            if (count == 0)
            {
                SeedDefaultArticles(conn);
            }

            _initialized = true;
        }
    }

    public IReadOnlyList<KnowledgeSearchHit> Search(string query, int limit = 10)
    {
        EnsureInitialized();
        var results = new List<KnowledgeSearchHit>();
        using var conn = new SqliteConnection($"Data Source={_dbPath};Mode=ReadOnly");
        conn.Open();

        if (string.IsNullOrWhiteSpace(query))
        {
            using var allCmd = conn.CreateCommand();
            allCmd.CommandText = "SELECT id, category, title, summary, tags FROM articles LIMIT $lim;";
            allCmd.Parameters.AddWithValue("$lim", limit);
            using var r = allCmd.ExecuteReader();
            while (r.Read())
                results.Add(new KnowledgeSearchHit(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4)));
            return results;
        }

        // Sanitize FTS5 query tokens into prefix OR/AND query
        var terms = query.Split([' ', '\t', '-', '/', '.', ',', ';', ':', '"', '\''], StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length >= 2)
            .Select(t => $"\"{t.Replace("\"", "")}\"*")
            .ToList();
        var ftsExpr = terms.Count > 0 ? string.Join(" OR ", terms) : $"\"{query.Replace("\"", "")}\"";

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, category, title, snippet(articles_fts, 3, '[', ']', '...', 24), tags
            FROM articles_fts
            WHERE articles_fts MATCH $q
            ORDER BY bm25(articles_fts)
            LIMIT $lim;
            """;
        cmd.Parameters.AddWithValue("$q", ftsExpr);
        cmd.Parameters.AddWithValue("$lim", limit);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            results.Add(new KnowledgeSearchHit(
                reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4)));
        }
        return results;
    }

    public KnowledgeArticle? GetArticle(string id)
    {
        EnsureInitialized();
        using var conn = new SqliteConnection($"Data Source={_dbPath};Mode=ReadOnly");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, category, title, summary, body, tags FROM articles WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        using var r = cmd.ExecuteReader();
        return r.Read()
            ? new KnowledgeArticle(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5))
            : null;
    }

    private static void SeedDefaultArticles(SqliteConnection conn)
    {
        var docs = new KnowledgeArticle[]
        {
            new("dax-divide-best-practice", "DAX", "Use DIVIDE() Instead of '/' Operator",
                "Safe division avoids Infinity/NaN errors and improves Storage Engine performance.",
                "Always use DIVIDE(numerator, denominator[, alternateResult]) instead of '/' or IFERROR(a/b, 0). Returning BLANK() (omitting the 3rd argument) prevents dense matrix visual explosions in Power BI.",
                "dax,divide,iferror,performance,blank"),
            new("dax-filter-columns-not-tables", "DAX", "Filter Columns, Never Entire Tables Inside CALCULATE",
                "Avoid FILTER(Table, ...) inside CALCULATE; filter specific columns instead.",
                "Passing FILTER(Sales, Sales[Qty] > 5) inside CALCULATE forces the Formula Engine to materialize the entire expanded fact table. Rewrite as CALCULATE([Sales Amount], Sales[Qty] > 5) or FILTER(VALUES(Sales[Qty]), Sales[Qty] > 5).",
                "dax,calculate,filter,storage-engine,optimization"),
            new("dax-variables-caching", "DAX", "Cache Repeated Expressions with VAR / RETURN",
                "Store repeated measure or CALCULATE sub-expressions in VAR to avoid duplicate scans.",
                "DAX evaluates each VAR once in the definition context and reuses its scalar or table result in RETURN. Never repeat identical CALCULATE([Sales Amount], SAMEPERIODLASTYEAR('Date'[Date])) expressions in YoY % formulas.",
                "dax,var,return,performance,yoy"),
            new("dax-udfs-1702", "DAX", "Authoring DAX User-Defined Functions (UDFs) in Compat 1702+",
                "Package reusable parameterized DAX logic using dotted namespaces and VAL/EXPR modes.",
                "DAX UDFs require compatibility level 1702 or later. Use Area.SubArea.FunctionName naming, declare parameter passing modes (VAL for eager value, EXPR for unevaluated expression), and serialize each UDF as an individual file under functions/*.tmdl.",
                "dax,udf,daxlib,functions,tmdl"),
            new("tmdl-source-control", "Modeling", "TMDL (Tabular Model Definition Language) & Git Workflows",
                "Human-readable indentation-based semantic model serialization designed for Git PRs.",
                "TMDL splits a semantic model into database.tmdl, model.tmdl, relationships.tmdl, expressions.tmdl, tables/*.tmdl, roles/*.tmdl, perspectives/*.tmdl, and functions/*.tmdl. This eliminates JSON merge conflicts in team Git workflows.",
                "tmdl,git,pbip,source-control,serialization"),
            new("vertipaq-memory-tuning", "Performance", "VertiPaq Memory & Compression Optimization",
                "Reduce RAM footprint via column removal, IsAvailableInMDX=false, and fixed Decimal.",
                "High-cardinality string columns, floating-point Double columns, and unnecessary calculated columns dominate VertiPaq memory. Set IsAvailableInMdx = false on hidden foreign key and numeric columns, split DateTime into separate Date and Time columns, and avoid Auto Date/Time hidden tables.",
                "vertipaq,vpax,memory,compression,mdx,cardinality"),
            new("direct-lake-fabric", "Fabric", "Direct Lake on OneLake vs Direct Lake on SQL",
                "Architecture and fallback behavior for Microsoft Fabric Direct Lake semantic models.",
                "Direct Lake loads Delta Parquet columns directly from OneLake into VertiPaq memory on demand without scheduled imports. Configure DirectLakeBehavior (Automatic, DirectLakeOnly, DirectQueryOnly) to control fallback to SQL analytics endpoints.",
                "fabric,onelake,direct-lake,delta,parquet"),
            new("rls-ols-security", "Security", "Row-Level Security (RLS) and Object-Level Security (OLS)",
                "Apply RLS filters on dimension tables and verify role permissions.",
                "Always place RLS filter expressions on low-cardinality dimension tables (e.g. Store[Region] = \"EMEA\") so single-direction relationships propagate security to Fact tables cleanly. Avoid applying RLS directly on multi-million-row fact tables.",
                "rls,ols,security,roles,permissions"),
            new("csharp-scripting-macros", "Automation", "C# Scripting & Reusable Macros with Roslyn",
                "Automate bulk TOM edits via Model, Selected, FormatDax, and AnalyzeBpa.",
                "C# scripts run inside a single atomic Undo transaction and produce a full ModelDiffResult. Under enterprise governance, enabling BlockUnsafeScripts enforces a Roslyn AST sandbox blocking System.IO, System.Net, Process, and Reflection while permitting all pure semantic model automation.",
                "csharp,roslyn,scripting,macros,sandbox,automation"),
            new("mcp-server-agents", "AI & MCP", "Connecting External AI Agents via Built-In MCP Server",
                "Streamable HTTP Model Context Protocol server with token auth and 5-resource permissions.",
                "TabularStudio hosts a local Streamable HTTP MCP server at /mcp. External coding agents (Claude Code, VS Code, Cursor, Codex) inspect live TOM metadata, run BPA/DAX diagnostics, and execute audited C# scripts with atomic Undo rather than blindly editing raw files.",
                "mcp,ai,agents,claude,cursor,vscode,audit"),
            new("semantic-bridge-databricks", "Semantic Bridge", "Importing Databricks Metric Views into Tabular Models",
                "Translate Databricks Unity Catalog Metric View YAML definitions into DAX and M.",
                "Semantic Bridge parses Databricks Metric View YAML (source, joins, dimensions, measures), translates SQL aggregate expressions (SUM, COUNT DISTINCT, COUNT *) into DAX measures, generates DatabricksMultiCloud.Catalogs M partitions, and wires star-schema relationships.",
                "semantic-bridge,databricks,metric-view,yaml,sql-to-dax"),
            new("multi-calendar-time-intelligence", "Modeling", "Calendar Metadata & Multi-Calendar Time Intelligence",
                "Map fiscal, retail 4-4-5, and Gregorian calendars directly on Date tables.",
                "Configure Table.Calendars with explicit TimeUnit mappings (Year, Quarter, Month, Week, Date) and associated sort/label columns so calendar-based DAX time intelligence functions evaluate accurately without relying on implicit date hierarchies.",
                "calendar,time-intelligence,date-table,fiscal")
        };

        using var tx = conn.BeginTransaction();
        foreach (var d in docs)
        {
            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = """
                INSERT INTO articles (id, category, title, summary, body, tags)
                VALUES ($id, $cat, $title, $sum, $body, $tags);
                INSERT INTO articles_fts (id, category, title, body, tags)
                VALUES ($id, $cat, $title, $body, $tags);
                """;
            ins.Parameters.AddWithValue("$id", d.Id);
            ins.Parameters.AddWithValue("$cat", d.Category);
            ins.Parameters.AddWithValue("$title", d.Title);
            ins.Parameters.AddWithValue("$sum", d.Summary);
            ins.Parameters.AddWithValue("$body", d.Body);
            ins.Parameters.AddWithValue("$tags", d.Tags);
            ins.ExecuteNonQuery();
        }
        tx.Commit();
    }
}
