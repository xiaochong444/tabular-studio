using TabularStudio.AI.Tools;
using TabularStudio.Core.Model;
using TabularStudio.Core.Samples;
using TabularStudio.Core.TomBridge;
using TabularStudio.Core.Undo;

namespace TabularStudio.Server.Services;

/// <summary>
/// Thread-safe singleton managing the active semantic model session, atomic Undo/Redo history,
/// and live server connection metadata shared across REST controllers, Roslyn scripts, AI, and MCP.
/// </summary>
public sealed class WorkspaceSession : IWorkspaceModelAccessor
{
    private readonly object _gate = new();
    private TabularModel _model;
    private readonly UndoManager _undo = new(100);
    private string? _connectedServer;
    private AsConnectionInfo? _connectionInfo;
    private long _version = 1;

    public WorkspaceSession()
    {
        _model = SampleModelFactory.CreateContosoRetailModel();
    }

    public long Version { get { lock (_gate) return _version; } }

    public TabularModel GetCurrentModel()
    {
        lock (_gate) return _model;
    }

    public UndoManager GetUndoManager() => _undo;

    public string? GetConnectedServer()
    {
        lock (_gate) return _connectedServer;
    }

    public AsConnectionInfo? GetConnectionInfo()
    {
        lock (_gate) return _connectionInfo;
    }

    public void SetConnectedServer(string? connectedServer, string? databaseName = null)
    {
        var connInfo = string.IsNullOrWhiteSpace(connectedServer) ? null : AsConnectionInfo.FromInput(connectedServer);
        SetConnectedServer(connInfo, databaseName);
    }

    public void SetConnectedServer(AsConnectionInfo? connectionInfo, string? databaseName = null)
    {
        lock (_gate)
        {
            _connectionInfo = connectionInfo;
            _connectedServer = connectionInfo?.ToSafeDisplayString();
            if (!string.IsNullOrWhiteSpace(databaseName))
            {
                _model.DatabaseName = databaseName;
                _model.ServerName = _connectedServer;
                if (connectionInfo is not null)
                    _model.SourceType = ModelSourceType.Database;
            }
            _version++;
        }
    }

    public void UpdateServerBaseline(DateTime? lastSchemaUpdateUtc, int? serverCompatibilityLevel, bool syncModelCompatibilityLevel = false)
    {
        lock (_gate)
        {
            bool changed = false;
            if (lastSchemaUpdateUtc.HasValue)
            {
                _model.ServerLastSchemaUpdateUtc = lastSchemaUpdateUtc;
                changed = true;
            }
            if (serverCompatibilityLevel.HasValue)
            {
                _model.ServerCompatibilityLevel = serverCompatibilityLevel;
                if (syncModelCompatibilityLevel && serverCompatibilityLevel.Value > 0)
                    _model.CompatibilityLevel = serverCompatibilityLevel.Value;
                changed = true;
            }
            if (changed)
                _version++;
        }
    }

    public void SetModel(TabularModel model, string? connectedServer = null)
    {
        var connInfo = string.IsNullOrWhiteSpace(connectedServer) ? null : AsConnectionInfo.FromInput(connectedServer);
        SetModel(model, connInfo);
    }

    public void SetModel(TabularModel model, AsConnectionInfo? connectionInfo)
    {
        lock (_gate)
        {
            model.NormalizeParentLinks();
            _model = model;
            _connectionInfo = connectionInfo;
            _connectedServer = connectionInfo?.ToSafeDisplayString();
            _undo.Clear();
            _version++;
        }
    }

    public T Mutate<T>(string description, Func<TabularModel, T> action)
    {
        lock (_gate)
        {
            var before = UndoManager.CaptureSnapshot(_model);
            var result = action(_model);
            _model.NormalizeParentLinks();
            _undo.RecordChange(description, before, _model);
            _version++;
            return result;
        }
    }

    public void Mutate(string description, Action<TabularModel> action)
    {
        Mutate<object?>(description, m => { action(m); return null; });
    }

    public bool Undo()
    {
        lock (_gate)
        {
            var prev = _undo.Undo();
            if (prev is null) return false;
            PreserveLiveServerBaseline(prev, _model);
            _model = prev;
            _version++;
            return true;
        }
    }

    public bool Redo()
    {
        lock (_gate)
        {
            var next = _undo.Redo();
            if (next is null) return false;
            PreserveLiveServerBaseline(next, _model);
            _model = next;
            _version++;
            return true;
        }
    }

    private void PreserveLiveServerBaseline(TabularModel restored, TabularModel current)
    {
        if (_connectionInfo is null) return;
        restored.ServerName = current.ServerName;
        restored.DatabaseName = current.DatabaseName;
        restored.ServerLastSchemaUpdateUtc = current.ServerLastSchemaUpdateUtc;
        restored.ServerCompatibilityLevel = current.ServerCompatibilityLevel;
        restored.SourceType = current.SourceType;
    }

    public void NotifyModelMutated(string reason)
    {
        lock (_gate)
        {
            _model.NormalizeParentLinks();
            _version++;
        }
    }
}
