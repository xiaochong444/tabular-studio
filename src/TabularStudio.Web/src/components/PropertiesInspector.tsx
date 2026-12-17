import React, { useEffect, useMemo, useState } from 'react';
import { Trash2, ChevronDown, ChevronRight, Plug, Download, Calendar, Shield } from 'lucide-react';
import { api } from '../api/client';
import { useI18n } from '../i18n/I18nContext';
import { UiSelect } from './UiSelect';
import { FormatStringPicker } from './FormatStringPicker';
import { getTableStorageMode } from '../utils/storageMode';
import type {
  SelectedItem,
  TabularCalculationItem,
  TabularColumn,
  TabularDataSource,
  TabularDaxFunction,
  TabularHierarchy,
  TabularMeasure,
  TabularModel,
  TabularNamedExpression,
  TabularPartition,
  TabularRelationship,
  TabularRole,
  TabularTable,
} from '../types/tabular';

export interface ParsedDataSourceConn {
  providerId: string;
  settings: Record<string, string>;
}

/** Parses server / database / auth fields out of a Provider or Structured TabularDataSource. */
export function parseDataSourceConnection(ds: TabularDataSource): ParsedDataSourceConn {
  const settings: Record<string, string> = {};
  if (ds.address) {
    if (ds.address.server) settings.server = ds.address.server;
    if (ds.address.database) settings.database = ds.address.database;
  }
  if (ds.connectionString) {
    for (const seg of ds.connectionString.split(';')) {
      const idx = seg.indexOf('=');
      if (idx <= 0) continue;
      const k = seg.slice(0, idx).trim().toLowerCase();
      const v = seg.slice(idx + 1).trim();
      if (k === 'data source' || k === 'server' || k === 'addr') settings.server = v;
      else if (k === 'initial catalog' || k === 'database') settings.database = v;
      else if (k === 'user id' || k === 'uid') settings.username = v;
      else if (k === 'password' || k === 'pwd') settings.password = v;
      else if (k === 'trustservercertificate' || k === 'trust server certificate') settings.trustServerCertificate = v;
    }
  }
  if (!settings.trustServerCertificate) settings.trustServerCertificate = 'true';
  const proto = (ds.protocol ?? '').toLowerCase();
  const prov = (ds.provider ?? '').toLowerCase();
  const providerId = proto.includes('databricks')
    ? 'databricks'
    : proto.includes('snowflake')
      ? 'snowflake'
      : proto.includes('oracle') || prov.includes('oracle')
        ? 'oracle'
        : proto.includes('odbc') || prov.includes('odbc')
          ? 'odbc'
          : 'sqlserver';
  return { providerId, settings };
}

interface Props {
  model: TabularModel;
  selected: SelectedItem | null;
  selectedIds?: string[];
  onUpdateObject: (id: string, updates: Record<string, unknown>) => Promise<void>;
  onBatchUpdateObjects?: (ids: string[], updates: Record<string, unknown>) => Promise<void>;
  onDeleteObject: (id: string) => Promise<void>;
  onBatchDeleteObjects?: (ids: string[]) => Promise<void>;
  onImportFromDataSource: (ds: TabularDataSource) => void;
  onToast: (msg: string) => void;
}

export const PropertiesInspector: React.FC<Props> = ({
  model,
  selected,
  selectedIds = [],
  onUpdateObject,
  onBatchUpdateObjects,
  onDeleteObject,
  onBatchDeleteObjects,
  onImportFromDataSource,
  onToast,
}) => {
  const { locale, t, localizeDomain } = useI18n();
  const isZh = locale === 'zh-CN';
  const [testingDs, setTestingDs] = useState(false);
  const [batchFolder, setBatchFolder] = useState('');
  const [batchFormat, setBatchFormat] = useState('');
  const [batchSum, setBatchSum] = useState('');
  const [batchCat, setBatchCat] = useState('');
  const [batchEnc, setBatchEnc] = useState('');
  const [batchStorageMode, setBatchStorageMode] = useState('');

  const resolved = useMemo(() => {
    if (!selected || selected.id === model.id) return { kind: 'Model' as const, obj: model };
    for (const tb of model.tables) {
      if (tb.id === selected.id) return { kind: 'Table' as const, obj: tb };
      const c = tb.columns.find((x) => x.id === selected.id);
      if (c) return { kind: 'Column' as const, obj: c, parentTable: tb };
      const m = tb.measures.find((x) => x.id === selected.id);
      if (m) return { kind: 'Measure' as const, obj: m, parentTable: tb };
      const p = tb.partitions.find((x) => x.id === selected.id);
      if (p) return { kind: 'Partition' as const, obj: p, parentTable: tb };
      const h = tb.hierarchies.find((x) => x.id === selected.id);
      if (h) return { kind: 'Hierarchy' as const, obj: h, parentTable: tb };
      const ci = tb.calculationGroup?.calculationItems.find((x) => x.id === selected.id);
      if (ci) return { kind: 'CalculationItem' as const, obj: ci, parentTable: tb };
    }
    const ds = model.dataSources.find((x) => x.id === selected.id);
    if (ds) return { kind: 'DataSource' as const, obj: ds };
    const rel = model.relationships.find((x) => x.id === selected.id);
    if (rel) return { kind: 'Relationship' as const, obj: rel };
    const role = model.roles.find((x) => x.id === selected.id);
    if (role) return { kind: 'Role' as const, obj: role };
    const fn = model.functions.find((x) => x.id === selected.id);
    if (fn) return { kind: 'Function' as const, obj: fn };
    const ne = model.expressions.find((x) => x.id === selected.id);
    if (ne) return { kind: 'NamedExpression' as const, obj: ne };
    return null;
  }, [model, selected]);

  const L = (zh: string, en: string) => (isZh ? zh : en);

  // Multi-select Batch Properties Mode (TE3-style bulk editing)
  if (selectedIds.length > 1 && onBatchUpdateObjects) {
    const resolvedItems: { id: string; label: string; kind: string }[] = [];
    const idSet = new Set(selectedIds);
    for (const tb of model.tables) {
      if (idSet.has(tb.id)) resolvedItems.push({ id: tb.id, label: tb.name, kind: 'Table' });
      for (const m of tb.measures) if (idSet.has(m.id)) resolvedItems.push({ id: m.id, label: `[${m.name}]`, kind: 'Measure' });
      for (const c of tb.columns) if (idSet.has(c.id)) resolvedItems.push({ id: c.id, label: `'${tb.name}'[${c.name}]`, kind: 'Column' });
      for (const h of tb.hierarchies) if (idSet.has(h.id)) resolvedItems.push({ id: h.id, label: h.name, kind: 'Hierarchy' });
      for (const p of tb.partitions) if (idSet.has(p.id)) resolvedItems.push({ id: p.id, label: p.name, kind: 'Partition' });
      for (const ci of tb.calculationGroup?.calculationItems ?? []) if (idSet.has(ci.id)) resolvedItems.push({ id: ci.id, label: ci.name, kind: 'CalculationItem' });
    }
    const validIds = resolvedItems.map((x) => x.id);
    const hasTable = resolvedItems.some((x) => x.kind === 'Table');
    const hasColumn = resolvedItems.some((x) => x.kind === 'Column');
    const hasMeasureOrCol = resolvedItems.some((x) => x.kind === 'Measure' || x.kind === 'Column');

    return (
      <div className="panel-scroll">
        <div
          style={{
            padding: '9px 10px',
            borderBottom: '1px solid var(--border)',
            background: 'var(--bg-elevated)',
            display: 'flex',
            justifyContent: 'space-between',
            alignItems: 'center',
            gap: 6,
          }}
        >
          <div style={{ minWidth: 0 }}>
            <div style={{ fontSize: 11, color: '#e5c07b', fontWeight: 700, textTransform: 'uppercase' }}>
              {L('批量属性编辑', 'Batch Properties')}
            </div>
            <div style={{ fontWeight: 700, fontSize: 13 }}>
              {L(`已选中 ${validIds.length} 个对象`, `${validIds.length} objects selected`)}
            </div>
          </div>
          {onBatchDeleteObjects && (
            <button className="btn btn-danger" style={{ height: 24, fontSize: 11.5 }} onClick={() => onBatchDeleteObjects(validIds)}>
              <Trash2 size={12} /> {L('批量删除', 'Delete All')}
            </button>
          )}
        </div>

        <div style={{ padding: '6px 10px', borderBottom: '1px solid var(--border)', maxHeight: 88, overflowY: 'auto', display: 'flex', flexWrap: 'wrap', gap: 4 }}>
          {resolvedItems.map((it) => (
            <span key={it.id} className="mono" style={{ fontSize: 10.5, padding: '1px 6px', borderRadius: 4, background: 'var(--bg-canvas)', border: '1px solid var(--border)', color: 'var(--text-secondary)' }}>
              {it.label}
            </span>
          ))}
        </div>

        <PropSection title={L('批量显示与隐藏', 'Display & Visibility')}>
          <div className="prop-row">
            <span className="prop-label">{L('显示文件夹', 'Display Folder')}</span>
            <div style={{ display: 'flex', gap: 4, minWidth: 0, width: '100%' }}>
              <input
                className="input"
                style={{ flex: 1, minWidth: 0, width: 0, height: 26, fontSize: 12 }}
                placeholder={L('如 Revenue\\KPIs', 'e.g. Revenue\\KPIs')}
                value={batchFolder}
                onChange={(e) => setBatchFolder(e.target.value)}
              />
              <button className="btn btn-primary" style={{ height: 26, fontSize: 11.5, padding: '0 8px', flexShrink: 0 }} onClick={() => onBatchUpdateObjects(validIds, { displayFolder: batchFolder.trim() })}>
                {L('应用', 'Apply')}
              </button>
            </div>
          </div>
          <div className="prop-row">
            <span className="prop-label">{L('隐藏状态', 'Hidden')}</span>
            <div style={{ display: 'flex', gap: 6 }}>
              <button className="btn" style={{ flex: 1, height: 25, fontSize: 11.5, justifyContent: 'center' }} onClick={() => onBatchUpdateObjects(validIds, { isHidden: true })}>
                {L('全部隐藏', 'Hide All')}
              </button>
              <button className="btn" style={{ flex: 1, height: 25, fontSize: 11.5, justifyContent: 'center' }} onClick={() => onBatchUpdateObjects(validIds, { isHidden: false })}>
                {L('全部显示', 'Unhide All')}
              </button>
            </div>
          </div>
        </PropSection>

        {hasTable && (
          <PropSection title={L('表批量选项', 'Table Options')}>
            <div className="prop-row">
              <span className="prop-label">{L('批量存储模式', 'Storage Mode')}</span>
              <UiSelect
                value={batchStorageMode}
                placeholder={L('选择后立即应用...', 'Pick to apply...')}
                style={{ width: '100%' }}
                onChange={(v) => { setBatchStorageMode(v); if (v) onBatchUpdateObjects(validIds, { storageMode: v }); }}
                options={[
                  { value: 'Import', label: L('导入缓存 (Import)', 'Import (Cached)') },
                  { value: 'DirectQuery', label: L('直连查询 (DirectQuery)', 'DirectQuery (Live SQL)') },
                  { value: 'Dual', label: L('混合双模式 (Dual)', 'Dual (Import + DQ)') },
                  { value: 'DirectLake', label: 'Direct Lake' },
                ]}
              />
            </div>
          </PropSection>
        )}

        {hasMeasureOrCol && (
          <PropSection title={L('批量格式化', 'Formatting')}>
            <FormatStringPicker label={L('格式字符串', 'Format String')} value={batchFormat} onCommit={setBatchFormat} />
            <button
              className="btn btn-primary"
              style={{ width: '100%', height: 26, fontSize: 11.5, justifyContent: 'center', marginTop: 6 }}
              onClick={() => onBatchUpdateObjects(validIds, { formatString: batchFormat })}
            >
              {L(`应用格式到全部 ${validIds.length} 项`, `Apply Format to All ${validIds.length}`)}
            </button>
          </PropSection>
        )}

        {hasColumn && (
          <PropSection title={L('列批量选项', 'Column Options')}>
            <div className="prop-row">
              <span className="prop-label">{L('默认汇总', 'Summarize By')}</span>
              <UiSelect
                value={batchSum}
                placeholder={L('选择后立即应用...', 'Pick to apply...')}
                style={{ width: '100%' }}
                onChange={(v) => { setBatchSum(v); if (v) onBatchUpdateObjects(validIds, { summarizeBy: v }); }}
                options={[
                  { value: 'None', label: L('不汇总 (None)', 'None') },
                  { value: 'Default', label: L('默认 (Default)', 'Default') },
                  { value: 'Sum', label: L('求和 (Sum)', 'Sum') },
                  { value: 'Average', label: L('平均值 (Average)', 'Average') },
                  { value: 'Count', label: L('计数 (Count)', 'Count') },
                  { value: 'DistinctCount', label: L('非重复计数', 'DistinctCount') },
                ]}
              />
            </div>
            <div className="prop-row">
              <span className="prop-label">{L('数据类别', 'Data Category')}</span>
              <UiSelect
                value={batchCat}
                placeholder={L('选择后立即应用...', 'Pick to apply...')}
                style={{ width: '100%' }}
                onChange={(v) => { setBatchCat(v); onBatchUpdateObjects(validIds, { dataCategory: v }); }}
                options={[
                  { value: 'Uncategorized', label: L('未分类', 'Uncategorized') },
                  { value: 'City', label: L('城市 (City)', 'City') },
                  { value: 'Country', label: L('国家 (Country)', 'Country') },
                  { value: 'StateOrProvince', label: L('省/州', 'StateOrProvince') },
                  { value: 'WebUrl', label: L('网址 (WebUrl)', 'WebUrl') },
                  { value: 'ImageUrl', label: L('图片链接', 'ImageUrl') },
                ]}
              />
            </div>
            <div className="prop-row">
              <span className="prop-label">{L('编码提示', 'Encoding Hint')}</span>
              <UiSelect
                value={batchEnc}
                placeholder={L('选择后立即应用...', 'Pick to apply...')}
                style={{ width: '100%' }}
                onChange={(v) => { setBatchEnc(v); if (v) onBatchUpdateObjects(validIds, { encodingHint: v }); }}
                options={[
                  { value: 'Default', label: 'Default' },
                  { value: 'Hash', label: 'Hash' },
                  { value: 'Value', label: 'Value' },
                ]}
              />
            </div>
            <div className="prop-row">
              <span className="prop-label">{L('MDX 可用性', 'Available in MDX')}</span>
              <div style={{ display: 'flex', gap: 6 }}>
                <button className="btn" style={{ flex: 1, height: 24, fontSize: 11.5, justifyContent: 'center' }} onClick={() => onBatchUpdateObjects(validIds, { isAvailableInMdx: true })}>
                  {L('全部启用', 'Enable')}
                </button>
                <button className="btn" style={{ flex: 1, height: 24, fontSize: 11.5, justifyContent: 'center' }} onClick={() => onBatchUpdateObjects(validIds, { isAvailableInMdx: false })}>
                  {L('全部禁用', 'Disable')}
                </button>
              </div>
            </div>
          </PropSection>
        )}
      </div>
    );
  }

  if (!resolved) {
    return <div style={{ padding: 14, color: 'var(--text-secondary)' }}>{t.selectObjPropHint}</div>;
  }

  const { kind, obj } = resolved;
  const update = (patch: Record<string, unknown>) => onUpdateObject(obj.id, patch);
  const displayTitle =
    kind === 'Relationship'
      ? `${(obj as TabularRelationship).fromTable}[${(obj as TabularRelationship).fromColumn}] → ${(obj as TabularRelationship).toTable}[${(obj as TabularRelationship).toColumn}]`
      : obj.name;

  return (
    <div className="panel-scroll">
      {/* Header Bar */}
      <div
        style={{
          padding: '9px 10px',
          borderBottom: '1px solid var(--border)',
          background: 'var(--bg-elevated)',
          display: 'flex',
          justifyContent: 'space-between',
          alignItems: 'center',
          gap: 6,
        }}
      >
        <div style={{ minWidth: 0 }}>
          <div style={{ fontSize: 11, color: 'var(--accent)', fontWeight: 700, textTransform: 'uppercase' }}>
            {localizeDomain(kind)}
          </div>
          <div
            style={{ fontWeight: 700, fontSize: 13, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}
            title={displayTitle}
          >
            {displayTitle}
          </div>
        </div>
        {obj.id !== model.id && (
          <button className="btn btn-danger" style={{ height: 24, fontSize: 11.5, flexShrink: 0 }} onClick={() => onDeleteObject(obj.id)}>
            <Trash2 size={12} /> {t.deleteBtn}
          </button>
        )}
      </div>

      {/* 1. MODEL */}
      {kind === 'Model' && (() => {
        const mdl = obj as TabularModel;
        return (
          <>
            <PropSection title={L('基本信息', 'Basic')}>
              <PropText label={t.propName} value={mdl.name} onCommit={(v) => update({ name: v })} />
              <PropText label={L('数据库名称', 'Database Name')} value={mdl.databaseName} onCommit={(v) => update({ databaseName: v })} />
              <PropTextArea label={t.propDesc} value={mdl.description ?? ''} onCommit={(v) => update({ description: v })} />
            </PropSection>
            <PropSection title={L('模型引擎与存储', 'Engine & Storage')}>
              <PropDropdown
                label={t.propCompatLevel}
                value={String(mdl.compatibilityLevel)}
                options={[
                  { value: '1500', label: '1500 (SSAS 2019)' },
                  { value: '1600', label: '1600 (SSAS 2022 / 2025)' },
                  { value: '1604', label: '1604 (Power BI / AAS)' },
                  { value: '1702', label: '1702 (Fabric / DAX UDF)' },
                ]}
                onChange={(v) => update({ compatibilityLevel: Number(v) })}
              />
              <PropDropdown
                label={t.propCulture}
                value={mdl.culture}
                options={[
                  { value: 'zh-CN', label: 'zh-CN (简体中文)' },
                  { value: 'en-US', label: 'en-US (English - US)' },
                  { value: 'zh-TW', label: 'zh-TW (繁體中文)' },
                  { value: 'en-GB', label: 'en-GB (English - UK)' },
                  { value: 'ja-JP', label: 'ja-JP (日本語)' },
                  { value: 'de-DE', label: 'de-DE (Deutsch)' },
                ]}
                onChange={(v) => update({ culture: v })}
              />
              <PropDropdown
                label={L('默认存储模式', 'Default Mode')}
                value={mdl.defaultMode}
                options={[
                  { value: 'Import', label: L('导入缓存 (Import)', 'Import (Cached)') },
                  { value: 'DirectQuery', label: L('直连查询 (DirectQuery)', 'DirectQuery (Live SQL)') },
                  { value: 'Dual', label: L('混合模式 (Dual)', 'Dual') },
                  { value: 'DirectLake', label: 'Direct Lake' },
                ]}
                onChange={(v) => update({ defaultMode: v })}
              />
              <div style={{ display: 'flex', gap: 6, marginTop: 2 }}>
                <button
                  className="btn"
                  style={{ flex: 1, height: 24, fontSize: 11, justifyContent: 'center' }}
                  onClick={() => update({ defaultMode: 'Import', applyModeToAllTables: true })}
                >
                  {L('全表设为 Import', 'All Tables Import')}
                </button>
                <button
                  className="btn"
                  style={{ flex: 1, height: 24, fontSize: 11, justifyContent: 'center', borderColor: 'rgba(240,136,62,0.45)', color: '#f0883e' }}
                  onClick={() => update({ defaultMode: 'DirectQuery', applyModeToAllTables: true })}
                >
                  {L('全表设为 DirectQuery', 'All Tables DQ')}
                </button>
              </div>
              <div style={{ fontSize: 10.5, lineHeight: 1.4, color: 'var(--text-muted)', padding: '3px 2px' }}>
                {L(
                  '说明：Power BI / Fabric 支持同模型混用 Import + DirectQuery + Dual（复合模型）；本地 SSAS 需整库统一为 Import 或 DirectQuery。',
                  'Note: Power BI / Fabric support mixed Composite Models (Import + DirectQuery + Dual); On-Premises SSAS requires all tables to share Import or DirectQuery.',
                )}
              </div>
              <PropDropdown
                label={L('Direct Lake 行为', 'Direct Lake Behavior')}
                value={mdl.directLakeBehavior ?? 'Automatic'}
                options={[
                  { value: 'Automatic', label: L('自动回退 (Automatic)', 'Automatic') },
                  { value: 'DirectLakeOnly', label: L('仅 Direct Lake', 'DirectLakeOnly') },
                  { value: 'DirectQueryOnly', label: L('仅 DirectQuery', 'DirectQueryOnly') },
                ]}
                onChange={(v) => update({ directLakeBehavior: v })}
              />
              <PropBool label={t.propDiscourageImplicit} value={mdl.discourageImplicitMeasures} onChange={(v) => update({ discourageImplicitMeasures: v })} />
            </PropSection>
          </>
        );
      })()}

      {/* 2. TABLE */}
      {kind === 'Table' && (() => {
        const tb = obj as TabularTable;
        const tableGroups = ['Facts', 'Dimensions', 'Calculation Groups', 'Measures', 'Imported', 'Custom'];
        const currentGroup = tb.tableGroup ?? '';
        const groupOpts = [
          { value: '', label: L('(无分组)', '(None)') },
          ...tableGroups.map((g) => ({ value: g, label: localizeDomain(g) })),
          ...(currentGroup && !tableGroups.includes(currentGroup) ? [{ value: currentGroup, label: currentGroup }] : []),
        ];
        const tableMode = getTableStorageMode(tb, model.defaultMode);
        const modeHint =
          tableMode === 'DirectQuery'
            ? L('实时透传 SQL 到源数据库，无内存缓存，数据即时最新、无需刷新。', 'Queries pass through live to the SQL source with zero in-memory cache.')
            : tableMode === 'Dual'
              ? L('同时支持内存缓存与 DirectQuery 联查，复合模型中建议用于维度表。', 'Cached for Import queries and DirectQuery-capable for DQ fact tables.')
              : tableMode === 'DirectLake'
                ? L('直接从 Fabric OneLake Delta 表按需加载列数据。', 'Loads Delta Parquet columns directly from Fabric OneLake.')
                : tableMode === 'Mixed'
                  ? L('当前表的不同分区配置了混合模式，选择上方选项可统一所有分区。', 'Partitions have mixed modes. Selecting a mode above unifies all partitions.')
                  : L('数据缓存在 VertiPaq 内存中，查询极快，源数据变更后需刷新。', 'Data is cached in VertiPaq memory for fastest queries; refresh to update.');
        const modeBorderColor =
          tableMode === 'DirectQuery'
            ? 'rgba(240, 136, 62, 0.45)'
            : tableMode === 'Dual'
              ? 'rgba(188, 140, 255, 0.45)'
              : tableMode === 'DirectLake'
                ? 'rgba(56, 211, 246, 0.45)'
                : 'var(--border)';
        return (
          <>
            <PropSection title={L('基本信息', 'Basic')}>
              <PropText label={t.propName} value={tb.name} onCommit={(v) => update({ name: v })} />
              <PropTextArea label={t.propDesc} value={tb.description ?? ''} onCommit={(v) => update({ description: v })} />
              <PropDropdown label={t.propTableGroup} value={currentGroup} options={groupOpts} onChange={(v) => update({ tableGroup: v })} />
              <PropDropdown
                label={t.propDataCategory}
                value={tb.dataCategory ?? ''}
                options={[
                  { value: '', label: L('常规表 (Regular)', 'Regular') },
                  { value: 'Time', label: L('日期表 (Time)', 'Time (Date Table)') },
                  { value: 'Geography', label: L('地理维度 (Geography)', 'Geography') },
                  { value: 'Products', label: L('产品维度 (Products)', 'Products') },
                  { value: 'Organization', label: L('组织架构 (Organization)', 'Organization') },
                  { value: 'Accounts', label: L('财务科目 (Accounts)', 'Accounts') },
                ]}
                onChange={(v) => update({ dataCategory: v })}
              />
              {tb.dataCategory !== 'Time' && !tb.calculationGroup && (
                <button
                  className="btn"
                  style={{ height: 26, fontSize: 12, marginTop: 4, width: '100%', justifyContent: 'center' }}
                  onClick={() => update({ dataCategory: 'Time' })}
                >
                  <Calendar size={12} color="#2ea8ff" /> {L('一键标记为日期表 (DataCategory = Time)', 'Mark as Date Table')}
                </button>
              )}
            </PropSection>

            {tableMode !== 'Calculated' && (
              <PropSection title={L('存储与查询模式', 'Storage Mode')}>
                <PropDropdown
                  label={L('存储模式', 'Storage Mode')}
                  value={tableMode}
                  options={[
                    ...(tableMode === 'Mixed' ? [{ value: 'Mixed', label: L('混合分区模式 (Mixed)', 'Mixed Partitions') }] : []),
                    { value: 'Import', label: L('导入缓存 (Import · 内存加速)', 'Import (In-Memory Cache)') },
                    { value: 'DirectQuery', label: L('直连查询 (DirectQuery · 实时 SQL)', 'DirectQuery (Live SQL)') },
                    { value: 'Dual', label: L('混合双模式 (Dual · 维度表推荐)', 'Dual (Import + DirectQuery)') },
                    { value: 'DirectLake', label: 'Direct Lake (OneLake)' },
                  ]}
                  onChange={(v) => {
                    if (v && v !== 'Mixed') update({ storageMode: v });
                  }}
                />
                <div
                  style={{
                    fontSize: 11,
                    lineHeight: 1.45,
                    color: 'var(--text-secondary)',
                    padding: '5px 8px',
                    borderRadius: 4,
                    background: 'var(--bg-canvas)',
                    border: `1px solid ${modeBorderColor}`,
                    marginTop: 2,
                  }}
                >
                  {modeHint}
                </div>
              </PropSection>
            )}

            {tb.calculationGroup && (
              <PropSection title={L('计算组配置', 'Calculation Group')}>
                <PropNumber
                  label={L('优先级 (Precedence)', 'Precedence')}
                  value={tb.calculationGroup.precedence}
                  onCommit={(v) => update({ precedence: v })}
                />
              </PropSection>
            )}

            <PropSection title={L('可见性与高级', 'Visibility & Advanced')}>
              <PropBool label={t.propIsHidden} value={tb.isHidden} onChange={(v) => update({ isHidden: v })} />
              <PropBool label={L('私有系统表 (IsPrivate)', 'Is Private')} value={tb.isPrivate} onChange={(v) => update({ isPrivate: v })} />
              <PropText label={L('血缘标识 (LineageTag)', 'Lineage Tag')} value={tb.lineageTag ?? ''} onCommit={(v) => update({ lineageTag: v })} />
            </PropSection>
          </>
        );
      })()}

      {/* 3. MEASURE */}
      {kind === 'Measure' && (() => {
        const ms = obj as TabularMeasure;
        return (
          <>
            <PropSection title={L('基本信息', 'Basic')}>
              <PropText label={t.propName} value={ms.name} onCommit={(v) => update({ name: v })} />
              <PropReadOnly label={L('所属表', 'Home Table')} value={ms.tableName} />
              <PropText label={t.propDisplayFolder} value={ms.displayFolder ?? ''} onCommit={(v) => update({ displayFolder: v })} />
              <PropTextArea label={t.propDesc} value={ms.description ?? ''} onCommit={(v) => update({ description: v })} />
            </PropSection>
            <PropSection title={L('格式化与展示', 'Formatting & Display')}>
              <FormatStringPicker
                label={t.propFormatString}
                value={ms.formatString ?? ''}
                onCommit={(v) => update({ formatString: v })}
              />
              <PropText
                label={L('动态格式表达式', 'Dynamic Format DAX')}
                value={ms.formatStringExpression ?? ''}
                placeholder={L('可选，如 "+0.0%;-0.0%;0.0%"', 'Optional DAX expression')}
                onCommit={(v) => update({ formatStringExpression: v })}
              />
              <PropBool label={t.propIsHidden} value={ms.isHidden} onChange={(v) => update({ isHidden: v })} />
            </PropSection>
            <PropSection title={L('高级选项', 'Advanced')} defaultOpen={false}>
              <PropText
                label={L('钻取明细表达式', 'Detail Rows DAX')}
                value={ms.detailRowsExpression ?? ''}
                onCommit={(v) => update({ detailRowsExpression: v })}
              />
              <PropText label={L('血缘标识', 'Lineage Tag')} value={ms.lineageTag ?? ''} onCommit={(v) => update({ lineageTag: v })} />
            </PropSection>
          </>
        );
      })()}

      {/* 4. COLUMN */}
      {kind === 'Column' && (() => {
        const col = obj as TabularColumn;
        const siblings = (resolved.parentTable?.columns ?? []).filter(
          (c) => c.id !== col.id && c.columnType !== 'RowNumber' && !c.name.startsWith('RowNumber-'),
        );
        return (
          <>
            <PropSection title={L('基本信息', 'Basic')}>
              <PropText label={t.propName} value={col.name} onCommit={(v) => update({ name: v })} />
              <PropReadOnly label={L('列类型', 'Column Type')} value={localizeDomain(col.columnType === 'Calculated' ? 'CalculatedColumn' : 'Column')} />
              {col.columnType === 'Data' && (
                <PropText label={L('源列名 (SourceColumn)', 'Source Column')} value={col.sourceColumn ?? ''} onCommit={(v) => update({ sourceColumn: v })} />
              )}
              <PropText label={t.propDisplayFolder} value={col.displayFolder ?? ''} onCommit={(v) => update({ displayFolder: v })} />
              <PropTextArea label={t.propDesc} value={col.description ?? ''} onCommit={(v) => update({ description: v })} />
            </PropSection>

            <PropSection title={L('数据类型与格式', 'Data Type & Format')}>
              <PropDropdown
                label={t.propDataType}
                value={col.dataType}
                options={[
                  { value: 'String', label: L('文本 (String)', 'String') },
                  { value: 'Int64', label: L('整数 (Int64)', 'Int64') },
                  { value: 'Decimal', label: L('定点数/货币 (Decimal)', 'Decimal (Fixed)') },
                  { value: 'Double', label: L('浮点数 (Double)', 'Double') },
                  { value: 'DateTime', label: L('日期时间 (DateTime)', 'DateTime') },
                  { value: 'Boolean', label: L('布尔 (Boolean)', 'Boolean') },
                  { value: 'Binary', label: L('二进制 (Binary)', 'Binary') },
                ]}
                onChange={(v) => update({ dataType: v })}
              />
              <FormatStringPicker
                label={t.propFormatString}
                value={col.formatString ?? ''}
                onCommit={(v) => update({ formatString: v })}
              />
              <PropDropdown
                label={t.propDataCategory}
                value={col.dataCategory ?? ''}
                searchable
                options={[
                  { value: '', label: L('未分类 (Uncategorized)', 'Uncategorized') },
                  { value: 'Country', label: L('国家/地区 (Country)', 'Country') },
                  { value: 'StateOrProvince', label: L('省/州 (StateOrProvince)', 'State or Province') },
                  { value: 'City', label: L('城市 (City)', 'City') },
                  { value: 'County', label: L('县/区 (County)', 'County') },
                  { value: 'PostalCode', label: L('邮政编码 (PostalCode)', 'Postal Code') },
                  { value: 'Address', label: L('详细地址 (Address)', 'Address') },
                  { value: 'Continent', label: L('大洲 (Continent)', 'Continent') },
                  { value: 'Latitude', label: L('纬度 (Latitude)', 'Latitude') },
                  { value: 'Longitude', label: L('经度 (Longitude)', 'Longitude') },
                  { value: 'Place', label: L('地点 (Place)', 'Place') },
                  { value: 'WebUrl', label: L('网页链接 (WebUrl)', 'Web URL') },
                  { value: 'ImageUrl', label: L('图片链接 (ImageUrl)', 'Image URL') },
                  { value: 'Barcode', label: L('条形码 (Barcode)', 'Barcode') },
                ]}
                onChange={(v) => update({ dataCategory: v })}
              />
            </PropSection>

            <PropSection title={L('汇总与排序', 'Summarization & Sorting')}>
              <PropDropdown
                label={t.propSummarizeBy}
                value={col.summarizeBy}
                options={['Default', 'None', 'Sum', 'Min', 'Max', 'Count', 'Average', 'DistinctCount'].map((o) => ({
                  value: o,
                  label: localizeDomain(o),
                }))}
                onChange={(v) => update({ summarizeBy: v })}
              />
              <PropDropdown
                label={t.propSortByColumn}
                value={col.sortByColumn ?? ''}
                searchable
                options={[
                  { value: '', label: L('(按本列自身排序)', '(None — Sort by Self)') },
                  ...siblings.map((c) => ({ value: c.name, label: `${c.name} (${c.dataType})` })),
                ]}
                onChange={(v) => update({ sortByColumn: v })}
              />
            </PropSection>

            <PropSection title={L('存储与 VertiPaq 优化', 'Storage & VertiPaq')}>
              <PropDropdown
                label={L('编码提示 (EncodingHint)', 'Encoding Hint')}
                value={col.encodingHint ?? 'Default'}
                options={[
                  { value: 'Default', label: L('默认 (Default)', 'Default') },
                  { value: 'Hash', label: L('哈希编码 (Hash)', 'Hash') },
                  { value: 'Value', label: L('值编码 (Value)', 'Value') },
                ]}
                onChange={(v) => update({ encodingHint: v === 'Default' ? '' : v })}
              />
              <PropBool label={t.propIsHidden} value={col.isHidden} onChange={(v) => update({ isHidden: v })} />
              <PropBool label={t.propIsKey} value={col.isKey} onChange={(v) => update({ isKey: v })} />
              <PropBool label={L('值唯一 (IsUnique)', 'Is Unique')} value={Boolean(col.isUnique)} onChange={(v) => update({ isUnique: v })} />
              <PropBool label={L('允许空值 (IsNullable)', 'Is Nullable')} value={col.isNullable !== false} onChange={(v) => update({ isNullable: v })} />
              <PropBool label={t.propAvailableMdx} value={col.isAvailableInMdx} onChange={(v) => update({ isAvailableInMdx: v })} />
            </PropSection>
          </>
        );
      })()}

      {/* 5. DATA SOURCE (Full Editable Properties + Test Connection + Import Tables!) */}
      {kind === 'DataSource' && (() => {
        const ds = obj as TabularDataSource;
        const parsed = parseDataSourceConnection(ds);
        const handleTestDs = async () => {
          setTestingDs(true);
          try {
            const res = await api.testConnectorPlugin(parsed.providerId, parsed.settings);
            onToast(`${res.success ? '✓' : '✗'} ${res.message}`);
          } catch (e) {
            onToast(`✗ ${e instanceof Error ? e.message : String(e)}`);
          } finally {
            setTestingDs(false);
          }
        };
        return (
          <>
            <PropSection title={L('数据源基本配置', 'Data Source Settings')}>
              <PropText label={t.propName} value={ds.name} onCommit={(v) => update({ name: v })} />
              <PropDropdown
                label={L('数据源类型', 'Source Type')}
                value={ds.type || 'provider'}
                options={[
                  { value: 'provider', label: L('Provider（原生 SQL / SSAS 推荐）', 'Provider (Native SQL / SSAS)') },
                  { value: 'structured', label: L('Structured（Power Query M 结构化）', 'Structured (Power Query M)') },
                ]}
                onChange={(v) => update({ type: v })}
              />
              <PropTextArea label={t.propDesc} value={ds.description ?? ''} onCommit={(v) => update({ description: v })} />
            </PropSection>

            <PropSection title={L('连接与认证凭据', 'Connection & Credentials')}>
              {ds.type === 'structured' ? (
                <>
                  <PropDropdown
                    label={L('协议 (Protocol)', 'Protocol')}
                    value={ds.protocol ?? 'tds'}
                    options={[
                      { value: 'tds', label: 'tds (SQL Server / Fabric SQL)' },
                      { value: 'databricks', label: 'databricks (Unity Catalog)' },
                      { value: 'snowflake', label: 'snowflake (Snowflake)' },
                      { value: 'oracle', label: 'oracle (Oracle DB)' },
                      { value: 'odbc', label: 'odbc (ODBC / OLE DB)' },
                    ]}
                    onChange={(v) => update({ protocol: v })}
                  />
                  <PropText
                    label={L('服务器地址 (Server)', 'Server Address')}
                    value={ds.address?.server ?? parsed.settings.server ?? ''}
                    onCommit={(v) => update({ addressServer: v })}
                  />
                  <PropText
                    label={L('数据库名称 (Database)', 'Database Name')}
                    value={ds.address?.database ?? parsed.settings.database ?? ''}
                    onCommit={(v) => update({ addressDatabase: v })}
                  />
                </>
              ) : (
                <>
                  <PropDropdown
                    label={L('数据提供程序', 'Provider')}
                    value={ds.provider ?? 'System.Data.SqlClient'}
                    options={[
                      { value: 'System.Data.SqlClient', label: 'System.Data.SqlClient (.NET SQL)' },
                      { value: 'MSOLEDBSQL', label: 'MSOLEDBSQL (OLE DB 18)' },
                      { value: 'MSOLEDBSQL19', label: 'MSOLEDBSQL19 (OLE DB 19)' },
                      { value: 'SQLNCLI11', label: 'SQLNCLI11 (SQL Native Client)' },
                      { value: 'Oracle.ManagedDataAccess.Client', label: 'Oracle Managed Driver' },
                      { value: 'System.Data.Odbc', label: 'System.Data.Odbc' },
                    ]}
                    onChange={(v) => update({ provider: v })}
                  />
                  <PropTextArea
                    label={L('连接字符串', 'Connection String')}
                    value={ds.connectionString ?? ''}
                    mono
                    rows={3}
                    onCommit={(v) => update({ connectionString: v })}
                  />
                  <PropDropdown
                    label={L('身份模拟模式', 'Impersonation Mode')}
                    value={ds.impersonationMode ?? 'impersonateServiceAccount'}
                    options={[
                      { value: 'impersonateServiceAccount', label: L('SSAS 服务账号 (ServiceAccount)', 'Impersonate Service Account') },
                      { value: 'impersonateCurrentUser', label: L('当前用户 (CurrentUser)', 'Impersonate Current User') },
                      { value: 'impersonateAccount', label: L('指定 Windows 账号', 'Impersonate Account') },
                      { value: 'default', label: L('默认 (Default)', 'Default') },
                    ]}
                    onChange={(v) => update({ impersonationMode: v })}
                  />
                </>
              )}

              <div style={{ display: 'flex', gap: 6, marginTop: 8, flexWrap: 'wrap' }}>
                <button className="btn" style={{ flex: 1, justifyContent: 'center' }} disabled={testingDs} onClick={handleTestDs}>
                  <Plug size={12} color="#2ea8ff" /> {testingDs ? t.connectingMsg : L('测试连接', 'Test Connection')}
                </button>
                <button className="btn btn-primary" style={{ flex: 1, justifyContent: 'center' }} onClick={() => onImportFromDataSource(ds)}>
                  <Download size={12} /> {L('导入表 / 视图', 'Import Tables')}
                </button>
              </div>
            </PropSection>
          </>
        );
      })()}

      {/* 6. PARTITION */}
      {kind === 'Partition' && (() => {
        const part = obj as TabularPartition;
        return (
          <>
            <PropSection title={L('分区配置', 'Partition Settings')}>
              <PropText label={t.propName} value={part.name} onCommit={(v) => update({ name: v })} />
              <PropReadOnly label={L('所属表', 'Table')} value={part.tableName} />
              <PropDropdown
                label={L('来源类型', 'Source Type')}
                value={part.sourceType}
                options={[
                  { value: 'Query', label: L('SQL 查询 (Query)', 'Query (SQL)') },
                  { value: 'M', label: 'Power Query (M)' },
                  { value: 'Calculated', label: L('DAX 计算表 (Calculated)', 'Calculated (DAX)') },
                  { value: 'Entity', label: L('实体引用 (Entity / Direct Lake)', 'Entity (Direct Lake)') },
                ]}
                onChange={(v) => update({ sourceType: v })}
              />
              <PropDropdown
                label={L('存储模式', 'Storage Mode')}
                value={part.mode}
                options={[
                  { value: 'Import', label: L('导入缓存 (Import)', 'Import (Cached)') },
                  { value: 'DirectQuery', label: L('直连查询 (DirectQuery)', 'DirectQuery (Live SQL)') },
                  { value: 'Dual', label: L('混合双模式 (Dual)', 'Dual (Import + DQ)') },
                  { value: 'DirectLake', label: 'Direct Lake' },
                  { value: 'Push', label: L('推送模式 (Push)', 'Push') },
                  { value: 'Default', label: L('继承模型默认 (Default)', 'Default (Model Default)') },
                ]}
                onChange={(v) => update({ mode: v })}
              />
              <PropDropdown
                label={L('绑定数据源', 'Data Source')}
                value={part.dataSourceName ?? ''}
                options={[
                  { value: '', label: L('(无 / 内联 M 表达式)', '(None / Inline M)') },
                  ...model.dataSources.map((d) => ({ value: d.name, label: d.name })),
                ]}
                onChange={(v) => update({ dataSourceName: v })}
              />
              {part.sourceType === 'Entity' && (
                <>
                  <PropText label={L('架构名 (Schema)', 'Schema Name')} value={part.schemaName ?? ''} onCommit={(v) => update({ schemaName: v })} />
                  <PropText label={L('实体名 (Entity)', 'Entity Name')} value={part.entityName ?? ''} onCommit={(v) => update({ entityName: v })} />
                </>
              )}
            </PropSection>
          </>
        );
      })()}

      {/* 7. RELATIONSHIP */}
      {kind === 'Relationship' && (() => {
        const rel = obj as TabularRelationship;
        const fromCols = (model.tables.find((tb) => tb.name === rel.fromTable)?.columns ?? []).filter((c) => !c.name.startsWith('RowNumber-'));
        const toCols = (model.tables.find((tb) => tb.name === rel.toTable)?.columns ?? []).filter((c) => !c.name.startsWith('RowNumber-'));
        return (
          <>
            <PropSection title={L('关系连接列', 'Join Endpoints')}>
              <PropDropdown
                label={L('源表 (From)', 'From Table')}
                value={rel.fromTable}
                options={model.tables.map((tb) => ({ value: tb.name, label: tb.name }))}
                onChange={(v) => update({ fromTable: v })}
              />
              <PropDropdown
                label={L('源列 (From Col)', 'From Column')}
                value={rel.fromColumn}
                searchable
                options={fromCols.map((c) => ({ value: c.name, label: `${c.name} (${c.dataType})` }))}
                onChange={(v) => update({ fromColumn: v })}
              />
              <PropDropdown
                label={L('目标表 (To)', 'To Table')}
                value={rel.toTable}
                options={model.tables.map((tb) => ({ value: tb.name, label: tb.name }))}
                onChange={(v) => update({ toTable: v })}
              />
              <PropDropdown
                label={L('目标列 (To Col)', 'To Column')}
                value={rel.toColumn}
                searchable
                options={toCols.map((c) => ({ value: c.name, label: `${c.name} (${c.dataType})` }))}
                onChange={(v) => update({ toColumn: v })}
              />
            </PropSection>
            <PropSection title={L('基数与筛选行为', 'Cardinality & Filtering')}>
              <PropDropdown
                label={L('源端基数', 'From Cardinality')}
                value={rel.fromCardinality}
                options={[
                  { value: 'Many', label: L('多 (Many / *)', 'Many (*)') },
                  { value: 'One', label: L('一 (One / 1)', 'One (1)') },
                ]}
                onChange={(v) => update({ fromCardinality: v })}
              />
              <PropDropdown
                label={L('目标端基数', 'To Cardinality')}
                value={rel.toCardinality}
                options={[
                  { value: 'One', label: L('一 (One / 1)', 'One (1)') },
                  { value: 'Many', label: L('多 (Many / *)', 'Many (*)') },
                ]}
                onChange={(v) => update({ toCardinality: v })}
              />
              <PropDropdown
                label={t.propCrossFilter}
                value={rel.crossFilteringBehavior}
                options={['OneDirection', 'BothDirections', 'Automatic'].map((o) => ({ value: o, label: localizeDomain(o) }))}
                onChange={(v) => update({ crossFilteringBehavior: v })}
              />
              <PropDropdown
                label={L('安全筛选传播', 'Security Filtering')}
                value={rel.securityFilteringBehavior ?? 'OneDirection'}
                options={[
                  { value: 'OneDirection', label: L('单向传播', 'One Direction') },
                  { value: 'BothDirections', label: L('双向传播', 'Both Directions') },
                  { value: 'None', label: L('不传播', 'None') },
                ]}
                onChange={(v) => update({ securityFilteringBehavior: v })}
              />
              <PropBool label={t.propIsActive} value={rel.isActive} onChange={(v) => update({ isActive: v })} />
              <PropBool label={L('假设引用完整性', 'Assume Ref. Integrity')} value={Boolean(rel.relyOnReferentialIntegrity)} onChange={(v) => update({ relyOnReferentialIntegrity: v })} />
            </PropSection>
          </>
        );
      })()}

      {/* 8. CALCULATION ITEM */}
      {kind === 'CalculationItem' && (() => {
        const ci = obj as TabularCalculationItem;
        return (
          <PropSection title={L('计算项属性', 'Calculation Item')}>
            <PropText label={t.propName} value={ci.name} onCommit={(v) => update({ name: v })} />
            <PropNumber label={L('排序号 (Ordinal)', 'Ordinal')} value={ci.ordinal} onCommit={(v) => update({ ordinal: v })} />
            <PropText
              label={L('动态格式表达式', 'Format Expression')}
              value={ci.formatStringExpression ?? ''}
              placeholder='"+0.0%;-0.0%;0.0%"'
              onCommit={(v) => update({ formatStringExpression: v })}
            />
            <div style={{ display: 'flex', gap: 5, flexWrap: 'wrap', marginBottom: 6 }}>
              <button className="btn" style={{ height: 22, fontSize: 11 }} onClick={() => update({ formatStringExpression: '"+0.0%;-0.0%;0.0%"' })}>
                +0.0% {L('增长率', 'Growth')}
              </button>
              <button className="btn" style={{ height: 22, fontSize: 11 }} onClick={() => update({ formatStringExpression: '"#,0.00"' })}>
                #,0.00 {L('数值', 'Number')}
              </button>
              <button className="btn" style={{ height: 22, fontSize: 11 }} onClick={() => update({ formatStringExpression: '' })}>
                {L('跟随原度量值', 'Inherit')}
              </button>
            </div>
            <PropTextArea label={t.propDesc} value={ci.description ?? ''} onCommit={(v) => update({ description: v })} />
          </PropSection>
        );
      })()}

      {/* 9. ROLE */}
      {kind === 'Role' && (() => {
        const role = obj as TabularRole;
        return (
          <PropSection title={L('安全角色配置', 'Security Role')}>
            <PropText label={t.propName} value={role.name} onCommit={(v) => update({ name: v })} />
            <PropDropdown
              label={L('模型权限', 'Model Permission')}
              value={role.modelPermission}
              options={['None', 'Read', 'ReadRefresh', 'Refresh', 'Administrator'].map((p) => ({
                value: p,
                label: localizeDomain(p),
              }))}
              onChange={(v) => update({ modelPermission: v })}
            />
            <PropTextArea label={t.propDesc} value={role.description ?? ''} onCommit={(v) => update({ description: v })} />
            <div style={{ fontSize: 12, color: 'var(--text-secondary)', display: 'flex', alignItems: 'center', gap: 6, marginTop: 4 }}>
              <Shield size={13} color="#f85149" />
              {L(`已配置 ${role.tablePermissions.length} 条表筛选规则，${role.members.length} 名成员`, `${role.tablePermissions.length} table rule(s), ${role.members.length} member(s)`)}
            </div>
          </PropSection>
        );
      })()}

      {/* 10. HIERARCHY / FUNCTION / NAMED EXPRESSION */}
      {kind === 'Hierarchy' && (() => {
        const h = obj as TabularHierarchy;
        return (
          <PropSection title={L('层次结构属性', 'Hierarchy')}>
            <PropText label={t.propName} value={h.name} onCommit={(v) => update({ name: v })} />
            <PropText label={t.propDisplayFolder} value={h.displayFolder ?? ''} onCommit={(v) => update({ displayFolder: v })} />
            <PropBool label={t.propIsHidden} value={h.isHidden} onChange={(v) => update({ isHidden: v })} />
            <PropReadOnly label={L('层级顺序', 'Levels')} value={h.levels.map((lv) => lv.columnName).join(' → ')} />
          </PropSection>
        );
      })()}

      {kind === 'Function' && (() => {
        const fn = obj as TabularDaxFunction;
        return (
          <PropSection title={L('DAX 自定义函数 (UDF)', 'DAX User-Defined Function')}>
            <PropText label={t.propName} value={fn.name} onCommit={(v) => update({ name: v })} />
            <PropTextArea label={t.propDesc} value={fn.description ?? ''} onCommit={(v) => update({ description: v })} />
            {fn.packageId && <PropReadOnly label={L('来源函数包', 'Package')} value={`${fn.packageId} v${fn.packageVersion ?? ''}`} />}
          </PropSection>
        );
      })()}

      {kind === 'NamedExpression' && (() => {
        const ne = obj as TabularNamedExpression;
        return (
          <PropSection title={L('共享 M 表达式', 'Shared Expression')}>
            <PropText label={t.propName} value={ne.name} onCommit={(v) => update({ name: v })} />
            <PropDropdown
              label={L('表达式类型', 'Kind')}
              value={ne.kind}
              options={[
                { value: 'm', label: 'Power Query (M)' },
                { value: 'dax', label: 'DAX' },
              ]}
              onChange={(v) => update({ kind: v })}
            />
            <PropText label={L('查询分组', 'Query Group')} value={ne.queryGroup ?? ''} onCommit={(v) => update({ queryGroup: v })} />
            <PropTextArea label={t.propDesc} value={ne.description ?? ''} onCommit={(v) => update({ description: v })} />
          </PropSection>
        );
      })()}
    </div>
  );
};

/* Collapsible TE3-Style Property Category Card */
const PropSection: React.FC<{ title: string; defaultOpen?: boolean; children: React.ReactNode }> = ({
  title,
  defaultOpen = true,
  children,
}) => {
  const [open, setOpen] = useState(defaultOpen);
  return (
    <div style={{ borderBottom: '1px solid var(--border)' }}>
      <button
        type="button"
        onClick={() => setOpen((o) => !o)}
        style={{
          width: '100%',
          border: 'none',
          background: 'rgba(255, 255, 255, 0.025)',
          color: 'var(--text-secondary)',
          padding: '6px 10px',
          fontSize: 11.5,
          fontWeight: 700,
          display: 'flex',
          alignItems: 'center',
          gap: 5,
          cursor: 'pointer',
          textAlign: 'left',
        }}
      >
        {open ? <ChevronDown size={13} /> : <ChevronRight size={13} />}
        <span>{title}</span>
      </button>
      {open && <div style={{ padding: '8px 10px' }}>{children}</div>}
    </div>
  );
};

const PropReadOnly: React.FC<{ label: string; value: string }> = ({ label, value }) => (
  <div className="prop-row">
    <span className="prop-label">{label}</span>
    <span className="mono" style={{ fontSize: 12, color: 'var(--text-secondary)', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }} title={value}>
      {value}
    </span>
  </div>
);

const PropText: React.FC<{ label: string; value: string; placeholder?: string; onCommit: (v: string) => void }> = ({ label, value, placeholder, onCommit }) => {
  const [val, setVal] = useState(value);
  useEffect(() => setVal(value), [value]);
  return (
    <div className="prop-row">
      <span className="prop-label">{label}</span>
      <input
        className="input"
        placeholder={placeholder}
        value={val}
        onChange={(e) => setVal(e.target.value)}
        onBlur={() => { if (val !== value) onCommit(val); }}
        onKeyDown={(e) => { if (e.key === 'Enter' && val !== value) onCommit(val); }}
      />
    </div>
  );
};

const PropTextArea: React.FC<{ label: string; value: string; mono?: boolean; rows?: number; onCommit: (v: string) => void }> = ({
  label,
  value,
  mono,
  rows = 2,
  onCommit,
}) => {
  const [val, setVal] = useState(value);
  useEffect(() => setVal(value), [value]);
  return (
    <div className="prop-row" style={{ alignItems: 'start' }}>
      <span className="prop-label" style={{ paddingTop: 4 }}>{label}</span>
      <textarea
        className={`input ${mono ? 'mono' : ''}`}
        rows={rows}
        style={{ resize: 'vertical', fontSize: mono ? 11.5 : 12, lineHeight: 1.4 }}
        value={val}
        onChange={(e) => setVal(e.target.value)}
        onBlur={() => { if (val !== value) onCommit(val); }}
      />
    </div>
  );
};

const PropNumber: React.FC<{ label: string; value: number; onCommit: (v: number) => void }> = ({ label, value, onCommit }) => {
  const [val, setVal] = useState(String(value));
  useEffect(() => setVal(String(value)), [value]);
  return (
    <div className="prop-row">
      <span className="prop-label">{label}</span>
      <input
        className="input mono"
        type="number"
        value={val}
        onChange={(e) => setVal(e.target.value)}
        onBlur={() => {
          const n = Number(val);
          if (Number.isFinite(n) && n !== value) onCommit(n);
        }}
        onKeyDown={(e) => {
          if (e.key === 'Enter') {
            const n = Number(val);
            if (Number.isFinite(n) && n !== value) onCommit(n);
          }
        }}
      />
    </div>
  );
};

const PropDropdown: React.FC<{
  label: string;
  value: string;
  options: { value: string; label: string }[];
  searchable?: boolean;
  onChange: (v: string) => void;
}> = ({ label, value, options, searchable, onChange }) => (
  <div className="prop-row">
    <span className="prop-label">{label}</span>
    <UiSelect value={value} options={options} searchable={searchable} style={{ width: '100%' }} onChange={onChange} />
  </div>
);

const PropBool: React.FC<{ label: string; value: boolean; onChange: (v: boolean) => void }> = ({ label, value, onChange }) => (
  <div className="prop-row">
    <span className="prop-label">{label}</span>
    <input type="checkbox" checked={value} onChange={(e) => onChange(e.target.checked)} style={{ justifySelf: 'start' }} />
  </div>
);
