using TabularStudio.AI.Tools;
using TabularStudio.Core.Model;
using TabularStudio.Core.Samples;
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

    public void SetConnectedServer(string? connectedServer, string? databaseName = null)
    {
        lock (_gate)
        {
            _connectedServer = connectedServer;
            if (!string.IsNullOrWhiteSpace(databaseName))
            {
                _model.DatabaseName = databaseName;
                _model.ServerName = connectedServer;
            }
            _version++;
        }
    }

    public void UpdateServerBaseline(DateTime? lastSchemaUpdateUtc, int? serverCompatibilityLevel)
    {
        lock (_gate)
        {
            if (lastSchemaUpdateUtc.HasValue)
                _model.ServerLastSchemaUpdateUtc = lastSchemaUpdateUtc;
            if (serverCompatibilityLevel.HasValue)
                _model.ServerCompatibilityLevel = serverCompatibilityLevel;
        }
    }

    public void SetModel(TabularModel model, string? connectedServer = null)
    {
        lock (_gate)
        {
            model.NormalizeParentLinks();
            _model = model;
            _connectedServer = connectedServer;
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
            _model = next;
            _version++;
            return true;
        }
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
