import React, { useEffect, useRef, useState } from 'react';
import Editor, { type OnMount } from '@monaco-editor/react';
import type * as Monaco from 'monaco-editor';
import { Play, Package, Download, Trash2, GitMerge, Globe, Eye, FileCode2, BookOpen, Code2 } from 'lucide-react';
import { api } from '../api/client';
import { useI18n } from '../i18n/I18nContext';
import { registerTabularLanguages } from '../monaco/daxLanguage';
import { UiSelect } from './UiSelect';
import { DaxReferenceDrawer } from './DaxReferenceDrawer';
import type { DaxPackageInfo, QueryResultTable, TabularModel } from '../types/tabular';

/* 1. DAX Query & Table Data Preview */
export const DaxQueryWorkspace: React.FC<{
  model: TabularModel;
  connectedServer?: string | null;
  autoPreviewTable?: string | null;
  onPreviewConsumed?: () => void;
}> = ({ model, connectedServer, autoPreviewTable, onPreviewConsumed }) => {
  const { locale, t, fmt } = useI18n();
  const isZh = locale === 'zh-CN';
  const queryEditorRef = useRef<Monaco.editor.IStandaloneCodeEditor | null>(null);
  const [drawerTab, setDrawerTab] = useState<'functions' | 'snippets' | null>(null);
  const buildDefaultQuery = (m: TabularModel) => {
    const dimCol = m.tables
      .filter((tb) => !tb.calculationGroup)
      .flatMap((tb) =>
        tb.columns
          .filter((c) => !c.isHidden && c.columnType !== 'RowNumber' && !c.name.startsWith('RowNumber-') && c.dataType === 'String' && !c.name.endsWith('Key'))
          .map((c) => ({ table: tb.name, col: c.name })),
      )[0];
    const measures = m.tables.flatMap((tb) => tb.measures).slice(0, 2);
    if (dimCol && measures.length > 0) {
      const mLines = measures.map((ms) => `    "${ms.name}", [${ms.name}]`).join(',\n');
      return `EVALUATE\nSUMMARIZECOLUMNS(\n    '${dimCol.table}'[${dimCol.col}],\n${mLines}\n)\nORDER BY [${measures[0].name}] DESC`;
    }
    const firstTbl = m.tables[0]?.name ?? 'Sales';
    return `EVALUATE\nTOPN(50, '${firstTbl}')`;
  };
  const [query, setQuery] = useState(() => buildDefaultQuery(model));
  useEffect(() => {
    setQuery(buildDefaultQuery(model));
  }, [model.id, model.name]);
  const [result, setResult] = useState<QueryResultTable | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [running, setRunning] = useState(false);

  const runQuery = async () => {
    setRunning(true);
    setError(null);
    try {
      setResult(await api.runDaxQuery(query));
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setRunning(false);
    }
  };

  const previewTable = async (tableName: string) => {
    setRunning(true);
    setError(null);
    try {
      const r = await api.previewTable(tableName, 100);
      setResult(r);
      if (r.executedQuery) setQuery(r.executedQuery);
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setRunning(false);
    }
  };

  useEffect(() => {
    if (!autoPreviewTable) return;
    void previewTable(autoPreviewTable);
    onPreviewConsumed?.();
  }, [autoPreviewTable]);

  return (
    <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
      <div className="panel-header" style={{ background: 'var(--bg-elevated)' }}>
        <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
          <span>{t.daxQueryTitle}</span>
          <span style={{ fontSize: 12, color: connectedServer ? 'var(--success)' : 'var(--text-muted)' }}>
            {connectedServer ? fmt(t.connectedTo, connectedServer) : t.offlineQueryHint}
          </span>
        </div>
        <div style={{ display: 'flex', gap: 5 }}>
          <button
            className={`btn ${drawerTab === 'functions' ? 'btn-primary' : ''}`}
            onClick={() => setDrawerTab((cur) => (cur === 'functions' ? null : 'functions'))}
          >
            <BookOpen size={13} color={drawerTab === 'functions' ? undefined : '#e5c07b'} /> {isZh ? '函数速查' : 'Functions'}
          </button>
          <button
            className={`btn ${drawerTab === 'snippets' ? 'btn-primary' : ''}`}
            onClick={() => setDrawerTab((cur) => (cur === 'snippets' ? null : 'snippets'))}
          >
            <Code2 size={13} color={drawerTab === 'snippets' ? undefined : '#3fb950'} /> {isZh ? '常用片段' : 'Snippets'}
          </button>
          <UiSelect
            value=""
            placeholder={t.previewTableOpt}
            style={{ height: 28, minWidth: 145 }}
            onChange={(val) => { if (val) previewTable(val); }}
            options={model.tables.map((tb) => ({ value: tb.name, label: tb.name }))}
          />
          <button className="btn btn-primary" disabled={running} onClick={runQuery}>
            <Play size={13} /> {running ? t.running : t.executeQuery}
          </button>
        </div>
      </div>

      <div style={{ flex: 1, minHeight: 0, display: 'flex', overflow: 'hidden' }}>
        <div style={{ flex: 1, minWidth: 0, display: 'flex', flexDirection: 'column' }}>
          <div style={{ height: '44%', minHeight: 160 }}>
            <Editor
              height="100%"
              language="dax"
              theme="tabular-studio-dark"
              value={query}
              onChange={(v) => setQuery(v ?? '')}
              onMount={((ed, monaco) => {
                registerTabularLanguages(monaco);
                monaco.editor.setTheme('tabular-studio-dark');
                queryEditorRef.current = ed;
              }) as OnMount}
              options={{ minimap: { enabled: false }, fontSize: 13, automaticLayout: true, scrollBeyondLastLine: false }}
            />
          </div>

          <div style={{ flex: 1, minHeight: 0, borderTop: '1px solid var(--border)', display: 'flex', flexDirection: 'column' }}>
            <div className="panel-header" style={{ height: 30 }}>
              <span>{t.queryResults} {result ? `(${result.totalRowsReturned} · ${result.elapsedMilliseconds}ms)` : ''}</span>
            </div>
            <div className="panel-scroll">
              {error && <div className="sev-error" style={{ padding: 12 }}>{error}</div>}
              {result && (
                <table className="data-table">
                  <thead>
                    <tr>{result.columns.map((c, i) => <th key={i}>{c}</th>)}</tr>
                  </thead>
                  <tbody>
                    {result.rows.length === 0 ? (
                      <tr><td colSpan={Math.max(1, result.columns.length)} style={{ color: 'var(--text-muted)', padding: 14 }}>{t.noRowsMsg}</td></tr>
                    ) : (
                      result.rows.map((row, ri) => (
                        <tr key={ri}>{row.map((cell, ci) => <td key={ci} className="mono">{cell === null ? '' : String(cell)}</td>)}</tr>
                      ))
                    )}
                  </tbody>
                </table>
              )}
            </div>
          </div>
        </div>

        {drawerTab && (
          <div style={{ width: 370, flexShrink: 0, height: '100%' }}>
            <DaxReferenceDrawer
              initialTab={drawerTab}
              compatibilityLevel={model.compatibilityLevel}
              currentCode={query}
              onInsert={(snippet) => {
                const ed = queryEditorRef.current;
                const sel = ed?.getSelection();
                if (ed && sel) {
                  ed.executeEdits('dax-query-ref', [{ range: sel, text: snippet, forceMoveMarkers: true }]);
                  ed.focus();
                } else {
                  setQuery((prev) => (prev ? `${prev}\n${snippet}` : snippet));
                }
              }}
              onReplace={(snippet) => {
                setQuery(snippet);
                queryEditorRef.current?.focus();
              }}
              onClose={() => setDrawerTab(null)}
            />
          </div>
        )}
      </div>
    </div>
  );
};

/* 2. Batch DAX Script Workspace */
export const DaxBatchScriptWorkspace: React.FC<{ model: TabularModel; onApplied: () => Promise<void> }> = ({ model, onApplied }) => {
  const { locale, t, fmt } = useI18n();
  const isZh = locale === 'zh-CN';
  const queryEditorRef = useRef<Monaco.editor.IStandaloneCodeEditor | null>(null);
  const [drawerTab, setDrawerTab] = useState<'functions' | 'snippets' | null>(null);
  const [tableName, setTableName] = useState(model.tables[0]?.name ?? 'Sales');
  const [script, setScript] = useState('');
  const [status, setStatus] = useState('');

  useEffect(() => {
    if (!tableName) return;
    api.getMeasureScript(tableName).then((r) => setScript(r.script)).catch(() => {});
  }, [tableName, model.tables.length]);

  const apply = async () => {
    const res = await api.applyMeasureScript(script);
    setStatus(fmt(t.toastBatchApplied, res.updatedCount));
    await onApplied();
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
      <div className="panel-header" style={{ background: 'var(--bg-elevated)' }}>
        <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
          <FileCode2 size={14} color="#2ea8ff" />
          <span>{t.batchDaxTitle}</span>
          <UiSelect
            value={tableName}
            onChange={setTableName}
            style={{ height: 26, minWidth: 120 }}
            options={model.tables.map((tb) => ({ value: tb.name, label: tb.name }))}
          />
          {status && <span className="sev-ok" style={{ fontSize: 12 }}>{status}</span>}
        </div>
        <button className="btn btn-primary" onClick={apply}>{t.applyScriptToModel}</button>
      </div>
      <div style={{ flex: 1, minHeight: 0 }}>
        <Editor
          height="100%"
          language="dax"
          theme="tabular-studio-dark"
          value={script}
          onChange={(v) => setScript(v ?? '')}
          options={{ minimap: { enabled: false }, fontSize: 13, automaticLayout: true, scrollBeyondLastLine: false }}
        />
      </div>
    </div>
  );
};

/* 3. Perspectives & Metadata Translations Matrix */
export const PerspectivesTranslationsWorkspace: React.FC<{ model: TabularModel; onRefresh: () => Promise<void> }> = ({ model, onRefresh }) => {
  const { t, fmt, localizeDomain } = useI18n();
  const [mode, setMode] = useState<'perspectives' | 'translations'>('perspectives');
  const [newPersp, setNewPersp] = useState('');
  const [culture, setCulture] = useState(model.cultures[0]?.name ?? 'zh-CN');

  const toggle = async (persp: string, type: string, key: string, included: boolean) => {
    await api.togglePerspective(persp, type, key, included);
    await onRefresh();
  };

  const updateTranslation = async (objKey: string, caption: string) => {
    await api.upsertTranslation(culture, objKey, caption);
    await onRefresh();
  };

  const activeCulture = model.cultures.find((c) => c.name === culture);

  return (
    <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
      <div className="panel-header" style={{ background: 'var(--bg-elevated)' }}>
        <div style={{ display: 'flex', gap: 6 }}>
          <button className={`btn ${mode === 'perspectives' ? 'btn-primary' : ''}`} onClick={() => setMode('perspectives')}>
            <Eye size={13} /> {t.perspectivesTitle} ({model.perspectives.length})
          </button>
          <button className={`btn ${mode === 'translations' ? 'btn-primary' : ''}`} onClick={() => setMode('translations')}>
            <Globe size={13} /> {t.translationsTitle} ({model.cultures.length})
          </button>
        </div>
        {mode === 'perspectives' ? (
          <div style={{ display: 'flex', gap: 6 }}>
            <input className="input" style={{ height: 26, width: 170 }} placeholder={t.newPerspPlaceholder} value={newPersp} onChange={(e) => setNewPersp(e.target.value)} />
            <button className="btn" disabled={!newPersp.trim()} onClick={async () => { await api.addPerspective(newPersp.trim()); setNewPersp(''); await onRefresh(); }}>{t.add}</button>
          </div>
        ) : (
          <div style={{ display: 'flex', gap: 6, alignItems: 'center' }}>
            <span style={{ fontSize: 12, color: 'var(--text-secondary)' }}>{t.cultureLabel}</span>
            <input className="input" style={{ height: 26, width: 100 }} value={culture} onChange={(e) => setCulture(e.target.value)} />
          </div>
        )}
      </div>

      <div className="panel-scroll">
        {mode === 'perspectives' ? (
          <table className="data-table">
            <thead>
              <tr>
                <th>{t.colObject}</th>
                <th>{t.colType}</th>
                {model.perspectives.map((p) => <th key={p.id}>{p.name}</th>)}
              </tr>
            </thead>
            <tbody>
              {model.tables.flatMap((t) => [
                <tr key={`t-${t.id}`}>
                  <td style={{ fontWeight: 600 }}>{t.name}</td>
                  <td>{localizeDomain('Table')}</td>
                  {model.perspectives.map((p) => {
                    const checked = p.includedTables.includes(t.name);
                    return (
                      <td key={p.id}>
                        <input type="checkbox" checked={checked} onChange={(e) => toggle(p.name, 'table', t.name, e.target.checked)} />
                      </td>
                    );
                  })}
                </tr>,
                ...t.measures.map((m) => {
                  const key = `${t.name}.${m.name}`;
                  return (
                    <tr key={`m-${m.id}`}>
                      <td style={{ paddingLeft: 24 }}>{m.name}</td>
                      <td>{localizeDomain('Measure')}</td>
                      {model.perspectives.map((p) => {
                        const checked = p.includedMeasures.includes(key);
                        return (
                          <td key={p.id}>
                            <input type="checkbox" checked={checked} onChange={(e) => toggle(p.name, 'measure', key, e.target.checked)} />
                          </td>
                        );
                      })}
                    </tr>
                  );
                }),
              ])}
            </tbody>
          </table>
        ) : (
          <table className="data-table">
            <thead>
              <tr>
                <th>{t.colObject}</th>
                <th>{t.colType}</th>
                <th>{fmt(t.colTranslatedCaption, culture)}</th>
              </tr>
            </thead>
            <tbody>
              {model.tables.flatMap((t) => [
                <tr key={`tr-t-${t.id}`}>
                  <td style={{ fontWeight: 600 }}>{t.name}</td>
                  <td>{localizeDomain('Table')}</td>
                  <td>
                    <input
                      className="input"
                      style={{ width: 260 }}
                      defaultValue={activeCulture?.translations[t.name]?.translatedCaption ?? ''}
                      onBlur={(e) => { if (e.target.value !== (activeCulture?.translations[t.name]?.translatedCaption ?? '')) updateTranslation(t.name, e.target.value); }}
                    />
                  </td>
                </tr>,
                ...t.measures.map((m) => {
                  const key = `${t.name}.${m.name}`;
                  const val = activeCulture?.translations[key]?.translatedCaption ?? '';
                  return (
                    <tr key={`tr-m-${m.id}`}>
                      <td style={{ paddingLeft: 24 }}>{m.name}</td>
                      <td>{localizeDomain('Measure')}</td>
                      <td>
                        <input
                          className="input"
                          style={{ width: 260 }}
                          defaultValue={val}
                          onBlur={(e) => { if (e.target.value !== val) updateTranslation(key, e.target.value); }}
                        />
                      </td>
                    </tr>
                  );
                }),
              ])}
            </tbody>
          </table>
        )}
      </div>
    </div>
  );
};

/* 4. DAX Package Manager (DaxLib) & Semantic Bridge (Databricks Metric View YAML) */
const SAMPLE_METRIC_VIEW_YAML = `version: 0.1
name: RevenueMetrics
source: main.sales.fact_orders
comment: Databricks Unity Catalog Metric View for Retail Revenue
joins:
  - name: DimChannel
    source: main.sales.dim_channel
    on: fact_orders.channel_id = dim_channel.channel_id
dimensions:
  - name: OrderDate
    expr: order_date
    comment: Transaction date
  - name: Region
    expr: region_name
measures:
  - name: Total Revenue
    expr: SUM(net_amount)
    format: currency
    comment: Total net order revenue
  - name: Active Customers
    expr: COUNT(DISTINCT customer_id)
    format: number
  - name: Order Rows
    expr: COUNT(*)
    format: number
`;

export const EcosystemWorkspace: React.FC<{ model: TabularModel; onRefresh: () => Promise<void> }> = ({ model, onRefresh }) => {
  const { t, fmt, localizeDaxLib } = useI18n();
  const [subTab, setSubTab] = useState<'daxlib' | 'bridge'>('daxlib');
  const [query, setQuery] = useState('');
  const [packages, setPackages] = useState<DaxPackageInfo[]>([]);
  const [yaml, setYaml] = useState(SAMPLE_METRIC_VIEW_YAML);
  const [hostname, setHostname] = useState('adb-123456789.azuredatabricks.net');
  const [httpPath, setHttpPath] = useState('/sql/1.0/warehouses/contoso-wh');
  const [bridgeMsg, setBridgeMsg] = useState('');

  useEffect(() => {
    api.searchDaxLib(query).then(setPackages).catch(() => {});
  }, [query]);

  const installedIds = new Set(model.functions.map((f) => f.packageId).filter(Boolean));

  const handleImportMetricView = async () => {
    const { result } = await api.importMetricView(yaml, hostname, httpPath);
    setBridgeMsg(
      result.success
        ? fmt(t.bridgeImportedMsg, result.tableName, result.columnsAdded, result.measuresAdded, result.relationshipsAdded)
        : fmt(t.bridgeFailedMsg, result.diagnostics.map((d) => d.message).join('; '))
    );
    if (result.success) await onRefresh();
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
      <div className="panel-header" style={{ background: 'var(--bg-elevated)' }}>
        <div style={{ display: 'flex', gap: 6 }}>
          <button className={`btn ${subTab === 'daxlib' ? 'btn-primary' : ''}`} onClick={() => setSubTab('daxlib')}>
            <Package size={13} /> {t.daxLibTitle}
          </button>
          <button className={`btn ${subTab === 'bridge' ? 'btn-primary' : ''}`} onClick={() => setSubTab('bridge')}>
            <GitMerge size={13} /> {t.semanticBridgeTitle}
          </button>
        </div>
      </div>

      {subTab === 'daxlib' ? (
        <div className="panel-scroll" style={{ padding: 14, display: 'flex', flexDirection: 'column', gap: 12 }}>
          <div style={{ display: 'flex', gap: 8 }}>
            <input className="input" style={{ width: 320 }} placeholder={t.searchPkgPlaceholder} value={query} onChange={(e) => setQuery(e.target.value)} />
          </div>
          {packages.map((pkg) => {
            const isInstalled = installedIds.has(pkg.id);
            return (
              <div key={pkg.id} style={{ padding: 12, borderRadius: 6, border: '1px solid var(--border)', background: 'var(--bg-panel)' }}>
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 4 }}>
                  <div>
                    <span style={{ fontWeight: 700, fontSize: 14 }}>{pkg.id}</span>
                    <span style={{ marginLeft: 8, color: 'var(--text-muted)' }}>v{pkg.version} · {pkg.authors}</span>
                  </div>
                  {isInstalled ? (
                    <button className="btn btn-danger" onClick={async () => { await api.uninstallDaxPackage(pkg.id); await onRefresh(); }}>
                      <Trash2 size={13} /> {t.uninstall}
                    </button>
                  ) : (
                    <button className="btn btn-primary" onClick={async () => { await api.installDaxPackage(pkg.id); await onRefresh(); }}>
                      <Download size={13} /> {t.install} ({pkg.functions.length} UDF)
                    </button>
                  )}
                </div>
                <div style={{ color: 'var(--text-secondary)', marginBottom: 8 }}>{localizeDaxLib(pkg.id, pkg.description)}</div>
                <div className="mono" style={{ fontSize: 12, color: 'var(--accent)' }}>
                  {pkg.functions.map((f) => f.fullName).join('  ·  ')}
                </div>
              </div>
            );
          })}
        </div>
      ) : (
        <div style={{ flex: 1, display: 'flex', flexDirection: 'column', minHeight: 0 }}>
          <div style={{ padding: '8px 12px', borderBottom: '1px solid var(--border)', display: 'flex', gap: 8, alignItems: 'center', flexWrap: 'wrap' }}>
            <input className="input" style={{ width: 240 }} value={hostname} onChange={(e) => setHostname(e.target.value)} placeholder={t.dbxHostPlaceholder} />
            <input className="input" style={{ width: 220 }} value={httpPath} onChange={(e) => setHttpPath(e.target.value)} placeholder={t.dbxPathPlaceholder} />
            <button className="btn btn-primary" onClick={handleImportMetricView}>{t.importMetricView}</button>
            {bridgeMsg && <span className="sev-ok" style={{ fontSize: 12 }}>{bridgeMsg}</span>}
          </div>
          <div style={{ flex: 1, minHeight: 0 }}>
            <Editor
              height="100%"
              language="yaml"
              theme="tabular-studio-dark"
              value={yaml}
              onChange={(v) => setYaml(v ?? '')}
              options={{ minimap: { enabled: false }, fontSize: 13, automaticLayout: true, scrollBeyondLastLine: false }}
            />
          </div>
        </div>
      )}
    </div>
  );
};
