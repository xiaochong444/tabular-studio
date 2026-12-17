using System.Text.Json;
using TabularStudio.Core.Model;

namespace TabularStudio.Core.Undo;

public sealed record UndoEntry(
    string Description,
    string BeforeSnapshotJson,
    string AfterSnapshotJson,
    DateTimeOffset Timestamp);

/// <summary>
/// Snapshot-based atomic Undo/Redo manager ensuring UI edits, multi-step transactions,
/// C# scripts, and AI agent tool calls each collapse into a single reversible undo step.
/// </summary>
public sealed class UndoManager
{
    private static readonly JsonSerializerOptions SnapshotOptions = new()
    {
        WriteIndented = false
    };

    private readonly Stack<UndoEntry> _undoStack = new();
    private readonly Stack<UndoEntry> _redoStack = new();
    private readonly int _maxEntries;

    private string? _activeTxDescription;
    private string? _activeTxBeforeSnapshot;

    public UndoManager(int maxEntries = 100)
    {
        _maxEntries = maxEntries;
    }

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;
    public string? NextUndoDescription => _undoStack.TryPeek(out var e) ? e.Description : null;
    public string? NextRedoDescription => _redoStack.TryPeek(out var e) ? e.Description : null;
    public int UndoCount => _undoStack.Count;
    public int RedoCount => _redoStack.Count;

    public static string CaptureSnapshot(TabularModel model) =>
        JsonSerializer.Serialize(model, SnapshotOptions);

    public static TabularModel RestoreSnapshot(string json)
    {
        var model = JsonSerializer.Deserialize<TabularModel>(json, SnapshotOptions)
            ?? throw new InvalidOperationException("Failed to deserialize model snapshot.");
        model.NormalizeParentLinks();
        return model;
    }

    public void BeginTransaction(TabularModel model, string description)
    {
        if (_activeTxBeforeSnapshot is not null)
            throw new InvalidOperationException($"Transaction '{_activeTxDescription}' is already active.");
        _activeTxDescription = description;
        _activeTxBeforeSnapshot = CaptureSnapshot(model);
    }

    public bool CommitTransaction(TabularModel model)
    {
        if (_activeTxBeforeSnapshot is null)
            return false;

        var after = CaptureSnapshot(model);
        var desc = _activeTxDescription ?? "Model Change";
        var before = _activeTxBeforeSnapshot;
        _activeTxDescription = null;
        _activeTxBeforeSnapshot = null;

        if (before == after)
            return false;

        PushEntry(new UndoEntry(desc, before, after, DateTimeOffset.UtcNow));
        return true;
    }

    public TabularModel? RollbackTransaction()
    {
        if (_activeTxBeforeSnapshot is null)
            return null;

        var before = _activeTxBeforeSnapshot;
        _activeTxDescription = null;
        _activeTxBeforeSnapshot = null;
        return RestoreSnapshot(before);
    }

    public void RecordChange(string description, string beforeSnapshot, TabularModel afterModel)
    {
        var after = CaptureSnapshot(afterModel);
        if (beforeSnapshot == after) return;
        PushEntry(new UndoEntry(description, beforeSnapshot, after, DateTimeOffset.UtcNow));
    }

    public TabularModel? Undo()
    {
        if (!_undoStack.TryPop(out var entry))
            return null;

        _redoStack.Push(entry);
        return RestoreSnapshot(entry.BeforeSnapshotJson);
    }

    public TabularModel? Redo()
    {
        if (!_redoStack.TryPop(out var entry))
            return null;

        _undoStack.Push(entry);
        return RestoreSnapshot(entry.AfterSnapshotJson);
    }

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        _activeTxBeforeSnapshot = null;
        _activeTxDescription = null;
    }

    private void PushEntry(UndoEntry entry)
    {
        _undoStack.Push(entry);
        _redoStack.Clear();

        if (_undoStack.Count > _maxEntries)
        {
            var items = _undoStack.ToArray();
            _undoStack.Clear();
            for (int i = Math.Min(items.Length, _maxEntries) - 1; i >= 0; i--)
                _undoStack.Push(items[i]);
        }
    }
}
