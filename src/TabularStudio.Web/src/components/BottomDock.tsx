import React, { useEffect, useState } from 'react';
import {
  ShieldAlert,
  AlertTriangle,
  Network,
  BarChart3,
  GitBranch,
  ChevronDown,
  ChevronUp,
  Wrench,
  RefreshCw,
} from 'lucide-react';
import { api } from '../api/client';
import { useI18n } from '../i18n/I18nContext';
import type {
  BpaAnalysisResult,
  DaxDiagnostic,
  DependencyGraph,
  GitStatusSnapshot,
  SelectedItem,
  TabularModel,
  VpaSummary,
} from '../types/tabular';

type BottomTab = 'bpa' | 'messages' | 'deps' | 'vpax' | 'git';

interface Props {
  model: TabularModel;
  modelVersion: number;
  selected: SelectedItem | null;
  height: number;
  onSelectObjectById: (id: string) => void;
  onModelMutated: () => Promise<void>;
  onToast?: (msg: string) => void;
}

export const BottomDock: React.FC<Props> = ({
  model,
  modelVersion,
  selected,
  height,
  onSelectObjectById,
  onModelMutated,
  onToast,
}) => {
  const { locale, t, fmt, localizeDomain, localizeBpaRule, localizeDiagnostic, localizeGitError } = useI18n();
  const [collapsed, setCollapsed] = useState(false);
  const [fixingAll, setFixingAll] = useState(false);
  const [tab, setTab] = useState<BottomTab>('bpa');
  const [bpa, setBpa] = useState<BpaAnalysisResult | null>(null);
  const [diagnostics, setDiagnostics] = useState<DaxDiagnostic[]>([]);
  const [deps, setDeps] = useState<DependencyGraph | null>(null);
  const [vpax, setVpax] = useState<VpaSummary | null>(null);
  const [git, setGit] = useState<GitStatusSnapshot | null>(null);
  const [commitMsg, setCommitMsg] = useState('');

  const refreshData = async () => {
    try {
      const [b, d, v] = await Promise.all([api.runBpa(), api.getModelDiagnostics(), api.getVpaxStats()]);
      setBpa(b);
      setDiagnostics(d);
      setVpax(v);
    } catch { /* ignore */ }
  };

  useEffect(() => {
    refreshData();
  }, [modelVersion]);

  useEffect(() => {
    if (tab === 'deps') {
      const focus =
        selected?.kind === 'Measure' && selected.tableName
          ? `M:${selected.tableName}.${selected.name}`
          : undefined;
      api.getDependencies(focus).then(setDeps).catch(() => {});
    } else if (tab === 'git') {
      api.getGitStatus().then(setGit).catch(() => {});
    }
  }, [tab, selected?.id, modelVersion]);

  const handleApplyFix = async (ruleId: string, objectId: string) => {
    const res = await api.applyBpaFix(ruleId, objectId);
    if (res.success) await onModelMutated();
  };

  const fixableCount = bpa?.violations.filter((v) => v.hasAutoFix).length ?? 0;

  const handleFixAllBpa = async () => {
    if (fixingAll || fixableCount === 0) return;
    setFixingAll(true);
    try {
      const res = await api.applyAllBpaFixes();
      await onModelMutated();
      await refreshData();
      onToast?.(
        locale === 'zh-CN'
          ? `✓ 已批量自动修复 ${res.fixedCount} 条 BPA 违规（剩余 ${res.remainingViolations} 条）`
          : `✓ Auto-fixed ${res.fixedCount} BPA violation(s) (${res.remainingViolations} remaining)`,
      );
    } finally {
      setFixingAll(false);
    }
  };

  return (
    <section className={`bottom-dock ${collapsed ? 'collapsed' : ''}`} style={collapsed ? undefined : { height }}>
      <div className="panel-header" style={{ height: 32, padding: '0 6px' }}>
        <div style={{ display: 'flex', gap: 2, overflowX: 'auto', scrollbarWidth: 'none', minWidth: 0 }}>
          <button className={`ws-tab ${tab === 'bpa' ? 'active' : ''}`} style={{ height: 28 }} onClick={() => { setTab('bpa'); setCollapsed(false); }}>
            <ShieldAlert size={13} color="#d29922" /> {t.bpaTab} ({bpa?.violations.length ?? 0})
          </button>
          <button className={`ws-tab ${tab === 'messages' ? 'active' : ''}`} style={{ height: 28 }} onClick={() => { setTab('messages'); setCollapsed(false); }}>
            <AlertTriangle size={13} color="#f85149" /> {t.messagesTab} ({diagnostics.length})
          </button>
          <button className={`ws-tab ${tab === 'deps' ? 'active' : ''}`} style={{ height: 28 }} onClick={() => { setTab('deps'); setCollapsed(false); }}>
            <Network size={13} color="#2ea8ff" /> {t.depsTab}
          </button>
          <button className={`ws-tab ${tab === 'vpax' ? 'active' : ''}`} style={{ height: 28 }} onClick={() => { setTab('vpax'); setCollapsed(false); }}>
            <BarChart3 size={13} color="#3fb950" /> {t.vpaxTab}
          </button>
          <button className={`ws-tab ${tab === 'git' ? 'active' : ''}`} style={{ height: 28 }} onClick={() => { setTab('git'); setCollapsed(false); }}>
            <GitBranch size={13} /> {t.gitTab}
          </button>
        </div>

        <div style={{ display: 'flex', gap: 4, flexShrink: 0, alignItems: 'center' }}>
          {tab === 'bpa' && fixableCount > 0 && !collapsed && (
            <button
              className="btn"
              style={{ height: 22, fontSize: 11.5, padding: '0 7px', borderColor: 'rgba(63,185,80,0.5)', color: '#7ee787' }}
              disabled={fixingAll}
              onClick={handleFixAllBpa}
            >
              <Wrench size={11} /> {fixingAll ? (locale === 'zh-CN' ? '修复中...' : 'Fixing...') : (locale === 'zh-CN' ? `一键修复全部 (${fixableCount})` : `Fix All (${fixableCount})`)}
            </button>
          )}
          <button className="btn-ghost" style={{ border: 'none', cursor: 'pointer' }} title={t.refresh} onClick={refreshData}>
            <RefreshCw size={13} />
          </button>
          <button className="btn-ghost" style={{ border: 'none', cursor: 'pointer' }} onClick={() => setCollapsed((c) => !c)}>
            {collapsed ? <ChevronUp size={15} /> : <ChevronDown size={15} />}
          </button>
        </div>
      </div>

      {!collapsed && (
        <div className="panel-scroll">
          {tab === 'bpa' && (
            <table className="data-table">
              <thead>
                <tr>
                  <th>{t.colSeverity}</th>
                  <th>{t.colCategory}</th>
                  <th>{t.colRule}</th>
                  <th>{t.colObject}</th>
                  <th>{t.colFix}</th>
                </tr>
              </thead>
              <tbody>
                {bpa?.violations.map((v, i) => {
                  const locRule = localizeBpaRule(v.ruleId, v.ruleName, v.description);
                  return (
                    <tr key={`${v.ruleId}-${v.objectId}-${i}`} style={{ cursor: 'pointer' }} onClick={() => onSelectObjectById(v.objectId)}>
                      <td className={v.severity === 3 ? 'sev-error' : v.severity === 2 ? 'sev-warning' : 'sev-info'}>
                        {v.severity === 3 ? t.sevError : v.severity === 2 ? t.sevWarning : t.sevInfo}
                      </td>
                      <td>{localizeDomain(v.category)}</td>
                      <td title={locRule.desc}>{locRule.name}</td>
                      <td className="mono">{v.objectPath}</td>
                      <td>
                        {v.hasAutoFix && (
                          <button
                            className="btn"
                            style={{ height: 22, fontSize: 11.5 }}
                            onClick={(e) => { e.stopPropagation(); handleApplyFix(v.ruleId, v.objectId); }}
                          >
                            <Wrench size={11} /> {t.autoFix}
                          </button>
                        )}
                      </td>
                    </tr>
                  );
                })}
                {bpa && bpa.violations.length === 0 && (
                  <tr><td colSpan={5} className="sev-ok" style={{ padding: 14 }}>{fmt(t.bpaAllPassed, bpa.rulesEvaluated)}</td></tr>
                )}
              </tbody>
            </table>
          )}

          {tab === 'messages' && (
            <table className="data-table">
              <thead>
                <tr>
                  <th>{t.colSeverity}</th>
                  <th>{t.colCode}</th>
                  <th>{t.colObject}</th>
                  <th>{t.colLine}</th>
                  <th>{t.colMessage}</th>
                </tr>
              </thead>
              <tbody>
                {diagnostics.map((d, i) => (
                  <tr key={i}>
                    <td className={d.severity === 'Error' ? 'sev-error' : d.severity === 'Warning' ? 'sev-warning' : 'sev-info'}>
                      {d.severity === 'Error' ? t.sevError : d.severity === 'Warning' ? t.sevWarning : t.sevInfo}
                    </td>
                    <td className="mono">{d.code}</td>
                    <td className="mono">{d.objectPath}</td>
                    <td>{d.line}:{d.column}</td>
                    <td>{localizeDiagnostic(d.code, d.message)}</td>
                  </tr>
                ))}
                {diagnostics.length === 0 && (
                  <tr><td colSpan={5} className="sev-ok" style={{ padding: 14 }}>{fmt(t.noDaxErrors, model.tables.length)}</td></tr>
                )}
              </tbody>
            </table>
          )}

          {tab === 'deps' && deps && (
            <table className="data-table">
              <thead>
                <tr>
                  <th>{t.colSourceObj}</th>
                  <th>{t.colRelKind}</th>
                  <th>{t.colDependsOn}</th>
                </tr>
              </thead>
              <tbody>
                {deps.edges.map((e, i) => {
                  const from = deps.nodes.find((n) => n.id === e.fromId);
                  const to = deps.nodes.find((n) => n.id === e.toId);
                  return (
                    <tr key={i}>
                      <td className="mono">{from?.name ?? e.fromId}</td>
                      <td style={{ color: 'var(--text-muted)' }}>({localizeDomain(e.referenceKind)}) →</td>
                      <td className="mono" style={{ color: 'var(--accent)' }}>{to?.name ?? e.toId}</td>
                    </tr>
                  );
                })}
                {deps.edges.length === 0 && (
                  <tr><td colSpan={3} style={{ color: 'var(--text-muted)', padding: 14 }}>{t.selectMeasureDeps}</td></tr>
                )}
              </tbody>
            </table>
          )}

          {tab === 'vpax' && vpax && (
            <div>
              <div style={{ padding: '6px 10px', fontSize: 12, color: 'var(--text-secondary)', borderBottom: '1px solid var(--border)' }}>
                {t.statusSource}: <strong>{localizeDomain(vpax.source)}</strong> · {t.statusTables}: {vpax.tableCount} · {t.colColumns}: {vpax.columnCount} · {t.statusRelationships}: {vpax.relationshipCount}
              </div>
              <table className="data-table">
                <thead>
                  <tr>
                    <th>{t.colTable}</th>
                    <th>{t.colColumns}</th>
                    <th>{t.colPartitions}</th>
                    <th>{t.colEstSize}</th>
                    <th>{t.colShare}</th>
                  </tr>
                </thead>
                <tbody>
                  {vpax.tables.map((tb) => (
                    <tr key={tb.tableName}>
                      <td style={{ fontWeight: 600 }}>{tb.tableName}</td>
                      <td>{tb.columnCount}</td>
                      <td>{tb.partitionCount}</td>
                      <td className="mono">{(tb.totalSizeBytes / 1024).toFixed(1)} KB</td>
                      <td>
                        <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                          <div style={{ width: 90, height: 6, background: 'var(--bg-canvas)', borderRadius: 3, overflow: 'hidden' }}>
                            <div style={{ width: `${Math.min(100, tb.percentOfModel)}%`, height: '100%', background: 'var(--accent)' }} />
                          </div>
                          <span>{tb.percentOfModel}%</span>
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}

          {tab === 'git' && (
            <div style={{ padding: 10 }}>
              {!git?.isGitRepository ? (
                <div style={{ color: 'var(--text-secondary)' }}>
                  {localizeGitError(git?.error) ?? t.gitNotRepo}
                </div>
              ) : (
                <div>
                  <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 8 }}>
                    <span>{t.gitBranch}: <strong className="mono">{git.currentBranch}</strong> ({git.files.length} {t.gitChangedFiles})</span>
                    <div style={{ display: 'flex', gap: 6 }}>
                      <input className="input" style={{ width: 240 }} placeholder={t.gitCommitPlaceholder} value={commitMsg} onChange={(e) => setCommitMsg(e.target.value)} />
                      <button
                        className="btn btn-primary"
                        disabled={!commitMsg.trim()}
                        onClick={async () => {
                          await api.commitGit(commitMsg.trim(), true);
                          setCommitMsg('');
                          setGit(await api.getGitStatus());
                        }}
                      >
                        {t.gitCommitAll}
                      </button>
                    </div>
                  </div>
                  <table className="data-table">
                    <thead><tr><th>{t.colStatus}</th><th>{t.colPath}</th></tr></thead>
                    <tbody>
                      {git.files.map((f) => (
                        <tr key={f.path}>
                          <td className="mono">{f.indexStatus}{f.workTreeStatus}</td>
                          <td className="mono">{f.path}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </div>
          )}
        </div>
      )}
    </section>
  );
};
