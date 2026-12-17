namespace TabularStudio.Dax.Debugger;

public sealed record DebugFilterEntry(
    string Id,
    string TableName,
    string ColumnName,
    string FilterExpression,
    bool IsEnabled = true);

public sealed record DebugEvaluationContext(
    IReadOnlyList<DebugFilterEntry> FilterContext,
    IReadOnlyDictionary<string, string> RowContext);

public sealed record DebugLocalVariable(string Name, string Value, string DataType);

public sealed record DebugCallTreeNode(
    string NodeId,
    string Label,
    string Expression,
    string? EvaluatedValue,
    int Line,
    IReadOnlyList<DebugCallTreeNode> Children);

public sealed record DebugSessionState(
    string SessionId,
    string EntryExpression,
    string CurrentNodeId,
    DebugCallTreeNode CallTree,
    DebugEvaluationContext Context,
    IReadOnlyList<DebugLocalVariable> Locals,
    IReadOnlyDictionary<string, string> Watches);

/// <summary>
/// Phase 2 DAX Debugger contract enabling interactive stepping, evaluation context inspection,
/// toggleable filters, locals, and watch expressions.
/// </summary>
public interface IDaxDebuggerService
{
    Task<DebugSessionState> StartSessionAsync(string expression, DebugEvaluationContext? initialContext = null, CancellationToken ct = default);
    Task<DebugSessionState> StepIntoAsync(string sessionId, CancellationToken ct = default);
    Task<DebugSessionState> StepOverAsync(string sessionId, CancellationToken ct = default);
    Task<DebugSessionState> ToggleFilterAsync(string sessionId, string filterId, bool enabled, CancellationToken ct = default);
    Task<DebugSessionState> EvaluateWatchAsync(string sessionId, string watchExpression, CancellationToken ct = default);
    void StopSession(string sessionId);
}
