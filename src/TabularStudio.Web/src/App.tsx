import React, { useCallback, useEffect, useState } from 'react';
import {
  Code2,
  Network,
  TerminalSquare,
  Play,
  FileCode2,
  Eye,
  Package,
  Undo2,
  Redo2,
  FolderOpen,
  Save,
  Server,
  FileJson,
  Sparkles,
  Bot,
  Plug,
  Bug,
  TableProperties,
  Gauge,
  Wrench,
  Replace,
  Languages,
  HelpCircle,
  FilePlus2,
  Rocket,
  ArrowUpCircle,
} from 'lucide-react';
import { api, type AppUpdateStatus } from './api/client';
import { useI18n } from './i18n/I18nContext';
import type { HelpJumpTarget } from './i18n/helpDocs';
import { setDaxCompletionItems, setDaxModelCompatibilityLevel } from './monaco/daxLanguage';
import { TomExplorer, type TomContextActions } from './components/TomExplorer';
import { DiagramView } from './components/DiagramView';
import { ExpressionWorkspace } from './components/ExpressionWorkspace';
import { ScriptingWorkspace } from './components/ScriptingWorkspace';
import { DebuggerWorkspace } from './components/DebuggerWorkspace';
import { PivotGridWorkspace } from './components/PivotGridWorkspace';
import { OperationsStudioWorkspace, OptimizerWorkspace } from './components/OptimizerAndOperationsWorkspace';
import {
  DaxBatchScriptWorkspace,
  DaxQueryWorkspace,
  EcosystemWorkspace,
  PerspectivesTranslationsWorkspace,
} from './components/AdvancedWorkspaces';
import { BottomDock } from './components/BottomDock';
import { RightDock, type RightTab } from './components/RightDock';
import { BatchRenameModal, ConnectModal, CreateRelationshipModal, DeployModal, ExportModal, FileModal, NewModelModal, ServerVersionConflictModal } from './components/Modals';
import { ObjectCreationModal, type ObjectModalSpec } from './components/ObjectCreationModals';
import { HelpModal } from './components/HelpModal';
import { TimeIntelligenceModal } from './components/TimeIntelligenceModal';
import { UpdateModal } from './components/UpdateModal';
import { parseDataSourceConnection } from './components/PropertiesInspector';
import type { MacroDefinition, SelectedItem, ServerVersionCheck, TabularColumn, TabularDataSource, TabularMeasure, WorkspaceResponse } from './types/tabular';

type CenterTab = 'editor' | 'diagram' | 'debugger' | 'pivot' | 'scripting' | 'optimizer' | 'query' | 'daxscript' | 'perspectives' | 'ecosystem' | 'operations';

function readStoredSize(key: string, fallback: number, min: number, max: number): number {
  try {
    const raw = localStorage.getItem(key);
    if (raw) {
      const n = Number(raw);
      if (Number.isFinite(n)) return Math.max(min, Math.min(max, n));
    }
  } catch { /* ignore */ }
  return fallback;
}

export const App: React.FC = () => {
  const { locale, toggleLocale, t, fmt, localizeDomain, localizeMacro } = useI18n();
  const [workspace, setWorkspace] = useState<WorkspaceResponse | null>(null);
  const [selected, setSelected] = useState<SelectedItem | null>(null);
  const [selectedIds, setSelectedIds] = useState<string[]>([]);
  const [centerTab, setCenterTab] = useState<CenterTab>('editor');
  const [rightTab, setRightTab] = useState<RightTab>('properties');
  const [modal, setModal] = useState<'new' | 'connect' | 'connect-import' | 'deploy' | 'open' | 'save' | 'export' | 'rename' | 'help' | 'time-intel' | 'create-rel' | 'update' | null>(null);
  const [updateStatus, setUpdateStatus] = useState<AppUpdateStatus | null>(null);
  const [objectModal, setObjectModal] = useState<ObjectModalSpec | null>(null);
  const [pendingPreviewTable, setPendingPreviewTable] = useState<string | null>(null);
  const [syncingServer, setSyncingServer] = useState(false);
  const [versionConflict, setVersionConflict] = useState<ServerVersionCheck | null>(null);
  const [isMaximized, setIsMaximized] = useState(false);

  const isDesktop =
    typeof window !== 'undefined' &&
    Boolean((window as unknown as { __TABULARSTUDIO_DESKTOP__?: boolean }).__TABULARSTUDIO_DESKTOP__);

  const sendDesktopMsg = useCallback((cmd: string) => {
    try {
      const wv = (window as unknown as { chrome?: { webview?: { postMessage: (msg: string) => void } } }).chrome?.webview;
      wv?.postMessage(cmd);
    } catch { /* ignore in browser */ }
  }, []);

  useEffect(() => {
    if (!isDesktop) return;
    const wv = (window as unknown as {
      chrome?: {
        webview?: {
          addEventListener: (ev: string, fn: (e: { data: unknown }) => void) => void;
          removeEventListener: (ev: string, fn: (e: { data: unknown }) => void) => void;
          postMessage: (msg: string) => void;
        };
      };
    }).chrome?.webview;
    if (!wv) return;
    const onMsg = (e: { data: unknown }) => {
      const d = e.data as { type?: string; maximized?: boolean } | null;
      if (d && d.type === 'window-state') setIsMaximized(Boolean(d.maximized));
    };
    wv.addEventListener('message', onMsg);
    wv.postMessage('window:query-state');
    return () => wv.removeEventListener('message', onMsg);
  }, [isDesktop]);
  const [tiTarget, setTiTarget] = useState<{ measure?: TabularMeasure | null; mode: 'measures' | 'calcgroup' }>({ mode: 'measures' });
  const [connectPrefill, setConnectPrefill] = useState<{ providerId?: string; settings?: Record<string, string>; dataSourceName?: string; autoBrowse?: boolean } | null>(null);
  const [relPrefill, setRelPrefill] = useState<{ fromTable?: string; fromColumn?: string; toTable?: string; toColumn?: string } | null>(null);
  const [macros, setMacros] = useState<MacroDefinition[]>([]);
  const [toast, setToast] = useState<string | null>(null);
  const [aiRefreshTick, setAiRefreshTick] = useState(0);
  const [leftWidth, setLeftWidth] = useState<number>(() => readStoredSize('tabularstudio.leftWidth', 236, 180, 520));
  const [rightWidth, setRightWidth] = useState<number>(() => readStoredSize('tabularstudio.rightWidth', 292, 240, 620));
  const [bottomHeight, setBottomHeight] = useState<number>(() => readStoredSize('tabularstudio.bottomHeight', 230, 110, 520));
  const [resizing, setResizing] = useState<'left' | 'right' | 'bottom' | null>(null);

  const startResize = useCallback(
    (which: 'left' | 'right' | 'bottom', e: React.MouseEvent) => {
      e.preventDefault();
      const startX = e.clientX;
      const startY = e.clientY;
      const startLeft = leftWidth;
      const startRight = rightWidth;
      const startBottom = bottomHeight;
      setResizing(which);

      const onMove = (ev: MouseEvent) => {
        if (which === 'left') {
          const next = Math.max(180, Math.min(520, startLeft + (ev.clientX - startX)));
          setLeftWidth(next);
          try { localStorage.setItem('tabularstudio.leftWidth', String(Math.round(next))); } catch { /* ignore */ }
        } else if (which === 'right') {
          const next = Math.max(240, Math.min(620, startRight - (ev.clientX - startX)));
          setRightWidth(next);
          try { localStorage.setItem('tabularstudio.rightWidth', String(Math.round(next))); } catch { /* ignore */ }
        } else {
          const next = Math.max(110, Math.min(520, startBottom - (ev.clientY - startY)));
          setBottomHeight(next);
          try { localStorage.setItem('tabularstudio.bottomHeight', String(Math.round(next))); } catch { /* ignore */ }
        }
      };

      const onUp = () => {
        setResizing(null);
        window.removeEventListener('mousemove', onMove);
        window.removeEventListener('mouseup', onUp);
      };

      window.addEventListener('mousemove', onMove);
      window.addEventListener('mouseup', onUp);
    },
    [leftWidth, rightWidth, bottomHeight],
  );

  const showToast = useCallback((msg: string) => {
    setToast(msg);
    setTimeout(() => setToast((cur) => (cur === msg ? null : cur)), 3200);
  }, []);

  const refreshModel = useCallback(async () => {
    const ws = await api.getModel();
    setWorkspace(ws);
    setDaxModelCompatibilityLevel(ws.model.compatibilityLevel);
    try {
      const [items, macroList] = await Promise.all([api.getDaxCompletions(), api.listMacros()]);
      setDaxCompletionItems(items);
      setMacros(macroList);
    } catch { /* ignore */ }
    setSelected((prev) => {
      if (prev) return prev;
      const margin = ws.model.tables.flatMap((t) => t.measures).find((m) => m.name === 'Margin %')
        ?? ws.model.tables.flatMap((t) => t.measures)[0];
      return margin ? { id: margin.id, kind: 'Measure', name: margin.name, tableName: margin.tableName } : { id: ws.model.id, kind: 'Model', name: ws.model.name };
    });
  }, []);

  useEffect(() => {
    refreshModel();
  }, [refreshModel]);

  // Silent startup update check against GitHub Releases (respects user toggle, never noisy offline)
  useEffect(() => {
    let cancelled = false;
    api.getUpdateStatus().then((st) => {
      if (!cancelled) setUpdateStatus(st);
    }).catch(() => {});

    let shouldAutoCheck = true;
    let includePre = false;
    try {
      shouldAutoCheck = localStorage.getItem('tabularstudio.autoCheckUpdates') !== 'false';
      includePre = localStorage.getItem('tabularstudio.includePrerelease') === 'true';
    } catch { /* ignore */ }

    if (!shouldAutoCheck) return () => { cancelled = true; };

    const timer = window.setTimeout(() => {
      api.checkForUpdates(includePre).then((st) => {
        if (cancelled) return;
        setUpdateStatus(st);
        if (st.updateAvailable && st.latestVersion) {
          showToast(
            locale === 'zh-CN'
              ? `发现新版本 v${st.latestVersion}，点击右上角更新按钮可自动更新`
              : `New version v${st.latestVersion} available — click Update in the top bar`,
          );
        }
      }).catch(() => {});
    }, 2500);

    return () => {
      cancelled = true;
      window.clearTimeout(timer);
    };
  }, []);

  // Keep DAX IntelliSense completions & Monaco compatibility level synced immediately when CL changes
  useEffect(() => {
    if (!workspace?.model) return;
    setDaxModelCompatibilityLevel(workspace.model.compatibilityLevel);
    api.getDaxCompletions().then(setDaxCompletionItems).catch(() => {});
  }, [workspace?.model.compatibilityLevel, workspace?.model.id]);

  // Lightweight auto-sync when external MCP agents modify the live model
  useEffect(() => {
    if (!workspace) return;
    const currentVersion = workspace.version;
    const timer = window.setInterval(async () => {
      if (document.hidden) return;
      try {
        const v = await api.getModelVersion();
        if (v.version !== currentVersion) {
          await refreshModel();
          setAiRefreshTick((n) => n + 1);
          showToast(
            locale === 'zh-CN'
              ? `✓ 模型已由外部 Agent / MCP 同步更新 (${v.tableCount} 表 · ${v.measureCount} 度量值 · ${v.relationshipCount} 关系)`
              : `✓ Workspace synced from external MCP Agent (${v.tableCount} tables · ${v.measureCount} measures · ${v.relationshipCount} rels)`,
          );
        }
      } catch { /* ignore transient poll errors */ }
    }, 2500);
    return () => window.clearInterval(timer);
  }, [workspace?.version, refreshModel, showToast, locale]);

  const handleSaveMetadataToServer = useCallback(async (force = false) => {
    if (!workspace?.connectedServer || syncingServer) return;
    setSyncingServer(true);
    try {
      const res = await api.saveMetadataToServer(force);
      if (res.requiresConfirmation && res.versionCheck) {
        setVersionConflict(res.versionCheck);
        return;
      }
      if (res.success) {
        setVersionConflict(null);
        await refreshModel();
        showToast(
          locale === 'zh-CN'
            ? `✓ 已保存到服务器模型 ${workspace.model.databaseName}（已加载数据已保留）`
            : `✓ ${res.message}`,
        );
      } else {
        showToast(`✗ ${res.message}`);
      }
    } catch (e) {
      showToast(`✗ ${e instanceof Error ? e.message : String(e)}`);
    } finally {
      setSyncingServer(false);
    }
  }, [workspace?.connectedServer, workspace?.model.databaseName, syncingServer, refreshModel, showToast, locale]);

  // Smart Save (TE3-style): live SSAS model -> save directly to server; local file -> save in place; unsaved -> Save As dialog
  const handleSmartSave = useCallback(async () => {
    if (!workspace || syncingServer) return;
    if (workspace.connectedServer) {
      await handleSaveMetadataToServer(false);
      return;
    }
    const existingPath = workspace.model.sourcePath?.trim();
    if (existingPath) {
      setSyncingServer(true);
      try {
        const res = await api.savePath(existingPath, workspace.model.saveFormat || 'Tmdl');
        await refreshModel();
        showToast(fmt(t.savedModelMsg, res.format, res.path));
      } catch (e) {
        showToast(`✗ ${e instanceof Error ? e.message : String(e)}`);
      } finally {
        setSyncingServer(false);
      }
      return;
    }
    setModal('save');
  }, [workspace, syncingServer, handleSaveMetadataToServer, refreshModel, showToast, fmt, t.savedModelMsg]);

  // Global Ctrl+Z / Ctrl+Y Undo/Redo, F1 Help, F2 Rename, and Ctrl+S Live Metadata Save
  useEffect(() => {
    const onKey = async (e: KeyboardEvent) => {
      if (e.key === 'F1') {
        e.preventDefault();
        setModal((cur) => (cur === 'help' ? null : 'help'));
        return;
      }
      const inEditable =
        document.activeElement?.tagName === 'TEXTAREA' ||
        document.activeElement?.tagName === 'INPUT' ||
        (document.activeElement as HTMLElement | null)?.closest('.monaco-editor') !== null;

      if (e.key === 'F2' && !inEditable && selected && selected.kind !== 'Relationship' && workspace) {
        e.preventDefault();
        setObjectModal({ kind: 'rename', objectId: selected.id, currentName: selected.name });
        return;
      }
      if ((e.ctrlKey || e.metaKey) && e.shiftKey && e.key.toLowerCase() === 's' && !inEditable) {
        e.preventDefault();
        setModal('save');
        return;
      }
      if ((e.ctrlKey || e.metaKey) && !e.shiftKey && e.key.toLowerCase() === 's' && !inEditable) {
        e.preventDefault();
        void handleSmartSave();
        return;
      }
      if ((e.ctrlKey || e.metaKey) && !e.shiftKey && e.key.toLowerCase() === 'z' && !inEditable) {
        if (workspace?.canUndo) {
          e.preventDefault();
          const ws = await api.undo();
          setWorkspace(ws);
          showToast(t.toastUndid);
        }
      } else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'y' && !inEditable) {
        if (workspace?.canRedo) {
          e.preventDefault();
          const ws = await api.redo();
          setWorkspace(ws);
          showToast(t.toastRedid);
        }
      }
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [workspace?.canUndo, workspace?.canRedo, selected, handleSmartSave, showToast, t.toastUndid, t.toastRedid]);

  const handleSelectObjectById = useCallback((id: string) => {
    if (!workspace) return;
    const m = workspace.model;
    if (m.id === id) { setSelected({ id, kind: 'Model', name: m.name }); return; }
    for (const t of m.tables) {
      if (t.id === id) { setSelected({ id, kind: 'Table', name: t.name, tableName: t.name }); return; }
      const col = t.columns.find((c) => c.id === id);
      if (col) { setSelected({ id, kind: 'Column', name: col.name, tableName: t.name }); return; }
      const ms = t.measures.find((x) => x.id === id);
      if (ms) { setSelected({ id, kind: 'Measure', name: ms.name, tableName: t.name }); setCenterTab('editor'); return; }
      const part = t.partitions.find((p) => p.id === id);
      if (part) { setSelected({ id, kind: 'Partition', name: part.name, tableName: t.name }); setCenterTab('editor'); return; }
    }
    const rel = m.relationships.find((r) => r.id === id);
    if (rel) { setSelected({ id, kind: 'Relationship', name: `${rel.fromTable} → ${rel.toTable}` }); return; }
    const fn = m.functions.find((f) => f.id === id);
    if (fn) { setSelected({ id, kind: 'Function', name: fn.name }); setCenterTab('editor'); }
  }, [workspace]);

  if (!workspace) {
    return (
      <div className="ide-shell" style={{ alignItems: 'center', justifyContent: 'center', color: 'var(--text-secondary)' }}>
        {t.initializing}
      </div>
    );
  }

  const { model } = workspace;

  const handleAddTable = () => setObjectModal({ kind: 'table' });
  const handleAddMeasure = (tableName: string) => setObjectModal({ kind: 'measure', tableName });
  const handleAddColumn = (tableName: string) => setObjectModal({ kind: 'column', tableName, isCalculated: false });
  const handleAddCalcColumn = (tableName: string) => setObjectModal({ kind: 'column', tableName, isCalculated: true });
  const handleAddUdf = () => setObjectModal({ kind: 'udf' });

  const handleCreateRelationship = async (fromTable: string, fromColumn: string, toTable: string, toColumn: string) => {
    try {
      const res = await api.addRelationship(fromTable, fromColumn, toTable, toColumn);
      await refreshModel();
      const sel: SelectedItem = { id: res.created.id, kind: 'Relationship', name: `${fromTable}[${fromColumn}] → ${toTable}[${toColumn}]` };
      setSelected(sel);
      setSelectedIds([sel.id]);
      showToast(fmt(t.toastCreatedRel, fromTable, fromColumn, toTable, toColumn));
    } catch (e) {
      showToast(`✗ ${e instanceof Error ? e.message : String(e)}`);
    }
  };

  const handleUpdateObject = async (id: string, updates: Record<string, unknown>) => {
    const ws = await api.updateObject(id, updates);
    setWorkspace(ws);
    showToast(t.toastPropUpdated);
  };

  const handleBatchUpdateObjects = async (ids: string[], updates: Record<string, unknown>) => {
    const res = await api.batchUpdateObjects(ids, updates);
    setWorkspace(res.workspace);
    showToast(locale === 'zh-CN' ? `已批量更新 ${res.updatedCount} 个对象` : `Batch updated ${res.updatedCount} object(s)`);
  };

  const handleDeleteObject = async (id: string) => {
    const ws = await api.deleteObject(id);
    setWorkspace(ws);
    setSelected({ id: ws.model.id, kind: 'Model', name: ws.model.name });
    setSelectedIds([ws.model.id]);
    showToast(t.toastDeleted);
  };

  const handleBatchDeleteObjects = async (ids: string[]) => {
    let lastWs: WorkspaceResponse | null = null;
    for (const id of ids) {
      lastWs = await api.deleteObject(id);
    }
    if (lastWs) {
      setWorkspace(lastWs);
      setSelected({ id: lastWs.model.id, kind: 'Model', name: lastWs.model.name });
      setSelectedIds([lastWs.model.id]);
      showToast(locale === 'zh-CN' ? `已批量删除 ${ids.length} 个对象` : `Deleted ${ids.length} object(s)`);
    }
  };

  const handleCreateSumMeasure = async (tableName: string, col: TabularColumn) => {
    const mName = locale === 'zh-CN' ? `${col.name} 合计` : `Sum of ${col.name}`;
    const res = await api.addMeasure(tableName, mName, `SUM('${tableName}'[${col.name}])`, 'Auto Measures', col.formatString ?? '#,0.00');
    await refreshModel();
    handleSelectObjectById(res.created.id);
    setCenterTab('editor');
    showToast(fmt(t.toastSumCreated, col.name, mName));
  };

  const handleFormatMeasure = async (m: TabularMeasure) => {
    const { formatted } = await api.formatDax(m.expression);
    const ws = await api.updateObject(m.id, { expression: formatted });
    setWorkspace(ws);
    showToast(fmt(t.toastFormatted, `[${m.name}]`));
  };

  const handleDebugMeasure = (m: TabularMeasure) => {
    setSelected({ id: m.id, kind: 'Measure', name: m.name, tableName: m.tableName });
    setCenterTab('debugger');
  };

  const handleAskAiOptimize = async (m: TabularMeasure) => {
    setSelected({ id: m.id, kind: 'Measure', name: m.name, tableName: m.tableName });
    setRightTab('ai');
    const promptText = locale === 'zh-CN'
      ? `请帮我做 DAX 性能优化分析（重点检查度量值 [${m.name}]）`
      : `Run DAX performance optimization analysis focusing on measure [${m.name}]`;
    try {
      await api.sendAiChat(promptText, 'dax-authoring', locale);
      setAiRefreshTick((n) => n + 1);
      showToast(locale === 'zh-CN' ? `已向 AI 助手发送 [${m.name}] 优化分析请求` : `Sent [${m.name}] optimization request to AI Assistant`);
    } catch { /* user can view AI tab directly */ }
  };

  const handleRenameObject = (id: string, currentName: string) => {
    setObjectModal({ kind: 'rename', objectId: id, currentName });
  };

  const handleCopyText = (value: string) => {
    navigator.clipboard?.writeText(value).catch(() => {});
    showToast(fmt(t.toastCopied, value.length > 40 ? value.slice(0, 40) + '...' : value));
  };

  const handleHelpJump = (target: HelpJumpTarget) => {
    if (target === 'new-model') {
      setModal('new');
    } else if (target === 'connect') {
      setModal('connect');
    } else if (target === 'connect-import') {
      setModal('connect-import');
    } else if (target === 'create-rel') {
      setRelPrefill(null);
      setModal('create-rel');
    } else if (target === 'time-intel') {
      setTiTarget({ measure: null, mode: 'measures' });
      setModal('time-intel');
    } else if (target === 'deploy') {
      setModal('deploy');
    } else if (target === 'save') {
      setModal('save');
    } else if (target === 'ai') {
      setRightTab('ai');
    } else if (target === 'mcp') {
      setRightTab('mcp');
    } else {
      setCenterTab(target);
    }
  };

  const tomActions: TomContextActions = {
    onAddTable: handleAddTable,
    onAddMeasure: handleAddMeasure,
    onAddColumn: handleAddColumn,
    onAddCalcColumn: handleAddCalcColumn,
    onAddHierarchy: (tableName) => setObjectModal({ kind: 'hierarchy', tableName }),
    onAddCalcGroup: () => setObjectModal({ kind: 'calcgroup' }),
    onAddCalcItem: (tableName) => setObjectModal({ kind: 'calcitem', tableName }),
    onAddPartition: (tableName) => setObjectModal({ kind: 'partition', tableName }),
    onAddNamedExpression: () => setObjectModal({ kind: 'expression' }),
    onAddUdf: handleAddUdf,
    onCreateSumMeasure: handleCreateSumMeasure,
    onFormatMeasure: handleFormatMeasure,
    onDebugMeasure: handleDebugMeasure,
    onAskAiOptimize: handleAskAiOptimize,
    onOpenEditor: (item) => { setSelected(item); setSelectedIds([item.id]); setCenterTab('editor'); },
    onPreviewTable: (tableName) => { setPendingPreviewTable(tableName); setCenterTab('query'); },
    onRefreshTable: async (tableName, refreshType) => {
      try {
        showToast(locale === 'zh-CN' ? `正在刷新表 ${tableName} (${refreshType})...` : `Refreshing ${tableName} (${refreshType})...`);
        const job = await api.refreshModel(tableName, refreshType);
        if (job.status === 'Succeeded') await refreshModel();
        showToast(
          job.status === 'Succeeded'
            ? (locale === 'zh-CN' ? `✓ 表 ${tableName} 刷新完成 (${refreshType})` : `✓ Refreshed ${tableName} (${refreshType})`)
            : `✗ ${job.errorMessage || job.status}`,
        );
      } catch (e) {
        showToast(`✗ ${e instanceof Error ? e.message : String(e)}`);
      }
    },
    onScriptTableMeasures: () => setCenterTab('daxscript'),
    onShowDiagram: () => setCenterTab('diagram'),
    onOpenOptimizer: () => setCenterTab('optimizer'),
    onOpenBatchRename: () => setModal('rename'),
    onOpenExport: () => setModal('export'),
    onManageRoles: () => setCenterTab('operations'),
    onManagePerspectives: () => setCenterTab('perspectives'),
    onUpdateObject: handleUpdateObject,
    onBatchUpdateObjects: handleBatchUpdateObjects,
    onOpenBatchFolder: (ids) => setObjectModal({ kind: 'batch-folder', objectIds: ids }),
    onBatchDeleteObjects: handleBatchDeleteObjects,
    onRenameObject: handleRenameObject,
    onDeleteObject: handleDeleteObject,
    onCopyText: handleCopyText,
    onOpenTimeIntelligence: (measure, mode = 'measures') => {
      setTiTarget({ measure: measure ?? null, mode });
      setModal('time-intel');
    },
    onRunMacro: async (macro, targetObjectIds) => {
      const res = await api.runMacro(macro.id, targetObjectIds);
      const loc = localizeMacro(macro.id, macro.name, macro.description);
      if (res.success) {
        await refreshModel();
        const detail = res.messages[0]?.text || (res.diff ? `+${res.diff.addedCount} / ~${res.diff.modifiedCount}` : 'OK');
        showToast(fmt(t.toastMacroExecuted, loc.name, detail));
      } else {
        showToast(res.runtimeError || res.compileErrors.map((e) => e.message).join('; ') || 'Macro failed');
      }
    },
    onAddDataSource: () => setObjectModal({ kind: 'datasource' }),
    onImportFromDataSource: (ds: TabularDataSource) => {
      const parsed = parseDataSourceConnection(ds);
      setConnectPrefill({ providerId: parsed.providerId, settings: parsed.settings, dataSourceName: ds.name, autoBrowse: true });
      setModal('connect-import');
    },
    onTestDataSource: async (ds: TabularDataSource) => {
      const parsed = parseDataSourceConnection(ds);
      try {
        const res = await api.testConnectorPlugin(parsed.providerId, parsed.settings);
        showToast(`${res.success ? '✓' : '✗'} ${res.message}`);
      } catch (e) {
        showToast(`✗ ${e instanceof Error ? e.message : String(e)}`);
      }
    },
    onOpenCreateRelationship: (prefill) => {
      setRelPrefill(prefill ?? null);
      setModal('create-rel');
    },
  };

  return (
    <div className={`ide-shell ${resizing === 'left' || resizing === 'right' ? 'ide-resizing-v' : resizing === 'bottom' ? 'ide-resizing-h' : ''}`}>
      {/* UNIFIED TOP COMMAND & TITLE BAR */}
      <header className={`ide-topbar ${isDesktop ? 'desktop-titlebar' : ''}`}>
        <div className="topbar-left">
          <div
            className="brand-mark"
            style={isDesktop ? { cursor: 'default', userSelect: 'none' } : undefined}
            onMouseDown={(e) => {
              if (isDesktop && e.button === 0 && e.detail === 1) sendDesktopMsg('window:drag');
            }}
            onDoubleClick={() => {
              if (isDesktop) sendDesktopMsg('window:toggle-maximize');
            }}
          >
            <span className="brand-icon">TS</span>
            <span>TabularStudio</span>
          </div>
          <button className="btn" title={t.newModelTooltip} onClick={() => setModal('new')}><FilePlus2 size={13} color="#2ea8ff" /> {t.newModelBtn}</button>
          <button className="btn" onClick={() => setModal('open')}><FolderOpen size={13} /> {t.open}</button>
          <button
            className="btn"
            disabled={syncingServer}
            style={workspace.connectedServer ? { borderColor: 'rgba(46, 168, 255, 0.55)', color: '#79c0ff' } : undefined}
            title={
              workspace.connectedServer
                ? (locale === 'zh-CN'
                    ? `直接保存元数据修改到当前服务器模型 ${model.databaseName}（保留已加载数据，Ctrl+S）`
                    : `Save metadata directly to live server database ${model.databaseName} (preserves data, Ctrl+S)`)
                : model.sourcePath
                  ? (locale === 'zh-CN' ? `保存到原路径：${model.sourcePath} (Ctrl+S)` : `Save to ${model.sourcePath} (Ctrl+S)`)
                  : (locale === 'zh-CN' ? '保存模型到文件 (Ctrl+S)' : 'Save model to file (Ctrl+S)')
            }
            onClick={() => void handleSmartSave()}
          >
            <Save size={13} color={workspace.connectedServer ? '#2ea8ff' : undefined} />{' '}
            {syncingServer ? (locale === 'zh-CN' ? '保存中...' : 'Saving...') : t.save}
          </button>
          <button
            className="btn"
            title={locale === 'zh-CN' ? '另存为本地 .bim 文件或 TMDL 文件夹 (Ctrl+Shift+S)' : 'Save a copy as .bim file or TMDL folder (Ctrl+Shift+S)'}
            onClick={() => setModal('save')}
          >
            <Save size={13} color="var(--text-secondary)" /> {locale === 'zh-CN' ? '另存为' : 'Save As'}
          </button>
          <button className="btn" title={t.connectTooltip} onClick={() => setModal('connect')}><Server size={13} color="#2ea8ff" /> {t.connect}</button>
          <button className="btn" title={t.deployTooltip} style={{ borderColor: 'rgba(63, 185, 80, 0.55)', color: '#7ee787' }} onClick={() => setModal('deploy')}>
            <Rocket size={13} color="#3fb950" /> {t.deployBtn}
          </button>
          <button className="btn" onClick={() => setModal('export')}><FileJson size={13} /> {t.exportBtn}</button>
          <button className="btn" onClick={() => setModal('rename')}><Replace size={13} /> {t.rename}</button>
          <button
            className="btn"
            onClick={async () => {
              const ws = await api.loadSample();
              setWorkspace(ws);
              showToast(t.toastSampleReset);
            }}
          >
            <Sparkles size={13} color="#e5c07b" /> {t.sample}
          </button>
        </div>

        <div
          className="topbar-drag-region"
          onMouseDown={(e) => {
            if (isDesktop && e.button === 0 && e.detail === 1) sendDesktopMsg('window:drag');
          }}
          onDoubleClick={() => {
            if (isDesktop) sendDesktopMsg('window:toggle-maximize');
          }}
          title={isDesktop ? (locale === 'zh-CN' ? '拖动移动窗口，双击最大化/还原' : 'Drag to move window, double-click to maximize/restore') : undefined}
        />

        <div className="topbar-right">
          <button
            className="btn"
            disabled={!workspace.canUndo}
            title={workspace.nextUndo ? `${t.undo}: ${workspace.nextUndo}` : t.undo}
            onClick={async () => { setWorkspace(await api.undo()); showToast(t.toastUndid); }}
          >
            <Undo2 size={13} /> {t.undo}
          </button>
          <button
            className="btn"
            disabled={!workspace.canRedo}
            title={workspace.nextRedo ? `${t.redo}: ${workspace.nextRedo}` : t.redo}
            onClick={async () => { setWorkspace(await api.redo()); showToast(t.toastRedid); }}
          >
            <Redo2 size={13} /> {t.redo}
          </button>
          <button className="btn" onClick={() => setRightTab('ai')}><Bot size={13} color="#2ea8ff" /> {t.aiAssistant}</button>
          <button className="btn" onClick={() => setRightTab('mcp')}><Plug size={13} color="#3fb950" /> {t.mcpServer}</button>
          <button className="btn" title={t.helpTooltip} onClick={() => setModal('help')}>
            <HelpCircle size={13} color="#e5c07b" /> {t.helpBtn}
          </button>
          <button
            className="btn"
            title={
              updateStatus?.updateAvailable && updateStatus.latestVersion
                ? (locale === 'zh-CN' ? `发现新版本 v${updateStatus.latestVersion}，点击查看并自动更新` : `Update available: v${updateStatus.latestVersion}`)
                : (locale === 'zh-CN' ? '检查 GitHub Release 新版本并自动更新' : 'Check for updates from GitHub Releases')
            }
            style={
              updateStatus?.updateAvailable
                ? { borderColor: 'rgba(63, 185, 80, 0.7)', background: 'rgba(63, 185, 80, 0.14)', color: '#7ee787', fontWeight: 600 }
                : undefined
            }
            onClick={() => setModal('update')}
          >
            <ArrowUpCircle size={13} color={updateStatus?.updateAvailable ? '#3fb950' : '#79c0ff'} />{' '}
            {updateStatus?.updateAvailable && updateStatus.latestVersion
              ? `v${updateStatus.latestVersion}`
              : (locale === 'zh-CN' ? '更新' : 'Update')}
          </button>
          <button
            className="btn"
            title="Switch Language / 切换中英文"
            onClick={toggleLocale}
            style={{ fontWeight: 600, borderColor: 'var(--accent)', color: 'var(--accent)' }}
          >
            <Languages size={13} /> {locale === 'zh-CN' ? 'EN' : '中文'}
          </button>

          {isDesktop && (
            <div className="win-controls" aria-label="Window Controls">
              <button
                type="button"
                className="win-ctrl-btn"
                title={locale === 'zh-CN' ? '最小化' : 'Minimize'}
                onClick={() => sendDesktopMsg('window:minimize')}
              >
                <svg width="10" height="10" viewBox="0 0 10 10" fill="none">
                  <path d="M1 5.5H9" stroke="currentColor" strokeWidth="1.2" />
                </svg>
              </button>
              <button
                type="button"
                className="win-ctrl-btn"
                title={isMaximized ? (locale === 'zh-CN' ? '向下还原' : 'Restore') : (locale === 'zh-CN' ? '最大化' : 'Maximize')}
                onClick={() => sendDesktopMsg('window:toggle-maximize')}
              >
                {isMaximized ? (
                  <svg width="10" height="10" viewBox="0 0 10 10" fill="none">
                    <path d="M3 3V1.5H8.5V7H7" stroke="currentColor" strokeWidth="1.15" />
                    <rect x="1.5" y="3" width="5.5" height="5.5" stroke="currentColor" strokeWidth="1.15" />
                  </svg>
                ) : (
                  <svg width="10" height="10" viewBox="0 0 10 10" fill="none">
                    <rect x="1.5" y="1.5" width="7" height="7" stroke="currentColor" strokeWidth="1.15" />
                  </svg>
                )}
              </button>
              <button
                type="button"
                className="win-ctrl-btn win-ctrl-close"
                title={locale === 'zh-CN' ? '关闭' : 'Close'}
                onClick={() => sendDesktopMsg('window:close')}
              >
                <svg width="10" height="10" viewBox="0 0 10 10" fill="none">
                  <path d="M1.5 1.5L8.5 8.5M8.5 1.5L1.5 8.5" stroke="currentColor" strokeWidth="1.25" />
                </svg>
              </button>
            </div>
          )}
        </div>
      </header>

      {/* MAIN 3-PANE IDE WORKBENCH */}
      <div className="ide-body">
        <TomExplorer
          model={model}
          connectedServer={workspace.connectedServer}
          selected={selected}
          selectedIds={selectedIds}
          width={leftWidth}
          macros={macros}
          onSelect={(item, ids) => {
            setSelected(item);
            setSelectedIds(ids ?? [item.id]);
            if ((ids?.length ?? 1) === 1 && (item.kind === 'Measure' || item.kind === 'Partition' || item.kind === 'CalculationItem' || item.kind === 'Function' || item.kind === 'NamedExpression')) {
              setCenterTab('editor');
            }
          }}
          actions={tomActions}
        />

        <div
          className={`splitter-v ${resizing === 'left' ? 'active' : ''}`}
          role="separator"
          aria-orientation="vertical"
          title={t.dragResizeTooltip}
          onMouseDown={(e) => startResize('left', e)}
          onDoubleClick={() => {
            setLeftWidth(236);
            try { localStorage.setItem('tabularstudio.leftWidth', '236'); } catch { /* ignore */ }
          }}
        />

        <main className="center-column">
          <nav className="workspace-tabs">
            <button className={`ws-tab ${centerTab === 'editor' ? 'active' : ''}`} onClick={() => setCenterTab('editor')}>
              <Code2 size={13} /> {t.tabEditor}
            </button>
            <button className={`ws-tab ${centerTab === 'diagram' ? 'active' : ''}`} onClick={() => setCenterTab('diagram')}>
              <Network size={13} /> {t.tabDiagram}
            </button>
            <button className={`ws-tab ${centerTab === 'debugger' ? 'active' : ''}`} onClick={() => setCenterTab('debugger')}>
              <Bug size={13} color="#f2a365" /> {t.tabDebugger}
            </button>
            <button className={`ws-tab ${centerTab === 'pivot' ? 'active' : ''}`} onClick={() => setCenterTab('pivot')}>
              <TableProperties size={13} color="#2ea8ff" /> {t.tabPivot}
            </button>
            <button className={`ws-tab ${centerTab === 'scripting' ? 'active' : ''}`} onClick={() => setCenterTab('scripting')}>
              <TerminalSquare size={13} /> {t.tabScripting}
            </button>
            <button className={`ws-tab ${centerTab === 'optimizer' ? 'active' : ''}`} onClick={() => setCenterTab('optimizer')}>
              <Gauge size={13} color="#3fb950" /> {t.tabOptimizer}
            </button>
            <button className={`ws-tab ${centerTab === 'query' ? 'active' : ''}`} onClick={() => setCenterTab('query')}>
              <Play size={13} /> {t.tabQuery}
            </button>
            <button className={`ws-tab ${centerTab === 'daxscript' ? 'active' : ''}`} onClick={() => setCenterTab('daxscript')}>
              <FileCode2 size={13} /> {t.tabBatch}
            </button>
            <button className={`ws-tab ${centerTab === 'perspectives' ? 'active' : ''}`} onClick={() => setCenterTab('perspectives')}>
              <Eye size={13} /> {t.tabPerspectives}
            </button>
            <button className={`ws-tab ${centerTab === 'ecosystem' ? 'active' : ''}`} onClick={() => setCenterTab('ecosystem')}>
              <Package size={13} /> {t.tabDaxLib}
            </button>
            <button className={`ws-tab ${centerTab === 'operations' ? 'active' : ''}`} onClick={() => setCenterTab('operations')}>
              <Wrench size={13} /> {t.tabStudio}
            </button>
          </nav>

          <div className="workspace-stage">
            {centerTab === 'editor' && (
              <ExpressionWorkspace
                model={model}
                selected={selected}
                onSaveExpression={async (id, expression) => {
                  const ws = await api.updateObject(id, { expression });
                  setWorkspace(ws);
                  showToast(t.toastExprSaved);
                }}
              />
            )}
            {centerTab === 'diagram' && (
              <DiagramView
                model={model}
                selected={selected}
                onSelect={(item) => setSelected(item)}
                onCreateRelationship={handleCreateRelationship}
                onOpenCreateRelationshipModal={(prefill) => {
                  setRelPrefill(prefill ?? null);
                  setModal('create-rel');
                }}
                onUpdateRelationship={handleUpdateObject}
                onDeleteRelationship={handleDeleteObject}
              />
            )}
            {centerTab === 'debugger' && (
              <DebuggerWorkspace
                model={model}
                initialMeasureName={selected?.kind === 'Measure' ? selected.name : undefined}
              />
            )}
            {centerTab === 'pivot' && <PivotGridWorkspace model={model} />}
            {centerTab === 'scripting' && (
              <ScriptingWorkspace
                selectedObjectIds={selectedIds.length > 0 ? selectedIds : (selected ? [selected.id] : [])}
                onModelMutated={refreshModel}
              />
            )}
            {centerTab === 'optimizer' && (
              <OptimizerWorkspace model={model} onModelMutated={refreshModel} onToast={showToast} />
            )}
            {centerTab === 'query' && (
              <DaxQueryWorkspace
                model={model}
                connectedServer={workspace.connectedServer}
                autoPreviewTable={pendingPreviewTable}
                onPreviewConsumed={() => setPendingPreviewTable(null)}
              />
            )}
            {centerTab === 'daxscript' && (
              <DaxBatchScriptWorkspace model={model} onApplied={refreshModel} />
            )}
            {centerTab === 'perspectives' && (
              <PerspectivesTranslationsWorkspace model={model} onRefresh={refreshModel} />
            )}
            {centerTab === 'ecosystem' && (
              <EcosystemWorkspace model={model} onRefresh={refreshModel} />
            )}
            {centerTab === 'operations' && (
              <OperationsStudioWorkspace
                model={model}
                connectedServer={workspace.connectedServer}
                onRefreshModel={refreshModel}
                onToast={showToast}
              />
            )}
          </div>

          <div
            className={`splitter-h ${resizing === 'bottom' ? 'active' : ''}`}
            role="separator"
            aria-orientation="horizontal"
            title={t.dragResizeTooltip}
            onMouseDown={(e) => startResize('bottom', e)}
            onDoubleClick={() => {
              setBottomHeight(230);
              try { localStorage.setItem('tabularstudio.bottomHeight', '230'); } catch { /* ignore */ }
            }}
          />

          <BottomDock
            model={model}
            modelVersion={workspace.version}
            selected={selected}
            height={bottomHeight}
            onSelectObjectById={(id) => { handleSelectObjectById(id); setSelectedIds([id]); }}
            onModelMutated={refreshModel}
            onToast={showToast}
          />
        </main>

        <div
          className={`splitter-v ${resizing === 'right' ? 'active' : ''}`}
          role="separator"
          aria-orientation="vertical"
          title={t.dragResizeTooltip}
          onMouseDown={(e) => startResize('right', e)}
          onDoubleClick={() => {
            setRightWidth(292);
            try { localStorage.setItem('tabularstudio.rightWidth', '292'); } catch { /* ignore */ }
          }}
        />

        <RightDock
          activeTab={rightTab}
          onTabChange={setRightTab}
          width={rightWidth}
          aiRefreshTick={aiRefreshTick}
          model={model}
          selected={selected}
          selectedIds={selectedIds}
          onUpdateObject={handleUpdateObject}
          onBatchUpdateObjects={handleBatchUpdateObjects}
          onDeleteObject={handleDeleteObject}
          onBatchDeleteObjects={handleBatchDeleteObjects}
          onImportFromDataSource={tomActions.onImportFromDataSource}
          onModelMutated={refreshModel}
          onToast={showToast}
        />
      </div>

      {/* STATUS BAR */}
      <footer className="ide-statusbar">
        <div>
          {t.statusModel}: <strong>{model.name}</strong> · {t.statusCompat} {model.compatibilityLevel} · {model.tables.length} {t.statusTables} ·{' '}
          {model.tables.reduce((acc, tb) => acc + tb.measures.length, 0)} {t.statusMeasures} · {model.relationships.length} {t.statusRelationships}
        </div>
        <div>
          {workspace.connectedServer ? `${t.statusLiveServer}: ${workspace.connectedServer}` : `${t.statusSource}: ${localizeDomain(model.sourceType)}`} · {t.statusMcpReady}
          {updateStatus?.currentVersion && (
            <>
              {' · '}
              <span
                style={{ cursor: 'pointer', color: updateStatus.updateAvailable ? '#7ee787' : 'var(--text-secondary)' }}
                title={locale === 'zh-CN' ? '点击检查更新' : 'Click to check for updates'}
                onClick={() => setModal('update')}
              >
                v{updateStatus.currentVersion}
                {updateStatus.updateAvailable && updateStatus.latestVersion ? ` → v${updateStatus.latestVersion}` : ''}
              </span>
            </>
          )}
        </div>
      </footer>

      {/* MODALS */}
      {modal === 'new' && (
        <NewModelModal
          onClose={() => setModal(null)}
          onCreated={async (openImportWizard) => {
            setSelected(null);
            await refreshModel();
            setModal(openImportWizard ? 'connect-import' : null);
          }}
          onToast={showToast}
        />
      )}
      {(modal === 'connect' || modal === 'connect-import') && (
        <ConnectModal
          initialTab={modal === 'connect-import' ? 'plugins' : 'as'}
          initialProviderId={connectPrefill?.providerId}
          initialPluginSettings={connectPrefill?.settings}
          targetDataSourceName={connectPrefill?.dataSourceName}
          autoBrowse={connectPrefill?.autoBrowse}
          existingTableNames={model.tables.map((tb) => tb.name)}
          onClose={() => { setConnectPrefill(null); setModal(null); }}
          onConnected={refreshModel}
          onToast={showToast}
        />
      )}
      {modal === 'deploy' && (
        <DeployModal
          model={model}
          connectedServer={workspace.connectedServer}
          onClose={() => setModal(null)}
          onDeployed={refreshModel}
          onGoPivot={() => setCenterTab('pivot')}
          onToast={showToast}
        />
      )}
      {(modal === 'open' || modal === 'save') && (
        <FileModal
          mode={modal}
          defaultPath={model.sourcePath ?? ''}
          modelName={model.databaseName || model.name}
          onClose={() => setModal(null)}
          onDone={refreshModel}
          onToast={showToast}
        />
      )}
      {modal === 'export' && <ExportModal onClose={() => setModal(null)} />}
      {modal === 'rename' && (
        <BatchRenameModal onClose={() => setModal(null)} onDone={refreshModel} onToast={showToast} />
      )}
      {modal === 'help' && (
        <HelpModal onClose={() => setModal(null)} onJump={handleHelpJump} />
      )}
      {modal === 'update' && (
        <UpdateModal
          initialStatus={updateStatus}
          onStatusChange={setUpdateStatus}
          onClose={() => setModal(null)}
          onToast={showToast}
        />
      )}
      {modal === 'time-intel' && (
        <TimeIntelligenceModal
          model={model}
          initialMeasure={tiTarget.measure}
          initialMode={tiTarget.mode}
          onClose={() => setModal(null)}
          onGenerated={refreshModel}
          onToast={showToast}
        />
      )}
      {modal === 'create-rel' && (
        <CreateRelationshipModal
          model={model}
          initialFromTable={relPrefill?.fromTable}
          initialFromColumn={relPrefill?.fromColumn}
          initialToTable={relPrefill?.toTable}
          initialToColumn={relPrefill?.toColumn}
          onClose={() => { setRelPrefill(null); setModal(null); }}
          onCreated={async (createdId) => {
            await refreshModel();
            setSelected({ id: createdId, kind: 'Relationship', name: 'Relationship' });
            setSelectedIds([createdId]);
            setRightTab('properties');
          }}
          onToast={showToast}
        />
      )}
      {objectModal && (
        <ObjectCreationModal
          spec={objectModal}
          model={model}
          onClose={() => setObjectModal(null)}
          onDone={async (created) => {
            await refreshModel();
            if (created) {
              setSelected({ id: created.id, kind: created.kind as SelectedItem['kind'], name: created.name, tableName: created.tableName });
              setSelectedIds([created.id]);
              if (created.kind === 'Measure' || created.kind === 'Partition' || created.kind === 'CalculationItem' || created.kind === 'Function' || created.kind === 'NamedExpression') {
                setCenterTab('editor');
              }
            }
          }}
          onToast={showToast}
        />
      )}

      {versionConflict && workspace.connectedServer && (
        <ServerVersionConflictModal
          serverName={workspace.connectedServer}
          databaseName={model.databaseName}
          check={versionConflict}
          busy={syncingServer}
          onCancel={() => setVersionConflict(null)}
          onReloadFromServer={async () => {
            setSyncingServer(true);
            try {
              await api.openFromServer(workspace.connectedServer!, model.databaseName);
              await refreshModel();
              setVersionConflict(null);
              showToast(locale === 'zh-CN' ? `✓ 已从服务器重新加载最新版本：${model.databaseName}` : `✓ Reloaded latest version of ${model.databaseName} from server`);
            } finally {
              setSyncingServer(false);
            }
          }}
          onForceSave={() => handleSaveMetadataToServer(true)}
        />
      )}

      {toast && <div className="toast">{toast}</div>}
    </div>
  );
};
