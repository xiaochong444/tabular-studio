import React, { useEffect, useState } from 'react';
import {
  Gauge,
  Calendar,
  Shield,
  RefreshCw,
  GitCompare,
  Rocket,
  BookOpen,
  Wrench,
  Plus,
  Lock,
  Download,
} from 'lucide-react';
import { api } from '../api/client';
import { useI18n } from '../i18n/I18nContext';
import { UiSelect } from './UiSelect';
import type {
  DaxOptimizationReport,
  KnowledgeArticle,
  KnowledgeSearchHit,
  SavedRefreshOverrideProfile,
  SchemaDriftItem,
  TabularModel,
} from '../types/tabular';

/* 1. Local DAX Performance Optimizer Workspace */
export const OptimizerWorkspace: React.FC<{ model: TabularModel; onModelMutated: () => Promise<void>; onToast: (m: string) => void }> = ({
  model,
  onModelMutated,
  onToast,
}) => {
  const { t, fmt, localizeDomain, localizeOptimizer } = useI18n();
  const [report, setReport] = useState<DaxOptimizationReport | null>(null);
  const [filterPriority, setFilterPriority] = useState<'All' | 'High' | 'Medium' | 'Low'>('All');

  const analyze = async () => {
    setReport(await api.runOptimizer());
  };

  useEffect(() => {
    analyze().catch(() => {});
  }, [model.tables.length, model.roles.length]);

  const applyFix = async (objectId: string, ruleCode: string, suggested: string) => {
    const res = await api.applyOptimization(objectId, ruleCode, suggested);
    setReport(res.report);
    await onModelMutated();
    onToast(fmt(t.toastOptApplied, ruleCode));
  };

  const visibleIssues = report?.issues.filter((i) => filterPriority === 'All' || i.priority === filterPriority) ?? [];

  return (
    <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
      <div className="panel-header" style={{ background: 'var(--bg-elevated)', flexWrap: 'wrap', height: 'auto', padding: '6px 10px' }}>
        <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
          <Gauge size={15} color="#2ea8ff" />
          <span>{t.optimizerTitle}</span>
          {report && (
            <span style={{ fontSize: 12.5, fontWeight: 700, color: report.healthScore >= 80 ? 'var(--success)' : report.healthScore >= 60 ? 'var(--warning)' : 'var(--danger)' }}>
              {t.healthScore}: {report.healthScore}/100
            </span>
          )}
          {report && (
            <span style={{ fontSize: 12, color: 'var(--text-secondary)' }}>
              {t.highPriority}: {report.highPriorityCount} · {t.medPriority}: {report.mediumPriorityCount} · {t.lowPriority}: {report.lowPriorityCount}
            </span>
          )}
        </div>
        <div style={{ display: 'flex', gap: 6 }}>
          <UiSelect
            value={filterPriority}
            onChange={(v) => setFilterPriority(v as 'All' | 'High' | 'Medium' | 'Low')}
            style={{ height: 26, minWidth: 112 }}
            options={[
              { value: 'All', label: t.allPriorities },
              { value: 'High', label: t.highPriority },
              { value: 'Medium', label: t.medPriority },
              { value: 'Low', label: t.lowPriority },
            ]}
          />
          <button className="btn btn-primary" onClick={analyze}><RefreshCw size={12} /> {t.reAnalyze}</button>
        </div>
      </div>

      <div className="panel-scroll" style={{ padding: 12, display: 'flex', flexDirection: 'column', gap: 10 }}>
        {visibleIssues.map((iss) => {
          const loc = localizeOptimizer(iss.ruleCode, iss.title, iss.explanation, iss.recommendation);
          return (
            <div key={iss.issueId} style={{ padding: 11, borderRadius: 6, border: '1px solid var(--border)', background: 'var(--bg-panel)' }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 4 }}>
                <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                  <span className={iss.priority === 'High' ? 'sev-error' : iss.priority === 'Medium' ? 'sev-warning' : 'sev-info'}>
                    [{localizeDomain(iss.priority)}] {iss.ruleCode}
                  </span>
                  <span style={{ fontWeight: 700 }}>{loc.title}</span>
                </div>
                <span className="mono" style={{ fontSize: 12, color: 'var(--accent)' }}>{iss.objectPath} ({localizeDomain(iss.impactCategory)})</span>
              </div>
              <div style={{ color: 'var(--text-secondary)', fontSize: 12.5, marginBottom: 6 }}>{loc.explanation}</div>
              <div style={{ fontSize: 12.5, marginBottom: iss.suggestedExpression ? 8 : 0 }}>
                <strong>{t.recommendation}</strong> {loc.recommendation}
              </div>
              {iss.suggestedExpression && (
                <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 10, padding: '6px 8px', borderRadius: 4, background: 'var(--bg-canvas)', border: '1px solid var(--border)' }}>
                  <code className="mono" style={{ fontSize: 12, color: '#7ee787', whiteSpace: 'pre-wrap' }}>{iss.suggestedExpression}</code>
                  <button className="btn btn-primary" style={{ flexShrink: 0 }} onClick={() => applyFix(iss.objectId, iss.ruleCode, iss.suggestedExpression!)}>
                    <Wrench size={12} /> {t.applyRewrite}
                  </button>
                </div>
              )}
            </div>
          );
        })}
        {report && visibleIssues.length === 0 && (
          <div className="sev-ok" style={{ padding: 16 }}>{t.noOptIssues}</div>
        )}
      </div>
    </div>
  );
};

/* 2. Unified Modeling & Operations Studio: Multi-Calendar, RLS/OLS Security, Refresh Profiles, Schema Sync, Deployment & Knowledge Base */
export const OperationsStudioWorkspace: React.FC<{
  model: TabularModel;
  connectedServer?: string | null;
  onRefreshModel: () => Promise<void>;
  onToast: (m: string) => void;
}> = ({ model, connectedServer, onRefreshModel, onToast }) => {
  const { t, fmt, localizeDomain, localizeRefreshProfile, localizeKb } = useI18n();
  const [section, setSection] = useState<'calendars' | 'rls' | 'refresh' | 'schema' | 'deploy' | 'kb'>('calendars');

  // Calendars state
  const dateTable = model.tables.find((t) => t.dataCategory === 'Time' || t.name.toLowerCase().includes('date')) ?? model.tables[0];
  const [calTableName, setCalTableName] = useState(dateTable?.name ?? '');
  const [calName, setCalName] = useState('Fiscal 4-4-5 Calendar');

  // RLS/OLS state — dynamically derived from current model
  const defaultDimTable = model.tables.find((tb) => !tb.calculationGroup && (tb.tableGroup?.toLowerCase().includes('dim') || tb.measures.length === 0)) ?? model.tables[0];
  const defaultFilterCol = defaultDimTable?.columns.find((c) => c.dataType === 'String' && !c.isHidden && !c.name.startsWith('RowNumber-')) ?? defaultDimTable?.columns[0];
  const [newRoleName, setNewRoleName] = useState('');
  const [selectedRoleId, setSelectedRoleId] = useState(model.roles[0]?.id ?? '');
  const [rlsTable, setRlsTable] = useState(defaultDimTable?.name ?? '');
  const [rlsExpr, setRlsExpr] = useState(
    defaultDimTable && defaultFilterCol ? `'${defaultDimTable.name}'[${defaultFilterCol.name}] = "Value"` : 'TRUE()',
  );
  const [olsMode, setOlsMode] = useState('Default');
  const [memberEmail, setMemberEmail] = useState('');

  // Refresh & Schema & Deploy state
  const [profiles, setProfiles] = useState<SavedRefreshOverrideProfile[]>([]);
  const [jobs, setJobs] = useState<{ jobId: string; target: string; refreshType: string; status: string; startedAt: string; errorMessage?: string }[]>([]);
  const [refreshMsg, setRefreshMsg] = useState('');
  const [schemaTable, setSchemaTable] = useState(model.tables[0]?.name ?? '');
  const [drifts, setDrifts] = useState<SchemaDriftItem[] | null>(null);
  const [deployServer, setDeployServer] = useState(connectedServer || 'localhost');
  const [deployDb, setDeployDb] = useState(model.databaseName);
  const [deployTmsl, setDeployTmsl] = useState('');
  const [vpaxPreview, setVpaxPreview] = useState('');

  // Knowledge Base state
  const [kbQuery, setKbQuery] = useState('');
  const [kbHits, setKbHits] = useState<KnowledgeSearchHit[]>([]);
  const [kbArticle, setKbArticle] = useState<KnowledgeArticle | null>(null);

  useEffect(() => {
    if (section === 'refresh') {
      api.listRefreshProfiles().then((r) => { setProfiles(r.profiles); setJobs(r.jobs); }).catch(() => {});
    } else if (section === 'kb') {
      api.searchKb(kbQuery).then((r) => setKbHits(r.hits)).catch(() => {});
    }
  }, [section, kbQuery]);

  const activeCalTable = model.tables.find((t) => t.name === calTableName);
  const activeRole = model.roles.find((r) => r.id === selectedRoleId) ?? model.roles[0];

  return (
    <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
      <div className="panel-header" style={{ background: 'var(--bg-elevated)', flexWrap: 'wrap', height: 'auto', padding: '5px 8px', gap: 4 }}>
        <div style={{ display: 'flex', gap: 4, flexWrap: 'wrap' }}>
          <button className={`btn ${section === 'calendars' ? 'btn-primary' : ''}`} onClick={() => setSection('calendars')}><Calendar size={12} /> {t.subCalendars}</button>
          <button className={`btn ${section === 'rls' ? 'btn-primary' : ''}`} onClick={() => setSection('rls')}><Shield size={12} /> {t.subRls}</button>
          <button className={`btn ${section === 'refresh' ? 'btn-primary' : ''}`} onClick={() => setSection('refresh')}><RefreshCw size={12} /> {t.subRefresh}</button>
          <button className={`btn ${section === 'schema' ? 'btn-primary' : ''}`} onClick={() => setSection('schema')}><GitCompare size={12} /> {t.subSchema}</button>
          <button className={`btn ${section === 'deploy' ? 'btn-primary' : ''}`} onClick={() => setSection('deploy')}><Rocket size={12} /> {t.subDeploy}</button>
          <button className={`btn ${section === 'kb' ? 'btn-primary' : ''}`} onClick={() => setSection('kb')}><BookOpen size={12} /> {t.subKb}</button>
        </div>
      </div>

      <div className="panel-scroll" style={{ padding: 14 }}>
        {/* MULTI-CALENDAR MANAGER */}
        {section === 'calendars' && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
            <div style={{ display: 'flex', gap: 8, alignItems: 'center', flexWrap: 'wrap' }}>
              <span>{t.dateTableLabel}</span>
              <UiSelect
                value={calTableName}
                onChange={setCalTableName}
                style={{ minWidth: 130 }}
                options={model.tables.map((tb) => ({ value: tb.name, label: tb.name }))}
              />
              <input className="input" style={{ width: 200 }} value={calName} onChange={(e) => setCalName(e.target.value)} placeholder={t.newCalPlaceholder} />
              <button
                className="btn btn-primary"
                onClick={async () => {
                  if (!activeCalTable) return;
                  await api.upsertCalendar(activeCalTable.name, {
                    id: crypto.randomUUID(),
                    name: calName.trim() || 'Custom Calendar',
                    objectType: 'Calendar',
                    tableName: activeCalTable.name,
                    mappings: [
                      { timeUnit: 'Year', primaryColumn: activeCalTable.columns.find((c) => c.name.includes('Year'))?.name ?? activeCalTable.columns[0]?.name ?? 'Year', associatedColumns: [] },
                      { timeUnit: 'Date', primaryColumn: activeCalTable.columns.find((c) => c.dataType === 'DateTime')?.name ?? activeCalTable.columns[0]?.name ?? 'Date', associatedColumns: [] },
                    ],
                  });
                  await onRefreshModel();
                  onToast(`${calName} (${activeCalTable.name})`);
                }}
              >
                <Plus size={12} /> {t.addCalendar}
              </button>
            </div>

            {activeCalTable?.calendars.map((cal) => (
              <div key={cal.id} style={{ padding: 10, border: '1px solid var(--border)', borderRadius: 6, background: 'var(--bg-panel)' }}>
                <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 6 }}>
                  <strong>{cal.name} ({cal.tableName})</strong>
                  <button
                    className="btn btn-danger"
                    style={{ height: 24, fontSize: 11.5 }}
                    onClick={async () => { await api.deleteCalendar(cal.tableName, cal.id); await onRefreshModel(); }}
                  >
                    {t.remove}
                  </button>
                </div>
                <table className="data-table">
                  <thead><tr><th>{t.timeUnit}</th><th>{t.primaryColumn}</th><th>{t.associatedCols}</th></tr></thead>
                  <tbody>
                    {cal.mappings.map((m, i) => (
                      <tr key={i}><td>{localizeDomain(m.timeUnit)}</td><td className="mono">{m.primaryColumn}</td><td className="mono">{m.associatedColumns.join(', ') || '—'}</td></tr>
                    ))}
                  </tbody>
                </table>
              </div>
            ))}
          </div>
        )}

        {/* RLS / OLS SECURITY ROLES */}
        {section === 'rls' && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
            <div style={{ display: 'flex', gap: 8, alignItems: 'center', flexWrap: 'wrap' }}>
              <input className="input" style={{ width: 200 }} placeholder={t.newRolePlaceholder} value={newRoleName} onChange={(e) => setNewRoleName(e.target.value)} />
              <button
                className="btn btn-primary"
                disabled={!newRoleName.trim()}
                onClick={async () => {
                  await api.addRole(newRoleName.trim(), 'Read');
                  setNewRoleName('');
                  await onRefreshModel();
                  onToast(t.createRole);
                }}
              >
                <Plus size={12} /> {t.createRole}
              </button>
              <UiSelect
                value={activeRole?.id ?? ''}
                onChange={setSelectedRoleId}
                style={{ minWidth: 165 }}
                options={model.roles.map((r) => ({ value: r.id, label: `${r.name} (${localizeDomain(r.modelPermission)})` }))}
              />
            </div>

            {activeRole && (
              <div style={{ padding: 12, borderRadius: 6, border: '1px solid var(--border)', background: 'var(--bg-panel)', display: 'flex', flexDirection: 'column', gap: 10 }}>
                <div style={{ fontWeight: 700 }}>{fmt(t.roleHeader, activeRole.name, localizeDomain(activeRole.modelPermission))}</div>
                <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', alignItems: 'center' }}>
                  <UiSelect
                    value={rlsTable}
                    onChange={setRlsTable}
                    style={{ minWidth: 120 }}
                    options={model.tables.map((tb) => ({ value: tb.name, label: tb.name }))}
                  />
                  <input className="input mono" style={{ flex: 1, minWidth: 200 }} placeholder={t.rlsExprPlaceholder} value={rlsExpr} onChange={(e) => setRlsExpr(e.target.value)} />
                  <UiSelect
                    value={olsMode}
                    onChange={setOlsMode}
                    style={{ minWidth: 150 }}
                    options={[
                      { value: 'Default', label: t.olsDefault },
                      { value: 'Read', label: t.olsRead },
                      { value: 'None', label: t.olsNone },
                    ]}
                  />
                  <button
                    className="btn btn-primary"
                    onClick={async () => {
                      await api.upsertRolePermission(activeRole.id, rlsTable, rlsExpr, olsMode);
                      await onRefreshModel();
                      onToast(`RLS/OLS: ${rlsTable}`);
                    }}
                  >
                    {t.saveTableRule}
                  </button>
                </div>

                <table className="data-table">
                  <thead><tr><th>{t.colTable}</th><th>{t.colRlsExpr}</th><th>{t.colOlsPerm}</th></tr></thead>
                  <tbody>
                    {activeRole.tablePermissions.map((tp) => (
                      <tr key={tp.id}><td>{tp.tableName}</td><td className="mono">{tp.filterExpression || '—'}</td><td>{localizeDomain(tp.metadataPermission)}</td></tr>
                    ))}
                  </tbody>
                </table>

                <div style={{ display: 'flex', gap: 8, alignItems: 'center' }}>
                  <input className="input" style={{ width: 260 }} placeholder={t.addMemberPlaceholder} value={memberEmail} onChange={(e) => setMemberEmail(e.target.value)} />
                  <button
                    className="btn"
                    disabled={!memberEmail.trim()}
                    onClick={async () => {
                      await api.addRoleMember(activeRole.id, memberEmail.trim());
                      setMemberEmail('');
                      await onRefreshModel();
                    }}
                  >
                    {t.addMember}
                  </button>
                  <span style={{ fontSize: 12, color: 'var(--text-secondary)' }}>{t.membersLabel} {activeRole.members.map((m) => m.memberName).join(', ') || t.none}</span>
                </div>
              </div>
            )}
          </div>
        )}

        {/* ADVANCED REFRESH OVERRIDE PROFILES */}
        {section === 'refresh' && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
            {refreshMsg && <div className="sev-info" style={{ padding: 8, background: 'var(--bg-panel)', borderRadius: 5 }}>{refreshMsg}</div>}
            {profiles.map((p) => {
              const locP = localizeRefreshProfile(p.name, p.description);
              return (
                <div key={p.id} style={{ padding: 11, borderRadius: 6, border: '1px solid var(--border)', background: 'var(--bg-panel)' }}>
                  <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                    <div>
                      <strong>{locP.name}</strong> <span style={{ color: 'var(--text-muted)' }}>({localizeDomain(p.defaultRefreshType)})</span>
                      <div style={{ fontSize: 12, color: 'var(--text-secondary)' }}>{locP.description}</div>
                    </div>
                    <button
                      className="btn btn-primary"
                      onClick={async () => {
                        const res = await api.runRefreshProfile(p.id);
                        setRefreshMsg(res.message ?? localizeDomain(res.status ?? ''));
                      }}
                    >
                      {t.runProfile}
                    </button>
                  </div>
                </div>
              );
            })}
            {jobs.length > 0 && (
              <table className="data-table">
                <thead><tr><th>{t.jobIdCol}</th><th>{t.colTable}</th><th>{t.colType}</th><th>{t.colStatus}</th><th>{t.colMessage}</th></tr></thead>
                <tbody>
                  {jobs.map((j) => (
                    <tr key={j.jobId}><td className="mono">{j.jobId}</td><td>{j.target}</td><td>{localizeDomain(j.refreshType)}</td><td>{localizeDomain(j.status)}</td><td>{j.errorMessage ?? 'OK'}</td></tr>
                  ))}
                </tbody>
              </table>
            )}
          </div>
        )}

        {/* SCHEMA COMPARE & SYNC */}
        {section === 'schema' && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
            <div style={{ display: 'flex', gap: 8, alignItems: 'center' }}>
              <span>{t.targetTable}</span>
              <UiSelect
                value={schemaTable}
                onChange={setSchemaTable}
                style={{ minWidth: 130 }}
                options={model.tables.map((tb) => ({ value: tb.name, label: tb.name }))}
              />
              <button className="btn btn-primary" onClick={async () => { const r = await api.compareTableSchema(schemaTable); setDrifts(r.drifts); }}>
                {t.detectDrift}
              </button>
              {drifts && drifts.length > 0 && (
                <button
                  className="btn"
                  onClick={async () => {
                    const r = await api.syncTableSchema(schemaTable, drifts);
                    setDrifts([]);
                    await onRefreshModel();
                    onToast(`${t.applySchemaSync}: ${r.appliedCount}`);
                  }}
                >
                  {t.applySchemaSync} ({drifts.length})
                </button>
              )}
            </div>
            {drifts && (
              <table className="data-table">
                <thead><tr><th>{t.colType}</th><th>{t.colTable}</th><th>{t.colObject}</th><th>{t.modelTypeCol}</th><th>{t.sourceTypeCol}</th></tr></thead>
                <tbody>
                  {drifts.length === 0 ? (
                    <tr><td colSpan={5} className="sev-ok">{t.schemaInSync}</td></tr>
                  ) : (
                    drifts.map((d, i) => (
                      <tr key={i}><td className="sev-warning">{localizeDomain(d.driftKind)}</td><td>{d.tableName}</td><td className="mono">{d.columnName}</td><td>{d.modelType ?? '—'}</td><td>{d.sourceType ?? '—'}</td></tr>
                    ))
                  )}
                </tbody>
              </table>
            )}
          </div>
        )}

        {/* DEPLOYMENT WIZARD & OBFUSCATED VPAX */}
        {section === 'deploy' && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
            <div style={{ padding: 12, borderRadius: 6, border: '1px solid var(--border)', background: 'var(--bg-panel)', display: 'flex', flexDirection: 'column', gap: 8 }}>
              <strong>{t.deployWizardTitle}</strong>
              <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                <input className="input" style={{ flex: 1 }} value={deployServer} onChange={(e) => setDeployServer(e.target.value)} placeholder={t.deployServerPlaceholder} />
                <input className="input" style={{ width: 200 }} value={deployDb} onChange={(e) => setDeployDb(e.target.value)} placeholder={t.deployDbPlaceholder} />
                <button
                  className="btn"
                  onClick={async () => {
                    const res = await api.deployModel(deployServer, deployDb, false);
                    setDeployTmsl(res.generatedTmsl ?? res.message);
                  }}
                >
                  {t.genTmslDryRun}
                </button>
                <button
                  className="btn btn-primary"
                  onClick={async () => {
                    const res = await api.deployModel(deployServer, deployDb, true);
                    onToast(res.message);
                  }}
                >
                  {t.deployLive}
                </button>
              </div>
              {deployTmsl && <pre className="mono" style={{ maxHeight: 170, overflow: 'auto', background: 'var(--bg-canvas)', padding: 10, margin: 0, fontSize: 11.5 }}>{deployTmsl}</pre>}
            </div>

            <div style={{ padding: 12, borderRadius: 6, border: '1px solid var(--border)', background: 'var(--bg-panel)', display: 'flex', flexDirection: 'column', gap: 8 }}>
              <strong>{t.vpaxObfTitle}</strong>
              <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                <a className="btn" href="/api/vpax/export?obfuscate=false" download><Download size={12} /> {t.downloadClearVpax}</a>
                <a className="btn btn-primary" href="/api/vpax/export?obfuscate=true" download><Lock size={12} /> {t.downloadObfVpax}</a>
                <button className="btn" onClick={async () => { const p = await api.previewVpaxObfuscation(); setVpaxPreview(p.dictionaryJson); }}>
                  {t.previewObfDict}
                </button>
              </div>
              {vpaxPreview && <pre className="mono" style={{ maxHeight: 150, overflow: 'auto', background: 'var(--bg-canvas)', padding: 10, margin: 0, fontSize: 11.5 }}>{vpaxPreview}</pre>}
            </div>
          </div>
        )}

        {/* LOCAL SQLITE FTS5 KNOWLEDGE BASE */}
        {section === 'kb' && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
            <input
              className="input"
              placeholder={t.kbSearchPlaceholder}
              value={kbQuery}
              onChange={(e) => setKbQuery(e.target.value)}
            />
            <div style={{ display: 'grid', gridTemplateColumns: kbArticle ? '1fr 1fr' : '1fr', gap: 10 }}>
              <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
                {kbHits.map((h) => {
                  const locH = localizeKb(h.id, h.title, h.snippet);
                  return (
                    <div
                      key={h.id}
                      style={{ padding: 9, borderRadius: 5, border: '1px solid var(--border)', background: 'var(--bg-panel)', cursor: 'pointer' }}
                      onClick={async () => setKbArticle(await api.getKbArticle(h.id))}
                    >
                      <div style={{ fontWeight: 600 }}><span style={{ color: 'var(--accent)', marginRight: 6 }}>[{localizeDomain(h.category)}]</span>{locH.title}</div>
                      <div style={{ fontSize: 12, color: 'var(--text-secondary)', marginTop: 3 }}>{locH.summary}</div>
                    </div>
                  );
                })}
              </div>
              {kbArticle && (() => {
                const locArt = localizeKb(kbArticle.id, kbArticle.title, kbArticle.summary, kbArticle.body);
                return (
                  <div style={{ padding: 12, borderRadius: 6, border: '1px solid var(--border-strong)', background: 'var(--bg-elevated)' }}>
                    <div style={{ fontWeight: 700, fontSize: 14, marginBottom: 4 }}>{locArt.title}</div>
                    <div style={{ fontSize: 12, color: 'var(--accent)', marginBottom: 8 }}>{localizeDomain(kbArticle.category)} · {kbArticle.tags}</div>
                    <div style={{ lineHeight: 1.6 }}>{locArt.body}</div>
                  </div>
                );
              })()}
            </div>
          </div>
        )}
      </div>
    </div>
  );
};
