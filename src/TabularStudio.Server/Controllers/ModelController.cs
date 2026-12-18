using Microsoft.AspNetCore.Mvc;
using System.Text.RegularExpressions;
using TabularStudio.Core.Model;
using TabularStudio.Core.Samples;
using TabularStudio.Core.Serialization;
using TabularStudio.Core.TomBridge;
using TabularStudio.Server.Services;

namespace TabularStudio.Server.Controllers;

[ApiController]
[Route("api/model")]
public sealed class ModelController : ControllerBase
{
    private readonly WorkspaceSession _session;

    public ModelController(WorkspaceSession session)
    {
        _session = session;
    }

    [HttpGet]
    public IActionResult GetModel()
    {
        var model = _session.GetCurrentModel();
        var undo = _session.GetUndoManager();
        return Ok(new
        {
            version = _session.Version,
            connectedServer = _session.GetConnectedServer(),
            canUndo = undo.CanUndo,
            canRedo = undo.CanRedo,
            nextUndo = undo.NextUndoDescription,
            nextRedo = undo.NextRedoDescription,
            model
        });
    }

    [HttpGet("version")]
    public IActionResult GetVersion()
    {
        var model = _session.GetCurrentModel();
        return Ok(new
        {
            version = _session.Version,
            connectedServer = _session.GetConnectedServer(),
            modelName = model.Name,
            tableCount = model.Tables.Count,
            measureCount = model.AllMeasures.Count(),
            relationshipCount = model.Relationships.Count
        });
    }

    [HttpPost("sample")]
    public IActionResult LoadSample()
    {
        _session.SetModel(SampleModelFactory.CreateContosoRetailModel());
        return GetModel();
    }

    [HttpPost("new")]
    public IActionResult NewModel([FromBody] NewModelRequest req)
    {
        var model = new TabularModel
        {
            Name = string.IsNullOrWhiteSpace(req.Name) ? "NewSemanticModel" : req.Name,
            DatabaseName = string.IsNullOrWhiteSpace(req.Name) ? "NewSemanticModel" : req.Name,
            CompatibilityLevel = req.CompatibilityLevel > 0 ? req.CompatibilityLevel : 1702,
            Culture = string.IsNullOrWhiteSpace(req.Culture) ? "en-US" : req.Culture,
            DiscourageImplicitMeasures = true
        };
        _session.SetModel(model);
        return GetModel();
    }

    [HttpPost("open")]
    public IActionResult OpenFromPath([FromBody] PathRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Path)) return BadRequest(new { error = "Path is required." });
        var model = TmdlSerializer.LoadFromPath(req.Path);
        _session.SetModel(model);
        return GetModel();
    }

    [HttpPost("save")]
    public IActionResult SaveToPath([FromBody] SaveModelRequest req)
    {
        var model = _session.GetCurrentModel();
        var target = string.IsNullOrWhiteSpace(req.Path) ? model.SourcePath : req.Path;
        if (string.IsNullOrWhiteSpace(target))
            return BadRequest(new { error = "Target file or folder path is required." });

        var format = Enum.TryParse<SaveFormat>(req.Format, true, out var parsed) ? parsed : model.SaveFormat;
        TmdlSerializer.SaveToPath(model, target, format);
        return Ok(new { saved = true, path = target, format = format.ToString() });
    }

    [HttpGet("fs-browse")]
    public IActionResult BrowseLocalFileSystem([FromQuery] string? path = null)
    {
        var quickLinks = new List<object>();
        void AddQuick(string label, string? p)
        {
            if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
                quickLinks.Add(new { label, path = p });
        }
        AddQuick("桌面 / Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        AddQuick("文档 / Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        AddQuick("用户目录 / Home", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

        var drives = DriveInfo.GetDrives()
            .Where(d => d.IsReady)
            .Select(d => new { name = d.Name.TrimEnd('\\'), fullPath = d.RootDirectory.FullName })
            .ToList();

        if (string.IsNullOrWhiteSpace(path))
        {
            return Ok(new
            {
                currentPath = "",
                parentPath = (string?)null,
                drives,
                quickLinks,
                directories = drives.Select(d => new { name = d.fullPath, fullPath = d.fullPath }),
                files = Array.Empty<object>()
            });
        }

        var targetDir = path.Trim();
        if (System.IO.File.Exists(targetDir))
            targetDir = Path.GetDirectoryName(targetDir) ?? targetDir;
        if (!Directory.Exists(targetDir))
        {
            var parentFallback = Path.GetDirectoryName(targetDir);
            if (!string.IsNullOrWhiteSpace(parentFallback) && Directory.Exists(parentFallback))
                targetDir = parentFallback;
            else
                return BadRequest(new { error = $"Directory does not exist: {path}" });
        }

        var dirInfo = new DirectoryInfo(targetDir);
        var directories = new List<object>();
        try
        {
            foreach (var d in dirInfo.EnumerateDirectories().OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                if ((d.Attributes & (FileAttributes.System | FileAttributes.Hidden)) != 0) continue;
                directories.Add(new { name = d.Name, fullPath = d.FullName });
            }
        }
        catch { /* ignore access-denied subdirectories */ }

        var allowedExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".bim", ".pbip", ".pbit", ".tmdl", ".json" };
        var files = new List<object>();
        try
        {
            foreach (var f in dirInfo.EnumerateFiles().OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                if ((f.Attributes & (FileAttributes.System | FileAttributes.Hidden)) != 0) continue;
                if (!allowedExt.Contains(f.Extension)) continue;
                files.Add(new { name = f.Name, fullPath = f.FullName, sizeBytes = f.Length });
            }
        }
        catch { /* ignore access-denied files */ }

        return Ok(new
        {
            currentPath = dirInfo.FullName,
            parentPath = dirInfo.Parent?.FullName ?? "",
            drives,
            quickLinks,
            directories,
            files
        });
    }

    [HttpPost("fs-mkdir")]
    public IActionResult CreateLocalDirectory([FromBody] CreateDirRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ParentPath) || !Directory.Exists(req.ParentPath))
            return BadRequest(new { error = "Valid parent directory is required." });
        var safeName = (req.FolderName ?? "").Trim();
        if (string.IsNullOrWhiteSpace(safeName) || safeName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return BadRequest(new { error = "Invalid folder name." });

        var created = Path.Combine(req.ParentPath, safeName);
        Directory.CreateDirectory(created);
        return Ok(new { createdPath = created });
    }

    [HttpGet("export/bim")]
    public IActionResult ExportBim() =>
        Content(BimSerializer.Serialize(_session.GetCurrentModel()), "application/json");

    [HttpGet("export/tmsl")]
    public IActionResult ExportTmsl()
    {
        var tmsl = OfficialTomBridge.GenerateCreateOrReplaceTmsl(_session.GetCurrentModel());
        return Content(tmsl, "application/json");
    }

    [HttpPost("undo")]
    public IActionResult Undo()
    {
        _session.Undo();
        return GetModel();
    }

    [HttpPost("redo")]
    public IActionResult Redo()
    {
        _session.Redo();
        return GetModel();
    }

    [HttpPost("table")]
    public IActionResult AddTable([FromBody] CreateTableRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Name))
            return BadRequest(new { error = "表名不能为空。" });
        if (_session.GetCurrentModel().GetTable(req.Name.Trim()) is not null)
            return BadRequest(new { error = $"表 '{req.Name.Trim()}' 已存在于当前模型中，不能重复创建。" });

        var table = _session.Mutate($"Add Table '{req.Name.Trim()}'", m =>
        {
            var t = m.AddTable(req.Name.Trim(), req.Description, req.TableGroup);
            if (!string.IsNullOrWhiteSpace(req.PartitionExpression))
                t.AddPartition(req.Name.Trim(), req.IsCalculated ? PartitionSourceType.Calculated : PartitionSourceType.M, req.PartitionExpression);
            return t;
        });
        return Ok(new { created = table, state = _session.GetCurrentModel() });
    }

    [HttpPost("measure")]
    public IActionResult AddMeasure([FromBody] CreateMeasureRequest req)
    {
        var created = _session.Mutate($"Add Measure '{req.Name}'", m =>
        {
            var t = m.GetTable(req.TableName) ?? throw new KeyNotFoundException($"Table '{req.TableName}' not found.");
            return t.AddMeasure(req.Name, req.Expression ?? "0", req.DisplayFolder, req.FormatString, req.Description);
        });
        return Ok(new { created, model = _session.GetCurrentModel() });
    }

    [HttpPost("column")]
    public IActionResult AddColumn([FromBody] CreateColumnRequest req)
    {
        var created = _session.Mutate($"Add Column '{req.Name}'", m =>
        {
            var t = m.GetTable(req.TableName) ?? throw new KeyNotFoundException($"Table '{req.TableName}' not found.");
            var dt = Enum.TryParse<DataType>(req.DataType, true, out var d) ? d : DataType.String;
            return req.IsCalculated
                ? t.AddCalculatedColumn(req.Name, req.Expression ?? "BLANK()", dt, req.FormatString)
                : t.AddColumn(req.Name, dt, req.SourceColumn ?? req.Name, req.IsHidden, req.FormatString);
        });
        return Ok(new { created, model = _session.GetCurrentModel() });
    }

    [HttpPost("relationship")]
    public IActionResult AddRelationship([FromBody] CreateRelationshipRequest req)
    {
        var rel = _session.Mutate($"Add Relationship {req.FromTable}[{req.FromColumn}] -> {req.ToTable}[{req.ToColumn}]", m =>
        {
            if (string.Equals(req.FromTable, req.ToTable, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("A relationship cannot connect a table to itself.");

            var ft = m.GetTable(req.FromTable) ?? throw new KeyNotFoundException($"Source table '{req.FromTable}' not found.");
            var tt = m.GetTable(req.ToTable) ?? throw new KeyNotFoundException($"Target table '{req.ToTable}' not found.");
            if (!ft.Columns.Any(c => c.Name.Equals(req.FromColumn, StringComparison.OrdinalIgnoreCase)))
                throw new KeyNotFoundException($"Column '{req.FromColumn}' not found on '{ft.Name}'.");
            if (!tt.Columns.Any(c => c.Name.Equals(req.ToColumn, StringComparison.OrdinalIgnoreCase)))
                throw new KeyNotFoundException($"Column '{req.ToColumn}' not found on '{tt.Name}'.");

            var exists = m.Relationships.Any(r =>
                r.FromTable.Equals(ft.Name, StringComparison.OrdinalIgnoreCase) &&
                r.FromColumn.Equals(req.FromColumn, StringComparison.OrdinalIgnoreCase) &&
                r.ToTable.Equals(tt.Name, StringComparison.OrdinalIgnoreCase) &&
                r.ToColumn.Equals(req.ToColumn, StringComparison.OrdinalIgnoreCase));
            if (exists)
                throw new InvalidOperationException($"Relationship {ft.Name}[{req.FromColumn}] -> {tt.Name}[{req.ToColumn}] already exists.");

            var created = m.AddRelationship(
                ft.Name, req.FromColumn, tt.Name, req.ToColumn,
                Enum.TryParse<RelationshipCardinality>(req.FromCardinality, true, out var fc) ? fc : RelationshipCardinality.Many,
                Enum.TryParse<RelationshipCardinality>(req.ToCardinality, true, out var tc) ? tc : RelationshipCardinality.One,
                Enum.TryParse<CrossFilteringBehavior>(req.CrossFilteringBehavior, true, out var cb) ? cb : CrossFilteringBehavior.OneDirection,
                req.IsActive ?? true);
            if (Enum.TryParse<SecurityFilteringBehavior>(req.SecurityFilteringBehavior, true, out var sb))
                created.SecurityFilteringBehavior = sb;
            if (req.RelyOnReferentialIntegrity.HasValue)
                created.RelyOnReferentialIntegrity = req.RelyOnReferentialIntegrity.Value;
            return created;
        });
        return Ok(new { created = rel, model = _session.GetCurrentModel() });
    }

    [HttpPost("function")]
    public IActionResult AddFunction([FromBody] CreateFunctionRequest req)
    {
        var fn = _session.Mutate($"Add DAX UDF '{req.Name}'", m => m.AddFunction(req.Name, req.Expression, req.Description));
        return Ok(new { created = fn, model = _session.GetCurrentModel() });
    }

    [HttpPost("role")]
    public IActionResult AddRole([FromBody] CreateRoleRequest req)
    {
        var role = _session.Mutate($"Add Role '{req.Name}'", m =>
        {
            var r = m.AddRole(req.Name, Enum.TryParse<ModelPermission>(req.ModelPermission, true, out var mp) ? mp : ModelPermission.Read);
            r.Description = req.Description;
            return r;
        });
        return Ok(new { created = role, model = _session.GetCurrentModel() });
    }

    [HttpPost("datasource")]
    public IActionResult AddDataSource([FromBody] CreateDataSourceRequest req)
    {
        var ds = _session.Mutate($"Add DataSource '{req.Name}'", m =>
        {
            var created = new TabularDataSource
            {
                Name = string.IsNullOrWhiteSpace(req.Name) ? "SqlServer_DataSource" : req.Name.Trim(),
                Type = string.IsNullOrWhiteSpace(req.Type) ? "provider" : req.Type,
                Provider = req.Provider ?? "System.Data.SqlClient",
                ConnectionString = req.ConnectionString ?? "Data Source=localhost;Initial Catalog=master;Integrated Security=True;TrustServerCertificate=True;",
                ImpersonationMode = req.ImpersonationMode ?? "impersonateServiceAccount",
                Protocol = req.Protocol,
                Description = req.Description
            };
            m.DataSources.Add(created);
            return created;
        });
        return Ok(new { created = ds, model = _session.GetCurrentModel() });
    }

    [HttpPost("hierarchy")]
    public IActionResult AddHierarchy([FromBody] CreateHierarchyRequest req)
    {
        var created = _session.Mutate($"Add Hierarchy '{req.Name}' on '{req.TableName}'", m =>
        {
            var t = m.GetTable(req.TableName) ?? throw new KeyNotFoundException($"Table '{req.TableName}' not found.");
            if (req.LevelColumns is null || req.LevelColumns.Count == 0)
                throw new ArgumentException("At least one column is required for a hierarchy.");
            var h = t.AddHierarchy(req.Name.Trim(), req.LevelColumns.ToArray());
            h.DisplayFolder = string.IsNullOrWhiteSpace(req.DisplayFolder) ? null : req.DisplayFolder.Trim();
            h.Description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description.Trim();
            return h;
        });
        return Ok(new { created, model = _session.GetCurrentModel() });
    }

    [HttpPost("calculation-group")]
    public IActionResult AddCalculationGroup([FromBody] CreateCalculationGroupRequest req)
    {
        var created = _session.Mutate($"Add Calculation Group '{req.Name}'", m =>
        {
            if (m.GetTable(req.Name) is not null)
                throw new InvalidOperationException($"Table '{req.Name}' already exists.");
            m.DiscourageImplicitMeasures = true;
            var tbl = m.AddCalculationGroup(
                req.Name.Trim(),
                req.Precedence ?? 10,
                string.IsNullOrWhiteSpace(req.AttributeColumnName) ? "Calculation Item" : req.AttributeColumnName.Trim());
            tbl.CalculationGroup!.AddItem("Current", "SELECTEDMEASURE()", 0);
            return tbl;
        });
        return Ok(new { created, model = _session.GetCurrentModel() });
    }

    [HttpPost("calculation-item")]
    public IActionResult AddCalculationItem([FromBody] CreateCalculationItemRequest req)
    {
        var created = _session.Mutate($"Add Calculation Item '{req.Name}' on '{req.TableName}'", m =>
        {
            var t = m.GetTable(req.TableName) ?? throw new KeyNotFoundException($"Table '{req.TableName}' not found.");
            if (t.CalculationGroup is null)
                throw new InvalidOperationException($"Table '{t.Name}' is not a Calculation Group.");
            return t.CalculationGroup.AddItem(
                req.Name.Trim(),
                string.IsNullOrWhiteSpace(req.Expression) ? "SELECTEDMEASURE()" : req.Expression,
                req.Ordinal,
                string.IsNullOrWhiteSpace(req.FormatStringExpression) ? null : req.FormatStringExpression);
        });
        return Ok(new { created, model = _session.GetCurrentModel() });
    }

    [HttpPost("partition")]
    public IActionResult AddPartition([FromBody] CreatePartitionRequest req)
    {
        var created = _session.Mutate($"Add Partition '{req.Name}' on '{req.TableName}'", m =>
        {
            var t = m.GetTable(req.TableName) ?? throw new KeyNotFoundException($"Table '{req.TableName}' not found.");
            var st = Enum.TryParse<PartitionSourceType>(req.SourceType, true, out var parsedSt) ? parsedSt : PartitionSourceType.Query;
            var md = Enum.TryParse<ModeType>(req.Mode, true, out var parsedMd) ? parsedMd : ModeType.Import;
            return t.AddPartition(req.Name.Trim(), st, req.Expression ?? string.Empty, md, string.IsNullOrWhiteSpace(req.DataSourceName) ? null : req.DataSourceName);
        });
        return Ok(new { created, model = _session.GetCurrentModel() });
    }

    [HttpPost("expression")]
    public IActionResult AddNamedExpression([FromBody] CreateNamedExpressionRequest req)
    {
        var created = _session.Mutate($"Add Shared Expression '{req.Name}'", m =>
        {
            var ex = new TabularNamedExpression
            {
                Name = req.Name.Trim(),
                Kind = string.IsNullOrWhiteSpace(req.Kind) ? "m" : req.Kind,
                Expression = req.Expression ?? "\"value\" meta [IsParameterQuery=true, Type=\"Text\", IsParameterQueryRequired=true]",
                QueryGroup = string.IsNullOrWhiteSpace(req.QueryGroup) ? null : req.QueryGroup.Trim(),
                Description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description.Trim()
            };
            m.Expressions.Add(ex);
            return ex;
        });
        return Ok(new { created, model = _session.GetCurrentModel() });
    }

    [HttpPost("perspective")]
    public IActionResult AddPerspective([FromBody] CreatePerspectiveRequest req)
    {
        var p = _session.Mutate($"Add Perspective '{req.Name}'", m => m.AddPerspective(req.Name));
        return Ok(new { created = p, model = _session.GetCurrentModel() });
    }

    [HttpPut("perspective/toggle")]
    public IActionResult TogglePerspectiveMember([FromBody] TogglePerspectiveRequest req)
    {
        _session.Mutate($"Update Perspective '{req.PerspectiveName}'", m =>
        {
            var p = m.Perspectives.FirstOrDefault(x => x.Name.Equals(req.PerspectiveName, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException($"Perspective '{req.PerspectiveName}' not found.");

            var targetSet = req.MemberType.ToLowerInvariant() switch
            {
                "table" => p.IncludedTables,
                "column" => p.IncludedColumns,
                "measure" => p.IncludedMeasures,
                "hierarchy" => p.IncludedHierarchies,
                _ => throw new ArgumentException("Invalid memberType")
            };

            if (req.Included) targetSet.Add(req.MemberKey);
            else targetSet.Remove(req.MemberKey);
        });
        return GetModel();
    }

    [HttpPut("translation")]
    public IActionResult UpsertTranslation([FromBody] UpsertTranslationRequest req)
    {
        _session.Mutate($"Update Translation ({req.CultureName}) {req.ObjectKey}", m =>
        {
            var cult = m.Cultures.FirstOrDefault(c => c.Name.Equals(req.CultureName, StringComparison.OrdinalIgnoreCase));
            if (cult is null)
            {
                cult = new TabularCulture { Name = req.CultureName };
                m.Cultures.Add(cult);
            }
            cult.Translations[req.ObjectKey] = new TranslationEntry
            {
                TranslatedCaption = req.TranslatedCaption,
                TranslatedDescription = req.TranslatedDescription,
                TranslatedDisplayFolder = req.TranslatedDisplayFolder
            };
        });
        return GetModel();
    }

    [HttpPut("object/{id}")]
    public IActionResult UpdateObject(string id, [FromBody] Dictionary<string, object?> updates)
    {
        _session.Mutate($"Edit object {id}", m =>
        {
            var obj = m.FindById(id) ?? throw new KeyNotFoundException($"Object '{id}' not found.");
            ApplyUpdates(obj, updates);
        });
        return GetModel();
    }

    [HttpPost("batch-update")]
    public IActionResult BatchUpdateObjects([FromBody] BatchUpdateRequest req)
    {
        if (req.Ids is null || req.Ids.Count == 0 || req.Updates is null || req.Updates.Count == 0)
            return BadRequest(new { error = "Ids and Updates are required." });

        int updatedCount = _session.Mutate($"Batch edit {req.Ids.Count} object(s)", m =>
        {
            int count = 0;
            foreach (var id in req.Ids)
            {
                var obj = m.FindById(id);
                if (obj is null) continue;
                ApplyUpdates(obj, req.Updates);
                count++;
            }
            return count;
        });
        return Ok(new { updatedCount, workspace = BuildWorkspaceEnvelope() });
    }

    private object BuildWorkspaceEnvelope()
    {
        var model = _session.GetCurrentModel();
        var undo = _session.GetUndoManager();
        return new
        {
            version = _session.Version,
            connectedServer = _session.GetConnectedServer(),
            canUndo = undo.CanUndo,
            canRedo = undo.CanRedo,
            nextUndo = undo.NextUndoDescription,
            nextRedo = undo.NextRedoDescription,
            model
        };
    }

    [HttpDelete("object/{id}")]
    public IActionResult DeleteObject(string id)
    {
        _session.Mutate($"Delete object {id}", m =>
        {
            if (m.Tables.RemoveAll(t => t.Id == id) > 0) return;
            if (m.DataSources.RemoveAll(d => d.Id == id) > 0) return;
            if (m.Relationships.RemoveAll(r => r.Id == id) > 0) return;
            if (m.Roles.RemoveAll(r => r.Id == id) > 0) return;
            if (m.Perspectives.RemoveAll(p => p.Id == id) > 0) return;
            if (m.Functions.RemoveAll(f => f.Id == id) > 0) return;
            if (m.Expressions.RemoveAll(e => e.Id == id) > 0) return;
            if (m.Cultures.RemoveAll(c => c.Id == id) > 0) return;
            foreach (var t in m.Tables)
            {
                if (t.Columns.RemoveAll(c => c.Id == id) > 0) return;
                if (t.Measures.RemoveAll(ms => ms.Id == id) > 0) return;
                if (t.Hierarchies.RemoveAll(h => h.Id == id) > 0) return;
                if (t.Partitions.RemoveAll(p => p.Id == id) > 0) return;
                if (t.CalculationGroup?.CalculationItems.RemoveAll(ci => ci.Id == id) > 0) return;
            }
        });
        return GetModel();
    }

    [HttpPost("batch-rename")]
    public IActionResult BatchRename([FromBody] BatchRenameRequest req)
    {
        int count = _session.Mutate($"Batch Rename ({req.Find} -> {req.Replace})", m =>
        {
            int renamed = 0;
            IEnumerable<TabularObject> targets = req.TargetType.ToLowerInvariant() switch
            {
                "measure" => m.AllMeasures,
                "column" => m.AllColumns,
                "table" => m.Tables,
                _ => m.AllMeasures.Cast<TabularObject>().Concat(m.AllColumns)
            };

            foreach (var obj in targets)
            {
                var updated = req.UseRegex
                    ? Regex.Replace(obj.Name, req.Find, req.Replace ?? "")
                    : obj.Name.Replace(req.Find, req.Replace ?? "", StringComparison.OrdinalIgnoreCase);
                if (updated != obj.Name)
                {
                    obj.Name = updated;
                    renamed++;
                }
            }
            return renamed;
        });
        return Ok(new { renamedCount = count, model = _session.GetCurrentModel() });
    }

    private static void ApplyUpdates(TabularObject obj, Dictionary<string, object?> updates)
    {
        string? Str(string k) => updates.TryGetValue(k, out var v) ? v?.ToString() : null;
        bool? Bool(string k) => updates.TryGetValue(k, out var v) && v is not null && bool.TryParse(v.ToString(), out var b) ? b : null;

        if (Str("name") is { Length: > 0 } name) obj.Name = name;
        if (updates.ContainsKey("description")) obj.Description = Str("description");
        if (updates.ContainsKey("lineageTag")) obj.LineageTag = Str("lineageTag");

        switch (obj)
        {
            case TabularModel mdl:
                if (Str("databaseName") is { Length: > 0 } dbn) mdl.DatabaseName = dbn;
                if (Str("culture") is { } cult) mdl.Culture = cult;
                if (Bool("discourageImplicitMeasures") is { } dim) mdl.DiscourageImplicitMeasures = dim;
                if (updates.TryGetValue("compatibilityLevel", out var cl) && int.TryParse(cl?.ToString(), out var clv)) mdl.CompatibilityLevel = clv;
                if (Str("defaultMode") is { } dm && Enum.TryParse<ModeType>(dm, true, out var dmv))
                {
                    mdl.DefaultMode = dmv;
                    if (Bool("applyModeToAllTables") == true)
                    {
                        foreach (var t in mdl.Tables.Where(x => x.CalculationGroup is null))
                        {
                            foreach (var p in t.Partitions.Where(x => x.SourceType != PartitionSourceType.Calculated))
                                p.Mode = dmv;
                        }
                    }
                }
                if (Str("directLakeBehavior") is { } dlb && Enum.TryParse<DirectLakeBehavior>(dlb, true, out var dlbv)) mdl.DirectLakeBehavior = dlbv;
                break;

            case TabularTable tbl:
                if (Bool("isHidden") is { } th) tbl.IsHidden = th;
                if (Bool("isPrivate") is { } tp) tbl.IsPrivate = tp;
                if (updates.ContainsKey("tableGroup")) tbl.TableGroup = string.IsNullOrWhiteSpace(Str("tableGroup")) ? null : Str("tableGroup");
                if (updates.ContainsKey("dataCategory")) tbl.DataCategory = string.IsNullOrWhiteSpace(Str("dataCategory")) ? null : Str("dataCategory");
                if (tbl.CalculationGroup is not null && updates.TryGetValue("precedence", out var prec) && int.TryParse(prec?.ToString(), out var pv))
                    tbl.CalculationGroup.Precedence = pv;
                if ((Str("storageMode") ?? Str("mode")) is { } sm && Enum.TryParse<ModeType>(sm, true, out var smv))
                {
                    foreach (var p in tbl.Partitions.Where(x => x.SourceType != PartitionSourceType.Calculated))
                        p.Mode = smv;
                }
                break;

            case TabularMeasure ms:
                if (updates.ContainsKey("expression")) ms.Expression = Str("expression") ?? "";
                if (updates.ContainsKey("formatString")) ms.FormatString = string.IsNullOrWhiteSpace(Str("formatString")) ? null : Str("formatString");
                if (updates.ContainsKey("formatStringExpression")) ms.FormatStringExpression = string.IsNullOrWhiteSpace(Str("formatStringExpression")) ? null : Str("formatStringExpression");
                if (updates.ContainsKey("displayFolder")) ms.DisplayFolder = string.IsNullOrWhiteSpace(Str("displayFolder")) ? null : Str("displayFolder");
                if (updates.ContainsKey("detailRowsExpression")) ms.DetailRowsExpression = string.IsNullOrWhiteSpace(Str("detailRowsExpression")) ? null : Str("detailRowsExpression");
                if (Bool("isHidden") is { } mh) ms.IsHidden = mh;
                break;

            case TabularColumn col:
                if (updates.ContainsKey("expression")) col.Expression = Str("expression");
                if (updates.ContainsKey("sourceColumn")) col.SourceColumn = Str("sourceColumn");
                if (updates.ContainsKey("formatString")) col.FormatString = string.IsNullOrWhiteSpace(Str("formatString")) ? null : Str("formatString");
                if (updates.ContainsKey("displayFolder")) col.DisplayFolder = string.IsNullOrWhiteSpace(Str("displayFolder")) ? null : Str("displayFolder");
                if (updates.ContainsKey("sortByColumn")) col.SortByColumn = string.IsNullOrWhiteSpace(Str("sortByColumn")) ? null : Str("sortByColumn");
                if (updates.ContainsKey("dataCategory")) col.DataCategory = string.IsNullOrWhiteSpace(Str("dataCategory")) ? null : Str("dataCategory");
                if (updates.ContainsKey("encodingHint")) col.EncodingHint = string.IsNullOrWhiteSpace(Str("encodingHint")) ? null : Str("encodingHint");
                if (Bool("isHidden") is { } ch) col.IsHidden = ch;
                if (Bool("isKey") is { } ck) col.IsKey = ck;
                if (Bool("isUnique") is { } cu) col.IsUnique = cu;
                if (Bool("isNullable") is { } cn) col.IsNullable = cn;
                if (Bool("isAvailableInMdx") is { } mdx) col.IsAvailableInMdx = mdx;
                if (Str("dataType") is { } dt && Enum.TryParse<DataType>(dt, true, out var dtv)) col.DataType = dtv;
                if (Str("summarizeBy") is { } sb && Enum.TryParse<SummarizeBy>(sb, true, out var sbv)) col.SummarizeBy = sbv;
                break;

            case TabularPartition part:
                if (updates.ContainsKey("expression")) part.Expression = Str("expression") ?? "";
                if (Str("mode") is { } md && Enum.TryParse<ModeType>(md, true, out var mv)) part.Mode = mv;
                if (Str("sourceType") is { } st && Enum.TryParse<PartitionSourceType>(st, true, out var stv)) part.SourceType = stv;
                if (updates.ContainsKey("dataSourceName")) part.DataSourceName = string.IsNullOrWhiteSpace(Str("dataSourceName")) ? null : Str("dataSourceName");
                if (updates.ContainsKey("schemaName")) part.SchemaName = string.IsNullOrWhiteSpace(Str("schemaName")) ? null : Str("schemaName");
                if (updates.ContainsKey("entityName")) part.EntityName = string.IsNullOrWhiteSpace(Str("entityName")) ? null : Str("entityName");
                break;

            case TabularCalculationItem ci:
                if (updates.ContainsKey("expression")) ci.Expression = Str("expression") ?? "";
                if (updates.ContainsKey("formatStringExpression")) ci.FormatStringExpression = string.IsNullOrWhiteSpace(Str("formatStringExpression")) ? null : Str("formatStringExpression");
                if (updates.TryGetValue("ordinal", out var ord) && int.TryParse(ord?.ToString(), out var ov)) ci.Ordinal = ov;
                break;

            case TabularRelationship rel:
                if (Str("fromTable") is { Length: > 0 } ft) rel.FromTable = ft;
                if (Str("fromColumn") is { Length: > 0 } fcol) rel.FromColumn = fcol;
                if (Str("toTable") is { Length: > 0 } tt) rel.ToTable = tt;
                if (Str("toColumn") is { Length: > 0 } tcol) rel.ToColumn = tcol;
                if (Bool("isActive") is { } ra) rel.IsActive = ra;
                if (Bool("relyOnReferentialIntegrity") is { } ri) rel.RelyOnReferentialIntegrity = ri;
                if (Str("crossFilteringBehavior") is { } cb && Enum.TryParse<CrossFilteringBehavior>(cb, true, out var cbv)) rel.CrossFilteringBehavior = cbv;
                if (Str("securityFilteringBehavior") is { } sfb && Enum.TryParse<SecurityFilteringBehavior>(sfb, true, out var sfbv)) rel.SecurityFilteringBehavior = sfbv;
                if (Str("fromCardinality") is { } fc && Enum.TryParse<RelationshipCardinality>(fc, true, out var fcv)) rel.FromCardinality = fcv;
                if (Str("toCardinality") is { } tc && Enum.TryParse<RelationshipCardinality>(tc, true, out var tcv)) rel.ToCardinality = tcv;
                break;

            case TabularDataSource ds:
                if (Str("type") is { Length: > 0 } dst) ds.Type = dst;
                if (updates.ContainsKey("provider")) ds.Provider = string.IsNullOrWhiteSpace(Str("provider")) ? null : Str("provider");
                if (updates.ContainsKey("connectionString")) ds.ConnectionString = string.IsNullOrWhiteSpace(Str("connectionString")) ? null : Str("connectionString");
                if (updates.ContainsKey("impersonationMode")) ds.ImpersonationMode = string.IsNullOrWhiteSpace(Str("impersonationMode")) ? null : Str("impersonationMode");
                if (updates.ContainsKey("protocol")) ds.Protocol = string.IsNullOrWhiteSpace(Str("protocol")) ? null : Str("protocol");
                if (updates.ContainsKey("addressServer"))
                {
                    var s = Str("addressServer");
                    if (string.IsNullOrWhiteSpace(s)) ds.Address.Remove("server");
                    else ds.Address["server"] = s;
                }
                if (updates.ContainsKey("addressDatabase"))
                {
                    var d = Str("addressDatabase");
                    if (string.IsNullOrWhiteSpace(d)) ds.Address.Remove("database");
                    else ds.Address["database"] = d;
                }
                break;

            case TabularHierarchy hier:
                if (updates.ContainsKey("displayFolder")) hier.DisplayFolder = string.IsNullOrWhiteSpace(Str("displayFolder")) ? null : Str("displayFolder");
                if (Bool("isHidden") is { } hh) hier.IsHidden = hh;
                break;

            case TabularDaxFunction fn:
                if (updates.ContainsKey("expression")) fn.Expression = Str("expression") ?? "";
                break;

            case TabularNamedExpression ne:
                if (updates.ContainsKey("expression")) ne.Expression = Str("expression") ?? "";
                if (updates.ContainsKey("kind") && Str("kind") is { Length: > 0 } nk) ne.Kind = nk;
                if (updates.ContainsKey("queryGroup")) ne.QueryGroup = string.IsNullOrWhiteSpace(Str("queryGroup")) ? null : Str("queryGroup");
                break;

            case TabularRole role:
                if (Str("modelPermission") is { } mp && Enum.TryParse<ModelPermission>(mp, true, out var mpv)) role.ModelPermission = mpv;
                break;
        }
    }
}

public sealed record CreateDataSourceRequest(string Name, string? Type, string? Provider, string? ConnectionString, string? ImpersonationMode, string? Protocol, string? Description);

public sealed record NewModelRequest(string Name, int CompatibilityLevel = 1702, string Culture = "en-US");
public sealed record PathRequest(string Path);
public sealed record CreateDirRequest(string ParentPath, string FolderName);
public sealed record SaveModelRequest(string? Path, string? Format);
public sealed record CreateTableRequest(string Name, string? Description, string? TableGroup, bool IsCalculated, string? PartitionExpression);
public sealed record CreateMeasureRequest(string TableName, string Name, string? Expression, string? DisplayFolder, string? FormatString, string? Description);
public sealed record CreateColumnRequest(string TableName, string Name, string? DataType, bool IsCalculated, string? Expression, string? SourceColumn, bool IsHidden, string? FormatString);
public sealed record CreateRelationshipRequest(
    string FromTable,
    string FromColumn,
    string ToTable,
    string ToColumn,
    string? FromCardinality = null,
    string? ToCardinality = null,
    string? CrossFilteringBehavior = null,
    bool? IsActive = null,
    string? SecurityFilteringBehavior = null,
    bool? RelyOnReferentialIntegrity = null);
public sealed record CreateFunctionRequest(string Name, string Expression, string? Description);
public sealed record CreateRoleRequest(string Name, string? ModelPermission, string? Description);
public sealed record CreatePerspectiveRequest(string Name);
public sealed record TogglePerspectiveRequest(string PerspectiveName, string MemberType, string MemberKey, bool Included);
public sealed record UpsertTranslationRequest(string CultureName, string ObjectKey, string? TranslatedCaption, string? TranslatedDescription, string? TranslatedDisplayFolder);
public sealed record BatchRenameRequest(string TargetType, string Find, string? Replace, bool UseRegex);
public sealed record BatchUpdateRequest(List<string> Ids, Dictionary<string, object?> Updates);
public sealed record CreateHierarchyRequest(string TableName, string Name, List<string> LevelColumns, string? DisplayFolder = null, string? Description = null);
public sealed record CreateCalculationGroupRequest(string Name, string? AttributeColumnName = null, int? Precedence = 10);
public sealed record CreateCalculationItemRequest(string TableName, string Name, string? Expression = null, string? FormatStringExpression = null, int? Ordinal = null);
public sealed record CreatePartitionRequest(string TableName, string Name, string SourceType, string? Expression = null, string? Mode = "Import", string? DataSourceName = null);
public sealed record CreateNamedExpressionRequest(string Name, string? Kind = "m", string? Expression = null, string? QueryGroup = null, string? Description = null);
