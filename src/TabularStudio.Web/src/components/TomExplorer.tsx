import React, { useMemo, useRef, useState } from 'react';
import {
  ChevronDown,
  ChevronRight,
  Database,
  Table2,
  Columns3,
  Calculator,
  GitBranch,
  Layers,
  Shield,
  Eye,
  EyeOff,
  Globe,
  Code2,
  FunctionSquare,
  Plus,
  Search,
  KeyRound,
  Calendar,
  FolderTree,
  Folder,
  FolderOpen,
  Bug,
  Wand2,
  Copy,
  Edit3,
  Trash2,
  Network,
  Play,
  FileCode2,
  Gauge,
  Replace,
  FileJson,
  Sparkles,
  Sliders,
  ArrowLeftRight,
  Power,
  TerminalSquare,
  Download,
  Plug,
  RefreshCw,
} from 'lucide-react';
import type {
  MacroDefinition,
  SelectedItem,
  TabularColumn,
  TabularDataSource,
  TabularHierarchy,
  TabularMeasure,
  TabularModel,
  TabularRelationship,
  TabularTable,
} from '../types/tabular';
import { useI18n } from '../i18n/I18nContext';
import { ContextMenu, type ContextMenuItem, type ContextMenuState } from './ContextMenu';
import { getTableStorageMode, getStorageModeBadge } from '../utils/storageMode';

export interface TomContextActions {
  onAddTable: () => void;
  onAddMeasure: (tableName: string) => void;
  onAddColumn: (tableName: string) => void;
  onAddCalcColumn: (tableName: string) => void;
  onAddHierarchy: (tableName: string) => void;
  onAddCalcGroup: () => void;
  onAddCalcItem: (tableName: string) => void;
  onAddPartition: (tableName: string) => void;
  onAddNamedExpression: () => void;
  onAddUdf: () => void;
  onCreateSumMeasure: (tableName: string, column: TabularColumn) => void;
  onFormatMeasure: (measure: TabularMeasure) => void;
  onDebugMeasure: (measure: TabularMeasure) => void;
  onAskAiOptimize: (measure: TabularMeasure) => void;
  onOpenEditor: (item: SelectedItem) => void;
  onPreviewTable: (tableName: string) => void;
  onRefreshTable: (tableName: string, refreshType: 'Full' | 'DataOnly' | 'Calculate') => void;
  onScriptTableMeasures: (tableName: string) => void;
  onShowDiagram: () => void;
  onOpenOptimizer: () => void;
  onOpenBatchRename: () => void;
  onOpenExport: () => void;
  onManageRoles: () => void;
  onManagePerspectives: () => void;
  onUpdateObject: (id: string, updates: Record<string, unknown>) => void;
  onBatchUpdateObjects: (ids: string[], updates: Record<string, unknown>) => void;
  onOpenBatchFolder: (ids: string[]) => void;
  onBatchDeleteObjects: (ids: string[]) => void;
  onRenameObject: (id: string, currentName: string) => void;
  onDeleteObject: (id: string) => void;
  onCopyText: (value: string) => void;
  onOpenTimeIntelligence: (measure?: TabularMeasure | null, mode?: 'measures' | 'calcgroup') => void;
  onRunMacro: (macro: MacroDefinition, targetObjectIds: string[]) => void;
  onAddDataSource: () => void;
  onImportFromDataSource: (ds: TabularDataSource) => void;
  onTestDataSource: (ds: TabularDataSource) => void;
  onOpenCreateRelationship: (prefill?: { fromTable?: string; fromColumn?: string; toTable?: string; toColumn?: string }) => void;
}

interface Props {
  model: TabularModel;
  connectedServer?: string | null;
  selected: SelectedItem | null;
  selectedIds: string[];
  width: number;
  macros: MacroDefinition[];
  onSelect: (item: SelectedItem, ids?: string[]) => void;
  actions: TomContextActions;
}

interface FolderNode {
  name: string;
  fullPath: string;
  subfolders: Map<string, FolderNode>;
  measures: TabularMeasure[];
  columns: TabularColumn[];
  hierarchies: TabularHierarchy[];
}

function buildDisplayFolderTree(
  measures: TabularMeasure[],
  columns: TabularColumn[],
  hierarchies: TabularHierarchy[],
): {
  rootFolders: FolderNode[];
  rootMeasures: TabularMeasure[];
  rootColumns: TabularColumn[];
  rootHierarchies: TabularHierarchy[];
} {
  const topMap = new Map<string, FolderNode>();
  const rootMeasures: TabularMeasure[] = [];
  const rootColumns: TabularColumn[] = [];
  const rootHierarchies: TabularHierarchy[] = [];

  const ensureFolder = (rawPath: string): FolderNode => {
    const parts = rawPath.split(/[\\/]+/).map((p) => p.trim()).filter(Boolean);
    let currentMap = topMap;
    let node!: FolderNode;
    let acc = '';
    for (const part of parts) {
      acc = acc ? `${acc}\\${part}` : part;
      const key = part.toLowerCase();
      if (!currentMap.has(key)) {
        currentMap.set(key, { name: part, fullPath: acc, subfolders: new Map(), measures: [], columns: [], hierarchies: [] });
      }
      node = currentMap.get(key)!;
      currentMap = node.subfolders;
    }
    return node;
  };

  for (const m of measures) {
    if (m.displayFolder?.trim()) ensureFolder(m.displayFolder).measures.push(m);
    else rootMeasures.push(m);
  }
  for (const c of columns) {
    if (c.displayFolder?.trim()) ensureFolder(c.displayFolder).columns.push(c);
    else rootColumns.push(c);
  }
  for (const h of hierarchies) {
    if (h.displayFolder?.trim()) ensureFolder(h.displayFolder).hierarchies.push(h);
    else rootHierarchies.push(h);
  }

  const rootFolders = Array.from(topMap.values()).sort((a, b) => a.name.localeCompare(b.name));
  return { rootFolders, rootMeasures, rootColumns, rootHierarchies };
}

function collectFolderItemIds(folder: FolderNode): string[] {
  const ids: string[] = [
    ...folder.measures.map((m) => m.id),
    ...folder.columns.map((c) => c.id),
    ...folder.hierarchies.map((h) => h.id),
  ];
  for (const sub of folder.subfolders.values()) {
    ids.push(...collectFolderItemIds(sub));
  }
  return ids;
}

export const TomExplorer: React.FC<Props> = ({
  model,
  connectedServer,
  selected,
  selectedIds,
  width,
  macros,
  onSelect,
  actions,
}) => {
  const { locale, t, fmt, localizeDomain, localizeMacro } = useI18n();
  const isZh = locale === 'zh-CN';
  const [filter, setFilter] = useState('');
  const [groupByFolders, setGroupByFolders] = useState(true);
  const [ctxMenu, setCtxMenu] = useState<ContextMenuState | null>(null);
  const lastClickedIdRef = useRef<string | null>(null);
  const [expanded, setExpanded] = useState<Record<string, boolean>>({
    sec_tables: true,
    sec_rels: true,
    sec_funcs: true,
    sec_roles: false,
    sec_persp: false,
    sec_cult: false,
    sec_ds: true,
    sec_expr: false,
  });

  const toggle = (key: string) => setExpanded((prev) => ({ ...prev, [key]: !prev[key] }));
  const q = filter.trim().toLowerCase();

  const filteredTables = useMemo(() => {
    if (!q) return model.tables;
    return model.tables.filter(
      (tb) =>
        tb.name.toLowerCase().includes(q) ||
        tb.columns.some((c) => c.name.toLowerCase().includes(q)) ||
        tb.measures.some((m) => m.name.toLowerCase().includes(q) || (m.displayFolder ?? '').toLowerCase().includes(q)),
    );
  }, [model.tables, q]);

  // Flat list of selectable IDs inside tables for Shift+Click range selection
  const flatSelectableIds = useMemo(() => {
    const out: string[] = [];
    for (const tb of filteredTables) {
      out.push(tb.id);
      for (const m of tb.measures) out.push(m.id);
      for (const ci of tb.calculationGroup?.calculationItems ?? []) out.push(ci.id);
      for (const c of tb.columns) {
        if (c.columnType !== 'RowNumber' && !c.name.startsWith('RowNumber-')) out.push(c.id);
      }
      for (const h of tb.hierarchies) out.push(h.id);
      for (const p of tb.partitions) out.push(p.id);
    }
    return out;
  }, [filteredTables]);

  const selectedSet = useMemo(() => new Set(selectedIds.length > 0 ? selectedIds : (selected ? [selected.id] : [])), [selectedIds, selected]);
  const isSelected = (id: string) => selectedSet.has(id);

  const handleRowClick = (e: React.MouseEvent, item: SelectedItem) => {
    if (e.ctrlKey || e.metaKey) {
      const next = new Set(selectedSet);
      if (next.has(item.id) && next.size > 1) next.delete(item.id);
      else next.add(item.id);
      lastClickedIdRef.current = item.id;
      onSelect(item, Array.from(next));
      return;
    }
    if (e.shiftKey && lastClickedIdRef.current) {
      const idxA = flatSelectableIds.indexOf(lastClickedIdRef.current);
      const idxB = flatSelectableIds.indexOf(item.id);
      if (idxA !== -1 && idxB !== -1) {
        const [lo, hi] = idxA < idxB ? [idxA, idxB] : [idxB, idxA];
        const range = flatSelectableIds.slice(lo, hi + 1);
        onSelect(item, range);
        return;
      }
    }
    lastClickedIdRef.current = item.id;
    onSelect(item, [item.id]);
  };

  const openMenu = (e: React.MouseEvent, header: string, items: ContextMenuItem[], selectItem?: SelectedItem) => {
    e.preventDefault();
    e.stopPropagation();
    if (selectItem && !selectedSet.has(selectItem.id)) {
      lastClickedIdRef.current = selectItem.id;
      onSelect(selectItem, [selectItem.id]);
    }
    setCtxMenu({ x: e.clientX, y: e.clientY, header, items });
  };

  const buildMacroSubmenu = (context: 'Model' | 'Table' | 'Measure' | 'Column', targetIds: string[]): ContextMenuItem | null => {
    const matching = macros.filter((mac) => {
      const ctx = (mac.validContexts || 'Model').toLowerCase();
      return ctx.includes(context.toLowerCase()) || ctx.includes('model');
    });
    if (matching.length === 0) return null;
    return {
      id: `macros-${context}`,
      label: targetIds.length > 1 ? `${t.ctxRunMacros} (${targetIds.length})` : t.ctxRunMacros,
      icon: <TerminalSquare size={13} color="#e5c07b" />,
      children: matching.map((mac) => {
        const loc = localizeMacro(mac.id, mac.name, mac.description);
        return {
          id: `run-macro-${mac.id}`,
          label: loc.name,
          icon: <Play size={12} color="#3fb950" />,
          onClick: () => actions.onRunMacro(mac, targetIds),
        };
      }),
    };
  };

  const openBatchMenu = (e: React.MouseEvent, ids: string[]) => {
    const macroSub = buildMacroSubmenu('Measure', ids);
    openMenu(e, isZh ? `批量操作 · 已选 ${ids.length} 项` : `Batch Actions · ${ids.length} selected`, [
      { id: 'batch-folder', label: isZh ? '批量设置显示文件夹...' : 'Set Display Folder...', icon: <Folder size={13} color="#e5c07b" />, onClick: () => actions.onOpenBatchFolder(ids) },
      { id: 'batch-hide', label: isZh ? '批量隐藏对象' : 'Hide Selected', icon: <EyeOff size={13} />, onClick: () => actions.onBatchUpdateObjects(ids, { isHidden: true }) },
      { id: 'batch-unhide', label: isZh ? '批量取消隐藏' : 'Unhide Selected', icon: <Eye size={13} />, onClick: () => actions.onBatchUpdateObjects(ids, { isHidden: false }) },
      { id: 'batch-nosum', label: isZh ? '批量关闭默认汇总 (None)' : 'Set SummarizeBy = None', icon: <Sliders size={13} />, onClick: () => actions.onBatchUpdateObjects(ids, { summarizeBy: 'None' }) },
      ...(macroSub ? [{ id: 'sep-bm', separator: true }, macroSub] : []),
      { id: 'sep-bdel', separator: true },
      { id: 'batch-del', label: isZh ? `批量删除 (${ids.length} 项)` : `Delete Selected (${ids.length})`, icon: <Trash2 size={13} />, danger: true, onClick: () => actions.onBatchDeleteObjects(ids) },
    ]);
  };

  const openModelMenu = (e: React.MouseEvent) => {
    const macroSub = buildMacroSubmenu('Model', [model.id]);
    openMenu(
      e,
      `${localizeDomain('Model')} · ${model.name}`,
      [
        { id: 'add-tbl', label: t.ctxCreateTable, icon: <Plus size={13} />, onClick: actions.onAddTable },
        { id: 'add-cg', label: isZh ? '新建计算组...' : 'New Calculation Group...', icon: <Layers size={13} color="#e5c07b" />, onClick: actions.onAddCalcGroup },
        { id: 'add-rel', label: t.ctxCreateRelationship, icon: <GitBranch size={13} color="#3fb950" />, onClick: () => actions.onOpenCreateRelationship() },
        { id: 'add-udf', label: t.ctxCreateUdf, icon: <FunctionSquare size={13} />, onClick: actions.onAddUdf },
        { id: 'ti-cg', label: t.ctxTimeIntelCalcGroup, icon: <Calendar size={13} color="#2ea8ff" />, onClick: () => actions.onOpenTimeIntelligence(null, 'calcgroup') },
        { id: 'sep-1', separator: true },
        ...(macroSub ? [macroSub, { id: 'sep-m', separator: true }] : []),
        { id: 'opt', label: t.ctxOpenOptimizer, icon: <Gauge size={13} />, onClick: actions.onOpenOptimizer },
        { id: 'rename-all', label: t.ctxBatchRename, icon: <Replace size={13} />, onClick: actions.onOpenBatchRename },
        { id: 'export', label: t.ctxExportMetadata, icon: <FileJson size={13} />, onClick: actions.onOpenExport },
        { id: 'sep-2', separator: true },
        { id: 'copy', label: t.ctxCopyName, icon: <Copy size={13} />, onClick: () => actions.onCopyText(model.name) },
      ],
      { id: model.id, kind: 'Model', name: model.name },
    );
  };

  const openTableMenu = (e: React.MouseEvent, table: TabularTable) => {
    if (selectedIds.length > 1 && selectedSet.has(table.id)) {
      openBatchMenu(e, selectedIds);
      return;
    }
    const macroSub = buildMacroSubmenu('Table', [table.id]);
    const isCg = !!table.calculationGroup;
    const effMode = getTableStorageMode(table, model.defaultMode);
    const storageModeSubmenu: ContextMenuItem | null =
      effMode === 'Calculated'
        ? null
        : {
            id: 'storage-mode',
            label: isZh ? `切换存储模式 (${effMode})` : `Storage Mode (${effMode})`,
            icon: <Database size={13} color="#f0883e" />,
            children: [
              { id: 'sm-import', label: isZh ? '导入缓存 (Import)' : 'Import (Cached)', disabled: effMode === 'Import', onClick: () => actions.onUpdateObject(table.id, { storageMode: 'Import' }) },
              { id: 'sm-dq', label: isZh ? '直连查询 (DirectQuery)' : 'DirectQuery (Live SQL)', disabled: effMode === 'DirectQuery', onClick: () => actions.onUpdateObject(table.id, { storageMode: 'DirectQuery' }) },
              { id: 'sm-dual', label: isZh ? '混合双模式 (Dual)' : 'Dual (Import + DQ)', disabled: effMode === 'Dual', onClick: () => actions.onUpdateObject(table.id, { storageMode: 'Dual' }) },
              { id: 'sm-dl', label: 'Direct Lake', disabled: effMode === 'DirectLake', onClick: () => actions.onUpdateObject(table.id, { storageMode: 'DirectLake' }) },
            ],
          };
    openMenu(
      e,
      `${localizeDomain(isCg ? 'CalculationGroup' : 'Table')} · ${table.name}`,
      [
        ...(isCg
          ? [{ id: 'add-ci', label: isZh ? '新建计算项...' : 'New Calculation Item...', icon: <Layers size={13} color="#e5c07b" />, onClick: () => actions.onAddCalcItem(table.name) }]
          : [
              { id: 'add-m', label: t.ctxCreateMeasure, icon: <Calculator size={13} color="#56b6ff" />, onClick: () => actions.onAddMeasure(table.name) },
              { id: 'add-c', label: t.ctxCreateColumn, icon: <Columns3 size={13} />, onClick: () => actions.onAddColumn(table.name) },
              { id: 'add-cc', label: t.ctxCreateCalcColumn, icon: <Sparkles size={13} color="#d2a8ff" />, onClick: () => actions.onAddCalcColumn(table.name) },
              { id: 'add-h', label: isZh ? '新建层次结构...' : 'New Hierarchy...', icon: <FolderTree size={13} color="#3fb950" />, onClick: () => actions.onAddHierarchy(table.name) },
              { id: 'add-p', label: isZh ? '新建分区...' : 'New Partition...', icon: <Code2 size={13} color="#7ee787" />, onClick: () => actions.onAddPartition(table.name) },
              { id: 'add-rel', label: t.ctxCreateRelationship, icon: <GitBranch size={13} color="#3fb950" />, onClick: () => actions.onOpenCreateRelationship({ fromTable: table.name }) },
            ]),
        { id: 'sep-1', separator: true },
        ...(storageModeSubmenu ? [storageModeSubmenu] : []),
        { id: 'preview', label: t.ctxPreviewTable, icon: <Play size={13} color="#3fb950" />, onClick: () => actions.onPreviewTable(table.name) },
        ...(connectedServer
          ? [
              {
                id: 'refresh-tbl',
                label: isZh ? '刷新此表 (SSAS)' : 'Refresh Table',
                icon: <RefreshCw size={13} color="#2ea8ff" />,
                children: [
                  { id: 'ref-full', label: isZh ? '完整刷新 (Full)' : 'Full Refresh', icon: <RefreshCw size={12} color="#3fb950" />, onClick: () => actions.onRefreshTable(table.name, 'Full') },
                  { id: 'ref-data', label: isZh ? '仅刷新数据 (DataOnly)' : 'Data Only', icon: <RefreshCw size={12} />, onClick: () => actions.onRefreshTable(table.name, 'DataOnly') },
                  { id: 'ref-calc', label: isZh ? '重新计算 (Calculate)' : 'Recalculate', icon: <RefreshCw size={12} />, onClick: () => actions.onRefreshTable(table.name, 'Calculate') },
                ],
              } as ContextMenuItem,
            ]
          : []),
        { id: 'script', label: t.ctxScriptAllMeasures, icon: <FileCode2 size={13} />, onClick: () => actions.onScriptTableMeasures(table.name) },
        { id: 'diagram', label: t.ctxShowInDiagram, icon: <Network size={13} />, onClick: actions.onShowDiagram },
        ...(macroSub ? [{ id: 'sep-m', separator: true }, macroSub] : []),
        { id: 'sep-2', separator: true },
        {
          id: 'hide',
          label: table.isHidden ? t.ctxUnhideObj : t.ctxHideObj,
          icon: table.isHidden ? <Eye size={13} /> : <EyeOff size={13} />,
          onClick: () => actions.onUpdateObject(table.id, { isHidden: !table.isHidden }),
        },
        { id: 'rename', label: `${t.ctxRenameObj} (F2)`, icon: <Edit3 size={13} />, onClick: () => actions.onRenameObject(table.id, table.name) },
        { id: 'copy', label: t.ctxCopyName, icon: <Copy size={13} />, onClick: () => actions.onCopyText(table.name) },
        { id: 'sep-3', separator: true },
        { id: 'del', label: t.ctxDeleteObj, icon: <Trash2 size={13} />, danger: true, onClick: () => actions.onDeleteObject(table.id) },
      ],
      { id: table.id, kind: 'Table', name: table.name, tableName: table.name },
    );
  };

  const openMeasureMenu = (e: React.MouseEvent, table: TabularTable, m: TabularMeasure) => {
    if (selectedIds.length > 1 && selectedSet.has(m.id)) {
      openBatchMenu(e, selectedIds);
      return;
    }
    const sel: SelectedItem = { id: m.id, kind: 'Measure', name: m.name, tableName: table.name };
    const macroSub = buildMacroSubmenu('Measure', [m.id]);
    openMenu(
      e,
      `${localizeDomain('Measure')} · [${m.name}]`,
      [
        { id: 'edit', label: t.ctxOpenEditor, icon: <Code2 size={13} />, onClick: () => actions.onOpenEditor(sel) },
        { id: 'ti-wiz', label: t.ctxTimeIntelWizard, icon: <Calendar size={13} color="#2ea8ff" />, onClick: () => actions.onOpenTimeIntelligence(m, 'measures') },
        { id: 'debug', label: t.ctxDebugMeasure, icon: <Bug size={13} color="#f2a365" />, onClick: () => actions.onDebugMeasure(m) },
        { id: 'fmt', label: t.ctxFormatDax, icon: <Wand2 size={13} color="#2ea8ff" />, onClick: () => actions.onFormatMeasure(m) },
        { id: 'ai', label: t.ctxAskAiOptimize, icon: <Sparkles size={13} color="#d2a8ff" />, onClick: () => actions.onAskAiOptimize(m) },
        ...(macroSub ? [{ id: 'sep-m', separator: true }, macroSub] : []),
        { id: 'sep-1', separator: true },
        { id: 'copy-ref', label: t.ctxCopyRef, icon: <Copy size={13} />, onClick: () => actions.onCopyText(`[${m.name}]`) },
        { id: 'copy-expr', label: t.ctxCopyExpr, icon: <FileCode2 size={13} />, onClick: () => actions.onCopyText(m.expression) },
        { id: 'sep-2', separator: true },
        {
          id: 'hide',
          label: m.isHidden ? t.ctxUnhideObj : t.ctxHideObj,
          icon: m.isHidden ? <Eye size={13} /> : <EyeOff size={13} />,
          onClick: () => actions.onUpdateObject(m.id, { isHidden: !m.isHidden }),
        },
        { id: 'rename', label: `${t.ctxRenameObj} (F2)`, icon: <Edit3 size={13} />, onClick: () => actions.onRenameObject(m.id, m.name) },
        { id: 'sep-3', separator: true },
        { id: 'del', label: t.ctxDeleteObj, icon: <Trash2 size={13} />, danger: true, onClick: () => actions.onDeleteObject(m.id) },
      ],
      sel,
    );
  };

  const openColumnMenu = (e: React.MouseEvent, table: TabularTable, c: TabularColumn) => {
    if (selectedIds.length > 1 && selectedSet.has(c.id)) {
      openBatchMenu(e, selectedIds);
      return;
    }
    const sel: SelectedItem = { id: c.id, kind: 'Column', name: c.name, tableName: table.name };
    const isNumeric = c.dataType === 'Int64' || c.dataType === 'Decimal' || c.dataType === 'Double';
    const macroSub = buildMacroSubmenu('Column', [c.id]);
    openMenu(
      e,
      `${localizeDomain(c.columnType === 'Calculated' ? 'CalculatedColumn' : 'Column')} · '${table.name}'[${c.name}]`,
      [
        ...(c.columnType === 'Calculated'
          ? [{ id: 'edit', label: t.ctxOpenEditor, icon: <Code2 size={13} />, onClick: () => actions.onOpenEditor(sel) }]
          : []),
        ...(isNumeric
          ? [{ id: 'sum', label: t.ctxCreateSumMeasure, icon: <Calculator size={13} color="#56b6ff" />, onClick: () => actions.onCreateSumMeasure(table.name, c) }]
          : []),
        { id: 'add-rel', label: t.ctxCreateRelationship, icon: <GitBranch size={13} color="#3fb950" />, onClick: () => actions.onOpenCreateRelationship({ fromTable: table.name, fromColumn: c.name }) },
        {
          id: 'nosum',
          label: t.ctxDisableSummarize,
          icon: <Sliders size={13} />,
          disabled: c.summarizeBy === 'None',
          onClick: () => actions.onUpdateObject(c.id, { summarizeBy: 'None' }),
        },
        {
          id: 'mdx',
          label: t.ctxToggleMdx,
          icon: <Sliders size={13} />,
          onClick: () => actions.onUpdateObject(c.id, { isAvailableInMdx: !c.isAvailableInMdx }),
        },
        ...(macroSub ? [{ id: 'sep-m', separator: true }, macroSub] : []),
        { id: 'sep-1', separator: true },
        {
          id: 'hide',
          label: c.isHidden ? t.ctxUnhideObj : t.ctxHideObj,
          icon: c.isHidden ? <Eye size={13} /> : <EyeOff size={13} />,
          onClick: () => actions.onUpdateObject(c.id, { isHidden: !c.isHidden }),
        },
        { id: 'copy-ref', label: t.ctxCopyRef, icon: <Copy size={13} />, onClick: () => actions.onCopyText(`'${table.name}'[${c.name}]`) },
        { id: 'rename', label: `${t.ctxRenameObj} (F2)`, icon: <Edit3 size={13} />, onClick: () => actions.onRenameObject(c.id, c.name) },
        { id: 'sep-2', separator: true },
        { id: 'del', label: t.ctxDeleteObj, icon: <Trash2 size={13} />, danger: true, onClick: () => actions.onDeleteObject(c.id) },
      ],
      sel,
    );
  };

  const openSimpleExprMenu = (e: React.MouseEvent, item: SelectedItem) => {
    openMenu(
      e,
      `${localizeDomain(item.kind)} · ${item.name}`,
      [
        { id: 'edit', label: t.ctxOpenEditor, icon: <Code2 size={13} />, onClick: () => actions.onOpenEditor(item) },
        { id: 'copy', label: t.ctxCopyName, icon: <Copy size={13} />, onClick: () => actions.onCopyText(item.name) },
        { id: 'rename', label: `${t.ctxRenameObj} (F2)`, icon: <Edit3 size={13} />, onClick: () => actions.onRenameObject(item.id, item.name) },
        { id: 'sep-1', separator: true },
        { id: 'del', label: t.ctxDeleteObj, icon: <Trash2 size={13} />, danger: true, onClick: () => actions.onDeleteObject(item.id) },
      ],
      item,
    );
  };

  const openRelMenu = (e: React.MouseEvent, r: TabularRelationship) => {
    const sel: SelectedItem = { id: r.id, kind: 'Relationship', name: `${r.fromTable}[${r.fromColumn}] → ${r.toTable}[${r.toColumn}]` };
    openMenu(
      e,
      `${localizeDomain('Relationship')} · ${r.fromTable} → ${r.toTable}`,
      [
        { id: 'new-rel', label: t.ctxCreateRelationship, icon: <Plus size={13} color="#3fb950" />, onClick: () => actions.onOpenCreateRelationship() },
        { id: 'sep-0', separator: true },
        {
          id: 'active',
          label: r.isActive ? t.ctxDeactivateRel : t.ctxActivateRel,
          icon: <Power size={13} />,
          onClick: () => actions.onUpdateObject(r.id, { isActive: !r.isActive }),
        },
        {
          id: 'cross',
          label: t.ctxToggleBiDir,
          icon: <ArrowLeftRight size={13} />,
          onClick: () =>
            actions.onUpdateObject(r.id, {
              crossFilteringBehavior: r.crossFilteringBehavior === 'BothDirections' ? 'OneDirection' : 'BothDirections',
            }),
        },
        { id: 'diagram', label: t.ctxShowInDiagram, icon: <Network size={13} />, onClick: actions.onShowDiagram },
        { id: 'sep-1', separator: true },
        { id: 'del', label: t.ctxDeleteObj, icon: <Trash2 size={13} />, danger: true, onClick: () => actions.onDeleteObject(r.id) },
      ],
      sel,
    );
  };

  const renderMeasureRow = (table: TabularTable, m: TabularMeasure, indent: number, showFolderBadge: boolean) => (
    <div
      key={m.id}
      className={`tree-row ${isSelected(m.id) ? 'selected' : ''} ${m.isHidden ? 'hidden-obj' : ''}`}
      style={{ paddingLeft: indent }}
      onClick={(e) => handleRowClick(e, { id: m.id, kind: 'Measure', name: m.name, tableName: table.name })}
      onContextMenu={(e) => openMeasureMenu(e, table, m)}
    >
      <Calculator size={13} color="#56b6ff" />
      <span className="tree-label">{m.name}</span>
      {showFolderBadge && m.displayFolder && <span className="tree-count">{m.displayFolder}</span>}
    </div>
  );

  const renderColumnRow = (table: TabularTable, c: TabularColumn, indent: number) => (
    <div
      key={c.id}
      className={`tree-row ${isSelected(c.id) ? 'selected' : ''} ${c.isHidden ? 'hidden-obj' : ''}`}
      style={{ paddingLeft: indent }}
      onClick={(e) => handleRowClick(e, { id: c.id, kind: 'Column', name: c.name, tableName: table.name })}
      onContextMenu={(e) => openColumnMenu(e, table, c)}
    >
      {c.isKey ? <KeyRound size={13} color="#e5c07b" /> : <Columns3 size={13} color={c.columnType === 'Calculated' ? '#d2a8ff' : '#8b949e'} />}
      <span className="tree-label">{c.name}</span>
      <span className="tree-count">{c.dataType}</span>
    </div>
  );

  const renderHierarchyRow = (table: TabularTable, h: TabularHierarchy, indent: number) => (
    <div
      key={h.id}
      className={`tree-row ${isSelected(h.id) ? 'selected' : ''} ${h.isHidden ? 'hidden-obj' : ''}`}
      style={{ paddingLeft: indent }}
      onClick={(e) => handleRowClick(e, { id: h.id, kind: 'Hierarchy', name: h.name, tableName: table.name })}
      onContextMenu={(e) =>
        openMenu(
          e,
          `${localizeDomain('Hierarchy')} · ${h.name}`,
          [
            { id: 'hide', label: h.isHidden ? t.ctxUnhideObj : t.ctxHideObj, icon: h.isHidden ? <Eye size={13} /> : <EyeOff size={13} />, onClick: () => actions.onUpdateObject(h.id, { isHidden: !h.isHidden }) },
            { id: 'rename', label: `${t.ctxRenameObj} (F2)`, icon: <Edit3 size={13} />, onClick: () => actions.onRenameObject(h.id, h.name) },
            { id: 'sep', separator: true },
            { id: 'del', label: t.ctxDeleteObj, icon: <Trash2 size={13} />, danger: true, onClick: () => actions.onDeleteObject(h.id) },
          ],
          { id: h.id, kind: 'Hierarchy', name: h.name, tableName: table.name },
        )
      }
    >
      <FolderTree size={13} color="#3fb950" />
      <span className="tree-label">{h.name}</span>
      <span className="tree-count">{h.levels.length} {t.lvlSuffix}</span>
    </div>
  );

  const renderFolderNode = (table: TabularTable, folder: FolderNode, depth: number) => {
    const fKey = `fld_${table.id}_${folder.fullPath}`;
    const isOpen = expanded[fKey] ?? true;
    const indent = 36 + depth * 14;
    const childIndent = indent + 16;
    const allIds = collectFolderItemIds(folder);
    const subArr = Array.from(folder.subfolders.values()).sort((a, b) => a.name.localeCompare(b.name));

    return (
      <div key={fKey}>
        <div
          className="tree-row"
          style={{ paddingLeft: indent }}
          onClick={() => toggle(fKey)}
          onContextMenu={(e) => {
            e.preventDefault();
            e.stopPropagation();
            if (allIds.length > 0) {
              const firstM = folder.measures[0];
              if (firstM) onSelect({ id: firstM.id, kind: 'Measure', name: firstM.name, tableName: table.name }, allIds);
              openBatchMenu(e, allIds);
            }
          }}
        >
          {isOpen ? <ChevronDown size={13} /> : <ChevronRight size={13} />}
          {isOpen ? <FolderOpen size={13} color="#e5c07b" /> : <Folder size={13} color="#e5c07b" />}
          <span className="tree-label" style={{ color: '#e6edf3' }}>{folder.name}</span>
          <span className="tree-count">{allIds.length}</span>
        </div>
        {isOpen && (
          <>
            {subArr.map((sub) => renderFolderNode(table, sub, depth + 1))}
            {folder.measures.map((m) => renderMeasureRow(table, m, childIndent, false))}
            {folder.hierarchies.map((h) => renderHierarchyRow(table, h, childIndent))}
            {folder.columns.map((c) => renderColumnRow(table, c, childIndent))}
          </>
        )}
      </div>
    );
  };

  const renderTable = (table: TabularTable) => {
    const key = `tbl_${table.id}`;
    const isOpen = expanded[key] ?? (table.name === 'Sales' || table.name === 'FactSales' || q.length > 0);
    const userCols = table.columns.filter((c) => c.columnType !== 'RowNumber' && !c.name.startsWith('RowNumber-'));
    const visibleCols = q ? userCols.filter((c) => c.name.toLowerCase().includes(q) || table.name.toLowerCase().includes(q)) : userCols;
    const visibleMeasures = q
      ? table.measures.filter((m) => m.name.toLowerCase().includes(q) || table.name.toLowerCase().includes(q) || (m.displayFolder ?? '').toLowerCase().includes(q))
      : table.measures;

    const folderTree = groupByFolders ? buildDisplayFolderTree(visibleMeasures, visibleCols, table.hierarchies) : null;
    const storageBadge = getStorageModeBadge(getTableStorageMode(table, model.defaultMode));

    return (
      <div key={table.id}>
        <div
          className={`tree-row ${isSelected(table.id) ? 'selected' : ''} ${table.isHidden ? 'hidden-obj' : ''}`}
          style={{ paddingLeft: 18 }}
          onClick={(e) => handleRowClick(e, { id: table.id, kind: 'Table', name: table.name, tableName: table.name })}
          onContextMenu={(e) => openTableMenu(e, table)}
        >
          <span onClick={(e) => { e.stopPropagation(); toggle(key); }} style={{ display: 'inline-flex' }}>
            {isOpen ? <ChevronDown size={14} /> : <ChevronRight size={14} />}
          </span>
          {table.calculationGroup ? <Layers size={14} color="#d29922" /> : <Table2 size={14} color={storageBadge ? storageBadge.color : '#2ea8ff'} />}
          <span className="tree-label">{table.name}</span>
          {storageBadge && (
            <span
              title={isZh ? storageBadge.titleZh : storageBadge.titleEn}
              style={{
                fontSize: 9.5,
                fontWeight: 700,
                padding: '0 4px',
                borderRadius: 3,
                background: storageBadge.bg,
                color: storageBadge.color,
                border: `1px solid ${storageBadge.border}`,
                lineHeight: '14px',
                flexShrink: 0,
                letterSpacing: 0.2,
              }}
            >
              {storageBadge.shortLabel}
            </span>
          )}
          <span className="tree-count">
            {isZh ? `${table.measures.length}度量 · ${userCols.length}列` : `${table.measures.length}m · ${userCols.length}c`}
          </span>
          <button
            className="btn-ghost"
            title={table.calculationGroup ? (isZh ? '新建计算项' : 'New Calculation Item') : fmt(t.addMeasureTooltip, table.name)}
            style={{ border: 'none', padding: '0 3px', cursor: 'pointer' }}
            onClick={(e) => {
              e.stopPropagation();
              if (table.calculationGroup) actions.onAddCalcItem(table.name);
              else actions.onAddMeasure(table.name);
            }}
          >
            <Plus size={12} />
          </button>
        </div>

        {isOpen && (
          <div>
            {folderTree ? (
              <>
                {folderTree.rootFolders.map((f) => renderFolderNode(table, f, 0))}
                {folderTree.rootMeasures.map((m) => renderMeasureRow(table, m, 38, false))}
                {table.calculationGroup?.calculationItems.map((ci) => (
                  <div
                    key={ci.id}
                    className={`tree-row ${isSelected(ci.id) ? 'selected' : ''}`}
                    style={{ paddingLeft: 38 }}
                    onClick={(e) => handleRowClick(e, { id: ci.id, kind: 'CalculationItem', name: ci.name, tableName: table.name })}
                    onContextMenu={(e) => openSimpleExprMenu(e, { id: ci.id, kind: 'CalculationItem', name: ci.name, tableName: table.name })}
                  >
                    <Layers size={13} color="#e5c07b" />
                    <span className="tree-label">{ci.name}</span>
                    <span className="tree-count">#{ci.ordinal}</span>
                  </div>
                ))}
                {folderTree.rootHierarchies.map((h) => renderHierarchyRow(table, h, 38))}
                {folderTree.rootColumns.map((c) => renderColumnRow(table, c, 38))}
              </>
            ) : (
              <>
                {visibleMeasures.map((m) => renderMeasureRow(table, m, 38, true))}
                {table.calculationGroup?.calculationItems.map((ci) => (
                  <div
                    key={ci.id}
                    className={`tree-row ${isSelected(ci.id) ? 'selected' : ''}`}
                    style={{ paddingLeft: 38 }}
                    onClick={(e) => handleRowClick(e, { id: ci.id, kind: 'CalculationItem', name: ci.name, tableName: table.name })}
                    onContextMenu={(e) => openSimpleExprMenu(e, { id: ci.id, kind: 'CalculationItem', name: ci.name, tableName: table.name })}
                  >
                    <Layers size={13} color="#e5c07b" />
                    <span className="tree-label">{ci.name}</span>
                    <span className="tree-count">#{ci.ordinal}</span>
                  </div>
                ))}
                {visibleCols.map((c) => renderColumnRow(table, c, 38))}
                {table.hierarchies.map((h) => renderHierarchyRow(table, h, 38))}
              </>
            )}

            {table.partitions.map((p) => (
              <div
                key={p.id}
                className={`tree-row ${isSelected(p.id) ? 'selected' : ''}`}
                style={{ paddingLeft: 38 }}
                onClick={(e) => handleRowClick(e, { id: p.id, kind: 'Partition', name: p.name, tableName: table.name })}
                onContextMenu={(e) => openSimpleExprMenu(e, { id: p.id, kind: 'Partition', name: p.name, tableName: table.name })}
              >
                <Code2 size={13} color="#7ee787" />
                <span className="tree-label">{t.partitionPrefix}: {p.name}</span>
                <span className="tree-count">{localizeDomain(p.mode)}</span>
              </div>
            ))}

            {table.calendars.map((cal) => (
              <div
                key={cal.id}
                className="tree-row"
                style={{ paddingLeft: 38 }}
                onClick={() => onSelect({ id: table.id, kind: 'Table', name: table.name, tableName: table.name }, [table.id])}
              >
                <Calendar size={13} color="#f2a365" />
                <span className="tree-label">{t.calendarPrefix}: {cal.name}</span>
                <span className="tree-count">{cal.mappings.length}</span>
              </div>
            ))}

            {!table.calculationGroup && (
              <div
                className="tree-row"
                style={{ paddingLeft: 38, color: 'var(--text-muted)', fontSize: 12 }}
                onClick={() => actions.onAddColumn(table.name)}
              >
                <Plus size={12} /> {fmt(t.addColumnTo, table.name)}
              </div>
            )}
          </div>
        )}
      </div>
    );
  };

  return (
    <aside className="left-sidebar" style={{ width }}>
      <div className="panel-header">
        <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
          {t.tomExplorer}
          {selectedIds.length > 1 && (
            <span
              style={{
                fontSize: 10.5,
                padding: '1px 6px',
                borderRadius: 10,
                background: 'rgba(46, 168, 255, 0.2)',
                color: '#79c0ff',
                cursor: 'pointer',
              }}
              title={isZh ? '点击取消多选' : 'Clear multi-selection'}
              onClick={() => { if (selected) onSelect(selected, [selected.id]); }}
            >
              {isZh ? `已选 ${selectedIds.length}` : `${selectedIds.length} sel`} ×
            </span>
          )}
        </span>
        <button className="btn" style={{ height: 24, padding: '0 7px', fontSize: 12 }} onClick={actions.onAddTable}>
          <Plus size={13} /> {t.addTable}
        </button>
      </div>

      <div style={{ padding: '7px 8px', borderBottom: '1px solid var(--border)', display: 'flex', alignItems: 'center', gap: 5 }}>
        <Search size={13} color="var(--text-muted)" style={{ flexShrink: 0 }} />
        <input
          className="input"
          style={{ width: '100%', padding: '3px 7px', height: 25, fontSize: 12 }}
          placeholder={t.filterPlaceholder}
          value={filter}
          onChange={(e) => setFilter(e.target.value)}
        />
        <button
          className={`btn ${groupByFolders ? 'btn-primary' : ''}`}
          style={{ height: 25, padding: '0 6px', flexShrink: 0 }}
          title={isZh ? '按显示文件夹 (DisplayFolder) 分组展示' : 'Toggle Display Folder grouping'}
          onClick={() => setGroupByFolders((v) => !v)}
        >
          <Folder size={12} />
        </button>
      </div>

      <div className="panel-scroll">
        {/* Model root */}
        <div
          className={`tree-row ${isSelected(model.id) ? 'selected' : ''}`}
          onClick={() => onSelect({ id: model.id, kind: 'Model', name: model.name }, [model.id])}
          onContextMenu={openModelMenu}
        >
          <Database size={14} color="#2ea8ff" />
          <span className="tree-label" style={{ fontWeight: 600 }}>{model.name}</span>
          <span className="tree-count">{isZh ? `兼容 ${model.compatibilityLevel}` : `CL ${model.compatibilityLevel}`}</span>
        </div>

        {/* Tables */}
        <div
          className="tree-row"
          onClick={() => toggle('sec_tables')}
          onContextMenu={(e) =>
            openMenu(e, t.secTables, [
              { id: 'new-tbl', label: t.ctxCreateTable, icon: <Plus size={13} />, onClick: actions.onAddTable },
              { id: 'new-cg', label: isZh ? '新建计算组...' : 'New Calculation Group...', icon: <Layers size={13} color="#e5c07b" />, onClick: actions.onAddCalcGroup },
            ])
          }
        >
          {expanded.sec_tables ? <ChevronDown size={14} /> : <ChevronRight size={14} />}
          <Table2 size={14} color="var(--text-secondary)" />
          <span className="tree-label" style={{ fontWeight: 600 }}>{t.secTables}</span>
          <span className="tree-count">{filteredTables.length}</span>
        </div>
        {expanded.sec_tables && filteredTables.map(renderTable)}

        {/* Relationships */}
        <div
          className="tree-row"
          onClick={() => toggle('sec_rels')}
          onContextMenu={(e) =>
            openMenu(e, t.secRelationships, [
              { id: 'new-rel', label: t.ctxCreateRelationship, icon: <Plus size={13} color="#3fb950" />, onClick: () => actions.onOpenCreateRelationship() },
              { id: 'diag', label: t.ctxShowInDiagram, icon: <Network size={13} />, onClick: actions.onShowDiagram },
            ])
          }
        >
          {expanded.sec_rels ? <ChevronDown size={14} /> : <ChevronRight size={14} />}
          <GitBranch size={14} color="var(--text-secondary)" />
          <span className="tree-label" style={{ fontWeight: 600 }}>{t.secRelationships}</span>
          <span className="tree-count">{model.relationships.length}</span>
          <button
            className="btn-ghost"
            title={t.ctxCreateRelationship}
            style={{ border: 'none', padding: '0 3px', cursor: 'pointer' }}
            onClick={(e) => { e.stopPropagation(); actions.onOpenCreateRelationship(); }}
          >
            <Plus size={12} />
          </button>
        </div>
        {expanded.sec_rels &&
          model.relationships.map((r) => (
            <div
              key={r.id}
              className={`tree-row ${isSelected(r.id) ? 'selected' : ''}`}
              style={{ paddingLeft: 24, opacity: r.isActive ? 1 : 0.6 }}
              onClick={() => onSelect({ id: r.id, kind: 'Relationship', name: `${r.fromTable}[${r.fromColumn}] → ${r.toTable}[${r.toColumn}]` }, [r.id])}
              onContextMenu={(e) => openRelMenu(e, r)}
            >
              <GitBranch size={13} color={r.isActive ? '#3fb950' : '#8b949e'} />
              <span className="tree-label">{r.fromTable}[{r.fromColumn}] → {r.toTable}[{r.toColumn}]</span>
            </div>
          ))}

        {/* DAX Functions (UDFs) */}
        <div
          className="tree-row"
          onClick={() => toggle('sec_funcs')}
          onContextMenu={(e) => openMenu(e, t.secFunctions, [{ id: 'new-udf', label: t.ctxCreateUdf, icon: <Plus size={13} />, onClick: actions.onAddUdf }])}
        >
          {expanded.sec_funcs ? <ChevronDown size={14} /> : <ChevronRight size={14} />}
          <FunctionSquare size={14} color="var(--text-secondary)" />
          <span className="tree-label" style={{ fontWeight: 600 }}>{t.secFunctions}</span>
          <span className="tree-count">{model.functions.length}</span>
          <button
            className="btn-ghost"
            title={t.ctxCreateUdf}
            style={{ border: 'none', padding: '0 3px', cursor: 'pointer' }}
            onClick={(e) => { e.stopPropagation(); actions.onAddUdf(); }}
          >
            <Plus size={12} />
          </button>
        </div>
        {expanded.sec_funcs &&
          model.functions.map((f) => (
            <div
              key={f.id}
              className={`tree-row ${isSelected(f.id) ? 'selected' : ''}`}
              style={{ paddingLeft: 24 }}
              onClick={() => onSelect({ id: f.id, kind: 'Function', name: f.name }, [f.id])}
              onContextMenu={(e) => openSimpleExprMenu(e, { id: f.id, kind: 'Function', name: f.name })}
            >
              <FunctionSquare size={13} color="#d2a8ff" />
              <span className="tree-label">{f.name}</span>
            </div>
          ))}

        {/* Shared Expressions (M) */}
        <div
          className="tree-row"
          onClick={() => toggle('sec_expr')}
          onContextMenu={(e) =>
            openMenu(e, t.secExpressions, [
              { id: 'new-expr', label: isZh ? '新建共享表达式 (M)...' : 'New Shared Expression (M)...', icon: <Plus size={13} color="#7ee787" />, onClick: actions.onAddNamedExpression },
            ])
          }
        >
          {expanded.sec_expr ? <ChevronDown size={14} /> : <ChevronRight size={14} />}
          <Code2 size={14} color="var(--text-secondary)" />
          <span className="tree-label" style={{ fontWeight: 600 }}>{t.secExpressions}</span>
          <span className="tree-count">{model.expressions.length}</span>
          <button
            className="btn-ghost"
            title={isZh ? '新建共享表达式 (M)' : 'New Shared Expression'}
            style={{ border: 'none', padding: '0 3px', cursor: 'pointer' }}
            onClick={(e) => { e.stopPropagation(); actions.onAddNamedExpression(); }}
          >
            <Plus size={12} />
          </button>
        </div>
        {expanded.sec_expr &&
          model.expressions.map((ex) => (
            <div
              key={ex.id}
              className={`tree-row ${isSelected(ex.id) ? 'selected' : ''}`}
              style={{ paddingLeft: 24 }}
              onClick={() => onSelect({ id: ex.id, kind: 'NamedExpression', name: ex.name }, [ex.id])}
              onContextMenu={(e) => openSimpleExprMenu(e, { id: ex.id, kind: 'NamedExpression', name: ex.name })}
            >
              <Code2 size={13} color="#7ee787" />
              <span className="tree-label">{ex.name}</span>
            </div>
          ))}

        {/* Data Sources */}
        <div
          className="tree-row"
          onClick={() => toggle('sec_ds')}
          onContextMenu={(e) =>
            openMenu(e, t.secDataSources, [
              { id: 'add-ds', label: t.ctxCreateDataSource, icon: <Plus size={13} color="#2ea8ff" />, onClick: actions.onAddDataSource },
            ])
          }
        >
          {expanded.sec_ds ? <ChevronDown size={14} /> : <ChevronRight size={14} />}
          <Database size={14} color="var(--text-secondary)" />
          <span className="tree-label" style={{ fontWeight: 600 }}>{t.secDataSources}</span>
          <span className="tree-count">{model.dataSources.length}</span>
          <button
            className="btn-ghost"
            title={t.ctxCreateDataSource}
            style={{ border: 'none', padding: '0 3px', cursor: 'pointer' }}
            onClick={(e) => { e.stopPropagation(); actions.onAddDataSource(); }}
          >
            <Plus size={12} />
          </button>
        </div>
        {expanded.sec_ds &&
          model.dataSources.map((ds) => (
            <div
              key={ds.id}
              className={`tree-row ${isSelected(ds.id) ? 'selected' : ''}`}
              style={{ paddingLeft: 24 }}
              onClick={() => onSelect({ id: ds.id, kind: 'DataSource', name: ds.name }, [ds.id])}
              onContextMenu={(e) =>
                openMenu(
                  e,
                  `${localizeDomain('DataSource')} · ${ds.name}`,
                  [
                    { id: 'ds-import', label: t.ctxImportTablesViews, icon: <Download size={13} color="#3fb950" />, onClick: () => actions.onImportFromDataSource(ds) },
                    { id: 'ds-test', label: t.ctxTestDataSource, icon: <Plug size={13} color="#2ea8ff" />, onClick: () => actions.onTestDataSource(ds) },
                    { id: 'sep-ds1', separator: true },
                    ...(ds.connectionString
                      ? [{ id: 'ds-copy', label: t.ctxCopyConnStr, icon: <Copy size={13} />, onClick: () => actions.onCopyText(ds.connectionString!) }]
                      : []),
                    { id: 'ds-ren', label: `${t.ctxRenameObj} (F2)`, icon: <Edit3 size={13} />, onClick: () => actions.onRenameObject(ds.id, ds.name) },
                    { id: 'sep-ds2', separator: true },
                    { id: 'ds-del', label: t.ctxDeleteObj, icon: <Trash2 size={13} />, danger: true, onClick: () => actions.onDeleteObject(ds.id) },
                  ],
                  { id: ds.id, kind: 'DataSource', name: ds.name },
                )
              }
            >
              <Database size={13} color="#f2a365" />
              <span className="tree-label">{ds.name}</span>
            </div>
          ))}

        {/* Roles */}
        <div
          className="tree-row"
          onClick={() => toggle('sec_roles')}
          onContextMenu={(e) => openMenu(e, t.secRoles, [{ id: 'roles', label: t.ctxManageRoles, icon: <Shield size={13} />, onClick: actions.onManageRoles }])}
        >
          {expanded.sec_roles ? <ChevronDown size={14} /> : <ChevronRight size={14} />}
          <Shield size={14} color="var(--text-secondary)" />
          <span className="tree-label" style={{ fontWeight: 600 }}>{t.secRoles}</span>
          <span className="tree-count">{model.roles.length}</span>
        </div>
        {expanded.sec_roles &&
          model.roles.map((role) => (
            <div
              key={role.id}
              className={`tree-row ${isSelected(role.id) ? 'selected' : ''}`}
              style={{ paddingLeft: 24 }}
              onClick={() => onSelect({ id: role.id, kind: 'Role', name: role.name }, [role.id])}
              onContextMenu={(e) =>
                openMenu(
                  e,
                  `${localizeDomain('Role')} · ${role.name}`,
                  [
                    { id: 'manage', label: t.ctxManageRoles, icon: <Shield size={13} />, onClick: actions.onManageRoles },
                    { id: 'rename', label: `${t.ctxRenameObj} (F2)`, icon: <Edit3 size={13} />, onClick: () => actions.onRenameObject(role.id, role.name) },
                    { id: 'del', label: t.ctxDeleteObj, icon: <Trash2 size={13} />, danger: true, onClick: () => actions.onDeleteObject(role.id) },
                  ],
                  { id: role.id, kind: 'Role', name: role.name },
                )
              }
            >
              <Shield size={13} color="#f85149" />
              <span className="tree-label">{role.name}</span>
            </div>
          ))}

        {/* Perspectives */}
        <div
          className="tree-row"
          onClick={() => toggle('sec_persp')}
          onContextMenu={(e) => openMenu(e, t.secPerspectives, [{ id: 'persp', label: t.ctxManagePerspectives, icon: <Eye size={13} />, onClick: actions.onManagePerspectives }])}
        >
          {expanded.sec_persp ? <ChevronDown size={14} /> : <ChevronRight size={14} />}
          <Eye size={14} color="var(--text-secondary)" />
          <span className="tree-label" style={{ fontWeight: 600 }}>{t.secPerspectives}</span>
          <span className="tree-count">{model.perspectives.length}</span>
        </div>
        {expanded.sec_persp &&
          model.perspectives.map((p) => (
            <div
              key={p.id}
              className={`tree-row ${isSelected(p.id) ? 'selected' : ''}`}
              style={{ paddingLeft: 24 }}
              onClick={() => onSelect({ id: p.id, kind: 'Perspective', name: p.name }, [p.id])}
              onContextMenu={(e) =>
                openMenu(
                  e,
                  `${localizeDomain('Perspective')} · ${p.name}`,
                  [
                    { id: 'manage', label: t.ctxManagePerspectives, icon: <Eye size={13} />, onClick: actions.onManagePerspectives },
                    { id: 'del', label: t.ctxDeleteObj, icon: <Trash2 size={13} />, danger: true, onClick: () => actions.onDeleteObject(p.id) },
                  ],
                  { id: p.id, kind: 'Perspective', name: p.name },
                )
              }
            >
              <Eye size={13} color="#2ea8ff" />
              <span className="tree-label">{p.name}</span>
            </div>
          ))}

        {/* Translations */}
        <div
          className="tree-row"
          onClick={() => toggle('sec_cult')}
          onContextMenu={(e) => openMenu(e, t.secTranslations, [{ id: 'tr', label: t.ctxManagePerspectives, icon: <Globe size={13} />, onClick: actions.onManagePerspectives }])}
        >
          {expanded.sec_cult ? <ChevronDown size={14} /> : <ChevronRight size={14} />}
          <Globe size={14} color="var(--text-secondary)" />
          <span className="tree-label" style={{ fontWeight: 600 }}>{t.secTranslations}</span>
          <span className="tree-count">{model.cultures.length}</span>
        </div>
        {expanded.sec_cult &&
          model.cultures.map((c) => (
            <div
              key={c.id}
              className={`tree-row ${isSelected(c.id) ? 'selected' : ''}`}
              style={{ paddingLeft: 24 }}
              onClick={() => onSelect({ id: c.id, kind: 'Culture', name: c.name }, [c.id])}
            >
              <Globe size={13} color="#3fb950" />
              <span className="tree-label">{c.name}</span>
            </div>
          ))}
      </div>

      <ContextMenu menu={ctxMenu} onClose={() => setCtxMenu(null)} />
    </aside>
  );
};
