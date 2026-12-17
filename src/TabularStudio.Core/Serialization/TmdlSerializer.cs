using System.IO.Compression;
using System.Text;
using System.Text.Json;
using TabularStudio.Core.Model;

namespace TabularStudio.Core.Serialization;

/// <summary>
/// Clean-room Tabular Model Definition Language (TMDL) serializer/deserializer supporting
/// database.tmdl, model.tmdl, relationships.tmdl, expressions.tmdl, tables/*.tmdl,
/// roles/*.tmdl, perspectives/*.tmdl, and per-file DAX UDF functions/*.tmdl.
/// Also handles Save-to-Folder, .pbip/.pbism, and .pbit archives.
/// </summary>
public static class TmdlSerializer
{
    public static void SaveToTmdlFolder(TabularModel model, string folderPath)
    {
        Directory.CreateDirectory(folderPath);
        var tablesDir = Path.Combine(folderPath, "tables");
        var rolesDir = Path.Combine(folderPath, "roles");
        var perspDir = Path.Combine(folderPath, "perspectives");
        var funcsDir = Path.Combine(folderPath, "functions");

        // database.tmdl
        var dbSb = new StringBuilder();
        dbSb.AppendLine($"database {QuoteId(model.DatabaseName)}");
        dbSb.AppendLine($"\tcompatibilityLevel: {model.CompatibilityLevel}");
        File.WriteAllText(Path.Combine(folderPath, "database.tmdl"), dbSb.ToString(), Encoding.UTF8);

        // model.tmdl
        var mSb = new StringBuilder();
        mSb.AppendLine($"model {QuoteId(model.Name)}");
        mSb.AppendLine($"\tculture: {model.Culture}");
        mSb.AppendLine($"\tdefaultPowerBIDataSourceVersion: {model.DefaultPowerBIDataSourceVersion}");
        mSb.AppendLine($"\tdefaultMode: {model.DefaultMode.ToString().ToLowerInvariant()}");
        if (model.DiscourageImplicitMeasures)
            mSb.AppendLine("\tdiscourageImplicitMeasures");
        foreach (var (k, v) in model.Annotations)
            mSb.AppendLine($"\tannotation {k} = {v}");
        mSb.AppendLine();
        foreach (var t in model.Tables)
            mSb.AppendLine($"ref table {QuoteId(t.Name)}");
        foreach (var r in model.Roles)
            mSb.AppendLine($"ref role {QuoteId(r.Name)}");
        foreach (var p in model.Perspectives)
            mSb.AppendLine($"ref perspective {QuoteId(p.Name)}");
        File.WriteAllText(Path.Combine(folderPath, "model.tmdl"), mSb.ToString(), Encoding.UTF8);

        // tables/*.tmdl
        Directory.CreateDirectory(tablesDir);
        foreach (var table in model.Tables)
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(table.Description))
                sb.AppendLine($"/// {table.Description.Replace("\n", "\n/// ")}");
            sb.AppendLine($"table {QuoteId(table.Name)}");
            if (table.IsHidden) sb.AppendLine("\tisHidden");
            if (!string.IsNullOrEmpty(table.DataCategory)) sb.AppendLine($"\tdataCategory: {table.DataCategory}");
            if (!string.IsNullOrEmpty(table.TableGroup)) sb.AppendLine($"\tannotation TabularEditor_TableGroup = {table.TableGroup}");

            if (table.CalculationGroup is { } cg)
            {
                sb.AppendLine();
                sb.AppendLine("\tcalculationGroup");
                sb.AppendLine($"\t\tprecedence: {cg.Precedence}");
                foreach (var ci in cg.CalculationItems.OrderBy(i => i.Ordinal))
                {
                    sb.AppendLine();
                    sb.AppendLine($"\t\tcalculationItem {QuoteId(ci.Name)} =");
                    WriteIndentedExpression(sb, ci.Expression, "\t\t\t");
                    sb.AppendLine($"\t\t\tordinal: {ci.Ordinal}");
                    if (!string.IsNullOrEmpty(ci.FormatStringExpression))
                        sb.AppendLine($"\t\t\tformatStringDefinition = {ci.FormatStringExpression}");
                }
            }

            foreach (var m in table.Measures)
            {
                sb.AppendLine();
                if (!string.IsNullOrWhiteSpace(m.Description))
                    sb.AppendLine($"\t/// {m.Description.Replace("\n", "\n\t/// ")}");
                if (!m.Expression.Contains('\n'))
                    sb.AppendLine($"\tmeasure {QuoteId(m.Name)} = {m.Expression}");
                else
                {
                    sb.AppendLine($"\tmeasure {QuoteId(m.Name)} = ```");
                    WriteIndentedExpression(sb, m.Expression, "\t\t");
                    sb.AppendLine("\t\t```");
                }
                if (!string.IsNullOrEmpty(m.FormatString)) sb.AppendLine($"\t\tformatString: {m.FormatString}");
                if (!string.IsNullOrEmpty(m.DisplayFolder)) sb.AppendLine($"\t\tdisplayFolder: {m.DisplayFolder}");
                if (m.IsHidden) sb.AppendLine("\t\tisHidden");
            }

            foreach (var col in table.Columns)
            {
                sb.AppendLine();
                if (!string.IsNullOrWhiteSpace(col.Description))
                    sb.AppendLine($"\t/// {col.Description.Replace("\n", "\n\t/// ")}");
                if (col.ColumnType == ColumnType.Calculated && !string.IsNullOrEmpty(col.Expression))
                    sb.AppendLine($"\tcolumn {QuoteId(col.Name)} = {col.Expression}");
                else
                    sb.AppendLine($"\tcolumn {QuoteId(col.Name)}");

                sb.AppendLine($"\t\tdataType: {col.DataType.ToString().ToLowerInvariant()}");
                if (!string.IsNullOrEmpty(col.SourceColumn)) sb.AppendLine($"\t\tsourceColumn: {col.SourceColumn}");
                if (!string.IsNullOrEmpty(col.FormatString)) sb.AppendLine($"\t\tformatString: {col.FormatString}");
                if (!string.IsNullOrEmpty(col.DisplayFolder)) sb.AppendLine($"\t\tdisplayFolder: {col.DisplayFolder}");
                if (!string.IsNullOrEmpty(col.SortByColumn)) sb.AppendLine($"\t\tsortByColumn: {col.SortByColumn}");
                if (col.SummarizeBy != SummarizeBy.Default) sb.AppendLine($"\t\tsummarizeBy: {col.SummarizeBy.ToString().ToLowerInvariant()}");
                if (col.IsHidden) sb.AppendLine("\t\tisHidden");
                if (col.IsKey) sb.AppendLine("\t\tisKey");
                if (!col.IsAvailableInMdx) sb.AppendLine("\t\tisAvailableInMdx: false");
            }

            foreach (var h in table.Hierarchies)
            {
                sb.AppendLine();
                sb.AppendLine($"\thierarchy {QuoteId(h.Name)}");
                if (!string.IsNullOrEmpty(h.DisplayFolder)) sb.AppendLine($"\t\tdisplayFolder: {h.DisplayFolder}");
                foreach (var lvl in h.Levels.OrderBy(l => l.Ordinal))
                {
                    sb.AppendLine($"\t\tlevel {QuoteId(lvl.Name)}");
                    sb.AppendLine($"\t\t\tcolumn: {lvl.ColumnName}");
                }
            }

            foreach (var part in table.Partitions)
            {
                sb.AppendLine();
                sb.AppendLine($"\tpartition {QuoteId(part.Name)} = {part.SourceType.ToString().ToLowerInvariant()}");
                sb.AppendLine($"\t\tmode: {part.Mode.ToString().ToLowerInvariant()}");
                if (!string.IsNullOrEmpty(part.DataSourceName))
                    sb.AppendLine($"\t\tdataSource: {QuoteId(part.DataSourceName)}");
                if (!string.IsNullOrEmpty(part.Expression))
                {
                    sb.AppendLine("\t\tsource =");
                    WriteIndentedExpression(sb, part.Expression, "\t\t\t");
                }
            }

            File.WriteAllText(Path.Combine(tablesDir, $"{SanitizeFileName(table.Name)}.tmdl"), sb.ToString(), Encoding.UTF8);
        }

        // relationships.tmdl
        if (model.Relationships.Count > 0)
        {
            var rSb = new StringBuilder();
            foreach (var r in model.Relationships)
            {
                rSb.AppendLine($"relationship {QuoteId(r.Name)}");
                rSb.AppendLine($"\tfromColumn: {QuoteId(r.FromTable)}.{QuoteId(r.FromColumn)}");
                rSb.AppendLine($"\ttoColumn: {QuoteId(r.ToTable)}.{QuoteId(r.ToColumn)}");
                if (r.CrossFilteringBehavior != CrossFilteringBehavior.OneDirection)
                    rSb.AppendLine($"\tcrossFilteringBehavior: {r.CrossFilteringBehavior}");
                if (!r.IsActive) rSb.AppendLine("\tisActive: false");
                rSb.AppendLine();
            }
            File.WriteAllText(Path.Combine(folderPath, "relationships.tmdl"), rSb.ToString(), Encoding.UTF8);
        }

        // dataSources.tmdl
        if (model.DataSources.Count > 0)
        {
            var dsSb = new StringBuilder();
            foreach (var ds in model.DataSources)
            {
                dsSb.AppendLine($"dataSource {QuoteId(ds.Name)}");
                dsSb.AppendLine($"\ttype: {ds.Type}");
                if (!string.IsNullOrEmpty(ds.Provider)) dsSb.AppendLine($"\tprovider: {ds.Provider}");
                if (!string.IsNullOrEmpty(ds.ConnectionString)) dsSb.AppendLine($"\tconnectionString: {ds.ConnectionString}");
                if (!string.IsNullOrEmpty(ds.ImpersonationMode)) dsSb.AppendLine($"\timpersonationMode: {ds.ImpersonationMode}");
                if (!string.IsNullOrEmpty(ds.Protocol)) dsSb.AppendLine($"\tprotocol: {ds.Protocol}");
                dsSb.AppendLine();
            }
            File.WriteAllText(Path.Combine(folderPath, "dataSources.tmdl"), dsSb.ToString(), Encoding.UTF8);
        }

        // expressions.tmdl
        if (model.Expressions.Count > 0)
        {
            var eSb = new StringBuilder();
            foreach (var ex in model.Expressions)
            {
                eSb.AppendLine($"expression {QuoteId(ex.Name)} =");
                WriteIndentedExpression(eSb, ex.Expression, "\t\t");
                if (!string.IsNullOrEmpty(ex.QueryGroup)) eSb.AppendLine($"\tqueryGroup: {ex.QueryGroup}");
                eSb.AppendLine();
            }
            File.WriteAllText(Path.Combine(folderPath, "expressions.tmdl"), eSb.ToString(), Encoding.UTF8);
        }

        // roles/*.tmdl
        if (model.Roles.Count > 0)
        {
            Directory.CreateDirectory(rolesDir);
            foreach (var role in model.Roles)
            {
                var sb = new StringBuilder();
                sb.AppendLine($"role {QuoteId(role.Name)}");
                sb.AppendLine($"\tmodelPermission: {role.ModelPermission.ToString().ToLowerInvariant()}");
                foreach (var tp in role.TablePermissions)
                    sb.AppendLine($"\ttablePermission {QuoteId(tp.TableName)} = {tp.FilterExpression}");
                File.WriteAllText(Path.Combine(rolesDir, $"{SanitizeFileName(role.Name)}.tmdl"), sb.ToString(), Encoding.UTF8);
            }
        }

        // perspectives/*.tmdl
        if (model.Perspectives.Count > 0)
        {
            Directory.CreateDirectory(perspDir);
            foreach (var p in model.Perspectives)
            {
                var sb = new StringBuilder();
                sb.AppendLine($"perspective {QuoteId(p.Name)}");
                foreach (var tn in p.IncludedTables)
                {
                    sb.AppendLine($"\tperspectiveTable {QuoteId(tn)}");
                    foreach (var c in p.IncludedColumns.Where(x => x.StartsWith(tn + ".", StringComparison.OrdinalIgnoreCase)))
                        sb.AppendLine($"\t\tperspectiveColumn {QuoteId(c[(tn.Length + 1)..])}");
                    foreach (var m in p.IncludedMeasures.Where(x => x.StartsWith(tn + ".", StringComparison.OrdinalIgnoreCase)))
                        sb.AppendLine($"\t\tperspectiveMeasure {QuoteId(m[(tn.Length + 1)..])}");
                }
                File.WriteAllText(Path.Combine(perspDir, $"{SanitizeFileName(p.Name)}.tmdl"), sb.ToString(), Encoding.UTF8);
            }
        }

        // functions/*.tmdl (Per-file UDF serialization, TE 3.27+ parity!)
        if (model.Functions.Count > 0)
        {
            Directory.CreateDirectory(funcsDir);
            foreach (var fn in model.Functions)
            {
                var sb = new StringBuilder();
                if (!string.IsNullOrWhiteSpace(fn.Description))
                    sb.AppendLine($"/// {fn.Description}");
                sb.AppendLine($"function {QuoteId(fn.Name)} = ```");
                WriteIndentedExpression(sb, fn.Expression, "\t");
                sb.AppendLine("\t```");
                File.WriteAllText(Path.Combine(funcsDir, $"{SanitizeFileName(fn.Name)}.tmdl"), sb.ToString(), Encoding.UTF8);
            }
        }
    }

    public static TabularModel LoadFromTmdlFolder(string folderPath)
    {
        var model = new TabularModel
        {
            SourcePath = folderPath,
            SourceType = ModelSourceType.TmdlFolder,
            SaveFormat = SaveFormat.Tmdl
        };

        var dbFile = Path.Combine(folderPath, "database.tmdl");
        if (File.Exists(dbFile))
        {
            foreach (var line in File.ReadAllLines(dbFile))
            {
                var trimmed = line.Trim();
                if (trimmed.StartsWith("database ", StringComparison.OrdinalIgnoreCase))
                    model.DatabaseName = UnquoteId(trimmed["database ".Length..]);
                else if (trimmed.StartsWith("compatibilityLevel:", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(trimmed["compatibilityLevel:".Length..].Trim(), out var lvl))
                    model.CompatibilityLevel = lvl;
            }
        }

        var modelFile = Path.Combine(folderPath, "model.tmdl");
        if (File.Exists(modelFile))
        {
            foreach (var line in File.ReadAllLines(modelFile))
            {
                var trimmed = line.Trim();
                if (trimmed.StartsWith("model ", StringComparison.OrdinalIgnoreCase))
                    model.Name = UnquoteId(trimmed["model ".Length..]);
                else if (trimmed.StartsWith("culture:", StringComparison.OrdinalIgnoreCase))
                    model.Culture = trimmed["culture:".Length..].Trim();
                else if (trimmed.StartsWith("defaultPowerBIDataSourceVersion:", StringComparison.OrdinalIgnoreCase))
                    model.DefaultPowerBIDataSourceVersion = trimmed["defaultPowerBIDataSourceVersion:".Length..].Trim();
                else if (trimmed.Equals("discourageImplicitMeasures", StringComparison.OrdinalIgnoreCase))
                    model.DiscourageImplicitMeasures = true;
                else if (trimmed.StartsWith("annotation ", StringComparison.OrdinalIgnoreCase))
                    ParseAnnotation(trimmed, model.Annotations);
            }
        }

        var tablesDir = Path.Combine(folderPath, "tables");
        if (Directory.Exists(tablesDir))
        {
            foreach (var file in Directory.GetFiles(tablesDir, "*.tmdl").OrderBy(f => f))
            {
                var table = ParseTableTmdl(File.ReadAllLines(file));
                if (table is not null) model.Tables.Add(table);
            }
        }

        var relFile = Path.Combine(folderPath, "relationships.tmdl");
        if (File.Exists(relFile))
            ParseRelationshipsTmdl(File.ReadAllLines(relFile), model.Relationships);

        var dsFile = Path.Combine(folderPath, "dataSources.tmdl");
        if (File.Exists(dsFile))
            ParseDataSourcesTmdl(File.ReadAllLines(dsFile), model.DataSources);

        var expFile = Path.Combine(folderPath, "expressions.tmdl");
        if (File.Exists(expFile))
            ParseExpressionsTmdl(File.ReadAllLines(expFile), model.Expressions);

        var rolesDir = Path.Combine(folderPath, "roles");
        if (Directory.Exists(rolesDir))
        {
            foreach (var file in Directory.GetFiles(rolesDir, "*.tmdl"))
                ParseRoleTmdl(File.ReadAllLines(file), model.Roles);
        }

        var perspDir = Path.Combine(folderPath, "perspectives");
        if (Directory.Exists(perspDir))
        {
            foreach (var file in Directory.GetFiles(perspDir, "*.tmdl"))
                ParsePerspectiveTmdl(File.ReadAllLines(file), model.Perspectives);
        }

        var funcsDir = Path.Combine(folderPath, "functions");
        if (Directory.Exists(funcsDir))
        {
            foreach (var file in Directory.GetFiles(funcsDir, "*.tmdl"))
                ParseFunctionTmdl(File.ReadAllLines(file), model.Functions);
        }

        model.NormalizeParentLinks();
        return model;
    }

    /// <summary>
    /// Unified loader supporting .bim, TMDL folders, .pbip/.pbism projects, Save-to-Folder, and .pbit archives.
    /// </summary>
    public static TabularModel LoadFromPath(string path)
    {
        if (Directory.Exists(path))
        {
            // Check for TMDL definition subfolder (PBIP structure)
            var defDir = Path.Combine(path, "definition");
            if (File.Exists(Path.Combine(defDir, "model.tmdl")))
                return LoadFromTmdlFolder(defDir);
            if (File.Exists(Path.Combine(path, "model.tmdl")))
                return LoadFromTmdlFolder(path);
            if (File.Exists(Path.Combine(path, "model.bim")))
                return LoadBimFile(Path.Combine(path, "model.bim"));
            if (File.Exists(Path.Combine(path, "database.json")))
                return LoadFromJsonFolder(path);

            throw new FileNotFoundException($"No recognizable TMDL, .bim, or Tabular folder model found in '{path}'.");
        }

        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".bim") return LoadBimFile(path);
        if (ext == ".pbit") return LoadPbitFile(path);
        if (ext == ".pbip" || ext == ".pbism")
        {
            var dir = Path.GetDirectoryName(path)!;
            var semanticModelDirs = Directory.GetDirectories(dir, "*.SemanticModel");
            var targetDir = semanticModelDirs.FirstOrDefault() ?? dir;
            var loaded = LoadFromPath(targetDir);
            loaded.SourceType = ModelSourceType.Pbip;
            loaded.SourcePath = path;
            return loaded;
        }
        if (ext == ".tmdl")
        {
            var dir = Path.GetDirectoryName(path)!;
            if (Path.GetFileName(dir).Equals("tables", StringComparison.OrdinalIgnoreCase))
                dir = Directory.GetParent(dir)!.FullName;
            return LoadFromTmdlFolder(dir);
        }

        throw new NotSupportedException($"Unsupported semantic model file type: '{ext}'.");
    }

    public static void SaveToPath(TabularModel model, string path, SaveFormat format)
    {
        model.SourcePath = path;
        model.SaveFormat = format;
        switch (format)
        {
            case SaveFormat.Bim:
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, BimSerializer.Serialize(model), Encoding.UTF8);
                break;
            case SaveFormat.Tmdl:
            case SaveFormat.Pbip:
                SaveToTmdlFolder(model, path);
                break;
            case SaveFormat.Folder:
                SaveToJsonFolder(model, path);
                break;
            default:
                throw new NotSupportedException($"Save format {format} is not supported directly.");
        }
    }

    private static TabularModel LoadBimFile(string filePath)
    {
        var model = BimSerializer.Deserialize(File.ReadAllText(filePath, Encoding.UTF8));
        model.SourcePath = filePath;
        model.SourceType = ModelSourceType.BimFile;
        model.SaveFormat = SaveFormat.Bim;
        return model;
    }

    private static TabularModel LoadPbitFile(string filePath)
    {
        using var zip = ZipFile.OpenRead(filePath);
        var schemaEntry = zip.GetEntry("DataModelSchema")
            ?? throw new InvalidDataException("PBIT archive does not contain a DataModelSchema entry.");
        using var stream = schemaEntry.Open();
        using var reader = new StreamReader(stream, Encoding.Unicode);
        var json = reader.ReadToEnd();
        var model = BimSerializer.Deserialize(json);
        model.SourcePath = filePath;
        model.SourceType = ModelSourceType.Pbit;
        model.SaveFormat = SaveFormat.Pbit;
        return model;
    }

    private static void SaveToJsonFolder(TabularModel model, string folderPath)
    {
        Directory.CreateDirectory(folderPath);
        var opts = new JsonSerializerOptions { WriteIndented = true };
        File.WriteAllText(Path.Combine(folderPath, "database.json"),
            JsonSerializer.Serialize(new { model.DatabaseName, model.CompatibilityLevel, model.Name, model.Culture }, opts));
        var tDir = Path.Combine(folderPath, "tables");
        Directory.CreateDirectory(tDir);
        foreach (var t in model.Tables)
            File.WriteAllText(Path.Combine(tDir, $"{SanitizeFileName(t.Name)}.json"), JsonSerializer.Serialize(t, opts));
        File.WriteAllText(Path.Combine(folderPath, "relationships.json"), JsonSerializer.Serialize(model.Relationships, opts));
        File.WriteAllText(Path.Combine(folderPath, "roles.json"), JsonSerializer.Serialize(model.Roles, opts));
        File.WriteAllText(Path.Combine(folderPath, "perspectives.json"), JsonSerializer.Serialize(model.Perspectives, opts));
        File.WriteAllText(Path.Combine(folderPath, "functions.json"), JsonSerializer.Serialize(model.Functions, opts));
    }

    private static TabularModel LoadFromJsonFolder(string folderPath)
    {
        var model = new TabularModel { SourcePath = folderPath, SourceType = ModelSourceType.Folder, SaveFormat = SaveFormat.Folder };
        var dbPath = Path.Combine(folderPath, "database.json");
        if (File.Exists(dbPath))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(dbPath));
            var r = doc.RootElement;
            if (r.TryGetProperty("DatabaseName", out var dn)) model.DatabaseName = dn.GetString() ?? model.DatabaseName;
            if (r.TryGetProperty("Name", out var n)) model.Name = n.GetString() ?? model.Name;
            if (r.TryGetProperty("CompatibilityLevel", out var cl)) model.CompatibilityLevel = cl.GetInt32();
            if (r.TryGetProperty("Culture", out var c)) model.Culture = c.GetString() ?? model.Culture;
        }
        var tDir = Path.Combine(folderPath, "tables");
        if (Directory.Exists(tDir))
            foreach (var f in Directory.GetFiles(tDir, "*.json"))
                if (JsonSerializer.Deserialize<TabularTable>(File.ReadAllText(f)) is { } t) model.Tables.Add(t);
        var rPath = Path.Combine(folderPath, "relationships.json");
        if (File.Exists(rPath) && JsonSerializer.Deserialize<List<TabularRelationship>>(File.ReadAllText(rPath)) is { } rels)
            model.Relationships = rels;
        var fPath = Path.Combine(folderPath, "functions.json");
        if (File.Exists(fPath) && JsonSerializer.Deserialize<List<TabularDaxFunction>>(File.ReadAllText(fPath)) is { } fns)
            model.Functions = fns;
        model.NormalizeParentLinks();
        return model;
    }

    private static TabularTable? ParseTableTmdl(string[] lines)
    {
        TabularTable? table = null;
        TabularColumn? currentCol = null;
        TabularMeasure? currentMeasure = null;
        TabularPartition? currentPart = null;
        TabularHierarchy? currentHier = null;
        TabularCalculationItem? currentCalcItem = null;
        bool inBacktickBlock = false;
        bool inPartitionSource = false;
        bool inCalcItemExpr = false;
        var exprBuffer = new StringBuilder();
        var pendingDesc = new List<string>();

        void FlushBuffers()
        {
            if (inPartitionSource && currentPart is not null)
            {
                currentPart.Expression = exprBuffer.ToString().TrimEnd();
                exprBuffer.Clear();
                inPartitionSource = false;
            }
            if (inCalcItemExpr && currentCalcItem is not null)
            {
                currentCalcItem.Expression = exprBuffer.ToString().TrimEnd();
                exprBuffer.Clear();
                inCalcItemExpr = false;
            }
        }

        for (int i = 0; i < lines.Length; i++)
        {
            var raw = lines[i];
            var trimmed = raw.Trim();

            if (inBacktickBlock)
            {
                if (trimmed == "```")
                {
                    if (currentMeasure is not null) currentMeasure.Expression = exprBuffer.ToString().TrimEnd();
                    exprBuffer.Clear();
                    inBacktickBlock = false;
                }
                else
                {
                    exprBuffer.AppendLine(raw.StartsWith("\t\t") ? raw[2..] : trimmed);
                }
                continue;
            }

            if (inPartitionSource && (raw.StartsWith("\t\t\t") || string.IsNullOrWhiteSpace(trimmed)))
            {
                exprBuffer.AppendLine(raw.StartsWith("\t\t\t") ? raw[3..] : string.Empty);
                continue;
            }
            else if (inPartitionSource)
            {
                FlushBuffers();
            }

            if (inCalcItemExpr && raw.StartsWith("\t\t\t") && !trimmed.StartsWith("ordinal:") && !trimmed.StartsWith("formatStringDefinition"))
            {
                exprBuffer.AppendLine(raw[3..]);
                continue;
            }
            else if (inCalcItemExpr)
            {
                FlushBuffers();
            }

            if (string.IsNullOrWhiteSpace(trimmed)) continue;
            if (trimmed.StartsWith("///"))
            {
                pendingDesc.Add(trimmed[3..].Trim());
                continue;
            }

            string? TakeDesc()
            {
                if (pendingDesc.Count == 0) return null;
                var d = string.Join(Environment.NewLine, pendingDesc);
                pendingDesc.Clear();
                return d;
            }

            if (trimmed.StartsWith("table ", StringComparison.OrdinalIgnoreCase) && !raw.StartsWith('\t'))
            {
                table = new TabularTable { Name = UnquoteId(trimmed["table ".Length..]), Description = TakeDesc() };
                currentCol = null; currentMeasure = null; currentPart = null; currentHier = null; currentCalcItem = null;
                continue;
            }

            if (table is null) continue;

            if (trimmed.StartsWith("measure ", StringComparison.OrdinalIgnoreCase))
            {
                currentCol = null; currentPart = null; currentHier = null; currentCalcItem = null;
                var rest = trimmed["measure ".Length..];
                var eqIdx = rest.IndexOf('=');
                var name = eqIdx >= 0 ? UnquoteId(rest[..eqIdx].Trim()) : UnquoteId(rest);
                var exprPart = eqIdx >= 0 ? rest[(eqIdx + 1)..].Trim() : string.Empty;
                currentMeasure = new TabularMeasure { TableName = table.Name, Name = name, Description = TakeDesc() };
                if (exprPart == "```")
                {
                    inBacktickBlock = true;
                    exprBuffer.Clear();
                }
                else
                {
                    currentMeasure.Expression = exprPart;
                }
                table.Measures.Add(currentMeasure);
                continue;
            }

            if (trimmed.StartsWith("column ", StringComparison.OrdinalIgnoreCase) && raw.StartsWith('\t') && !raw.StartsWith("\t\t"))
            {
                currentMeasure = null; currentPart = null; currentHier = null; currentCalcItem = null;
                var rest = trimmed["column ".Length..];
                var eqIdx = rest.IndexOf('=');
                currentCol = new TabularColumn
                {
                    TableName = table.Name,
                    Name = eqIdx >= 0 ? UnquoteId(rest[..eqIdx].Trim()) : UnquoteId(rest),
                    ColumnType = eqIdx >= 0 ? ColumnType.Calculated : ColumnType.Data,
                    Expression = eqIdx >= 0 ? rest[(eqIdx + 1)..].Trim() : null,
                    Description = TakeDesc()
                };
                table.Columns.Add(currentCol);
                continue;
            }

            if (trimmed.StartsWith("partition ", StringComparison.OrdinalIgnoreCase))
            {
                currentMeasure = null; currentCol = null; currentHier = null; currentCalcItem = null;
                var rest = trimmed["partition ".Length..];
                var eqIdx = rest.IndexOf('=');
                var name = eqIdx >= 0 ? UnquoteId(rest[..eqIdx].Trim()) : UnquoteId(rest);
                var srcStr = eqIdx >= 0 ? rest[(eqIdx + 1)..].Trim() : "m";
                currentPart = new TabularPartition
                {
                    TableName = table.Name,
                    Name = name,
                    SourceType = Enum.TryParse<PartitionSourceType>(srcStr, true, out var st) ? st : PartitionSourceType.M
                };
                table.Partitions.Add(currentPart);
                continue;
            }

            if (trimmed.StartsWith("hierarchy ", StringComparison.OrdinalIgnoreCase))
            {
                currentMeasure = null; currentCol = null; currentPart = null; currentCalcItem = null;
                currentHier = new TabularHierarchy { TableName = table.Name, Name = UnquoteId(trimmed["hierarchy ".Length..]) };
                table.Hierarchies.Add(currentHier);
                continue;
            }

            if (trimmed.Equals("calculationGroup", StringComparison.OrdinalIgnoreCase))
            {
                table.CalculationGroup ??= new TabularCalculationGroup { TableName = table.Name };
                currentMeasure = null; currentCol = null; currentPart = null; currentHier = null;
                continue;
            }

            if (trimmed.StartsWith("calculationItem ", StringComparison.OrdinalIgnoreCase) && table.CalculationGroup is not null)
            {
                var rest = trimmed["calculationItem ".Length..];
                var eqIdx = rest.IndexOf('=');
                var name = eqIdx >= 0 ? UnquoteId(rest[..eqIdx].Trim()) : UnquoteId(rest);
                var exprPart = eqIdx >= 0 ? rest[(eqIdx + 1)..].Trim() : string.Empty;
                currentCalcItem = new TabularCalculationItem
                {
                    TableName = table.Name,
                    Name = name,
                    Ordinal = table.CalculationGroup.CalculationItems.Count,
                    Expression = exprPart
                };
                table.CalculationGroup.CalculationItems.Add(currentCalcItem);
                if (string.IsNullOrEmpty(exprPart))
                {
                    inCalcItemExpr = true;
                    exprBuffer.Clear();
                }
                continue;
            }

            // Property lines
            if (currentCalcItem is not null)
            {
                if (trimmed.StartsWith("ordinal:", StringComparison.OrdinalIgnoreCase) && int.TryParse(trimmed["ordinal:".Length..].Trim(), out var ord))
                    currentCalcItem.Ordinal = ord;
                else if (trimmed.StartsWith("formatStringDefinition =", StringComparison.OrdinalIgnoreCase))
                    currentCalcItem.FormatStringExpression = trimmed["formatStringDefinition =".Length..].Trim();
            }
            else if (currentMeasure is not null)
            {
                if (trimmed.StartsWith("formatString:", StringComparison.OrdinalIgnoreCase))
                    currentMeasure.FormatString = trimmed["formatString:".Length..].Trim();
                else if (trimmed.StartsWith("displayFolder:", StringComparison.OrdinalIgnoreCase))
                    currentMeasure.DisplayFolder = trimmed["displayFolder:".Length..].Trim();
                else if (trimmed.Equals("isHidden", StringComparison.OrdinalIgnoreCase))
                    currentMeasure.IsHidden = true;
            }
            else if (currentCol is not null)
            {
                if (trimmed.StartsWith("dataType:", StringComparison.OrdinalIgnoreCase)
                    && Enum.TryParse<DataType>(trimmed["dataType:".Length..].Trim(), true, out var dt))
                    currentCol.DataType = dt;
                else if (trimmed.StartsWith("sourceColumn:", StringComparison.OrdinalIgnoreCase))
                    currentCol.SourceColumn = trimmed["sourceColumn:".Length..].Trim();
                else if (trimmed.StartsWith("formatString:", StringComparison.OrdinalIgnoreCase))
                    currentCol.FormatString = trimmed["formatString:".Length..].Trim();
                else if (trimmed.StartsWith("displayFolder:", StringComparison.OrdinalIgnoreCase))
                    currentCol.DisplayFolder = trimmed["displayFolder:".Length..].Trim();
                else if (trimmed.StartsWith("sortByColumn:", StringComparison.OrdinalIgnoreCase))
                    currentCol.SortByColumn = trimmed["sortByColumn:".Length..].Trim();
                else if (trimmed.StartsWith("summarizeBy:", StringComparison.OrdinalIgnoreCase)
                    && Enum.TryParse<SummarizeBy>(trimmed["summarizeBy:".Length..].Trim(), true, out var sb))
                    currentCol.SummarizeBy = sb;
                else if (trimmed.Equals("isHidden", StringComparison.OrdinalIgnoreCase))
                    currentCol.IsHidden = true;
                else if (trimmed.Equals("isKey", StringComparison.OrdinalIgnoreCase))
                    currentCol.IsKey = true;
                else if (trimmed.StartsWith("isAvailableInMdx:", StringComparison.OrdinalIgnoreCase))
                    currentCol.IsAvailableInMdx = !trimmed.EndsWith("false", StringComparison.OrdinalIgnoreCase);
            }
            else if (currentPart is not null)
            {
                if (trimmed.StartsWith("mode:", StringComparison.OrdinalIgnoreCase)
                    && Enum.TryParse<ModeType>(trimmed["mode:".Length..].Trim(), true, out var mt))
                    currentPart.Mode = mt;
                else if (trimmed.StartsWith("dataSource:", StringComparison.OrdinalIgnoreCase))
                    currentPart.DataSourceName = UnquoteId(trimmed["dataSource:".Length..].Trim());
                else if (trimmed.StartsWith("source =", StringComparison.OrdinalIgnoreCase))
                {
                    var rest = trimmed["source =".Length..].Trim();
                    if (!string.IsNullOrEmpty(rest)) currentPart.Expression = rest;
                    else { inPartitionSource = true; exprBuffer.Clear(); }
                }
            }
            else if (currentHier is not null)
            {
                if (trimmed.StartsWith("displayFolder:", StringComparison.OrdinalIgnoreCase))
                    currentHier.DisplayFolder = trimmed["displayFolder:".Length..].Trim();
                else if (trimmed.StartsWith("level ", StringComparison.OrdinalIgnoreCase))
                    currentHier.Levels.Add(new TabularLevel { Name = UnquoteId(trimmed["level ".Length..]), Ordinal = currentHier.Levels.Count });
                else if (trimmed.StartsWith("column:", StringComparison.OrdinalIgnoreCase) && currentHier.Levels.Count > 0)
                    currentHier.Levels[^1].ColumnName = trimmed["column:".Length..].Trim();
            }
            else
            {
                if (trimmed.Equals("isHidden", StringComparison.OrdinalIgnoreCase)) table.IsHidden = true;
                else if (trimmed.StartsWith("dataCategory:", StringComparison.OrdinalIgnoreCase))
                    table.DataCategory = trimmed["dataCategory:".Length..].Trim();
                else if (trimmed.StartsWith("precedence:", StringComparison.OrdinalIgnoreCase)
                    && table.CalculationGroup is not null && int.TryParse(trimmed["precedence:".Length..].Trim(), out var pr))
                    table.CalculationGroup.Precedence = pr;
                else if (trimmed.StartsWith("annotation ", StringComparison.OrdinalIgnoreCase))
                {
                    ParseAnnotation(trimmed, table.Annotations);
                    if (table.Annotations.TryGetValue("TabularEditor_TableGroup", out var tg)) table.TableGroup = tg;
                }
            }
        }

        FlushBuffers();
        return table;
    }

    private static void ParseRelationshipsTmdl(string[] lines, List<TabularRelationship> list)
    {
        TabularRelationship? cur = null;
        foreach (var raw in lines)
        {
            var t = raw.Trim();
            if (string.IsNullOrWhiteSpace(t)) continue;
            if (t.StartsWith("relationship ", StringComparison.OrdinalIgnoreCase))
            {
                cur = new TabularRelationship { Name = UnquoteId(t["relationship ".Length..]) };
                list.Add(cur);
            }
            else if (cur is not null)
            {
                if (t.StartsWith("fromColumn:", StringComparison.OrdinalIgnoreCase))
                    (cur.FromTable, cur.FromColumn) = SplitTableCol(t["fromColumn:".Length..].Trim());
                else if (t.StartsWith("toColumn:", StringComparison.OrdinalIgnoreCase))
                    (cur.ToTable, cur.ToColumn) = SplitTableCol(t["toColumn:".Length..].Trim());
                else if (t.StartsWith("crossFilteringBehavior:", StringComparison.OrdinalIgnoreCase)
                    && Enum.TryParse<CrossFilteringBehavior>(t["crossFilteringBehavior:".Length..].Trim(), true, out var cb))
                    cur.CrossFilteringBehavior = cb;
                else if (t.StartsWith("isActive:", StringComparison.OrdinalIgnoreCase))
                    cur.IsActive = !t.EndsWith("false", StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    private static void ParseExpressionsTmdl(string[] lines, List<TabularNamedExpression> list)
    {
        TabularNamedExpression? cur = null;
        var sb = new StringBuilder();
        foreach (var raw in lines)
        {
            var t = raw.Trim();
            if (t.StartsWith("expression ", StringComparison.OrdinalIgnoreCase) && !raw.StartsWith('\t'))
            {
                if (cur is not null) { cur.Expression = sb.ToString().Trim(); sb.Clear(); }
                var rest = t["expression ".Length..];
                var eq = rest.IndexOf('=');
                cur = new TabularNamedExpression { Name = UnquoteId(eq >= 0 ? rest[..eq].Trim() : rest) };
                if (eq >= 0 && rest[(eq + 1)..].Trim() is { Length: > 0 } inline) sb.AppendLine(inline);
                list.Add(cur);
            }
            else if (cur is not null)
            {
                if (t.StartsWith("queryGroup:", StringComparison.OrdinalIgnoreCase))
                    cur.QueryGroup = t["queryGroup:".Length..].Trim();
                else if (!string.IsNullOrWhiteSpace(t))
                    sb.AppendLine(raw.StartsWith("\t\t") ? raw[2..] : t);
            }
        }
        if (cur is not null) cur.Expression = sb.ToString().Trim();
    }

    private static void ParseRoleTmdl(string[] lines, List<TabularRole> list)
    {
        TabularRole? cur = null;
        foreach (var raw in lines)
        {
            var t = raw.Trim();
            if (t.StartsWith("role ", StringComparison.OrdinalIgnoreCase))
            {
                cur = new TabularRole { Name = UnquoteId(t["role ".Length..]) };
                list.Add(cur);
            }
            else if (cur is not null)
            {
                if (t.StartsWith("modelPermission:", StringComparison.OrdinalIgnoreCase)
                    && Enum.TryParse<ModelPermission>(t["modelPermission:".Length..].Trim(), true, out var mp))
                    cur.ModelPermission = mp;
                else if (t.StartsWith("tablePermission ", StringComparison.OrdinalIgnoreCase))
                {
                    var rest = t["tablePermission ".Length..];
                    var eq = rest.IndexOf('=');
                    var tbl = UnquoteId(eq >= 0 ? rest[..eq].Trim() : rest);
                    cur.TablePermissions.Add(new TabularTablePermission
                    {
                        Name = tbl,
                        TableName = tbl,
                        FilterExpression = eq >= 0 ? rest[(eq + 1)..].Trim() : string.Empty
                    });
                }
            }
        }
    }

    private static void ParsePerspectiveTmdl(string[] lines, List<TabularPerspective> list)
    {
        TabularPerspective? cur = null;
        string? curTable = null;
        foreach (var raw in lines)
        {
            var t = raw.Trim();
            if (t.StartsWith("perspective ", StringComparison.OrdinalIgnoreCase))
            {
                cur = new TabularPerspective { Name = UnquoteId(t["perspective ".Length..]) };
                list.Add(cur);
            }
            else if (cur is not null)
            {
                if (t.StartsWith("perspectiveTable ", StringComparison.OrdinalIgnoreCase))
                {
                    curTable = UnquoteId(t["perspectiveTable ".Length..]);
                    cur.IncludedTables.Add(curTable);
                }
                else if (curTable is not null && t.StartsWith("perspectiveColumn ", StringComparison.OrdinalIgnoreCase))
                    cur.IncludedColumns.Add($"{curTable}.{UnquoteId(t["perspectiveColumn ".Length..])}");
                else if (curTable is not null && t.StartsWith("perspectiveMeasure ", StringComparison.OrdinalIgnoreCase))
                    cur.IncludedMeasures.Add($"{curTable}.{UnquoteId(t["perspectiveMeasure ".Length..])}");
            }
        }
    }

    private static void ParseFunctionTmdl(string[] lines, List<TabularDaxFunction> list)
    {
        string? desc = null;
        TabularDaxFunction? fn = null;
        bool inBlock = false;
        var sb = new StringBuilder();
        foreach (var raw in lines)
        {
            var t = raw.Trim();
            if (inBlock)
            {
                if (t == "```")
                {
                    if (fn is not null) fn.Expression = sb.ToString().TrimEnd();
                    sb.Clear(); inBlock = false;
                }
                else sb.AppendLine(raw.StartsWith('\t') ? raw[1..] : raw);
                continue;
            }
            if (t.StartsWith("///")) { desc = t[3..].Trim(); continue; }
            if (t.StartsWith("function ", StringComparison.OrdinalIgnoreCase))
            {
                var rest = t["function ".Length..];
                var eq = rest.IndexOf('=');
                var name = UnquoteId(eq >= 0 ? rest[..eq].Trim() : rest);
                var expr = eq >= 0 ? rest[(eq + 1)..].Trim() : string.Empty;
                fn = new TabularDaxFunction { Name = name, Description = desc };
                if (expr == "```") { inBlock = true; sb.Clear(); }
                else fn.Expression = expr;
                list.Add(fn);
                desc = null;
            }
        }
    }

    private static void ParseDataSourcesTmdl(string[] lines, List<TabularDataSource> list)
    {
        TabularDataSource? current = null;
        foreach (var raw in lines)
        {
            var t = raw.Trim();
            if (string.IsNullOrEmpty(t)) continue;
            if (t.StartsWith("dataSource ", StringComparison.OrdinalIgnoreCase))
            {
                current = new TabularDataSource { Name = UnquoteId(t["dataSource ".Length..]) };
                list.Add(current);
            }
            else if (current is not null)
            {
                if (t.StartsWith("type:", StringComparison.OrdinalIgnoreCase))
                    current.Type = t["type:".Length..].Trim();
                else if (t.StartsWith("provider:", StringComparison.OrdinalIgnoreCase))
                    current.Provider = t["provider:".Length..].Trim();
                else if (t.StartsWith("connectionString:", StringComparison.OrdinalIgnoreCase))
                    current.ConnectionString = t["connectionString:".Length..].Trim();
                else if (t.StartsWith("impersonationMode:", StringComparison.OrdinalIgnoreCase))
                    current.ImpersonationMode = t["impersonationMode:".Length..].Trim();
                else if (t.StartsWith("protocol:", StringComparison.OrdinalIgnoreCase))
                    current.Protocol = t["protocol:".Length..].Trim();
            }
        }
    }

    private static (string Table, string Column) SplitTableCol(string expr)
    {
        int dotIdx = -1;
        bool inQuotes = false;
        for (int i = 0; i < expr.Length; i++)
        {
            if (expr[i] == '\'') inQuotes = !inQuotes;
            else if (expr[i] == '.' && !inQuotes) { dotIdx = i; break; }
        }
        if (dotIdx < 0) return (UnquoteId(expr), string.Empty);
        return (UnquoteId(expr[..dotIdx]), UnquoteId(expr[(dotIdx + 1)..]));
    }

    private static void ParseAnnotation(string line, Dictionary<string, string> target)
    {
        var rest = line["annotation ".Length..];
        var eq = rest.IndexOf('=');
        if (eq > 0) target[rest[..eq].Trim()] = rest[(eq + 1)..].Trim();
    }

    private static void WriteIndentedExpression(StringBuilder sb, string expr, string indent)
    {
        foreach (var line in expr.Replace("\r\n", "\n").Split('\n'))
            sb.AppendLine(string.IsNullOrEmpty(line) ? string.Empty : indent + line);
    }

    private static string QuoteId(string id) =>
        id.Any(c => char.IsWhiteSpace(c) || c == '.' || c == '-' || c == '\'' || c == ':')
            ? $"'{id.Replace("'", "''")}'"
            : id;

    private static string UnquoteId(string id)
    {
        id = id.Trim();
        if (id.Length >= 2 && id[0] == '\'' && id[^1] == '\'')
            return id[1..^1].Replace("''", "'");
        return id;
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
    }
}
