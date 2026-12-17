import React, { useEffect, useState } from 'react';
import Editor from '@monaco-editor/react';
import { Play, CheckCircle2, BookmarkPlus, Terminal, Layers } from 'lucide-react';
import { api } from '../api/client';
import { useI18n } from '../i18n/I18nContext';
import type { MacroDefinition, ScriptExecutionResult } from '../types/tabular';

const DEFAULT_SCRIPT = `// Roslyn C# Automation Script
// Available globals: Model, Selected, FormatDax(), AnalyzeBpa(), Output(), Info(), Warning()

int formatted = 0;
foreach (var m in Model.AllMeasures)
{
    var clean = FormatDax(m.Expression);
    if (clean != m.Expression)
    {
        m.Expression = clean;
        formatted++;
    }
}

Info($"Processed {Model.AllMeasures.Count()} measures, formatted {formatted}.");
`;

interface Props {
  selectedObjectIds: string[];
  onModelMutated: () => Promise<void>;
}

export const ScriptingWorkspace: React.FC<Props> = ({ selectedObjectIds, onModelMutated }) => {
  const { t, fmt, localizeMacro } = useI18n();
  const [code, setCode] = useState(DEFAULT_SCRIPT);
  const [macros, setMacros] = useState<MacroDefinition[]>([]);
  const [result, setResult] = useState<ScriptExecutionResult | null>(null);
  const [running, setRunning] = useState(false);
  const [macroName, setMacroName] = useState('');
  const [showMacros, setShowMacros] = useState(true);

  const loadMacros = async () => {
    try {
      setMacros(await api.listMacros());
    } catch { /* ignore */ }
  };

  useEffect(() => {
    loadMacros();
  }, []);

  const handleExecute = async () => {
    setRunning(true);
    try {
      const res = await api.executeScript(code, selectedObjectIds, 'C# Script Execution');
      setResult(res);
      if (res.success && res.diff?.hasChanges) {
        await onModelMutated();
      }
    } finally {
      setRunning(false);
    }
  };

  const handleRunMacro = async (m: MacroDefinition) => {
    setCode(m.code);
    setRunning(true);
    try {
      const res = await api.runMacro(m.id, selectedObjectIds);
      setResult(res);
      if (res.success && res.diff?.hasChanges) {
        await onModelMutated();
      }
    } finally {
      setRunning(false);
    }
  };

  const handleSaveMacro = async () => {
    if (!macroName.trim()) return;
    await api.saveMacro({
      name: macroName.trim(),
      category: 'Custom',
      description: 'User saved C# macro',
      validContexts: 'Model',
      code,
    });
    setMacroName('');
    await loadMacros();
  };

  return (
    <div style={{ display: 'flex', height: '100%' }}>
      {/* Left: Macros Library */}
      {showMacros && (
      <div style={{ width: 195, flexShrink: 0, borderRight: '1px solid var(--border)', background: 'var(--bg-panel)', display: 'flex', flexDirection: 'column' }}>
        <div className="panel-header">
          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
            <Layers size={14} color="#2ea8ff" /> {t.macrosLibrary}
          </span>
        </div>
        <div className="panel-scroll" style={{ padding: 8, display: 'flex', flexDirection: 'column', gap: 6 }}>
          {macros.map((m) => {
            const loc = localizeMacro(m.id, m.name, m.description);
            return (
              <div
                key={m.id}
                style={{
                  padding: '8px',
                  borderRadius: 5,
                  border: '1px solid var(--border)',
                  background: 'var(--bg-elevated)',
                }}
              >
                <div style={{ fontWeight: 600, marginBottom: 3 }}>{loc.name}</div>
                <div style={{ fontSize: 11.5, color: 'var(--text-secondary)', marginBottom: 6 }}>{loc.description}</div>
                <div style={{ display: 'flex', gap: 6 }}>
                  <button className="btn btn-primary" style={{ height: 24, fontSize: 12 }} onClick={() => handleRunMacro(m)}>
                    <Play size={11} /> {t.run}
                  </button>
                  <button className="btn" style={{ height: 24, fontSize: 12 }} onClick={() => setCode(m.code)}>
                    {t.load}
                  </button>
                </div>
              </div>
            );
          })}
        </div>
      </div>
      )}

      {/* Right: Editor + Output / Diff */}
      <div style={{ flex: 1, display: 'flex', flexDirection: 'column', minWidth: 0 }}>
        <div className="panel-header" style={{ background: 'var(--bg-elevated)', height: 'auto', minHeight: 36, padding: '5px 10px', flexWrap: 'wrap' }}>
          <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
            <button className="btn" style={{ height: 24, fontSize: 12 }} onClick={() => setShowMacros((s) => !s)}>
              <Layers size={12} /> {showMacros ? t.hideMacros : t.showMacros}
            </button>
            <span>{t.csharpTitle}</span>
          </div>
          <div style={{ display: 'flex', gap: 6, alignItems: 'center', flexWrap: 'wrap' }}>
            <input
              className="input"
              style={{ width: 135, height: 26 }}
              placeholder={t.macroNamePlaceholder}
              value={macroName}
              onChange={(e) => setMacroName(e.target.value)}
            />
            <button className="btn" disabled={!macroName.trim()} onClick={handleSaveMacro}>
              <BookmarkPlus size={13} /> {t.saveMacro}
            </button>
            <button className="btn btn-primary" disabled={running} onClick={handleExecute}>
              <Play size={13} /> {running ? t.running : t.runScript}
            </button>
          </div>
        </div>

        <div style={{ flex: 1, minHeight: 0 }}>
          <Editor
            height="100%"
            language="csharp"
            theme="tabular-studio-dark"
            value={code}
            onChange={(v) => setCode(v ?? '')}
            options={{
              minimap: { enabled: false },
              fontFamily: 'Cascadia Code, JetBrains Mono, Consolas, monospace',
              fontSize: 13,
              automaticLayout: true,
              scrollBeyondLastLine: false,
            }}
          />
        </div>

        {/* Execution Output & Atomic Diff */}
        {result && (
          <div style={{ height: 195, borderTop: '1px solid var(--border)', background: 'var(--bg-panel)', display: 'flex', flexDirection: 'column' }}>
            <div className="panel-header" style={{ height: 30 }}>
              <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
                <Terminal size={13} />
                {result.success ? (
                  <span className="sev-ok">{fmt(t.succeededIn, result.elapsedMilliseconds)}</span>
                ) : (
                  <span className="sev-error">{fmt(t.failedWith, result.runtimeError ?? '')}</span>
                )}
              </span>
              {result.diff?.hasChanges && (
                <span style={{ fontSize: 12, color: 'var(--text-secondary)' }}>
                  <CheckCircle2 size={12} color="#3fb950" style={{ verticalAlign: 'middle', marginRight: 4 }} />
                  {fmt(t.diffSummary, result.diff.addedCount, result.diff.modifiedCount, result.diff.removedCount)}
                </span>
              )}
            </div>
            <div className="panel-scroll mono" style={{ padding: '6px 10px', fontSize: 12 }}>
              {result.compileErrors.map((e, i) => (
                <div key={`ce-${i}`} className="sev-error">
                  Ln {e.line}:{e.column} [{e.id}] {e.message}
                </div>
              ))}
              {result.messages.map((m, i) => (
                <div key={`msg-${i}`} style={{ color: m.level === 'Warning' ? 'var(--warning)' : m.level === 'Error' ? 'var(--danger)' : 'var(--text-primary)' }}>
                  [{m.level}] {m.text}
                </div>
              ))}
              {result.diff?.changes.map((c, i) => (
                <div key={`diff-${i}`} style={{ color: c.action === 'Added' ? 'var(--success)' : c.action === 'Removed' ? 'var(--danger)' : 'var(--accent)' }}>
                  [{c.action}] {c.objectPath}{c.propertyName ? `.${c.propertyName}` : ''}{c.newValue ? ` = ${c.newValue.slice(0, 80)}` : ''}
                </div>
              ))}
            </div>
          </div>
        )}
      </div>
    </div>
  );
};
