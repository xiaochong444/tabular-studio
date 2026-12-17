import React, { useEffect, useState } from 'react';
import {
  Sliders,
  Bot,
  Plug,
  Send,
  Copy,
  RefreshCw,
  ShieldCheck,
  Check,
} from 'lucide-react';
import { api } from '../api/client';
import { useI18n } from '../i18n/I18nContext';
import { UiSelect } from './UiSelect';
import { PropertiesInspector } from './PropertiesInspector';
import type {
  AiStatusResponse,
  McpStatusResponse,
  PermissionGrants,
  SelectedItem,
  TabularDataSource,
  TabularModel,
} from '../types/tabular';

export type RightTab = 'properties' | 'ai' | 'mcp';

interface Props {
  activeTab: RightTab;
  onTabChange: (tab: RightTab) => void;
  width: number;
  aiRefreshTick?: number;
  model: TabularModel;
  selected: SelectedItem | null;
  selectedIds: string[];
  onUpdateObject: (id: string, updates: Record<string, unknown>) => Promise<void>;
  onBatchUpdateObjects: (ids: string[], updates: Record<string, unknown>) => Promise<void>;
  onDeleteObject: (id: string) => Promise<void>;
  onBatchDeleteObjects: (ids: string[]) => Promise<void>;
  onImportFromDataSource: (ds: TabularDataSource) => void;
  onModelMutated: () => Promise<void>;
  onToast: (msg: string) => void;
}

export const RightDock: React.FC<Props> = ({
  activeTab,
  onTabChange,
  width,
  aiRefreshTick,
  model,
  selected,
  selectedIds,
  onUpdateObject,
  onBatchUpdateObjects,
  onDeleteObject,
  onBatchDeleteObjects,
  onImportFromDataSource,
  onModelMutated,
  onToast,
}) => {
  const { locale, t, localizeDomain } = useI18n();
  const [aiStatus, setAiStatus] = useState<AiStatusResponse | null>(null);
  const [mcpStatus, setMcpStatus] = useState<McpStatusResponse | null>(null);
  const [prompt, setPrompt] = useState('');
  const [selectedSkill, setSelectedSkill] = useState('');
  const [sending, setSending] = useState(false);
  const [showAiConfig, setShowAiConfig] = useState(false);
  const [provider, setProvider] = useState('LocalBuiltIn');
  const [apiKey, setApiKey] = useState('');
  const [endpoint, setEndpoint] = useState('');
  const [modelName, setModelName] = useState('gpt-4o');
  const [copiedKey, setCopiedKey] = useState<string | null>(null);
  const [mcpCatalogTab, setMcpCatalogTab] = useState<'tools' | 'resources' | 'prompts'>('tools');
  const [mcpFilter, setMcpFilter] = useState('');

  const loadAiAndMcp = async () => {
    try {
      const [ai, mcp] = await Promise.all([api.getAiStatus(), api.getMcpStatus()]);
      setAiStatus(ai);
      setMcpStatus(mcp);
      setProvider(ai.provider);
      setEndpoint(ai.endpoint);
      setModelName(ai.modelName);
    } catch { /* ignore */ }
  };

  useEffect(() => {
    loadAiAndMcp();
  }, [activeTab, aiRefreshTick]);

  const handleSendChat = async () => {
    if (!prompt.trim() || sending) return;
    setSending(true);
    try {
      const res = await api.sendAiChat(prompt.trim(), selectedSkill || undefined, locale);
      setPrompt('');
      await loadAiAndMcp();
      if (res.modelWasModified) {
        await onModelMutated();
        onToast(t.toastAiMutated);
      }
    } catch (e) {
      onToast(e instanceof Error ? e.message : 'AI request failed');
    } finally {
      setSending(false);
    }
  };

  const copyText = (key: string, text: string) => {
    navigator.clipboard?.writeText(text);
    setCopiedKey(key);
    setTimeout(() => setCopiedKey(null), 1600);
  };

  const updateMcpPerm = async (field: keyof PermissionGrants, value: 'Deny' | 'Read' | 'Write') => {
    if (!mcpStatus) return;
    const updated = { ...mcpStatus.permissions, [field]: value };
    setMcpStatus(await api.updateMcpConfig({ permissions: updated }));
  };

  const permLabels: Record<keyof PermissionGrants, string> = {
    modelMetadata: t.resModelMetadata,
    modelData: t.resModelData,
    bpa: t.resBpa,
    documents: t.resDocuments,
    macros: t.resMacros,
  };

  return (
    <aside className="right-dock" style={{ width }}>
      <div className="workspace-tabs" style={{ padding: '0 4px' }}>
        <button className={`ws-tab ${activeTab === 'properties' ? 'active' : ''}`} onClick={() => onTabChange('properties')}>
          <Sliders size={12} /> {t.propTab}
        </button>
        <button className={`ws-tab ${activeTab === 'ai' ? 'active' : ''}`} onClick={() => onTabChange('ai')}>
          <Bot size={12} color="#2ea8ff" /> {t.aiChatTab}
        </button>
        <button className={`ws-tab ${activeTab === 'mcp' ? 'active' : ''}`} onClick={() => onTabChange('mcp')}>
          <Plug size={12} color="#3fb950" /> {t.mcpPolicyTab}
        </button>
      </div>

      {/* 1. PROPERTIES INSPECTOR (TE3-Grade Categorized + Batch Inspector) */}
      {activeTab === 'properties' && (
        <PropertiesInspector
          model={model}
          selected={selected}
          selectedIds={selectedIds}
          onUpdateObject={onUpdateObject}
          onBatchUpdateObjects={onBatchUpdateObjects}
          onDeleteObject={onDeleteObject}
          onBatchDeleteObjects={onBatchDeleteObjects}
          onImportFromDataSource={onImportFromDataSource}
          onToast={onToast}
        />
      )}

      {/* 2. AI ASSISTANT */}
      {activeTab === 'ai' && (
        <div style={{ flex: 1, minHeight: 0, display: 'flex', flexDirection: 'column' }}>
          <div style={{ padding: '8px 10px', borderBottom: '1px solid var(--border)', display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
            <span style={{ fontSize: 12, color: 'var(--text-secondary)' }}>
              {t.aiProviderLabel} <strong style={{ color: 'var(--text-primary)' }}>{localizeDomain(aiStatus?.provider ?? 'LocalBuiltIn')}</strong>
            </span>
            <div style={{ display: 'flex', gap: 4 }}>
              <button className="btn" style={{ height: 24, fontSize: 11.5 }} onClick={() => setShowAiConfig((s) => !s)}>
                {showAiConfig ? t.hideConfig : t.providerConfig}
              </button>
              <button className="btn" style={{ height: 24, fontSize: 11.5 }} onClick={async () => { await api.clearAiChat(); await loadAiAndMcp(); }}>
                {t.clear}
              </button>
            </div>
          </div>

          {showAiConfig && (
            <div style={{ padding: 10, borderBottom: '1px solid var(--border)', background: 'var(--bg-elevated)', display: 'flex', flexDirection: 'column', gap: 6 }}>
              <UiSelect
                value={provider}
                onChange={setProvider}
                style={{ width: '100%' }}
                options={[
                  { value: 'LocalBuiltIn', label: t.aiLocalBuiltInOpt },
                  { value: 'OpenAI', label: 'OpenAI' },
                  { value: 'Anthropic', label: 'Anthropic Claude' },
                  { value: 'AzureOpenAI', label: 'Azure OpenAI' },
                  { value: 'CustomOpenAICompatible', label: t.aiCustomProviderOpt },
                ]}
              />
              {provider !== 'LocalBuiltIn' && (
                <>
                  <input className="input" type="password" placeholder={t.aiApiKeyPlaceholder} value={apiKey} onChange={(e) => setApiKey(e.target.value)} />
                  <input className="input" placeholder={t.aiModelPlaceholder} value={modelName} onChange={(e) => setModelName(e.target.value)} />
                  <input className="input" placeholder={t.aiEndpointPlaceholder} value={endpoint} onChange={(e) => setEndpoint(e.target.value)} />
                </>
              )}
              <button
                className="btn btn-primary"
                onClick={async () => {
                  await api.updateAiSettings({ provider, apiKey: apiKey || undefined, endpoint, modelName });
                  setShowAiConfig(false);
                  await loadAiAndMcp();
                  onToast(`${t.aiProviderLabel} ${provider}`);
                }}
              >
                {t.saveProviderSettings}
              </button>
            </div>
          )}

          <div className="chat-messages">
            {(!aiStatus || aiStatus.history.length === 0) && (
              <div style={{ color: 'var(--text-secondary)', fontSize: 12.5 }}>
                {t.aiIntro}
                <div style={{ display: 'flex', flexWrap: 'wrap', gap: 6, marginTop: 10 }}>
                  {t.aiQuickPrompts.map((q) => (
                    <button key={q} className="btn" style={{ height: 24, fontSize: 11.5 }} onClick={() => setPrompt(q)}>
                      {q}
                    </button>
                  ))}
                </div>
              </div>
            )}

            {aiStatus?.history.map((msg, i) => (
              <div key={i} className={`chat-bubble ${msg.role}`}>
                <div style={{ fontSize: 11, color: 'var(--text-muted)', marginBottom: 4, fontWeight: 600 }}>
                  {msg.role === 'user' ? t.youLabel : t.aiLabel}
                </div>
                <SimpleMarkdown text={msg.content} />
                {msg.toolTraces && msg.toolTraces.length > 0 && (
                  <div style={{ marginTop: 6 }}>
                    {msg.toolTraces.map((tr, ti) => (
                      <div key={ti} className="chat-tool-trace">
                        {t.toolPrefix}: <strong style={{ color: tr.success ? 'var(--success)' : 'var(--danger)' }}>{tr.toolName}</strong>
                        {tr.mutatedModel ? ` ${t.modelUpdatedUndo}` : ''}
                      </div>
                    ))}
                  </div>
                )}
              </div>
            ))}
          </div>

          <div style={{ padding: 8, borderTop: '1px solid var(--border)', display: 'flex', flexDirection: 'column', gap: 6 }}>
            <UiSelect
              value={selectedSkill}
              onChange={setSelectedSkill}
              style={{ height: 26, fontSize: 12, width: '100%' }}
              options={[
                { value: '', label: t.aiSkillAuto },
                ...(aiStatus?.skills.map((s) => ({ value: s.id, label: `/${s.id} — ${localizeDomain(s.name)}` })) ?? []),
              ]}
            />
            <div style={{ display: 'flex', gap: 6 }}>
              <input
                className="input"
                style={{ flex: 1 }}
                placeholder={t.aiInputPlaceholder}
                value={prompt}
                onChange={(e) => setPrompt(e.target.value)}
                onKeyDown={(e) => { if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); handleSendChat(); } }}
              />
              <button className="btn btn-primary" disabled={sending || !prompt.trim()} onClick={handleSendChat}>
                <Send size={13} />
              </button>
            </div>
          </div>
        </div>
      )}

      {/* 3. MCP SERVER & ENTERPRISE GOVERNANCE */}
      {activeTab === 'mcp' && mcpStatus && aiStatus && (
        <div className="panel-scroll" style={{ padding: 12, display: 'flex', flexDirection: 'column', gap: 12 }}>
          <div style={{ padding: 10, borderRadius: 6, border: '1px solid var(--border)', background: 'var(--bg-elevated)' }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 6 }}>
              <span style={{ fontWeight: 700 }}>{t.mcpTitle}</span>
              <label style={{ display: 'inline-flex', alignItems: 'center', gap: 5, fontSize: 12 }}>
                <input
                  type="checkbox"
                  checked={mcpStatus.isEnabled}
                  onChange={async (e) => setMcpStatus(await api.updateMcpConfig({ isEnabled: e.target.checked }))}
                />
                {t.enabled}
              </label>
            </div>
            <div className="mono" style={{ fontSize: 12, color: 'var(--accent)', marginBottom: 6 }}>{mcpStatus.serverUri}</div>
            <div style={{ display: 'flex', gap: 6, alignItems: 'center' }}>
              <input className="input mono" style={{ flex: 1, fontSize: 11.5 }} readOnly value={mcpStatus.accessToken} />
              <button className="btn" title={t.copy} onClick={() => copyText('token', mcpStatus.accessToken)}>
                {copiedKey === 'token' ? <Check size={12} color="#3fb950" /> : <Copy size={12} />}
              </button>
              <button className="btn" title={t.refresh} onClick={async () => setMcpStatus(await api.regenerateMcpToken())}>
                <RefreshCw size={12} />
              </button>
            </div>
          </div>

          {/* 5-Resource Permission Matrix */}
          <div style={{ padding: 10, borderRadius: 6, border: '1px solid var(--border)', background: 'var(--bg-elevated)' }}>
            <div style={{ fontWeight: 700, marginBottom: 8 }}>{t.mcpPermsTitle}</div>
            {(['modelMetadata', 'modelData', 'bpa', 'documents', 'macros'] as (keyof PermissionGrants)[]).map((res) => (
              <div key={res} className="prop-row">
                <span className="prop-label">{permLabels[res]}</span>
                <UiSelect
                  value={mcpStatus.permissions[res]}
                  onChange={(v) => updateMcpPerm(res, v as 'Deny' | 'Read' | 'Write')}
                  style={{ width: '100%' }}
                  options={[
                    { value: 'Deny', label: t.permDeny },
                    { value: 'Read', label: t.permRead },
                    ...(res !== 'modelData' ? [{ value: 'Write', label: t.permWrite }] : []),
                  ]}
                />
              </div>
            ))}
          </div>

          {/* Client Registration Snippets */}
          <div style={{ padding: 10, borderRadius: 6, border: '1px solid var(--border)', background: 'var(--bg-elevated)' }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 6, gap: 6 }}>
              <span style={{ fontWeight: 700 }}>{t.mcpAgentsTitle}</span>
              {mcpStatus.catalog?.instructions && (
                <button
                  className="btn"
                  style={{ height: 22, fontSize: 11, padding: '0 7px' }}
                  title={locale === 'zh-CN' ? '复制给外部 Agent 的完整能力指引 (Markdown)' : 'Copy Agent instructions (Markdown)'}
                  onClick={() => copyText('guide', mcpStatus.catalog!.instructions)}
                >
                  {copiedKey === 'guide' ? <Check size={11} color="#3fb950" /> : <Copy size={11} />}
                  {locale === 'zh-CN' ? '复制指引' : 'Copy Guide'}
                </button>
              )}
            </div>
            <div style={{ display: 'flex', flexWrap: 'wrap', gap: 6 }}>
              {Object.entries(mcpStatus.snippets).map(([client, snippet]) => (
                <button key={client} className="btn" style={{ height: 24, fontSize: 12 }} onClick={() => copyText(client, snippet)}>
                  {copiedKey === client ? <Check size={11} color="#3fb950" /> : <Copy size={11} />} {client}
                </button>
              ))}
            </div>
          </div>

          {/* MCP Capability Catalog (Tools / Resources / Prompts) */}
          {mcpStatus.catalog && (() => {
            const cat = mcpStatus.catalog!;
            const isZh = locale === 'zh-CN';
            const catLabels: Record<string, string> = isZh ? {
              'Inspection': '模型检查与分析',
              'Measures & Time Intelligence': '度量值与时间智能',
              'Tables & Structure': '表 / 列 / 分区 / 计算组',
              'Relationships': '模型关系',
              'Data Sources & Import': '数据源与表/视图导入',
              'Security & Governance': '安全角色 / 透视 / 撤销',
              'DAX, BPA & Automation': 'DAX / BPA / C# 宏',
              'Lifecycle & Server': '模型生命周期与部署刷新',
            } : {};
            const q = mcpFilter.trim().toLowerCase();
            const filteredTools = cat.tools.filter((tl) =>
              !q ||
              tl.name.toLowerCase().includes(q) ||
              tl.title.toLowerCase().includes(q) ||
              tl.category.toLowerCase().includes(q) ||
              (catLabels[tl.category] ?? '').toLowerCase().includes(q) ||
              tl.description.toLowerCase().includes(q),
            );
            const groupedTools = filteredTools.reduce<Record<string, typeof filteredTools>>((acc, tl) => {
              (acc[tl.category] ??= []).push(tl);
              return acc;
            }, {});

            return (
              <div style={{ padding: 10, borderRadius: 6, border: '1px solid var(--border)', background: 'var(--bg-elevated)', display: 'flex', flexDirection: 'column', gap: 8 }}>
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 6 }}>
                  <span style={{ fontWeight: 700, fontSize: 12.5 }}>
                    {isZh ? 'MCP 能力目录' : 'MCP Capabilities'}
                  </span>
                  <span className="mono" style={{ fontSize: 10.5, color: 'var(--text-muted)' }}>
                    {cat.allowedToolCount}/{cat.toolCount} · v{cat.protocolVersion}
                  </span>
                </div>

                <div style={{ display: 'flex', gap: 4 }}>
                  <button
                    className={`btn ${mcpCatalogTab === 'tools' ? 'btn-primary' : ''}`}
                    style={{ flex: 1, height: 24, fontSize: 11.5, justifyContent: 'center', padding: '0 4px' }}
                    onClick={() => setMcpCatalogTab('tools')}
                  >
                    {isZh ? `工具 (${cat.toolCount})` : `Tools (${cat.toolCount})`}
                  </button>
                  <button
                    className={`btn ${mcpCatalogTab === 'resources' ? 'btn-primary' : ''}`}
                    style={{ flex: 1, height: 24, fontSize: 11.5, justifyContent: 'center', padding: '0 4px' }}
                    onClick={() => setMcpCatalogTab('resources')}
                  >
                    {isZh ? `资源 (${cat.resourceCount})` : `Resources (${cat.resourceCount})`}
                  </button>
                  <button
                    className={`btn ${mcpCatalogTab === 'prompts' ? 'btn-primary' : ''}`}
                    style={{ flex: 1, height: 24, fontSize: 11.5, justifyContent: 'center', padding: '0 4px' }}
                    onClick={() => setMcpCatalogTab('prompts')}
                  >
                    {isZh ? `提示词 (${cat.promptCount})` : `Prompts (${cat.promptCount})`}
                  </button>
                </div>

                {mcpCatalogTab === 'tools' && (
                  <>
                    <input
                      className="input"
                      style={{ height: 26, fontSize: 11.5 }}
                      placeholder={isZh ? '筛选工具 (如 measure / relationship / import)...' : 'Filter tools (measure, relationship, import)...'}
                      value={mcpFilter}
                      onChange={(e) => setMcpFilter(e.target.value)}
                    />
                    <div style={{ maxHeight: 260, overflowY: 'auto', display: 'flex', flexDirection: 'column', gap: 8, paddingRight: 2 }}>
                      {Object.entries(groupedTools).map(([groupName, list]) => (
                        <div key={groupName}>
                          <div style={{ fontSize: 11, fontWeight: 700, color: '#79c0ff', marginBottom: 4 }}>
                            {catLabels[groupName] ?? groupName} ({list.length})
                          </div>
                          <div style={{ display: 'flex', flexDirection: 'column', gap: 3 }}>
                            {list.map((tl) => (
                              <div
                                key={tl.name}
                                title={tl.description}
                                style={{
                                  padding: '4px 6px',
                                  borderRadius: 4,
                                  background: 'var(--bg-canvas)',
                                  border: '1px solid var(--border)',
                                  opacity: tl.allowed ? 1 : 0.45,
                                }}
                              >
                                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 4 }}>
                                  <span className="mono" style={{ fontSize: 11.5, fontWeight: 600, color: tl.allowed ? '#e6edf3' : 'var(--text-muted)' }}>
                                    {tl.name}
                                  </span>
                                  <span
                                    style={{
                                      fontSize: 9.5,
                                      padding: '1px 5px',
                                      borderRadius: 3,
                                      background: !tl.allowed
                                        ? 'rgba(248,81,73,0.16)'
                                        : tl.destructive
                                          ? 'rgba(248,81,73,0.16)'
                                          : tl.readOnly
                                            ? 'rgba(46,168,255,0.16)'
                                            : 'rgba(63,185,80,0.16)',
                                      color: !tl.allowed
                                        ? '#ff7b72'
                                        : tl.destructive
                                          ? '#ff7b72'
                                          : tl.readOnly
                                            ? '#79c0ff'
                                            : '#7ee787',
                                    }}
                                  >
                                    {!tl.allowed
                                      ? (isZh ? '受限' : 'Denied')
                                      : tl.destructive
                                        ? (isZh ? '删除' : 'Delete')
                                        : tl.readOnly
                                          ? (isZh ? '只读' : 'Read')
                                          : (isZh ? '写入' : 'Write')}
                                  </span>
                                </div>
                                <div style={{ fontSize: 10.5, color: 'var(--text-muted)', marginTop: 2, lineHeight: 1.35 }}>
                                  {tl.title}
                                </div>
                              </div>
                            ))}
                          </div>
                        </div>
                      ))}
                      {filteredTools.length === 0 && (
                        <div style={{ fontSize: 11.5, color: 'var(--text-muted)', textAlign: 'center', padding: 10 }}>
                          {isZh ? '未找到匹配的 MCP 工具' : 'No matching MCP tools'}
                        </div>
                      )}
                    </div>
                  </>
                )}

                {mcpCatalogTab === 'resources' && (
                  <div style={{ maxHeight: 260, overflowY: 'auto', display: 'flex', flexDirection: 'column', gap: 5 }}>
                    {cat.resources.map((r) => (
                      <div key={r.uri} style={{ padding: '5px 7px', borderRadius: 4, background: 'var(--bg-canvas)', border: '1px solid var(--border)' }}>
                        <div className="mono" style={{ fontSize: 11.5, color: '#a5d6ff', fontWeight: 600 }}>{r.uri}</div>
                        <div style={{ fontSize: 11, color: 'var(--text-primary)', marginTop: 1 }}>{r.name}</div>
                        <div style={{ fontSize: 10.5, color: 'var(--text-muted)', marginTop: 2, lineHeight: 1.35 }}>{r.description}</div>
                      </div>
                    ))}
                  </div>
                )}

                {mcpCatalogTab === 'prompts' && (
                  <div style={{ maxHeight: 260, overflowY: 'auto', display: 'flex', flexDirection: 'column', gap: 5 }}>
                    {cat.prompts.map((p) => (
                      <div key={p.name} style={{ padding: '5px 7px', borderRadius: 4, background: 'var(--bg-canvas)', border: '1px solid var(--border)' }}>
                        <div className="mono" style={{ fontSize: 11.5, color: '#d2a8ff', fontWeight: 600 }}>/{p.name}</div>
                        <div style={{ fontSize: 11, color: 'var(--text-primary)', marginTop: 1 }}>{p.title}</div>
                        <div style={{ fontSize: 10.5, color: 'var(--text-muted)', marginTop: 2, lineHeight: 1.35 }}>{p.description}</div>
                      </div>
                    ))}
                  </div>
                )}
              </div>
            );
          })()}

          {/* Enterprise Governance */}
          <div style={{ padding: 10, borderRadius: 6, border: '1px solid var(--border)', background: 'var(--bg-elevated)' }}>
            <div style={{ fontWeight: 700, marginBottom: 8, display: 'flex', alignItems: 'center', gap: 6 }}>
              <ShieldCheck size={14} color="#3fb950" /> {t.enterpriseGovTitle}
            </div>
            <label style={{ display: 'flex', alignItems: 'center', gap: 8, marginBottom: 6, fontSize: 12.5 }}>
              <input
                type="checkbox"
                checked={aiStatus.policy.blockUnsafeScripts}
                onChange={async (e) => {
                  const updated = await api.updatePolicy({ ...aiStatus.policy, blockUnsafeScripts: e.target.checked });
                  setAiStatus(updated);
                  onToast(t.blockUnsafeLabel);
                }}
              />
              {t.blockUnsafeLabel}
            </label>
            <div style={{ display: 'flex', gap: 6, marginTop: 6, marginBottom: 6 }}>
              <a className="btn" style={{ height: 24, fontSize: 11.5, textDecoration: 'none' }} href="/api/governance/admx" download="TabularStudio.admx">{t.exportAdmx}</a>
              <a className="btn" style={{ height: 24, fontSize: 11.5, textDecoration: 'none' }} href="/api/governance/adml" download="TabularStudio.adml">{t.exportAdml}</a>
            </div>
            <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginTop: 6 }}>
              {t.recentAuditLabel} ({aiStatus.recentAudit.length}):
            </div>
            {aiStatus.recentAudit.slice(0, 6).map((ev, i) => (
              <div key={i} className="mono" style={{ fontSize: 11, color: 'var(--text-secondary)', marginTop: 3 }}>
                [{ev.surface}] {ev.toolName} → {ev.outcome}
              </div>
            ))}
          </div>
        </div>
      )}
    </aside>
  );
};

const SimpleMarkdown: React.FC<{ text: string }> = ({ text }) => {
  const lines = text.split('\n');
  const renderInline = (line: string) => {
    const parts = line.split(/(\*\*[^*]+\*\*|`[^`]+`)/g);
    return parts.map((p, idx) => {
      if (p.startsWith('**') && p.endsWith('**')) return <strong key={idx}>{p.slice(2, -2)}</strong>;
      if (p.startsWith('`') && p.endsWith('`')) {
        return <code key={idx} className="mono" style={{ background: 'var(--bg-canvas)', padding: '1px 4px', borderRadius: 3, fontSize: 11.5, color: '#a5d6ff' }}>{p.slice(1, -1)}</code>;
      }
      return <React.Fragment key={idx}>{p}</React.Fragment>;
    });
  };
  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 3 }}>
      {lines.map((raw, i) => {
        const t = raw.trim();
        if (!t) return <div key={i} style={{ height: 4 }} />;
        if (t.startsWith('### ')) return <div key={i} style={{ fontWeight: 700, fontSize: 13.5, color: 'var(--accent)', marginTop: 2 }}>{renderInline(t.slice(4))}</div>;
        if (t.startsWith('- ')) return <div key={i} style={{ paddingLeft: 10 }}>• {renderInline(t.slice(2))}</div>;
        if (t.startsWith('> ')) return <div key={i} style={{ paddingLeft: 8, borderLeft: '2px solid var(--accent)', color: 'var(--text-secondary)', fontSize: 12 }}>{renderInline(t.slice(2))}</div>;
        return <div key={i}>{renderInline(raw)}</div>;
      })}
    </div>
  );
};
