import React, { useEffect, useRef, useState } from 'react';
import Editor, { type OnMount } from '@monaco-editor/react';
import type * as Monaco from 'monaco-editor';
import { Sparkles, Save, Wand2, AlertCircle, AlertTriangle, Info, BookOpen, Code2 } from 'lucide-react';
import { api } from '../api/client';
import { registerTabularLanguages } from '../monaco/daxLanguage';
import { useI18n } from '../i18n/I18nContext';
import { DaxReferenceDrawer } from './DaxReferenceDrawer';
import type { DaxCodeAction, DaxDiagnostic, SelectedItem, TabularModel } from '../types/tabular';

interface Props {
  model: TabularModel;
  selected: SelectedItem | null;
  onSaveExpression: (objectId: string, expression: string) => Promise<void>;
}

export const ExpressionWorkspace: React.FC<Props> = ({ model, selected, onSaveExpression }) => {
  const { locale, t, localizeDiagnostic, localizeCodeAction, localizeDomain } = useI18n();
  const editorRef = useRef<Monaco.editor.IStandaloneCodeEditor | null>(null);
  const monacoRef = useRef<typeof Monaco | null>(null);

  // Resolve current editable expression object
  const target = React.useMemo(() => {
    if (!selected) {
      const firstMeasure = model.tables.flatMap((tb) => tb.measures)[0];
      return firstMeasure
        ? { id: firstMeasure.id, title: `${firstMeasure.tableName}[${firstMeasure.name}]`, lang: 'dax' as const, expression: firstMeasure.expression, tableName: firstMeasure.tableName, kind: 'Measure' }
        : null;
    }

    for (const tb of model.tables) {
      const m = tb.measures.find((x) => x.id === selected.id);
      if (m) return { id: m.id, title: `${tb.name}[${m.name}]`, lang: 'dax' as const, expression: m.expression, tableName: tb.name, kind: 'Measure' };

      const c = tb.columns.find((x) => x.id === selected.id && x.columnType === 'Calculated');
      if (c) return { id: c.id, title: `'${tb.name}'[${c.name}] (${localizeDomain('CalculatedColumn')})`, lang: 'dax' as const, expression: c.expression ?? '', tableName: tb.name, kind: 'Column' };

      const p = tb.partitions.find((x) => x.id === selected.id);
      if (p) return { id: p.id, title: `${tb.name} · ${t.partitionPrefix} ${p.name} (${p.sourceType})`, lang: p.sourceType === 'Calculated' ? ('dax' as const) : ('powerquery' as const), expression: p.expression, tableName: tb.name, kind: 'Partition' };

      const ci = tb.calculationGroup?.calculationItems.find((x) => x.id === selected.id);
      if (ci) return { id: ci.id, title: `${tb.name} · ${localizeDomain('CalculationItem')} '${ci.name}'`, lang: 'dax' as const, expression: ci.expression, tableName: tb.name, kind: 'CalculationItem' };
    }

    const fn = model.functions.find((x) => x.id === selected.id);
    if (fn) return { id: fn.id, title: `${localizeDomain('Function')}: ${fn.name}`, lang: 'dax' as const, expression: fn.expression, tableName: undefined, kind: 'Function' };

    const ex = model.expressions.find((x) => x.id === selected.id);
    if (ex) return { id: ex.id, title: `${localizeDomain('NamedExpression')}: ${ex.name}`, lang: 'powerquery' as const, expression: ex.expression, tableName: undefined, kind: 'NamedExpression' };

    return null;
  }, [model, selected, locale]);

  const [code, setCode] = useState(target?.expression ?? '');
  const [dirty, setDirty] = useState(false);
  const [diagnostics, setDiagnostics] = useState<DaxDiagnostic[]>([]);
  const [codeActions, setCodeActions] = useState<DaxCodeAction[]>([]);
  const [saving, setSaving] = useState(false);
  const [drawerTab, setDrawerTab] = useState<'functions' | 'snippets' | null>(null);
  const saveActionRef = useRef<() => void>(() => {});
  const formatActionRef = useRef<() => void>(() => {});

  useEffect(() => {
    setCode(target?.expression ?? '');
    setDirty(false);
  }, [target?.id, target?.expression]);

  // Live semantic analysis + Monaco squiggly markers
  useEffect(() => {
    if (!target || target.lang !== 'dax') {
      setDiagnostics([]);
      setCodeActions([]);
      return;
    }

    const timer = setTimeout(async () => {
      try {
        const res = await api.analyzeDax(code, target.tableName);
        setDiagnostics(res.analysis.diagnostics);
        setCodeActions(res.codeActions);

        if (editorRef.current && monacoRef.current) {
          const edModel = editorRef.current.getModel();
          if (edModel) {
            const markers: Monaco.editor.IMarkerData[] = res.analysis.diagnostics.map((d) => ({
              startLineNumber: Math.max(1, d.line),
              startColumn: Math.max(1, d.column),
              endLineNumber: Math.max(1, d.line),
              endColumn: Math.max(2, d.column + Math.max(1, d.length)),
              message: `[${d.code}] ${localizeDiagnostic(d.code, d.message)}`,
              severity:
                d.severity === 'Error'
                  ? monacoRef.current!.MarkerSeverity.Error
                  : d.severity === 'Warning'
                    ? monacoRef.current!.MarkerSeverity.Warning
                    : monacoRef.current!.MarkerSeverity.Info,
            }));
            monacoRef.current.editor.setModelMarkers(edModel, 'dax-analyzer', markers);
          }
        }
      } catch {
        // Ignore transient typing errors
      }
    }, 260);

    return () => clearTimeout(timer);
  }, [code, target?.id, target?.lang, target?.tableName, locale]);

  const handleMount: OnMount = (editor, monaco) => {
    registerTabularLanguages(monaco);
    monaco.editor.setTheme('tabular-studio-dark');
    editorRef.current = editor;
    monacoRef.current = monaco;
    editor.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.KeyS, () => {
      saveActionRef.current();
    });
    editor.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyMod.Shift | monaco.KeyCode.KeyF, () => {
      formatActionRef.current();
    });
  };

  const handleFormat = async () => {
    if (target?.lang !== 'dax') return;
    const { formatted } = await api.formatDax(code);
    setCode(formatted);
    setDirty(true);
  };

  const handleSave = async () => {
    if (!target || !dirty || saving) return;
    setSaving(true);
    try {
      await onSaveExpression(target.id, code);
      setDirty(false);
    } finally {
      setSaving(false);
    }
  };

  saveActionRef.current = () => { void handleSave(); };
  formatActionRef.current = () => { void handleFormat(); };

  const insertAtCursor = (snippet: string) => {
    const ed = editorRef.current;
    if (ed) {
      const sel = ed.getSelection();
      if (sel) {
        ed.executeEdits('dax-reference', [{ range: sel, text: snippet, forceMoveMarkers: true }]);
        ed.focus();
        setDirty(true);
        return;
      }
    }
    setCode((prev) => (prev ? `${prev}\n${snippet}` : snippet));
    setDirty(true);
  };

  const replaceEditorCode = (snippet: string) => {
    setCode(snippet);
    setDirty(true);
    editorRef.current?.focus();
  };

  const toggleDrawer = (tab: 'functions' | 'snippets') => {
    setDrawerTab((cur) => (cur === tab ? null : tab));
  };

  if (!target) {
    return (
      <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
        <div className="panel-header" style={{ background: 'var(--bg-elevated)' }}>
          <span style={{ color: 'var(--text-secondary)', fontSize: 12.5 }}>
            {locale === 'zh-CN' ? 'DAX / M 表达式编辑器' : 'DAX / M Expression Editor'}
          </span>
          <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
            <button
              className={`btn ${drawerTab === 'functions' ? 'btn-primary' : ''}`}
              onClick={() => toggleDrawer('functions')}
            >
              <BookOpen size={13} color={drawerTab === 'functions' ? undefined : '#e5c07b'} />
              {locale === 'zh-CN' ? 'DAX 函数速查' : 'DAX Reference'}
            </button>
            <button
              className={`btn ${drawerTab === 'snippets' ? 'btn-primary' : ''}`}
              onClick={() => toggleDrawer('snippets')}
            >
              <Code2 size={13} color={drawerTab === 'snippets' ? undefined : '#3fb950'} />
              {locale === 'zh-CN' ? 'DAX 常用片段' : 'DAX Snippets'}
            </button>
          </div>
        </div>
        <div style={{ flex: 1, minHeight: 0, display: 'flex' }}>
          <div style={{ flex: 1, padding: 24, color: 'var(--text-secondary)' }}>
            {t.selectExpressionHint}
          </div>
          {drawerTab && (
            <div style={{ width: 380, flexShrink: 0, height: '100%' }}>
              <DaxReferenceDrawer
                initialTab={drawerTab}
                compatibilityLevel={model.compatibilityLevel}
                onInsert={(snippet) => navigator.clipboard?.writeText(snippet).catch(() => {})}
                onClose={() => setDrawerTab(null)}
              />
            </div>
          )}
        </div>
      </div>
    );
  }

  return (
    <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
      {/* Editor Toolbar */}
      <div className="panel-header" style={{ background: 'var(--bg-elevated)' }}>
        <div style={{ display: 'flex', alignItems: 'center', gap: 8, minWidth: 0 }}>
          <span className="mono" style={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{target.title}</span>
          {dirty && <span style={{ color: 'var(--warning)', fontSize: 12, flexShrink: 0 }}>● {t.unsaved}</span>}
        </div>
        <div style={{ display: 'flex', alignItems: 'center', gap: 5, flexShrink: 0 }}>
          {target.lang === 'dax' && (
            <>
              <button
                className={`btn ${drawerTab === 'functions' ? 'btn-primary' : ''}`}
                title={locale === 'zh-CN' ? '打开/收起 DAX 函数速查手册' : 'Toggle DAX Function Quick Reference'}
                onClick={() => toggleDrawer('functions')}
              >
                <BookOpen size={13} color={drawerTab === 'functions' ? undefined : '#e5c07b'} />
                {locale === 'zh-CN' ? '函数速查' : 'Functions'}
              </button>
              <button
                className={`btn ${drawerTab === 'snippets' ? 'btn-primary' : ''}`}
                title={locale === 'zh-CN' ? '打开/收起 DAX 常用代码片段库' : 'Toggle DAX Common Snippets'}
                onClick={() => toggleDrawer('snippets')}
              >
                <Code2 size={13} color={drawerTab === 'snippets' ? undefined : '#3fb950'} />
                {locale === 'zh-CN' ? '常用片段' : 'Snippets'}
              </button>
              <button className="btn" title="Ctrl+Shift+F" onClick={handleFormat}>
                <Wand2 size={13} /> {t.formatDaxOffline}
              </button>
            </>
          )}
          <button className="btn btn-primary" title="Ctrl+S" disabled={!dirty || saving} onClick={handleSave}>
            <Save size={13} /> {saving ? t.saving : `${t.applyToModel} (Ctrl+S)`}
          </button>
        </div>
      </div>

      {/* Live DAX Code Actions Refactoring Strip */}
      {codeActions.length > 0 && (
        <div className="code-actions-strip">
          <Sparkles size={14} color="#2ea8ff" style={{ flexShrink: 0 }} />
          <span style={{ fontSize: 12, color: 'var(--text-secondary)', whiteSpace: 'nowrap' }}>
            {t.quickRefactorings} ({codeActions.length}):
          </span>
          {codeActions.map((act) => {
            const loc = localizeCodeAction(act.id, act.title, act.description);
            return (
              <button
                key={act.id}
                className="btn"
                style={{ height: 24, fontSize: 12 }}
                title={loc.description}
                onClick={() => {
                  setCode(act.refactoredExpression);
                  setDirty(true);
                }}
              >
                {loc.title}
              </button>
            );
          })}
        </div>
      )}

      {/* Main Split: Monaco Editor + Optional DAX Reference / Snippets Drawer */}
      <div style={{ flex: 1, minHeight: 0, display: 'flex', overflow: 'hidden' }}>
        <div style={{ flex: 1, minWidth: 0, display: 'flex', flexDirection: 'column' }}>
          <div style={{ flex: 1, minHeight: 0 }}>
            <Editor
              height="100%"
              language={target.lang}
              theme="tabular-studio-dark"
              value={code}
              onChange={(v) => {
                setCode(v ?? '');
                setDirty(true);
              }}
              onMount={handleMount}
              options={{
                minimap: { enabled: false },
                fontFamily: 'Cascadia Code, JetBrains Mono, Consolas, monospace',
                fontSize: 13.5,
                lineHeight: 22,
                tabSize: 4,
                automaticLayout: true,
                scrollBeyondLastLine: false,
                wordWrap: 'on',
              }}
            />
          </div>

          {/* Inline Expression Diagnostics Footer */}
          {diagnostics.length > 0 && (
            <div style={{ maxHeight: 110, overflow: 'auto', borderTop: '1px solid var(--border)', background: 'var(--bg-panel)', padding: '6px 10px' }}>
              {diagnostics.map((d, idx) => (
                <div key={idx} style={{ display: 'flex', alignItems: 'center', gap: 6, fontSize: 12, marginBottom: 3 }}>
                  {d.severity === 'Error' ? <AlertCircle size={13} color="#f85149" /> : d.severity === 'Warning' ? <AlertTriangle size={13} color="#d29922" /> : <Info size={13} color="#2ea8ff" />}
                  <span className="mono" style={{ color: 'var(--text-muted)' }}>
                    {locale === 'zh-CN' ? `第 ${d.line} 行:${d.column} 列 [${d.code}]` : `Ln ${d.line}:${d.column} [${d.code}]`}
                  </span>
                  <span>{localizeDiagnostic(d.code, d.message)}</span>
                </div>
              ))}
            </div>
          )}
        </div>

        {drawerTab && (
          <div style={{ width: 375, flexShrink: 0, height: '100%' }}>
            <DaxReferenceDrawer
              initialTab={drawerTab}
              compatibilityLevel={model.compatibilityLevel}
              currentCode={code}
              onInsert={insertAtCursor}
              onReplace={replaceEditorCode}
              onClose={() => setDrawerTab(null)}
            />
          </div>
        )}
      </div>
    </div>
  );
};
