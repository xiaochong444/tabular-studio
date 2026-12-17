import React, { useEffect, useState } from 'react';
import { Bug, Play, StepForward, ArrowDownToLine, Plus, Eye } from 'lucide-react';
import { api } from '../api/client';
import { useI18n } from '../i18n/I18nContext';
import { UiSelect } from './UiSelect';
import type { DebugCallTreeNode, DebugSessionState, TabularModel } from '../types/tabular';

interface Props {
  model: TabularModel;
  initialMeasureName?: string;
}

export const DebuggerWorkspace: React.FC<Props> = ({ model, initialMeasureName }) => {
  const { t, localizeDomain } = useI18n();
  const allMeasures = model.tables.flatMap((t) => t.measures);
  const [measureName, setMeasureName] = useState(
    initialMeasureName ?? allMeasures.find((m) => m.name === 'YoY Growth %')?.name ?? allMeasures[0]?.name ?? ''
  );
  const [session, setSession] = useState<DebugSessionState | null>(null);
  const [watchInput, setWatchInput] = useState('[Sales Amount] - [Sales PY]');
  const [newFilterExpr, setNewFilterExpr] = useState("'Customer'[Segment] = \"Enterprise\"");

  const startSession = async (targetMeasure?: string) => {
    const name = targetMeasure ?? measureName;
    if (!name) return;
    const state = await api.startDebugger(undefined, name);
    setSession(state);
  };

  useEffect(() => {
    if (!session && measureName) {
      startSession(measureName).catch(() => {});
    }
  }, []);

  const findNode = (node: DebugCallTreeNode, id: string): DebugCallTreeNode | null => {
    if (node.nodeId === id) return node;
    for (const c of node.children) {
      const f = findNode(c, id);
      if (f) return f;
    }
    return null;
  };

  const activeNode = session ? findNode(session.callTree, session.currentNodeId) ?? session.callTree : null;

  const renderTree = (node: DebugCallTreeNode, depth = 0) => {
    const active = session?.currentNodeId === node.nodeId;
    return (
      <div key={node.nodeId}>
        <div
          className={`tree-row ${active ? 'selected' : ''}`}
          style={{ paddingLeft: 10 + depth * 16 }}
          onClick={async () => {
            if (session) setSession(await api.debugJump(session.sessionId, node.nodeId));
          }}
        >
          <span style={{ color: active ? '#2ea8ff' : 'var(--text-muted)', fontWeight: 700 }}>{active ? '▶' : '•'}</span>
          <span className="tree-label">{localizeDomain(node.label)}</span>
          <span className="mono" style={{ color: 'var(--success)', fontSize: 12 }}>{node.evaluatedValue}</span>
        </div>
        {node.children.map((c) => renderTree(c, depth + 1))}
      </div>
    );
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
      {/* Debugger Controls */}
      <div className="panel-header" style={{ background: 'var(--bg-elevated)', flexWrap: 'wrap', height: 'auto', padding: '5px 10px' }}>
        <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
          <Bug size={14} color="#f2a365" />
          <span>{t.daxDebugger}</span>
          <UiSelect
            value={measureName}
            onChange={(val) => { setMeasureName(val); startSession(val); }}
            style={{ height: 26, minWidth: 165 }}
            options={allMeasures.map((m) => ({ value: m.name, label: `${m.tableName}[${m.name}]` }))}
          />
        </div>
        <div style={{ display: 'flex', gap: 6 }}>
          <button className="btn btn-primary" onClick={() => startSession()}><Play size={12} /> {t.restart}</button>
          <button className="btn" disabled={!session} onClick={async () => { if (session) setSession(await api.debugStepInto(session.sessionId)); }}>
            <ArrowDownToLine size={12} /> {t.stepInto}
          </button>
          <button className="btn" disabled={!session} onClick={async () => { if (session) setSession(await api.debugStepOver(session.sessionId)); }}>
            <StepForward size={12} /> {t.stepOver}
          </button>
        </div>
      </div>

      {session && activeNode && (
        <div style={{ flex: 1, minHeight: 0, display: 'grid', gridTemplateColumns: '1fr 1fr', gridTemplateRows: '1fr 1fr', gap: 1, background: 'var(--border)' }}>
          {/* Top-Left: Call Tree */}
          <div style={{ background: 'var(--bg-canvas)', display: 'flex', flexDirection: 'column', minHeight: 0 }}>
            <div className="panel-header" style={{ height: 28, fontSize: 12 }}>{t.callTreeTitle}</div>
            <div className="panel-scroll">{renderTree(session.callTree)}</div>
          </div>

          {/* Top-Right: Active Frame Code & Value */}
          <div style={{ background: 'var(--bg-canvas)', display: 'flex', flexDirection: 'column', minHeight: 0 }}>
            <div className="panel-header" style={{ height: 28, fontSize: 12 }}>
              <span>{t.activeFrame}: {localizeDomain(activeNode.label)}</span>
              <span className="mono sev-ok">{t.valueLabel} = {activeNode.evaluatedValue}</span>
            </div>
            <pre className="panel-scroll mono" style={{ margin: 0, padding: 10, fontSize: 12.5, color: '#a5d6ff' }}>
              {activeNode.expression}
            </pre>
          </div>

          {/* Bottom-Left: Evaluation Context (Toggleable Filters) */}
          <div style={{ background: 'var(--bg-canvas)', display: 'flex', flexDirection: 'column', minHeight: 0 }}>
            <div className="panel-header" style={{ height: 28, fontSize: 12 }}>{t.evalFilterCtx}</div>
            <div className="panel-scroll" style={{ padding: 8, display: 'flex', flexDirection: 'column', gap: 5 }}>
              {session.context.filterContext.map((f) => (
                <label key={f.id} style={{ display: 'flex', alignItems: 'center', gap: 8, padding: '4px 6px', borderRadius: 4, background: 'var(--bg-panel)', cursor: 'pointer' }}>
                  <input
                    type="checkbox"
                    checked={f.isEnabled}
                    onChange={async (e) => setSession(await api.debugToggleFilter(session.sessionId, f.id, e.target.checked))}
                  />
                  <span className="mono" style={{ fontSize: 12, opacity: f.isEnabled ? 1 : 0.5, textDecoration: f.isEnabled ? 'none' : 'line-through' }}>
                    {f.filterExpression}
                  </span>
                </label>
              ))}
              <div style={{ display: 'flex', gap: 5, marginTop: 4 }}>
                <input className="input mono" style={{ flex: 1, fontSize: 11.5 }} value={newFilterExpr} onChange={(e) => setNewFilterExpr(e.target.value)} />
                <button
                  className="btn"
                  style={{ height: 26 }}
                  onClick={async () => {
                    if (!newFilterExpr.trim()) return;
                    setSession(await api.debugAddFilter(session.sessionId, 'Custom', 'Filter', newFilterExpr.trim()));
                  }}
                >
                  <Plus size={12} /> {t.addFilter}
                </button>
              </div>
            </div>
          </div>

          {/* Bottom-Right: Locals & Watch Expressions */}
          <div style={{ background: 'var(--bg-canvas)', display: 'flex', flexDirection: 'column', minHeight: 0 }}>
            <div className="panel-header" style={{ height: 28, fontSize: 12 }}>{t.localsAndWatch}</div>
            <div className="panel-scroll" style={{ padding: 8 }}>
              <table className="data-table" style={{ marginBottom: 8 }}>
                <thead><tr><th>{t.localVarCol}</th><th>{t.valCol}</th></tr></thead>
                <tbody>
                  {session.locals.map((l, i) => (
                    <tr key={i}><td className="mono">{l.name}</td><td className="mono sev-ok">{l.value}</td></tr>
                  ))}
                  {Object.entries(session.watches).map(([expr, val]) => (
                    <tr key={expr}><td className="mono" style={{ color: '#e5c07b' }}>{t.watchBtn}: {expr}</td><td className="mono sev-ok">{val}</td></tr>
                  ))}
                </tbody>
              </table>
              <div style={{ display: 'flex', gap: 5 }}>
                <input className="input mono" style={{ flex: 1, fontSize: 11.5 }} placeholder={t.watchPlaceholder} value={watchInput} onChange={(e) => setWatchInput(e.target.value)} />
                <button
                  className="btn"
                  style={{ height: 26 }}
                  onClick={async () => {
                    if (!watchInput.trim()) return;
                    setSession(await api.debugWatch(session.sessionId, watchInput.trim()));
                  }}
                >
                  <Eye size={12} /> {t.watchBtn}
                </button>
              </div>
            </div>
          </div>
        </div>
      )}
    </div>
  );
};
