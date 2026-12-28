import React, { useEffect, useState } from 'react';
import { X, Server, FolderOpen, Save, FileJson, Plug, FilePlus2, Rocket, RefreshCw, CheckCircle2, AlertTriangle, ArrowRight, GitBranch, Folder, FileText, ArrowUp, FolderPlus, HardDrive, ShieldCheck, Eye, EyeOff } from 'lucide-react';
import { api, type AsAuthMode, type AsAuthOptions } from '../api/client';
import { useI18n } from '../i18n/I18nContext';
import { UiSelect } from './UiSelect';
import { isDesktopApp, pickNativePath } from '../utils/desktopBridge';
import type { ConnectorMetadata, ServerVersionCheck, TabularModel } from '../types/tabular';

const stripAuthDisplaySuffix = (raw: string) =>
  raw.replace(/\s+\((?:Windows:\s*)?[^)]+\)\s*$/, '').trim();

const AsAuthFields: React.FC<{
  isZh: boolean;
  authMode: AsAuthMode;
  onAuthModeChange: (mode: AsAuthMode) => void;
  username: string;
  onUsernameChange: (v: string) => void;
  password: string;
  onPasswordChange: (v: string) => void;
  allowSessionReuse?: boolean;
  compact?: boolean;
}> = ({
  isZh,
  authMode,
  onAuthModeChange,
  username,
  onUsernameChange,
  password,
  onPasswordChange,
  allowSessionReuse = false,
  compact = false,
}) => {
  const [showPwd, setShowPwd] = useState(false);
  const needsCredentials = authMode === 'WindowsCredentials' || authMode === 'UsernamePassword';

  const authOptions = [
    ...(allowSessionReuse
      ? [{ value: 'Session', label: isZh ? '沿用当前会话凭据（已连接）' : 'Reuse Active Session Credentials' }]
      : []),
    { value: 'WindowsIntegrated', label: isZh ? 'Windows 集成认证（当前登录用户）' : 'Windows Integrated (Current User)' },
    { value: 'WindowsCredentials', label: isZh ? 'Windows 账号密码登录（远程 SSAS / 跨机）' : 'Windows Username & Password (Remote SSAS)' },
    { value: 'UsernamePassword', label: isZh ? '账号密码连接（HTTP msmdpump / Power BI / AAS）' : 'Username & Password (HTTP / Power BI / AAS)' },
    { value: 'ConnectionString', label: isZh ? '自定义完整连接字符串' : 'Custom Connection String' },
  ];

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: compact ? 6 : 8 }}>
      <div className="prop-row">
        <span className="prop-label" style={{ display: 'inline-flex', alignItems: 'center', gap: 5 }}>
          <ShieldCheck size={13} color="#2ea8ff" />
          {isZh ? '认证方式' : 'Authentication'}
        </span>
        <UiSelect
          value={authMode}
          onChange={(v) => onAuthModeChange(v as AsAuthMode)}
          style={{ width: '100%' }}
          options={authOptions}
        />
      </div>

      {needsCredentials && (
        <div
          style={{
            display: 'flex',
            flexDirection: 'column',
            gap: 8,
            padding: '9px 11px',
            borderRadius: 6,
            background: 'var(--bg-canvas)',
            border: '1px solid var(--border)',
          }}
        >
          <div className="prop-row">
            <span className="prop-label">
              {authMode === 'WindowsCredentials'
                ? (isZh ? 'Windows 用户名' : 'Windows User')
                : (isZh ? '用户名' : 'Username')}
            </span>
            <input
              className="input"
              autoComplete="username"
              placeholder={
                authMode === 'WindowsCredentials'
                  ? (isZh ? '例如 DOMAIN\\Administrator 或 192.168.1.10\\admin' : 'e.g. DOMAIN\\Administrator or ServerName\\admin')
                  : (isZh ? '例如 user@company.com' : 'e.g. user@company.com')
              }
              value={username}
              onChange={(e) => onUsernameChange(e.target.value)}
            />
          </div>
          <div className="prop-row">
            <span className="prop-label">{isZh ? '登录密码' : 'Password'}</span>
            <div style={{ display: 'flex', gap: 6, width: '100%' }}>
              <input
                className="input"
                style={{ flex: 1 }}
                type={showPwd ? 'text' : 'password'}
                autoComplete="current-password"
                placeholder={isZh ? '输入密码（仅驻留会话内存，不写入磁盘）' : 'Password (in-memory only, never saved to disk)'}
                value={password}
                onChange={(e) => onPasswordChange(e.target.value)}
              />
              <button
                type="button"
                className="btn"
                title={showPwd ? (isZh ? '隐藏密码' : 'Hide password') : (isZh ? '显示密码' : 'Show password')}
                onClick={() => setShowPwd((v) => !v)}
                style={{ padding: '0 8px' }}
              >
                {showPwd ? <EyeOff size={14} /> : <Eye size={14} />}
              </button>
            </div>
          </div>
          <div style={{ fontSize: 11.5, color: 'var(--text-muted)', lineHeight: 1.45 }}>
            {authMode === 'WindowsCredentials'
              ? (isZh
                  ? '提示：远程 SSAS (TCP 2383) 将通过 Windows 网络身份模拟 (NetOnly / NTLM) 登录，支持域账号 (DOMAIN\\User) 或远程工作组账号 (主机名\\Administrator)。'
                  : 'Tip: Remote SSAS (TCP 2383) uses Windows NetOnly impersonation (NTLM/Kerberos), supporting DOMAIN\\User or ServerName\\Administrator.')
              : (isZh
                  ? '提示：通过 MSOLAP User ID / Password 连接 HTTP 泵 (msmdpump.dll)、Azure Analysis Services 或 Power BI / Fabric XMLA 终结点。'
                  : 'Tip: Passes MSOLAP User ID / Password for HTTP (msmdpump.dll), Azure Analysis Services, or Power BI / Fabric XMLA endpoints.')}
          </div>
        </div>
      )}
    </div>
  );
};

/* 1. Connect to Power BI Desktop / SSAS / Fabric + Data Connector Plugins */
export const ConnectModal: React.FC<{
  initialTab?: 'as' | 'plugins';
  initialProviderId?: string;
  initialPluginSettings?: Record<string, string>;
  targetDataSourceName?: string;
  autoBrowse?: boolean;
  existingTableNames?: string[];
  onClose: () => void;
  onConnected: () => Promise<void>;
  onToast: (msg: string) => void;
}> = ({
  initialTab = 'as',
  initialProviderId = 'sqlserver',
  initialPluginSettings,
  targetDataSourceName,
  autoBrowse = false,
  existingTableNames = [],
  onClose,
  onConnected,
  onToast,
}) => {
  const { locale, t, fmt, localizeDomain, localizeConnector, localizeFieldLabel } = useI18n();
  const isZh = locale === 'zh-CN';
  const [tab, setTab] = useState<'as' | 'plugins'>(initialTab);
  const [pbiInstances, setPbiInstances] = useState<{ displayName: string; connectionString: string; port: number }[]>([]);
  const [server, setServer] = useState('');
  const [authMode, setAuthMode] = useState<AsAuthMode>('WindowsIntegrated');
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [databases, setDatabases] = useState<{ name: string; compatibilityLevel: number }[]>([]);
  const [selectedDb, setSelectedDb] = useState('');
  const [plugins, setPlugins] = useState<ConnectorMetadata[]>([]);
  const [activePlugin, setActivePlugin] = useState<string>(initialProviderId);
  const [pluginFields, setPluginFields] = useState<Record<string, string>>(initialPluginSettings ?? {});
  const [browsedTables, setBrowsedTables] = useState<{
    schema: string;
    name: string;
    objectType: string;
    alreadyInModel?: boolean;
    existingTableName?: string | null;
    columns: { name: string }[];
  }[]>([]);
  const [selectedImportTables, setSelectedImportTables] = useState<string[]>([]);
  const [importStorageMode, setImportStorageMode] = useState<'Import' | 'DirectQuery' | 'Dual'>('Import');
  const [tableFilter, setTableFilter] = useState('');
  const [hideImported, setHideImported] = useState(false);
  const [status, setStatus] = useState('');
  const [statusError, setStatusError] = useState(false);

  const existingSet = new Set(existingTableNames.map((x) => x.toLowerCase()));
  const isObjAlreadyInModel = (o: { schema: string; name: string; alreadyInModel?: boolean }) =>
    Boolean(o.alreadyInModel || existingSet.has(o.name.toLowerCase()) || existingSet.has(`${o.schema}.${o.name}`.toLowerCase()));

  const runBrowse = async (provId: string, fields: Record<string, string>) => {
    try {
      setStatusError(false);
      setStatus(t.connectingMsg);
      const objs = await api.browseConnectorPlugin(provId, fields);
      setBrowsedTables(objs);
      const available = objs.filter((o) => !isObjAlreadyInModel(o));
      const existingCount = objs.length - available.length;
      // Never auto-select already-imported tables/views
      setSelectedImportTables(available.length <= 20 ? available.map((o) => `${o.schema}.${o.name}`) : []);
      if (objs.length > 0 && available.length === 0) {
        setStatus(
          isZh
            ? `共发现 ${objs.length} 个表/视图，均已存在于当前模型中（禁止重复导入）`
            : `Found ${objs.length} table(s)/view(s); all already exist in the model (duplicate import disabled)`,
        );
      } else if (existingCount > 0) {
        setStatus(
          isZh
            ? `共发现 ${objs.length} 个表/视图（可导入 ${available.length}，已导入 ${existingCount}）`
            : `Found ${objs.length} object(s) (${available.length} available, ${existingCount} already imported)`,
        );
      } else {
        setStatus(fmt(t.browseFoundTables, objs.length));
      }
    } catch (e) {
      setStatusError(true);
      setStatus(`✗ ${e instanceof Error ? e.message : String(e)}`);
    }
  };

  useEffect(() => {
    api.discoverPbiInstances().then(setPbiInstances).catch(() => {});
    api.listConnectorPlugins().then(setPlugins).catch(() => {});
    if (autoBrowse && initialPluginSettings && Object.keys(initialPluginSettings).length > 0) {
      runBrowse(initialProviderId, initialPluginSettings);
    }
  }, []);

  const buildAuthOptions = (overrideMode?: AsAuthMode): AsAuthOptions => {
    const mode = overrideMode ?? authMode;
    if (mode === 'WindowsCredentials' || mode === 'UsernamePassword') {
      return { authMode: mode, username: username.trim(), password };
    }
    return { authMode: mode };
  };

  const listDbs = async (conn: string, overrideMode?: AsAuthMode) => {
    const mode = overrideMode ?? authMode;
    setServer(conn);
    if (overrideMode) setAuthMode(overrideMode);
    setStatusError(false);
    setStatus(t.connectingMsg);
    try {
      const dbs = await api.listDatabases(conn.trim(), buildAuthOptions(mode));
      setDatabases(dbs);
      setSelectedDb(dbs[0]?.name ?? '');
      setStatusError(false);
      setStatus(fmt(t.foundDbsMsg, dbs.length));
    } catch (e) {
      setDatabases([]);
      setSelectedDb('');
      setStatusError(true);
      setStatus(e instanceof Error ? e.message : t.connFailedMsg);
    }
  };

  const openDb = async () => {
    setStatusError(false);
    setStatus(t.connectingMsg);
    try {
      await api.openFromServer(server.trim(), selectedDb || undefined, buildAuthOptions());
      await onConnected();
      onToast(fmt(t.connectedToServerMsg, server.trim(), selectedDb || localizeDomain('Default')));
      onClose();
    } catch (e) {
      setStatusError(true);
      setStatus(e instanceof Error ? e.message : t.openFailedMsg);
    }
  };

  const currentPlugin = plugins.find((p) => p.providerId === activePlugin);

  return (
    <div className="modal-backdrop" onClick={onClose}>
      <div className="modal-card" onClick={(e) => e.stopPropagation()}>
        <div className="panel-header">
          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
            <Server size={15} color="#2ea8ff" /> {t.modalConnectTitle}
          </span>
          <button className="btn-ghost" style={{ border: 'none', cursor: 'pointer' }} onClick={onClose}><X size={16} /></button>
        </div>

        <div className="modal-body">
          <div style={{ display: 'flex', gap: 6 }}>
            <button className={`btn ${tab === 'as' ? 'btn-primary' : ''}`} onClick={() => setTab('as')}>
              <Server size={13} /> {t.modalAsTab}
            </button>
            <button className={`btn ${tab === 'plugins' ? 'btn-primary' : ''}`} onClick={() => setTab('plugins')}>
              <Plug size={13} /> {t.modalPluginsTab} ({plugins.length})
            </button>
          </div>

          {tab === 'as' ? (
            <>
              <div style={{ fontSize: 12, color: 'var(--text-secondary)', padding: '6px 9px', borderRadius: 5, background: 'var(--bg-canvas)', border: '1px solid var(--border)' }}>
                {t.modalAsDesc}
              </div>
              <div>
                <div style={{ fontWeight: 600, marginBottom: 6 }}>{t.localPbiTitle} ({pbiInstances.length})</div>
                {pbiInstances.length === 0 ? (
                  <div style={{ color: 'var(--text-muted)', fontSize: 12 }}>
                    {t.noLocalPbi}
                  </div>
                ) : (
                  <div style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
                    {pbiInstances.map((inst) => (
                      <button key={inst.port} className="btn" style={{ justifyContent: 'space-between' }} onClick={() => listDbs(inst.connectionString, 'WindowsIntegrated')}>
                        <span>{inst.displayName}</span>
                        <span className="mono" style={{ color: 'var(--accent)' }}>{inst.connectionString}</span>
                      </button>
                    ))}
                  </div>
                )}
              </div>

              <div className="prop-row">
                <span className="prop-label">{isZh ? '服务器地址' : 'Server'}</span>
                <div style={{ display: 'flex', gap: 8, width: '100%' }}>
                  <input
                    className="input"
                    style={{ flex: 1 }}
                    placeholder={
                      authMode === 'ConnectionString'
                        ? 'Provider=MSOLAP;Data Source=192.168.1.100;Initial Catalog=MyDB;...'
                        : (isZh ? '例如 localhost、192.168.1.100、192.168.1.100\\INST 或 powerbi://...' : 'e.g. localhost, 192.168.1.100, or powerbi://...')
                    }
                    value={server}
                    onChange={(e) => setServer(e.target.value)}
                  />
                  <button className="btn" disabled={!server.trim()} onClick={() => listDbs(server)}>{t.listDbs}</button>
                </div>
              </div>

              <AsAuthFields
                isZh={isZh}
                authMode={authMode}
                onAuthModeChange={(m) => { setAuthMode(m); setStatus(''); setStatusError(false); }}
                username={username}
                onUsernameChange={setUsername}
                password={password}
                onPasswordChange={setPassword}
              />

              {databases.length > 0 && (
                <div className="prop-row">
                  <span className="prop-label">{isZh ? '目标数据库' : 'Database'}</span>
                  <UiSelect
                    value={selectedDb}
                    onChange={setSelectedDb}
                    style={{ width: '100%' }}
                    options={databases.map((d) => ({ value: d.name, label: `${d.name} (CL ${d.compatibilityLevel})` }))}
                  />
                </div>
              )}

              {status && (
                <div
                  style={{
                    fontSize: 12,
                    color: statusError ? '#ff7b72' : 'var(--text-secondary)',
                    padding: statusError ? '7px 10px' : '2px 0',
                    borderRadius: statusError ? 5 : 0,
                    background: statusError ? 'rgba(248, 81, 73, 0.10)' : 'transparent',
                    border: statusError ? '1px solid rgba(248, 81, 73, 0.35)' : 'none',
                    lineHeight: 1.45,
                  }}
                >
                  {status}
                </div>
              )}
            </>
          ) : (
            <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
              <div style={{ fontSize: 12, color: 'var(--text-secondary)', padding: '6px 9px', borderRadius: 5, background: 'var(--bg-canvas)', border: '1px solid var(--border)' }}>
                {targetDataSourceName ? (
                  <span>
                    <strong style={{ color: '#79c0ff' }}>{locale === 'zh-CN' ? '当前数据源: ' : 'Data Source: '}</strong>
                    <span className="mono">{targetDataSourceName}</span> — {t.modalPluginsDesc}
                  </span>
                ) : t.modalPluginsDesc}
              </div>
              <UiSelect
                value={activePlugin}
                onChange={(val) => { setActivePlugin(val); setPluginFields({}); setBrowsedTables([]); setStatus(''); }}
                style={{ width: '100%' }}
                options={plugins.map((p) => {
                  const locP = localizeConnector(p.providerId, p.displayName, p.description);
                  return {
                    value: p.providerId,
                    label: `[${localizeDomain(p.category)}] ${locP.displayName} (${p.isNativeBuiltIn ? t.builtInTag : t.pluginTag})`,
                  };
                })}
              />
              {currentPlugin && (() => {
                const locCurr = localizeConnector(currentPlugin.providerId, currentPlugin.displayName, currentPlugin.description);
                return (
                  <>
                    <div style={{ fontSize: 12, color: 'var(--text-secondary)' }}>{locCurr.description}</div>
                    {currentPlugin.connectionFields.map((f) => (
                      <div key={f.key} className="prop-row">
                        <span className="prop-label">{localizeFieldLabel(f.label)}</span>
                        <input
                          className="input"
                          type={f.isSecret ? 'password' : 'text'}
                          placeholder={f.placeholder ?? ''}
                          value={pluginFields[f.key] ?? ''}
                          onChange={(e) => setPluginFields((prev) => ({ ...prev, [f.key]: e.target.value }))}
                        />
                      </div>
                    ))}
                    <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                      <button
                        className="btn"
                        onClick={async () => {
                          try {
                            const res = await api.testConnectorPlugin(currentPlugin.providerId, pluginFields);
                            setStatus(`${res.success ? '✓' : '✗'} ${res.message}`);
                          } catch (e) {
                            setStatus(`✗ ${e instanceof Error ? e.message : String(e)}`);
                          }
                        }}
                      >
                        {t.testConnector}
                      </button>
                      <button
                        className="btn btn-primary"
                        onClick={() => runBrowse(currentPlugin.providerId, pluginFields)}
                      >
                        {t.browseTablesBtn}
                      </button>
                    </div>
                    {browsedTables.length > 0 && (() => {
                      const availableObjs = browsedTables.filter((tb) => !isObjAlreadyInModel(tb));
                      const importedCount = browsedTables.length - availableObjs.length;
                      const visibleObjs = browsedTables.filter((tb) => {
                        if (hideImported && isObjAlreadyInModel(tb)) return false;
                        if (tableFilter.trim() && !`${tb.schema}.${tb.name}`.toLowerCase().includes(tableFilter.trim().toLowerCase())) {
                          return false;
                        }
                        return true;
                      });
                      const visibleAvailableKeys = visibleObjs
                        .filter((tb) => !isObjAlreadyInModel(tb))
                        .map((tb) => `${tb.schema}.${tb.name}`);

                      return (
                        <div style={{ maxHeight: 230, overflow: 'auto', border: '1px solid var(--border)', borderRadius: 5, padding: 8, display: 'flex', flexDirection: 'column', gap: 6, background: 'var(--bg-canvas)' }}>
                          <input
                            className="input"
                            style={{ padding: '4px 8px', fontSize: 12 }}
                            placeholder={isZh ? '筛选表或视图名称...' : 'Filter tables or views...'}
                            value={tableFilter}
                            onChange={(e) => setTableFilter(e.target.value)}
                          />
                          <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 8, fontSize: 11.5, color: 'var(--text-secondary)', flexWrap: 'wrap', paddingBottom: 4, borderBottom: '1px solid var(--border)' }}>
                            <span>
                              {isZh
                                ? `共 ${browsedTables.length} 项 · 可导入 ${availableObjs.length} · 已导入 ${importedCount}`
                                : `Total ${browsedTables.length} · Available ${availableObjs.length} · Imported ${importedCount}`}
                            </span>
                            <div style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
                              <label style={{ display: 'inline-flex', alignItems: 'center', gap: 4, cursor: 'pointer' }}>
                                <input
                                  type="checkbox"
                                  checked={hideImported}
                                  onChange={(e) => setHideImported(e.target.checked)}
                                />
                                <span>{isZh ? '仅看未导入' : 'Hide imported'}</span>
                              </label>
                              <button
                                type="button"
                                className="btn"
                                style={{ height: 22, padding: '0 7px', fontSize: 11 }}
                                disabled={visibleAvailableKeys.length === 0}
                                onClick={() => setSelectedImportTables(Array.from(new Set([...selectedImportTables, ...visibleAvailableKeys])))}
                              >
                                {isZh ? '全选可导入' : 'Select Available'}
                              </button>
                              <button
                                type="button"
                                className="btn"
                                style={{ height: 22, padding: '0 7px', fontSize: 11 }}
                                disabled={selectedImportTables.length === 0}
                                onClick={() => setSelectedImportTables([])}
                              >
                                {isZh ? '清空' : 'Clear'}
                              </button>
                            </div>
                          </div>
                          {visibleObjs.length === 0 ? (
                            <div style={{ fontSize: 12, color: 'var(--text-muted)', padding: '10px 4px', textAlign: 'center' }}>
                              {availableObjs.length === 0
                                ? (isZh ? '所有表和视图均已导入模型，无可重复导入的新对象。' : 'All tables and views are already in the model.')
                                : (isZh ? '无匹配的表或视图。' : 'No matching tables or views.')}
                            </div>
                          ) : (
                            visibleObjs.map((tb) => {
                              const key = `${tb.schema}.${tb.name}`;
                              const alreadyInModel = isObjAlreadyInModel(tb);
                              const checked = !alreadyInModel && selectedImportTables.includes(key);
                              const typeTag = tb.objectType === 'View'
                                ? (isZh ? '视图' : 'View')
                                : (isZh ? '表' : 'Table');
                              const mappedLabel = tb.existingTableName && tb.existingTableName.toLowerCase() !== tb.name.toLowerCase()
                                ? (isZh ? `已导入 → ${tb.existingTableName}` : `Imported → ${tb.existingTableName}`)
                                : (isZh ? '已导入（不可重复）' : 'Imported');
                              return (
                                <label
                                  key={key}
                                  title={alreadyInModel ? (isZh ? '该表或视图已存在于当前模型中，不能重复导入' : 'Already exists in the model; duplicate import is disabled') : key}
                                  style={{
                                    display: 'flex',
                                    alignItems: 'center',
                                    justifyContent: 'space-between',
                                    fontSize: 12,
                                    cursor: alreadyInModel ? 'not-allowed' : 'pointer',
                                    opacity: alreadyInModel ? 0.55 : 1,
                                  }}
                                >
                                  <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6, minWidth: 0 }}>
                                    <input
                                      type="checkbox"
                                      checked={checked}
                                      disabled={alreadyInModel}
                                      onChange={() => {
                                        if (alreadyInModel) return;
                                        setSelectedImportTables((prev) => (checked ? prev.filter((x) => x !== key) : [...prev, key]));
                                      }}
                                    />
                                    <span style={{ fontSize: 10.5, padding: '1px 5px', borderRadius: 3, background: tb.objectType === 'View' ? 'rgba(210,168,255,0.16)' : 'rgba(46,168,255,0.16)', color: tb.objectType === 'View' ? '#e2c8ff' : '#a5d6ff', flexShrink: 0 }}>
                                      {typeTag}
                                    </span>
                                    <span className="mono" style={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{key}</span>
                                    {alreadyInModel && (
                                      <span style={{ fontSize: 10.5, padding: '1px 6px', borderRadius: 3, background: 'rgba(210,153,34,0.14)', border: '1px solid rgba(210,153,34,0.35)', color: '#e3b341', flexShrink: 0 }}>
                                        {mappedLabel}
                                      </span>
                                    )}
                                  </span>
                                  <span style={{ color: 'var(--text-muted)', flexShrink: 0, marginLeft: 8 }}>{tb.columns.length} {t.colColumns}</span>
                                </label>
                              );
                            })
                          )}
                        </div>
                      );
                    })()}
                    {browsedTables.length > 0 && (() => {
                      const availableCount = browsedTables.filter((tb) => !isObjAlreadyInModel(tb)).length;
                      const validSelected = selectedImportTables.filter((k) => {
                        const match = browsedTables.find((tb) => `${tb.schema}.${tb.name}` === k);
                        return match && !isObjAlreadyInModel(match);
                      });
                      return (
                        <div style={{ display: 'flex', flexDirection: 'column', gap: 8, padding: '8px 10px', border: '1px solid var(--border)', borderRadius: 5, background: 'var(--bg-elevated)' }}>
                          {availableCount === 0 && (
                            <div style={{ fontSize: 12, color: '#e3b341', display: 'flex', alignItems: 'center', gap: 6 }}>
                              <AlertTriangle size={13} style={{ flexShrink: 0 }} />
                              <span>
                                {isZh
                                  ? '该数据源中的所有表和视图均已存在于当前模型中，不能重复导入。'
                                  : 'All tables and views from this source already exist in the current model and cannot be re-imported.'}
                              </span>
                            </div>
                          )}
                          <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                            <span style={{ fontSize: 12, color: 'var(--text-secondary)', whiteSpace: 'nowrap', fontWeight: 600 }}>
                              {isZh ? '导入存储模式' : 'Storage Mode'}
                            </span>
                            <UiSelect
                              value={importStorageMode}
                              onChange={(v) => setImportStorageMode(v as 'Import' | 'DirectQuery' | 'Dual')}
                              style={{ flex: 1 }}
                              options={[
                                { value: 'Import', label: isZh ? '导入缓存 (Import · 内存加速)' : 'Import (In-Memory Cache)' },
                                { value: 'DirectQuery', label: isZh ? '直连查询 (DirectQuery · 实时 SQL)' : 'DirectQuery (Live SQL Pass-through)' },
                                { value: 'Dual', label: isZh ? '混合双模式 (Dual · 维度表推荐)' : 'Dual (Import + DirectQuery)' },
                              ]}
                            />
                          </div>
                          <button
                            className="btn btn-primary"
                            style={{ width: '100%', justifyContent: 'center' }}
                            disabled={validSelected.length === 0}
                            onClick={async () => {
                              try {
                                setStatusError(false);
                                const res = await api.importTablesFromPlugin(
                                  currentPlugin.providerId,
                                  pluginFields,
                                  validSelected,
                                  targetDataSourceName,
                                  importStorageMode,
                                );
                                await onConnected();
                                onToast(fmt(t.importedTablesToast, res.importedCount));
                                onClose();
                              } catch (e) {
                                setStatusError(true);
                                setStatus(`✗ ${e instanceof Error ? e.message : String(e)}`);
                              }
                            }}
                          >
                            {fmt(t.importSelectedTablesBtn, validSelected.length)} ({importStorageMode})
                          </button>
                        </div>
                      );
                    })()}
                    {status && (
                      <div
                        className="mono"
                        style={{
                          fontSize: 12,
                          color: statusError ? '#ff7b72' : 'var(--text-secondary)',
                          padding: statusError ? '6px 9px' : 0,
                          borderRadius: statusError ? 5 : 0,
                          background: statusError ? 'rgba(248, 81, 73, 0.10)' : 'transparent',
                          border: statusError ? '1px solid rgba(248, 81, 73, 0.35)' : 'none',
                        }}
                      >
                        {status}
                      </div>
                    )}
                  </>
                );
              })()}
            </div>
          )}
        </div>

        <div className="modal-footer">
          <button className="btn" onClick={onClose}>{t.close}</button>
          {tab === 'as' && (
            <button className="btn btn-primary" disabled={!server.trim()} onClick={openDb}>{t.openFromServer}</button>
          )}
        </div>
      </div>
    </div>
  );
};

/* 2. Open / Save Model (.bim / TMDL / Folder / PBIP) with Native Windows Dialog & Visual Directory Picker */
export const FileModal: React.FC<{
  mode: 'open' | 'save';
  defaultPath: string;
  modelName?: string;
  onClose: () => void;
  onDone: () => Promise<void>;
  onToast: (msg: string) => void;
}> = ({ mode, defaultPath, modelName = 'model', onClose, onDone, onToast }) => {
  const { locale, t, fmt } = useI18n();
  const isZh = locale === 'zh-CN';
  const desktop = isDesktopApp();
  const safeModelName = (modelName || 'model').replace(/[\\/:*?"<>|]/g, '_');

  const initialIsBim = defaultPath.toLowerCase().endsWith('.bim');
  const [format, setFormat] = useState(initialIsBim ? 'Bim' : 'Tmdl');
  const [path, setPath] = useState(defaultPath);
  const [fileName, setFileName] = useState(() => {
    if (initialIsBim) {
      const parts = defaultPath.split(/[\\/]/);
      return parts[parts.length - 1] || `${safeModelName}.bim`;
    }
    return `${safeModelName}.bim`;
  });
  const [err, setErr] = useState('');
  const [saving, setSaving] = useState(false);

  // Built-in visual directory & file browser (default open in Web browser; also toggleable in Desktop)
  const [showBrowser, setShowBrowser] = useState(!desktop);
  const [fsLoading, setFsLoading] = useState(false);
  const [fsData, setFsData] = useState<{
    currentPath: string;
    parentPath: string | null;
    drives: { name: string; fullPath: string }[];
    quickLinks: { label: string; path: string }[];
    directories: { name: string; fullPath: string }[];
    files: { name: string; fullPath: string; sizeBytes: number }[];
  } | null>(null);
  const [creatingDir, setCreatingDir] = useState(false);
  const [newDirName, setNewDirName] = useState('');

  const loadDir = async (dirPath?: string) => {
    setFsLoading(true);
    setErr('');
    try {
      const res = await api.browseFs(dirPath);
      setFsData(res);
    } catch (e) {
      setErr(e instanceof Error ? e.message : String(e));
    } finally {
      setFsLoading(false);
    }
  };

  useEffect(() => {
    if (showBrowser) {
      const startDir = path.trim() ? path.trim() : undefined;
      void loadDir(startDir);
    }
  }, [showBrowser]);

  const joinPath = (dir: string, name: string) => {
    const cleanDir = dir.replace(/[\\/]+$/, '');
    return cleanDir ? `${cleanDir}\\${name}` : name;
  };

  const ensureBimFilename = (name: string) => {
    const trimmed = (name || `${safeModelName}.bim`).trim();
    return trimmed.toLowerCase().endsWith('.bim') ? trimmed : `${trimmed}.bim`;
  };

  // Resolve final path cleanly (if format=Bim and user chose a directory, auto-append <fileName>.bim)
  const computeFinalPath = () => {
    const raw = path.trim();
    if (!raw) return '';
    if (mode === 'save' && format === 'Bim') {
      if (raw.toLowerCase().endsWith('.bim')) return raw;
      return joinPath(raw, ensureBimFilename(fileName));
    }
    return raw;
  };

  const finalPath = computeFinalPath();

  const handleNativePick = async (pickMode: 'open-file' | 'open-folder' | 'save-file' | 'save-folder') => {
    setErr('');
    const picked = await pickNativePath({
      mode: pickMode,
      format,
      initialPath: path.trim() || fsData?.currentPath || '',
      defaultFileName: format === 'Bim' ? ensureBimFilename(fileName) : safeModelName,
    });
    if (!picked) return;
    if (pickMode === 'save-folder' && format === 'Bim') {
      setPath(joinPath(picked, ensureBimFilename(fileName)));
    } else {
      setPath(picked);
      if (picked.toLowerCase().endsWith('.bim')) {
        const parts = picked.split(/[\\/]/);
        setFileName(parts[parts.length - 1] || `${safeModelName}.bim`);
      }
    }
  };

  const handleSelectBrowserDir = (dirPath: string) => {
    if (!dirPath) return;
    if (mode === 'save' && format === 'Bim') {
      setPath(joinPath(dirPath, ensureBimFilename(fileName)));
    } else {
      setPath(dirPath);
    }
  };

  const handleCreateSubfolder = async () => {
    if (!fsData?.currentPath || !newDirName.trim()) return;
    try {
      const res = await api.mkdirFs(fsData.currentPath, newDirName.trim());
      setNewDirName('');
      setCreatingDir(false);
      await loadDir(res.createdPath);
      handleSelectBrowserDir(res.createdPath);
    } catch (e) {
      setErr(e instanceof Error ? e.message : String(e));
    }
  };

  const submit = async () => {
    if (!finalPath) return;
    setErr('');
    setSaving(true);
    try {
      if (mode === 'open') {
        await api.openPath(finalPath);
        onToast(fmt(t.openedModelMsg, finalPath));
      } else {
        const res = await api.savePath(finalPath, format);
        onToast(fmt(t.savedModelMsg, res.format, res.path));
      }
      await onDone();
      onClose();
    } catch (e) {
      setErr(e instanceof Error ? e.message : String(e));
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="modal-backdrop" onClick={onClose}>
      <div className="modal-card" style={{ width: showBrowser ? 640 : 540 }} onClick={(e) => e.stopPropagation()}>
        <div className="panel-header">
          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
            {mode === 'open' ? <FolderOpen size={15} color="#2ea8ff" /> : <Save size={15} color="#2ea8ff" />}
            {mode === 'open'
              ? t.modalOpenTitle
              : (isZh ? '另存为本地模型（选择目录 / .bim 文件）' : 'Save Model As (Select Folder / .bim File)')}
          </span>
          <button className="btn-ghost" style={{ border: 'none', cursor: 'pointer' }} onClick={onClose}><X size={16} /></button>
        </div>

        <div className="modal-body" style={{ gap: 10 }}>
          {mode === 'save' && (
            <div className="prop-row">
              <span className="prop-label">{isZh ? '保存格式' : 'Save Format'}</span>
              <UiSelect
                value={format}
                onChange={(v) => {
                  setFormat(v);
                  if (v === 'Bim' && path.trim() && !path.trim().toLowerCase().endsWith('.bim')) {
                    setPath(joinPath(path.trim(), ensureBimFilename(fileName)));
                  } else if (v !== 'Bim' && path.trim().toLowerCase().endsWith('.bim')) {
                    const idx = Math.max(path.lastIndexOf('\\'), path.lastIndexOf('/'));
                    if (idx > 0) setPath(path.slice(0, idx));
                  }
                }}
                style={{ width: '100%' }}
                options={[
                  { value: 'Tmdl', label: t.fmtTmdl },
                  { value: 'Bim', label: t.fmtBim },
                  { value: 'Pbip', label: isZh ? 'PBIP Power BI 项目文件夹' : 'PBIP Power BI Project Folder' },
                  { value: 'Folder', label: t.fmtFolder },
                ]}
              />
            </div>
          )}

          {/* Path input + Native Explorer / Directory Picker Buttons */}
          <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
            <span style={{ fontSize: 12, color: 'var(--text-secondary)', fontWeight: 600 }}>
              {mode === 'open'
                ? (isZh ? '模型文件或 TMDL 文件夹路径' : 'Model File or TMDL Folder Path')
                : format === 'Bim'
                  ? (isZh ? '保存目录与 .bim 文件路径' : 'Target Directory & .bim File Path')
                  : (isZh ? '目标保存目录' : 'Target Directory')}
            </span>
            <div style={{ display: 'flex', gap: 6 }}>
              <input
                className="input mono"
                style={{ flex: 1, minWidth: 0, fontSize: 12 }}
                placeholder={
                  mode === 'open'
                    ? (isZh ? '点击右侧按钮选择 .bim 文件或 TMDL 文件夹...' : 'Click browse to choose a .bim file or TMDL folder...')
                    : format === 'Bim'
                      ? (isZh ? '点击右侧「选择目录」或「选择保存位置」...' : 'Click Browse to choose directory or .bim path...')
                      : (isZh ? '点击右侧「选择目录」...' : 'Click Browse to choose folder...')
                }
                value={path}
                onChange={(e) => setPath(e.target.value)}
              />
              {desktop ? (
                mode === 'open' ? (
                  <>
                    <button className="btn btn-primary" style={{ flexShrink: 0 }} onClick={() => void handleNativePick('open-file')}>
                      <FileText size={13} /> {isZh ? '选文件...' : 'File...'}
                    </button>
                    <button className="btn" style={{ flexShrink: 0 }} onClick={() => void handleNativePick('open-folder')}>
                      <FolderOpen size={13} /> {isZh ? '选目录...' : 'Folder...'}
                    </button>
                  </>
                ) : format === 'Bim' ? (
                  <>
                    <button className="btn btn-primary" style={{ flexShrink: 0 }} onClick={() => void handleNativePick('save-file')}>
                      <Save size={13} /> {isZh ? '选择位置...' : 'Save To...'}
                    </button>
                    <button className="btn" style={{ flexShrink: 0 }} onClick={() => void handleNativePick('save-folder')}>
                      <FolderOpen size={13} /> {isZh ? '选目录...' : 'Folder...'}
                    </button>
                  </>
                ) : (
                  <button className="btn btn-primary" style={{ flexShrink: 0 }} onClick={() => void handleNativePick('save-folder')}>
                    <FolderOpen size={13} /> {isZh ? '选择目录...' : 'Choose Folder...'}
                  </button>
                )
              ) : (
                <button
                  className={`btn ${showBrowser ? '' : 'btn-primary'}`}
                  style={{ flexShrink: 0 }}
                  onClick={() => setShowBrowser((v) => !v)}
                >
                  <FolderOpen size={13} /> {showBrowser ? (isZh ? '收起目录浏览' : 'Hide Browser') : (isZh ? '选择目录...' : 'Browse...')}
                </button>
              )}
            </div>

            {mode === 'save' && format === 'Bim' && (
              <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                <span style={{ fontSize: 12, color: 'var(--text-secondary)', whiteSpace: 'nowrap' }}>
                  {isZh ? 'BIM 文件名' : 'BIM File Name'}
                </span>
                <input
                  className="input mono"
                  style={{ flex: 1, height: 26, fontSize: 12 }}
                  value={fileName}
                  onChange={(e) => {
                    const nextName = e.target.value;
                    setFileName(nextName);
                    if (path.trim()) {
                      const cleanDir = path.trim().toLowerCase().endsWith('.bim')
                        ? path.slice(0, Math.max(path.lastIndexOf('\\'), path.lastIndexOf('/')))
                        : path.trim();
                      if (cleanDir) setPath(joinPath(cleanDir, nextName));
                    }
                  }}
                />
              </div>
            )}

            {desktop && (
              <div style={{ display: 'flex', justifyContent: 'flex-end' }}>
                <button
                  type="button"
                  className="btn-ghost"
                  style={{ border: 'none', fontSize: 11.5, color: 'var(--text-muted)', cursor: 'pointer', padding: '1px 4px' }}
                  onClick={() => setShowBrowser((v) => !v)}
                >
                  {showBrowser ? (isZh ? '隐藏内嵌目录浏览' : 'Hide inline browser') : (isZh ? '使用内嵌目录浏览器' : 'Use inline folder browser')}
                </button>
              </div>
            )}
          </div>

          {/* Built-in Visual Local Disk / Folder Browser */}
          {showBrowser && (
            <div style={{ border: '1px solid var(--border)', borderRadius: 6, background: 'var(--bg-canvas)', overflow: 'hidden' }}>
              {/* Quick access & Drives strip */}
              <div style={{ display: 'flex', flexWrap: 'wrap', gap: 4, padding: '6px 8px', borderBottom: '1px solid var(--border)', background: 'var(--bg-elevated)', alignItems: 'center' }}>
                <button className="btn" style={{ height: 23, fontSize: 11, padding: '0 6px' }} onClick={() => void loadDir('')}>
                  <HardDrive size={11} color="#2ea8ff" /> {isZh ? '所有磁盘' : 'Drives'}
                </button>
                {fsData?.quickLinks.map((q) => (
                  <button
                    key={q.path}
                    className="btn"
                    style={{ height: 23, fontSize: 11, padding: '0 6px' }}
                    onClick={() => void loadDir(q.path)}
                  >
                    {q.label}
                  </button>
                ))}
                {fsData?.drives.map((d) => (
                  <button
                    key={d.fullPath}
                    className="btn mono"
                    style={{ height: 23, fontSize: 11, padding: '0 6px' }}
                    onClick={() => void loadDir(d.fullPath)}
                  >
                    {d.name}
                  </button>
                ))}
              </div>

              {/* Current folder bar + Up + New Folder + Select Current */}
              <div style={{ display: 'flex', alignItems: 'center', gap: 6, padding: '6px 8px', borderBottom: '1px solid var(--border)', fontSize: 12 }}>
                <button
                  className="btn"
                  style={{ height: 24, padding: '0 6px' }}
                  disabled={!fsData?.currentPath}
                  title={isZh ? '返回上级目录' : 'Parent Folder'}
                  onClick={() => void loadDir(fsData?.parentPath ?? '')}
                >
                  <ArrowUp size={12} />
                </button>
                <span className="mono" style={{ flex: 1, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap', color: '#a5d6ff' }} title={fsData?.currentPath || ''}>
                  {fsData?.currentPath || (isZh ? '此电脑 / 磁盘根目录' : 'This PC / Drives')}
                </span>
                {fsData?.currentPath && (
                  <>
                    <button
                      className="btn"
                      style={{ height: 24, fontSize: 11, padding: '0 7px' }}
                      onClick={() => setCreatingDir((v) => !v)}
                    >
                      <FolderPlus size={12} color="#3fb950" /> {isZh ? '新建文件夹' : 'New Folder'}
                    </button>
                    <button
                      className="btn btn-primary"
                      style={{ height: 24, fontSize: 11, padding: '0 8px' }}
                      onClick={() => handleSelectBrowserDir(fsData.currentPath)}
                    >
                      {mode === 'save' && format === 'Bim'
                        ? (isZh ? '保存到此目录' : 'Save Here')
                        : (isZh ? '选定此目录' : 'Use This Folder')}
                    </button>
                  </>
                )}
              </div>

              {creatingDir && fsData?.currentPath && (
                <div style={{ display: 'flex', gap: 6, padding: '6px 8px', borderBottom: '1px solid var(--border)', background: 'var(--bg-elevated)' }}>
                  <input
                    className="input"
                    style={{ flex: 1, height: 25, fontSize: 12 }}
                    placeholder={isZh ? '输入新文件夹名称...' : 'Enter new folder name...'}
                    value={newDirName}
                    onChange={(e) => setNewDirName(e.target.value)}
                    onKeyDown={(e) => { if (e.key === 'Enter') void handleCreateSubfolder(); }}
                    autoFocus
                  />
                  <button className="btn btn-primary" style={{ height: 25, fontSize: 11.5 }} disabled={!newDirName.trim()} onClick={() => void handleCreateSubfolder()}>
                    {isZh ? '创建' : 'Create'}
                  </button>
                  <button className="btn" style={{ height: 25, fontSize: 11.5 }} onClick={() => { setCreatingDir(false); setNewDirName(''); }}>
                    {t.cancel}
                  </button>
                </div>
              )}

              {/* Directory & File listing */}
              <div style={{ maxHeight: 210, overflowY: 'auto', padding: 4 }}>
                {fsLoading && <div style={{ padding: 10, fontSize: 12, color: 'var(--text-muted)' }}>{t.loadingText}</div>}
                {!fsLoading && fsData && fsData.directories.length === 0 && fsData.files.length === 0 && (
                  <div style={{ padding: 12, fontSize: 12, color: 'var(--text-muted)', textAlign: 'center' }}>
                    {isZh ? '该目录下暂无子文件夹或模型文件' : 'No subfolders or model files here'}
                  </div>
                )}
                {!fsLoading && fsData?.directories.map((d) => (
                  <div
                    key={d.fullPath}
                    className="tree-row"
                    style={{ padding: '4px 8px', borderRadius: 4 }}
                    onClick={() => {
                      handleSelectBrowserDir(d.fullPath);
                      void loadDir(d.fullPath);
                    }}
                  >
                    <Folder size={13} color="#e5c07b" />
                    <span className="tree-label">{d.name}</span>
                    <span style={{ fontSize: 10.5, color: 'var(--text-muted)' }}>{isZh ? '点击进入' : 'Open'}</span>
                  </div>
                ))}
                {!fsLoading && fsData?.files.map((f) => (
                  <div
                    key={f.fullPath}
                    className={`tree-row ${path === f.fullPath ? 'selected' : ''}`}
                    style={{ padding: '4px 8px', borderRadius: 4 }}
                    onClick={() => {
                      setPath(f.fullPath);
                      if (f.name.toLowerCase().endsWith('.bim')) {
                        setFileName(f.name);
                        if (mode === 'save') setFormat('Bim');
                      }
                    }}
                  >
                    <FileText size={13} color="#56b6ff" />
                    <span className="tree-label mono">{f.name}</span>
                    <span style={{ fontSize: 10.5, color: 'var(--text-muted)' }}>{Math.max(1, Math.round(f.sizeBytes / 1024))} KB</span>
                  </div>
                ))}
              </div>
            </div>
          )}

          {mode === 'save' && finalPath && (
            <div style={{ fontSize: 11.5, color: 'var(--text-secondary)', padding: '5px 8px', borderRadius: 4, background: 'var(--bg-canvas)', border: '1px solid var(--border)' }}>
              <span>{isZh ? '最终保存目标：' : 'Final target: '}</span>
              <span className="mono" style={{ color: '#7ee787' }}>{finalPath}</span>
            </div>
          )}

          {err && <div className="sev-error">{err}</div>}
        </div>

        <div className="modal-footer">
          <button className="btn" onClick={onClose}>{t.cancel}</button>
          <button className="btn btn-primary" disabled={!finalPath || saving} onClick={() => void submit()}>
            {saving
              ? (isZh ? '保存中...' : 'Saving...')
              : mode === 'open'
                ? t.openModelBtn
                : (format === 'Bim' ? (isZh ? '保存为 .bim' : 'Save as .bim') : t.saveModelBtn)}
          </button>
        </div>
      </div>
    </div>
  );
};

/* 3. Export BIM / TMSL Preview Modal */
export const ExportModal: React.FC<{ onClose: () => void }> = ({ onClose }) => {
  const { t } = useI18n();
  const [kind, setKind] = useState<'bim' | 'tmsl'>('bim');
  const [content, setContent] = useState(t.loadingText);

  useEffect(() => {
    setContent(t.loadingText);
    (kind === 'bim' ? api.exportBim() : api.exportTmsl())
      .then(setContent)
      .catch((e) => setContent(String(e)));
  }, [kind]);

  return (
    <div className="modal-backdrop" onClick={onClose}>
      <div className="modal-card" style={{ width: 760, height: '80vh' }} onClick={(e) => e.stopPropagation()}>
        <div className="panel-header">
          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
            <FileJson size={15} color="#2ea8ff" /> {t.modalExportTitle} ({kind.toUpperCase()})
          </span>
          <div style={{ display: 'flex', gap: 6 }}>
            <button className={`btn ${kind === 'bim' ? 'btn-primary' : ''}`} onClick={() => setKind('bim')}>model.bim</button>
            <button className={`btn ${kind === 'tmsl' ? 'btn-primary' : ''}`} onClick={() => setKind('tmsl')}>TMSL CreateOrReplace</button>
            <button className="btn" onClick={() => navigator.clipboard?.writeText(content)}>{t.copy}</button>
            <button className="btn-ghost" style={{ border: 'none', cursor: 'pointer' }} onClick={onClose}><X size={16} /></button>
          </div>
        </div>
        <pre className="panel-scroll mono" style={{ margin: 0, padding: 14, fontSize: 12, background: 'var(--bg-canvas)' }}>
          {content}
        </pre>
      </div>
    </div>
  );
};

/* 4. Batch Rename Modal */
export const BatchRenameModal: React.FC<{
  onClose: () => void;
  onDone: () => Promise<void>;
  onToast: (msg: string) => void;
}> = ({ onClose, onDone, onToast }) => {
  const { t } = useI18n();
  const [targetType, setTargetType] = useState('Measure');
  const [find, setFind] = useState('');
  const [replace, setReplace] = useState('');
  const [useRegex, setUseRegex] = useState(false);

  const run = async () => {
    const res = await api.batchRename(targetType, find, replace, useRegex);
    await onDone();
    onToast(`${t.rename}: ${res.renamedCount}`);
    onClose();
  };

  return (
    <div className="modal-backdrop" onClick={onClose}>
      <div className="modal-card" style={{ width: 460 }} onClick={(e) => e.stopPropagation()}>
        <div className="panel-header">
          <span>{t.modalBatchRenameTitle}</span>
          <button className="btn-ghost" style={{ border: 'none', cursor: 'pointer' }} onClick={onClose}><X size={16} /></button>
        </div>
        <div className="modal-body">
          <UiSelect
            value={targetType}
            onChange={setTargetType}
            style={{ width: '100%' }}
            options={[
              { value: 'Measure', label: t.statusMeasures },
              { value: 'Column', label: t.colColumns },
              { value: 'Table', label: t.statusTables },
              { value: 'All', label: `${t.statusMeasures} & ${t.colColumns}` },
            ]}
          />
          <input className="input" placeholder={t.findPlaceholder} value={find} onChange={(e) => setFind(e.target.value)} />
          <input className="input" placeholder={t.replacePlaceholder} value={replace} onChange={(e) => setReplace(e.target.value)} />
          <label style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
            <input type="checkbox" checked={useRegex} onChange={(e) => setUseRegex(e.target.checked)} />
            {t.useRegex}
          </label>
        </div>
        <div className="modal-footer">
          <button className="btn" onClick={onClose}>{t.cancel}</button>
          <button className="btn btn-primary" disabled={!find} onClick={run}>{t.applyBatchRename}</button>
        </div>
      </div>
    </div>
  );
};

/* 5. Create New Empty Semantic Model Modal */
export const NewModelModal: React.FC<{
  onClose: () => void;
  onCreated: (openImportWizard: boolean) => Promise<void>;
  onToast: (msg: string) => void;
}> = ({ onClose, onCreated, onToast }) => {
  const { locale, t, fmt } = useI18n();
  const [name, setName] = useState('MySemanticModel');
  const [compat, setCompat] = useState('1600');
  const [culture, setCulture] = useState<string>(locale);
  const [openImportAfter, setOpenImportAfter] = useState(true);
  const [creating, setCreating] = useState(false);

  const handleCreate = async () => {
    const clean = name.trim();
    if (!clean) return;
    setCreating(true);
    try {
      await api.newModel(clean, Number(compat), culture);
      onToast(fmt(t.toastNewModelCreated, clean));
      await onCreated(openImportAfter);
    } finally {
      setCreating(false);
    }
  };

  return (
    <div className="modal-backdrop" onClick={onClose}>
      <div className="modal-card" style={{ width: 500 }} onClick={(e) => e.stopPropagation()}>
        <div className="panel-header">
          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
            <FilePlus2 size={15} color="#2ea8ff" /> {t.modalNewModelTitle}
          </span>
          <button className="btn-ghost" style={{ border: 'none', cursor: 'pointer' }} onClick={onClose}><X size={16} /></button>
        </div>

        <div className="modal-body">
          <div className="prop-row">
            <span className="prop-label">{t.newModelNameLabel}</span>
            <input className="input" value={name} onChange={(e) => setName(e.target.value)} autoFocus />
          </div>
          <div className="prop-row">
            <span className="prop-label">{t.newModelCompatLabel}</span>
            <UiSelect
              value={compat}
              onChange={setCompat}
              style={{ width: '100%' }}
              options={[
                { value: '1600', label: locale === 'zh-CN' ? '1600 — SSAS 2022 / 2025（本地部署推荐）' : '1600 — SSAS 2022 / 2025 (Recommended for On-Prem)' },
                { value: '1500', label: locale === 'zh-CN' ? '1500 — SSAS 2019 兼容' : '1500 — SSAS 2019 Compatible' },
                { value: '1702', label: locale === 'zh-CN' ? '1702 — Power BI / Fabric 最新特性 (UDF)' : '1702 — Power BI / Fabric Latest (DAX UDF)' },
              ]}
            />
          </div>
          <div className="prop-row">
            <span className="prop-label">{t.newModelCultureLabel}</span>
            <UiSelect
              value={culture}
              onChange={setCulture}
              style={{ width: '100%' }}
              options={[
                { value: 'zh-CN', label: 'zh-CN (简体中文)' },
                { value: 'en-US', label: 'en-US (English - United States)' },
              ]}
            />
          </div>
          <label style={{ display: 'inline-flex', alignItems: 'center', gap: 8, marginTop: 4, fontSize: 12.5, cursor: 'pointer' }}>
            <input type="checkbox" checked={openImportAfter} onChange={(e) => setOpenImportAfter(e.target.checked)} />
            <span>{t.newModelOpenImportOpt}</span>
          </label>
        </div>

        <div className="modal-footer">
          <button className="btn" onClick={onClose}>{t.cancel}</button>
          <button className="btn btn-primary" disabled={!name.trim() || creating} onClick={handleCreate}>
            <FilePlus2 size={13} /> {t.createModelBtn}
          </button>
        </div>
      </div>
    </div>
  );
};

/* 6. Guided SSAS / Fabric Deploy & Auto-Refresh Wizard Modal */
export const DeployModal: React.FC<{
  model: TabularModel;
  connectedServer?: string | null;
  onClose: () => void;
  onDeployed: () => Promise<void>;
  onGoPivot: () => void;
  onToast: (msg: string) => void;
}> = ({ model, connectedServer, onClose, onDeployed, onGoPivot, onToast }) => {
  const { locale, t, fmt } = useI18n();
  const isZh = locale === 'zh-CN';
  const [server, setServer] = useState(connectedServer || model.serverName || 'localhost');
  const [authMode, setAuthMode] = useState<AsAuthMode>(connectedServer ? 'Session' : 'WindowsIntegrated');
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [dbName, setDbName] = useState(model.databaseName || model.name || 'NewSemanticModel');
  const [deployDataSources, setDeployDataSources] = useState(true);
  const [deployRoles, setDeployRoles] = useState(true);
  const [autoRefresh, setAutoRefresh] = useState(true);
  const [existingDbs, setExistingDbs] = useState<{ name: string; compatibilityLevel: number }[] | null>(null);
  const [tmslPreview, setTmslPreview] = useState('');
  const [busy, setBusy] = useState<'deploy' | 'refresh' | 'check' | null>(null);
  const [logs, setLogs] = useState<{ ok: boolean; text: string }[]>([]);
  const [deploySucceeded, setDeploySucceeded] = useState(false);
  const [pendingConflict, setPendingConflict] = useState<ServerVersionCheck | null>(null);

  const buildAuth = (): AsAuthOptions =>
    authMode === 'WindowsCredentials' || authMode === 'UsernamePassword'
      ? { authMode, username: username.trim(), password }
      : { authMode };

  const handleAuthModeChange = (nextMode: AsAuthMode) => {
    if (authMode === 'Session' && nextMode !== 'Session') {
      setServer((prev) => stripAuthDisplaySuffix(prev));
    }
    setAuthMode(nextMode);
  };

  const checkServer = async (preserveLogs = false) => {
    setBusy('check');
    try {
      const dbs = await api.listDatabases(server.trim(), buildAuth());
      setExistingDbs(dbs.map((d) => ({ name: d.name, compatibilityLevel: d.compatibilityLevel })));
      if (!preserveLogs) setLogs([]);
    } catch (e) {
      setExistingDbs(null);
      if (!preserveLogs) setLogs([{ ok: false, text: e instanceof Error ? e.message : String(e) }]);
    } finally {
      setBusy(null);
    }
  };

  useEffect(() => {
    checkServer().catch(() => {});
  }, []);

  const matchedDb = existingDbs?.find((d) => d.name.toLowerCase() === dbName.trim().toLowerCase()) ?? null;
  const targetExists = matchedDb !== null;
  const proactiveLowerCompat = matchedDb !== null && model.compatibilityLevel < matchedDb.compatibilityLevel;

  const handleDryRun = async () => {
    const res = await api.deployModel(server.trim(), dbName.trim(), false, {
      deployPartitions: deployDataSources,
      deployDataSources,
      deployRoles,
      ...buildAuth(),
    });
    setTmslPreview(res.generatedTmsl ?? res.message);
  };

  const handleDeploy = async (force = false) => {
    setBusy('deploy');
    setLogs([]);
    setPendingConflict(null);
    setDeploySucceeded(false);
    try {
      const res = await api.deployModel(server.trim(), dbName.trim(), true, {
        deployPartitions: deployDataSources,
        deployDataSources,
        deployRoles,
        force,
        ...buildAuth(),
      });
      if (res.requiresConfirmation && res.versionCheck) {
        setPendingConflict(res.versionCheck);
        return;
      }
      if (!res.success) {
        setLogs([{ ok: false, text: res.message }]);
        return;
      }

      const nextLogs: { ok: boolean; text: string }[] = [
        { ok: true, text: fmt(t.deployStep1Ok, server.trim(), dbName.trim()) },
      ];
      setLogs([...nextLogs]);

      if (autoRefresh) {
        const ref = await api.refreshModel(null, 'Full');
        if (ref.status === 'Succeeded') {
          nextLogs.push({ ok: true, text: t.deployStep2Ok });
        } else {
          nextLogs.push({ ok: false, text: fmt(t.deployStep2Fail, ref.errorMessage ?? ref.status) });
        }
        setLogs([...nextLogs]);
      }

      setDeploySucceeded(true);
      await onDeployed();
      onToast(res.message);
      await checkServer(true);
    } catch (e) {
      setLogs([{ ok: false, text: e instanceof Error ? e.message : String(e) }]);
    } finally {
      setBusy(null);
    }
  };

  const handleRefreshOnly = async () => {
    setBusy('refresh');
    try {
      const ref = await api.refreshModel(null, 'Full');
      setLogs([
        ref.status === 'Succeeded'
          ? { ok: true, text: t.deployStep2Ok }
          : { ok: false, text: fmt(t.deployStep2Fail, ref.errorMessage ?? ref.status) },
      ]);
      if (ref.status === 'Succeeded') {
        setDeploySucceeded(true);
        await onDeployed();
        onToast(t.deployStep2Ok);
      }
    } catch (e) {
      setLogs([{ ok: false, text: e instanceof Error ? e.message : String(e) }]);
    } finally {
      setBusy(null);
    }
  };

  return (
    <div className="modal-backdrop" onClick={onClose}>
      <div className="modal-card" style={{ width: 640 }} onClick={(e) => e.stopPropagation()}>
        <div className="panel-header">
          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
            <Rocket size={15} color="#3fb950" /> {t.modalDeployTitle}
          </span>
          <button className="btn-ghost" style={{ border: 'none', cursor: 'pointer' }} onClick={onClose}><X size={16} /></button>
        </div>

        <div className="modal-body">
          <div style={{ fontSize: 12.5, color: 'var(--text-secondary)', lineHeight: 1.5 }}>{t.deployDesc}</div>

          {model.tables.length === 0 && (
            <div style={{ padding: '8px 10px', borderRadius: 5, background: 'rgba(210, 153, 34, 0.12)', border: '1px solid rgba(210, 153, 34, 0.4)', color: 'var(--warning)', fontSize: 12, display: 'flex', alignItems: 'center', gap: 8 }}>
              <AlertTriangle size={14} style={{ flexShrink: 0 }} />
              <span>{t.deployNoTablesWarn}</span>
            </div>
          )}

          <div className="prop-row">
            <span className="prop-label">{t.deployServerLabel}</span>
            <div style={{ display: 'flex', gap: 6 }}>
              <input className="input" style={{ flex: 1 }} value={server} onChange={(e) => setServer(e.target.value)} placeholder="localhost, 192.168.1.100 or powerbi://..." />
              <button className="btn" disabled={busy !== null || !server.trim()} onClick={() => void checkServer(false)}>
                {t.deployCheckServer}
              </button>
            </div>
          </div>

          <AsAuthFields
            isZh={isZh}
            authMode={authMode}
            onAuthModeChange={handleAuthModeChange}
            username={username}
            onUsernameChange={setUsername}
            password={password}
            onPasswordChange={setPassword}
            allowSessionReuse={Boolean(connectedServer)}
            compact
          />

          <div className="prop-row">
            <span className="prop-label">{t.deployDbLabel}</span>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
              <input className="input" value={dbName} onChange={(e) => setDbName(e.target.value)} />
              {existingDbs !== null && (
                <span style={{ fontSize: 11.5, color: targetExists ? 'var(--warning)' : 'var(--success)' }}>
                  ● {targetExists ? `${t.deployWillOverwrite} (CL ${matchedDb!.compatibilityLevel})` : t.deployWillCreate}
                  {existingDbs.length > 0 ? ` (${existingDbs.map((d) => d.name).join(', ')})` : ''}
                </span>
              )}
              {proactiveLowerCompat && (
                <span style={{ fontSize: 11.5, color: '#ff7b72', display: 'inline-flex', alignItems: 'center', gap: 5 }}>
                  <AlertTriangle size={12} />
                  {isZh
                    ? `警告：本地兼容级别 (${model.compatibilityLevel}) 低于服务器现有库 (${matchedDb!.compatibilityLevel})，部署时将弹出确认并保持服务器兼容级别。`
                    : `Warning: Local CompatibilityLevel (${model.compatibilityLevel}) is lower than server DB (${matchedDb!.compatibilityLevel}).`}
                </span>
              )}
            </div>
          </div>

          <div style={{ display: 'flex', flexDirection: 'column', gap: 6, padding: '8px 10px', borderRadius: 6, background: 'var(--bg-canvas)', border: '1px solid var(--border)' }}>
            <label style={{ display: 'inline-flex', alignItems: 'center', gap: 8, fontSize: 12.5, cursor: 'pointer' }}>
              <input type="checkbox" checked={deployDataSources} onChange={(e) => setDeployDataSources(e.target.checked)} />
              <span>{t.deployOptDataSources}</span>
            </label>
            <label style={{ display: 'inline-flex', alignItems: 'center', gap: 8, fontSize: 12.5, cursor: 'pointer' }}>
              <input type="checkbox" checked={deployRoles} onChange={(e) => setDeployRoles(e.target.checked)} />
              <span>{t.deployOptRoles}</span>
            </label>
            <label style={{ display: 'inline-flex', alignItems: 'center', gap: 8, fontSize: 12.5, cursor: 'pointer', fontWeight: 600, color: 'var(--accent)' }}>
              <input type="checkbox" checked={autoRefresh} onChange={(e) => setAutoRefresh(e.target.checked)} />
              <span>{t.deployOptAutoRefresh}</span>
            </label>
          </div>

          {pendingConflict && (
            <div style={{ padding: '10px 12px', borderRadius: 6, background: 'rgba(210, 153, 34, 0.14)', border: '1px solid rgba(210, 153, 34, 0.55)', display: 'flex', flexDirection: 'column', gap: 8 }}>
              <div style={{ display: 'flex', alignItems: 'center', gap: 6, fontWeight: 700, color: '#f2cc60', fontSize: 12.5 }}>
                <AlertTriangle size={15} />
                {isZh ? '检测到服务器版本冲突 / 兼容级别不一致' : 'Server Version Conflict / Compatibility Mismatch'}
              </div>
              <VersionCheckDetails check={pendingConflict} isZh={isZh} />
              <div style={{ display: 'flex', gap: 8, justifyContent: 'flex-end', marginTop: 2 }}>
                <button className="btn" style={{ height: 26, fontSize: 12 }} onClick={() => setPendingConflict(null)}>
                  {isZh ? '取消' : 'Cancel'}
                </button>
                <button
                  className="btn"
                  style={{ height: 26, fontSize: 12 }}
                  onClick={async () => {
                    await api.openFromServer(server.trim(), dbName.trim(), buildAuth());
                    await onDeployed();
                    onToast(isZh ? `已从服务器重新加载 ${dbName.trim()}` : `Reloaded ${dbName.trim()} from server`);
                    onClose();
                  }}
                >
                  <RefreshCw size={12} /> {isZh ? '从服务器重新加载' : 'Reload from Server'}
                </button>
                <button
                  className="btn btn-danger"
                  style={{ height: 26, fontSize: 12 }}
                  onClick={() => handleDeploy(true)}
                >
                  <Rocket size={12} /> {isZh ? '确认风险，强制部署' : 'Force Deploy Anyway'}
                </button>
              </div>
            </div>
          )}

          {logs.length > 0 && (
            <div style={{ display: 'flex', flexDirection: 'column', gap: 5, padding: '8px 10px', borderRadius: 6, background: 'var(--bg-canvas)', border: '1px solid var(--border)' }}>
              {logs.map((l, i) => (
                <div key={i} className={l.ok ? 'sev-ok' : 'sev-error'} style={{ fontSize: 12.5, display: 'flex', alignItems: 'center', gap: 6 }}>
                  {l.ok ? <CheckCircle2 size={14} /> : <AlertTriangle size={14} />}
                  <span>{l.text}</span>
                </div>
              ))}
            </div>
          )}

          {tmslPreview && (
            <pre className="mono" style={{ maxHeight: 160, overflow: 'auto', margin: 0, padding: 10, borderRadius: 5, background: 'var(--bg-canvas)', border: '1px solid var(--border)', fontSize: 11.5, color: '#a5d6ff' }}>
              {tmslPreview}
            </pre>
          )}
        </div>

        <div className="modal-footer" style={{ justifyContent: 'space-between', flexWrap: 'wrap' }}>
          <div style={{ display: 'flex', gap: 6 }}>
            <button className="btn" disabled={busy !== null} onClick={handleDryRun}>{t.genTmslDryRun}</button>
            {connectedServer && (
              <button className="btn" disabled={busy !== null} onClick={handleRefreshOnly}>
                <RefreshCw size={12} /> {busy === 'refresh' ? t.refreshingBtn : t.refreshOnlyBtn}
              </button>
            )}
          </div>
          <div style={{ display: 'flex', gap: 6 }}>
            {deploySucceeded && (
              <button className="btn" style={{ borderColor: 'var(--success)', color: 'var(--success)' }} onClick={() => { onClose(); onGoPivot(); }}>
                {t.deployGoPivot} <ArrowRight size={13} />
              </button>
            )}
            <button className="btn" onClick={onClose}>{t.close}</button>
            <button className="btn btn-primary" disabled={busy !== null || !server.trim() || !dbName.trim() || model.tables.length === 0} onClick={() => handleDeploy(false)}>
              <Rocket size={13} /> {busy === 'deploy' ? t.deployingBtn : t.deployNowBtn}
            </button>
          </div>
        </div>
      </div>
    </div>
  );
};

/* 7. Create Relationship Modal */
export const CreateRelationshipModal: React.FC<{
  model: TabularModel;
  initialFromTable?: string;
  initialFromColumn?: string;
  initialToTable?: string;
  initialToColumn?: string;
  onClose: () => void;
  onCreated: (createdId: string) => Promise<void>;
  onToast: (msg: string) => void;
}> = ({
  model,
  initialFromTable,
  initialFromColumn,
  initialToTable,
  initialToColumn,
  onClose,
  onCreated,
  onToast,
}) => {
  const { locale, t, fmt } = useI18n();
  const isZh = locale === 'zh-CN';
  const eligibleTables = model.tables.filter((tb) => !tb.calculationGroup);
  const colsOf = (tableName: string) =>
    (eligibleTables.find((tb) => tb.name === tableName)?.columns ?? []).filter(
      (c) => c.columnType !== 'RowNumber' && !c.name.startsWith('RowNumber-'),
    );

  const defaultFromTable =
    initialFromTable && eligibleTables.some((tb) => tb.name === initialFromTable)
      ? initialFromTable
      : (eligibleTables.find((tb) => tb.tableGroup?.toLowerCase().includes('fact') || tb.measures.length > 0)?.name ?? eligibleTables[0]?.name ?? '');

  const defaultToTable =
    initialToTable && eligibleTables.some((tb) => tb.name === initialToTable && tb.name !== defaultFromTable)
      ? initialToTable
      : (eligibleTables.find((tb) => tb.name !== defaultFromTable)?.name ?? '');

  const [fromTable, setFromTable] = useState(defaultFromTable);
  const [fromColumn, setFromColumn] = useState(() => {
    const cols = colsOf(defaultFromTable);
    if (initialFromColumn && cols.some((c) => c.name === initialFromColumn)) return initialFromColumn;
    return cols.find((c) => /key$|id$/i.test(c.name))?.name ?? cols[0]?.name ?? '';
  });
  const [toTable, setToTable] = useState(defaultToTable);
  const [toColumn, setToColumn] = useState(() => {
    const cols = colsOf(defaultToTable);
    if (initialToColumn && cols.some((c) => c.name === initialToColumn)) return initialToColumn;
    if (initialFromColumn && cols.some((c) => c.name.toLowerCase() === initialFromColumn.toLowerCase())) {
      return cols.find((c) => c.name.toLowerCase() === initialFromColumn.toLowerCase())!.name;
    }
    return cols.find((c) => c.isKey || /key$|id$/i.test(c.name))?.name ?? cols[0]?.name ?? '';
  });
  const [fromCard, setFromCard] = useState<'Many' | 'One'>('Many');
  const [toCard, setToCard] = useState<'One' | 'Many'>('One');
  const [crossFilter, setCrossFilter] = useState<'OneDirection' | 'BothDirections'>('OneDirection');
  const [secFilter, setSecFilter] = useState<'OneDirection' | 'BothDirections'>('OneDirection');
  const [isActive, setIsActive] = useState(true);
  const [relyRi, setRelyRi] = useState(false);
  const [saving, setSaving] = useState(false);
  const [err, setErr] = useState('');

  const fromCols = colsOf(fromTable);
  const toCols = colsOf(toTable);

  const handleFromTableChange = (nextTbl: string) => {
    setFromTable(nextTbl);
    const cols = colsOf(nextTbl);
    const nextCol = cols.find((c) => /key$|id$/i.test(c.name))?.name ?? cols[0]?.name ?? '';
    setFromColumn(nextCol);
    if (nextTbl === toTable) {
      const alt = eligibleTables.find((tb) => tb.name !== nextTbl)?.name ?? '';
      setToTable(alt);
      const altCols = colsOf(alt);
      const match = altCols.find((c) => c.name.toLowerCase() === nextCol.toLowerCase())?.name ?? altCols[0]?.name ?? '';
      setToColumn(match);
    }
  };

  const handleFromColumnChange = (nextCol: string) => {
    setFromColumn(nextCol);
    const matchInCurrent = toCols.find((c) => c.name.toLowerCase() === nextCol.toLowerCase());
    if (matchInCurrent) {
      setToColumn(matchInCurrent.name);
      return;
    }
    // Smart-suggest another table containing an identical column name
    const matchingTable = eligibleTables.find(
      (tb) => tb.name !== fromTable && colsOf(tb.name).some((c) => c.name.toLowerCase() === nextCol.toLowerCase()),
    );
    if (matchingTable) {
      setToTable(matchingTable.name);
      const mCol = colsOf(matchingTable.name).find((c) => c.name.toLowerCase() === nextCol.toLowerCase());
      if (mCol) setToColumn(mCol.name);
    }
  };

  const handleToTableChange = (nextTbl: string) => {
    setToTable(nextTbl);
    const cols = colsOf(nextTbl);
    const match = cols.find((c) => c.name.toLowerCase() === fromColumn.toLowerCase())?.name
      ?? cols.find((c) => c.isKey || /key$|id$/i.test(c.name))?.name
      ?? cols[0]?.name
      ?? '';
    setToColumn(match);
  };

  const submit = async () => {
    if (!fromTable || !fromColumn || !toTable || !toColumn) return;
    if (fromTable === toTable) {
      setErr(isZh ? '源表和目标表不能相同。' : 'Source and target tables must be different.');
      return;
    }
    setSaving(true);
    setErr('');
    try {
      const res = await api.addRelationship(fromTable, fromColumn, toTable, toColumn, {
        fromCardinality: fromCard,
        toCardinality: toCard,
        crossFilteringBehavior: crossFilter,
        securityFilteringBehavior: secFilter,
        isActive,
        relyOnReferentialIntegrity: relyRi,
      });
      await onCreated(res.created.id);
      onToast(fmt(t.toastCreatedRel, fromTable, fromColumn, toTable, toColumn));
      onClose();
    } catch (e) {
      setErr(e instanceof Error ? e.message : String(e));
    } finally {
      setSaving(false);
    }
  };

  const fromSym = fromCard === 'Many' ? '*' : '1';
  const toSym = toCard === 'Many' ? '*' : '1';
  const arrowSym = crossFilter === 'BothDirections' ? '◀──▶' : (toCard === 'One' && fromCard === 'Many' ? '◀──' : '──▶');

  return (
    <div className="modal-backdrop" onClick={onClose}>
      <div className="modal-card" style={{ width: 560 }} onClick={(e) => e.stopPropagation()}>
        <div className="panel-header">
          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
            <GitBranch size={15} color="#3fb950" /> {isZh ? '新建模型关系' : 'Create Relationship'}
          </span>
          <button className="btn-ghost" style={{ border: 'none', cursor: 'pointer' }} onClick={onClose}><X size={16} /></button>
        </div>

        <div className="modal-body" style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
          {eligibleTables.length < 2 ? (
            <div style={{ fontSize: 12.5, color: 'var(--warning)' }}>
              {isZh ? '至少需要 2 张表才能建立关系，请先导入或新建表。' : 'At least 2 tables are required to create a relationship.'}
            </div>
          ) : (
            <>
              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
                <div style={{ padding: 10, borderRadius: 6, background: 'var(--bg-canvas)', border: '1px solid var(--border)', display: 'flex', flexDirection: 'column', gap: 8 }}>
                  <div style={{ fontSize: 11.5, fontWeight: 700, color: '#79c0ff' }}>
                    {isZh ? '源端（通常为事实表 / 外键）' : 'From (Fact / Foreign Key)'}
                  </div>
                  <div>
                    <div style={{ fontSize: 11, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '源表' : 'From Table'}</div>
                    <UiSelect
                      value={fromTable}
                      onChange={handleFromTableChange}
                      style={{ width: '100%' }}
                      options={eligibleTables.map((tb) => ({ value: tb.name, label: tb.name }))}
                    />
                  </div>
                  <div>
                    <div style={{ fontSize: 11, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '源列' : 'From Column'}</div>
                    <UiSelect
                      value={fromColumn}
                      onChange={handleFromColumnChange}
                      style={{ width: '100%' }}
                      options={fromCols.map((c) => ({ value: c.name, label: `${c.name} (${c.dataType})` }))}
                    />
                  </div>
                  <div>
                    <div style={{ fontSize: 11, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '源端基数' : 'From Cardinality'}</div>
                    <UiSelect
                      value={fromCard}
                      onChange={(v) => setFromCard(v as 'Many' | 'One')}
                      style={{ width: '100%' }}
                      options={[
                        { value: 'Many', label: isZh ? '多 (Many / *)' : 'Many (*)' },
                        { value: 'One', label: isZh ? '一 (One / 1)' : 'One (1)' },
                      ]}
                    />
                  </div>
                </div>

                <div style={{ padding: 10, borderRadius: 6, background: 'var(--bg-canvas)', border: '1px solid var(--border)', display: 'flex', flexDirection: 'column', gap: 8 }}>
                  <div style={{ fontSize: 11.5, fontWeight: 700, color: '#7ee787' }}>
                    {isZh ? '目标端（通常为维度表 / 主键）' : 'To (Dimension / Primary Key)'}
                  </div>
                  <div>
                    <div style={{ fontSize: 11, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '目标表' : 'To Table'}</div>
                    <UiSelect
                      value={toTable}
                      onChange={handleToTableChange}
                      style={{ width: '100%' }}
                      options={eligibleTables.filter((tb) => tb.name !== fromTable).map((tb) => ({ value: tb.name, label: tb.name }))}
                    />
                  </div>
                  <div>
                    <div style={{ fontSize: 11, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '目标列' : 'To Column'}</div>
                    <UiSelect
                      value={toColumn}
                      onChange={setToColumn}
                      style={{ width: '100%' }}
                      options={toCols.map((c) => ({ value: c.name, label: `${c.name} (${c.dataType})` }))}
                    />
                  </div>
                  <div>
                    <div style={{ fontSize: 11, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '目标端基数' : 'To Cardinality'}</div>
                    <UiSelect
                      value={toCard}
                      onChange={(v) => setToCard(v as 'One' | 'Many')}
                      style={{ width: '100%' }}
                      options={[
                        { value: 'One', label: isZh ? '一 (One / 1)' : 'One (1)' },
                        { value: 'Many', label: isZh ? '多 (Many / *)' : 'Many (*)' },
                      ]}
                    />
                  </div>
                </div>
              </div>

              {/* Filter & Status Row */}
              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
                <div>
                  <div style={{ fontSize: 11, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '交叉筛选方向' : 'Cross-Filter Direction'}</div>
                  <UiSelect
                    value={crossFilter}
                    onChange={(v) => setCrossFilter(v as 'OneDirection' | 'BothDirections')}
                    style={{ width: '100%' }}
                    options={[
                      { value: 'OneDirection', label: isZh ? '单向筛选 (推荐)' : 'Single Direction (Recommended)' },
                      { value: 'BothDirections', label: isZh ? '双向筛选' : 'Both Directions' },
                    ]}
                  />
                </div>
                <div>
                  <div style={{ fontSize: 11, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '安全筛选方向 (RLS)' : 'Security Filter Direction'}</div>
                  <UiSelect
                    value={secFilter}
                    onChange={(v) => setSecFilter(v as 'OneDirection' | 'BothDirections')}
                    style={{ width: '100%' }}
                    options={[
                      { value: 'OneDirection', label: isZh ? '单向传播' : 'Single Direction' },
                      { value: 'BothDirections', label: isZh ? '双向传播' : 'Both Directions' },
                    ]}
                  />
                </div>
              </div>

              <div style={{ display: 'flex', gap: 18, alignItems: 'center', fontSize: 12.5 }}>
                <label style={{ display: 'inline-flex', alignItems: 'center', gap: 6, cursor: 'pointer' }}>
                  <input type="checkbox" checked={isActive} onChange={(e) => setIsActive(e.target.checked)} />
                  <span>{isZh ? '设为活动关系 (Active)' : 'Make this relationship active'}</span>
                </label>
                <label style={{ display: 'inline-flex', alignItems: 'center', gap: 6, cursor: 'pointer' }}>
                  <input type="checkbox" checked={relyRi} onChange={(e) => setRelyRi(e.target.checked)} />
                  <span>{isZh ? '假定参照完整性' : 'Assume referential integrity'}</span>
                </label>
              </div>

              {/* Live Visual Preview */}
              <div
                className="mono"
                style={{
                  padding: '8px 12px',
                  borderRadius: 6,
                  background: 'rgba(46, 168, 255, 0.08)',
                  border: '1px solid rgba(46, 168, 255, 0.25)',
                  fontSize: 12,
                  textAlign: 'center',
                  color: '#e6edf3',
                }}
              >
                <span style={{ color: '#79c0ff' }}>{fromTable}[{fromColumn}]</span>{' '}
                <strong>({fromSym})</strong>{' '}
                <span style={{ color: isActive ? '#3fb950' : '#8b949e' }}>{arrowSym}</span>{' '}
                <strong>({toSym})</strong>{' '}
                <span style={{ color: '#7ee787' }}>{toTable}[{toColumn}]</span>
                {!isActive && <span style={{ marginLeft: 8, color: 'var(--warning)' }}>({isZh ? '非活动' : 'Inactive'})</span>}
              </div>

              {err && <div className="sev-error" style={{ fontSize: 12 }}>{err}</div>}
            </>
          )}
        </div>

        <div className="modal-footer">
          <button className="btn" onClick={onClose}>{t.close}</button>
          <button
            className="btn btn-primary"
            disabled={saving || eligibleTables.length < 2 || !fromTable || !fromColumn || !toTable || !toColumn}
            onClick={submit}
          >
            <GitBranch size={13} /> {saving ? (isZh ? '创建中...' : 'Creating...') : (isZh ? '创建关系' : 'Create Relationship')}
          </button>
        </div>
      </div>
    </div>
  );
};

/* Shared Version Check Details Renderer */
const formatUtcLocal = (iso?: string | null) => {
  if (!iso) return '—';
  try {
    return new Date(iso).toLocaleString();
  } catch {
    return iso;
  }
};

const VersionCheckDetails: React.FC<{ check: ServerVersionCheck; isZh: boolean }> = ({ check, isZh }) => (
  <div style={{ display: 'flex', flexDirection: 'column', gap: 6, fontSize: 12, color: 'var(--text-primary)' }}>
    {check.isSchemaOutdated && (
      <div style={{ padding: '7px 9px', borderRadius: 5, background: 'var(--bg-canvas)', border: '1px solid rgba(248, 81, 73, 0.45)' }}>
        <div style={{ fontWeight: 700, color: '#ff7b72', marginBottom: 4 }}>
          {isZh ? '① 并发架构版本冲突（服务器版本更新）' : '1. Concurrent Schema Conflict (Server is Newer)'}
        </div>
        <div style={{ color: 'var(--text-secondary)', lineHeight: 1.45 }}>
          {isZh
            ? '自您上次从服务器加载/同步后，服务器上的语义模型已被其他用户或工具修改。若强行保存将覆盖服务器上的最新改动。'
            : 'The server database has been modified since you loaded or last synced it. Force-saving will overwrite newer changes on the server.'}
        </div>
        <div className="mono" style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 8, marginTop: 6, fontSize: 11.5 }}>
          <div>{isZh ? '本地基准时间：' : 'Local Baseline: '}<strong>{formatUtcLocal(check.localBaselineSchemaUpdateUtc)}</strong></div>
          <div style={{ color: '#ff7b72' }}>{isZh ? '服务器最新时间：' : 'Server Latest: '}<strong>{formatUtcLocal(check.serverLastSchemaUpdateUtc)}</strong></div>
        </div>
      </div>
    )}

    {check.isCompatLevelLower && (
      <div style={{ padding: '7px 9px', borderRadius: 5, background: 'var(--bg-canvas)', border: '1px solid rgba(210, 153, 34, 0.5)' }}>
        <div style={{ fontWeight: 700, color: '#f2cc60', marginBottom: 4 }}>
          {isZh ? '② 本地兼容级别低于服务器现有库' : '2. Local Compatibility Level Lower Than Server DB'}
        </div>
        <div style={{ color: 'var(--text-secondary)', lineHeight: 1.45 }}>
          {isZh
            ? `当前本地模型兼容级别为 CL ${check.localCompatibilityLevel}，低于服务器现有数据库 CL ${check.serverDatabaseCompatibilityLevel}。SSAS 不允许降低现有库的兼容级别，继续保存将保持服务器原有兼容级别并可能忽略高版本特性。`
            : `Local model CompatibilityLevel (${check.localCompatibilityLevel}) is lower than the existing server DB (${check.serverDatabaseCompatibilityLevel}). SSAS forbids downgrading compatibility level.`}
        </div>
      </div>
    )}

    {check.isCompatLevelCapped && (
      <div style={{ padding: '7px 9px', borderRadius: 5, background: 'var(--bg-canvas)', border: '1px solid rgba(46, 168, 255, 0.45)' }}>
        <div style={{ fontWeight: 700, color: '#79c0ff', marginBottom: 4 }}>
          {isZh ? '③ 本地兼容级别高于服务器支持上限' : '3. Local Compatibility Level Exceeds Server Maximum'}
        </div>
        <div style={{ color: 'var(--text-secondary)', lineHeight: 1.45 }}>
          {isZh
            ? `当前本地模型为 CL ${check.localCompatibilityLevel}，高于目标服务器最高支持的 CL ${check.serverMaxSupportedCompatibilityLevel}。强制继续时将自动降级适配至 CL ${check.serverMaxSupportedCompatibilityLevel}（如 DAX UDF 等高版本特性可能不生效）。`
            : `Local model CL ${check.localCompatibilityLevel} exceeds server max CL ${check.serverMaxSupportedCompatibilityLevel} and will be capped to CL ${check.serverMaxSupportedCompatibilityLevel}.`}
        </div>
      </div>
    )}
  </div>
);

/* 8. Server Version Conflict & Compatibility Warning Modal (for Live Save / Ctrl+S) */
export const ServerVersionConflictModal: React.FC<{
  serverName: string;
  databaseName: string;
  check: ServerVersionCheck;
  busy?: boolean;
  onCancel: () => void;
  onReloadFromServer: () => Promise<void>;
  onForceSave: () => Promise<void>;
}> = ({ serverName, databaseName, check, busy = false, onCancel, onReloadFromServer, onForceSave }) => {
  const { locale } = useI18n();
  const isZh = locale === 'zh-CN';

  return (
    <div className="modal-backdrop" onClick={onCancel}>
      <div className="modal-card" style={{ width: 580 }} onClick={(e) => e.stopPropagation()}>
        <div className="panel-header" style={{ background: 'rgba(210, 153, 34, 0.14)', borderBottomColor: 'rgba(210, 153, 34, 0.4)' }}>
          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 7, color: '#f2cc60', fontWeight: 700 }}>
            <AlertTriangle size={16} />
            {isZh ? '版本冲突 / 兼容级别警告' : 'Server Version Conflict / Compatibility Warning'}
          </span>
          <button className="btn-ghost" style={{ border: 'none', cursor: 'pointer' }} onClick={onCancel}><X size={16} /></button>
        </div>

        <div className="modal-body" style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
          <div style={{ fontSize: 12.5, color: 'var(--text-secondary)' }}>
            {isZh ? '目标服务器：' : 'Target: '}
            <strong className="mono" style={{ color: 'var(--text-primary)' }}>{serverName} / {databaseName}</strong>
          </div>

          <VersionCheckDetails check={check} isZh={isZh} />
        </div>

        <div className="modal-footer" style={{ justifyContent: 'space-between', flexWrap: 'wrap' }}>
          <button className="btn" disabled={busy} onClick={onCancel}>
            {isZh ? '取消保存' : 'Cancel'}
          </button>
          <div style={{ display: 'flex', gap: 8 }}>
            <button className="btn" disabled={busy} onClick={onReloadFromServer}>
              <RefreshCw size={13} /> {isZh ? '从服务器重新加载' : 'Reload from Server'}
            </button>
            <button className="btn btn-danger" disabled={busy} onClick={onForceSave}>
              <Save size={13} /> {busy ? (isZh ? '保存中...' : 'Saving...') : (isZh ? '仍然强制保存' : 'Force Save Anyway')}
            </button>
          </div>
        </div>
      </div>
    </div>
  );
};
