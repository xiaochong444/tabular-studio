import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  ReactFlow,
  ReactFlowProvider,
  Background,
  Controls,
  MiniMap,
  Handle,
  Position,
  MarkerType,
  ConnectionMode,
  applyNodeChanges,
  useReactFlow,
  type Node,
  type Edge,
  type Connection,
  type NodeProps,
  type NodeChange,
} from '@xyflow/react';
import '@xyflow/react/dist/style.css';
import {
  KeyRound,
  Calculator,
  EyeOff,
  GitBranch,
  LayoutGrid,
  Maximize2,
  Map as MapIcon,
  Power,
  ArrowLeftRight,
  Trash2,
  Sliders,
  Plus,
} from 'lucide-react';
import type { SelectedItem, TabularModel, TabularRelationship, TabularTable } from '../types/tabular';
import { useI18n } from '../i18n/I18nContext';
import { ContextMenu, type ContextMenuState } from './ContextMenu';
import { getTableStorageMode, getStorageModeBadge } from '../utils/storageMode';

interface TableNodeData extends Record<string, unknown> {
  table: TabularTable;
  modelDefaultMode: string;
  linkedColumns: Set<string>;
  isSelectedNode: boolean;
  onSelect: (item: SelectedItem) => void;
  onTableContextMenu: (e: React.MouseEvent, table: TabularTable) => void;
}

const NODE_WIDTH = 236;

const TableNode: React.FC<NodeProps<Node<TableNodeData>>> = ({ data }) => {
  const { locale, t, fmt, localizeDomain } = useI18n();
  const { table, modelDefaultMode, linkedColumns, isSelectedNode, onSelect, onTableContextMenu } = data;
  const [showAllCols, setShowAllCols] = useState(false);
  const storageBadge = getStorageModeBadge(getTableStorageMode(table, modelDefaultMode));

  const kindClass = table.calculationGroup
    ? 'calc'
    : table.tableGroup?.toLowerCase().includes('fact') || table.measures.length >= 3
      ? 'fact'
      : 'dim';

  const allUserCols = useMemo(
    () => table.columns.filter((c) => c.columnType !== 'RowNumber' && !c.name.startsWith('RowNumber-')),
    [table.columns],
  );

  // Always include columns that participate in relationships so no edge handle is ever missing
  const visibleCols = useMemo(() => {
    if (showAllCols || allUserCols.length <= 12) return allUserCols;
    const base = allUserCols.slice(0, 12);
    const baseNames = new Set(base.map((c) => c.name.toLowerCase()));
    const extraLinked = allUserCols.filter(
      (c) => linkedColumns.has(c.name.toLowerCase()) && !baseNames.has(c.name.toLowerCase()),
    );
    return [...base, ...extraLinked];
  }, [allUserCols, showAllCols, linkedColumns]);

  const hiddenColsCount = Math.max(0, allUserCols.length - visibleCols.length);

  return (
    <div
      className={`rf-table-node ${isSelectedNode ? 'rf-table-selected' : ''}`}
      style={{
        width: NODE_WIDTH,
        ...(storageBadge ? { borderTop: `2.5px solid ${storageBadge.color}` } : {}),
      }}
    >
      <div
        className={`rf-table-header ${kindClass}`}
        onClick={() => onSelect({ id: table.id, kind: 'Table', name: table.name, tableName: table.name })}
        onContextMenu={(e) => onTableContextMenu(e, table)}
      >
        <span style={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap', display: 'inline-flex', alignItems: 'center', gap: 5, minWidth: 0 }} title={table.name}>
          <span style={{ overflow: 'hidden', textOverflow: 'ellipsis' }}>{table.name}</span>
          {storageBadge && (
            <span
              title={locale === 'zh-CN' ? storageBadge.titleZh : storageBadge.titleEn}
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
              }}
            >
              {storageBadge.shortLabel}
            </span>
          )}
        </span>
        <span style={{ fontSize: 10.5, color: 'var(--text-muted)', fontWeight: 400, flexShrink: 0, marginLeft: 8 }}>
          {table.tableGroup ? localizeDomain(table.tableGroup) : (table.calculationGroup ? t.calcGroupLabel : t.tableLabel)}
        </span>
      </div>

      <div className="rf-table-body">
        {visibleCols.map((col) => {
          const isLinked = linkedColumns.has(col.name.toLowerCase());
          return (
            <div
              key={col.id}
              className={`rf-col-row ${isLinked ? 'rf-col-linked' : ''}`}
              onClick={() => onSelect({ id: col.id, kind: 'Column', name: col.name, tableName: table.name })}
            >
              <Handle
                type="source"
                position={Position.Left}
                id={`L:${col.name}`}
                className={`rf-col-handle ${isLinked ? 'linked' : ''}`}
              />
              <span
                style={{
                  display: 'inline-flex',
                  alignItems: 'center',
                  gap: 5,
                  opacity: col.isHidden ? 0.65 : 1,
                  overflow: 'hidden',
                  textOverflow: 'ellipsis',
                  whiteSpace: 'nowrap',
                  minWidth: 0,
                }}
              >
                {(col.isKey || isLinked) && <KeyRound size={11} color={col.isKey ? '#e5c07b' : '#56b6ff'} />}
                {col.isHidden && <EyeOff size={10} color="#6e788a" />}
                <span style={{ overflow: 'hidden', textOverflow: 'ellipsis' }}>{col.name}</span>
              </span>
              <span style={{ fontSize: 10.5, color: 'var(--text-muted)', flexShrink: 0, marginLeft: 6 }}>{col.dataType}</span>
              <Handle
                type="source"
                position={Position.Right}
                id={`R:${col.name}`}
                className={`rf-col-handle ${isLinked ? 'linked' : ''}`}
              />
            </div>
          );
        })}

        {hiddenColsCount > 0 && (
          <div
            className="rf-col-row nodrag"
            style={{ color: 'var(--accent)', justifyContent: 'center', cursor: 'pointer', fontSize: 11 }}
            onClick={(e) => { e.stopPropagation(); setShowAllCols(true); }}
          >
            {locale === 'zh-CN' ? `展开其余 ${hiddenColsCount} 列...` : `Show ${hiddenColsCount} more columns...`}
          </div>
        )}

        {table.measures.slice(0, 5).map((m) => (
          <div
            key={m.id}
            className="rf-col-row measure"
            onClick={() => onSelect({ id: m.id, kind: 'Measure', name: m.name, tableName: table.name })}
          >
            <span style={{ display: 'inline-flex', alignItems: 'center', gap: 5, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
              <Calculator size={11} color="#56b6ff" />
              <span style={{ overflow: 'hidden', textOverflow: 'ellipsis' }}>{m.name}</span>
            </span>
            <span style={{ fontSize: 10, color: 'var(--text-muted)', flexShrink: 0, marginLeft: 6 }}>{t.measureBadge}</span>
          </div>
        ))}

        {table.measures.length > 5 && (
          <div className="rf-col-row" style={{ color: 'var(--text-muted)', justifyContent: 'center', fontSize: 11 }}>
            {fmt(t.moreMeasures, table.measures.length - 5)}
          </div>
        )}
      </div>
    </div>
  );
};

const nodeTypes = { tabularTable: TableNode };

function estimateTableHeight(t: TabularTable): number {
  const userCols = Math.min(12, t.columns.filter((c) => c.columnType !== 'RowNumber' && !c.name.startsWith('RowNumber-')).length);
  const measRows = Math.min(5, t.measures.length) + (t.measures.length > 5 ? 1 : 0);
  return 44 + (userCols + measRows) * 24 + 16;
}

function computeStarLayout(tables: TabularTable[], relationships: TabularRelationship[]): Record<string, { x: number; y: number }> {
  const relFromCount = new Map<string, number>();
  for (const r of relationships) {
    relFromCount.set(r.fromTable.toLowerCase(), (relFromCount.get(r.fromTable.toLowerCase()) ?? 0) + 1);
  }

  const facts = tables.filter(
    (t) =>
      !t.calculationGroup &&
      (t.tableGroup?.toLowerCase().includes('fact') ||
        (relFromCount.get(t.name.toLowerCase()) ?? 0) >= 2 ||
        t.measures.length >= 3),
  );
  const factSet = new Set(facts.map((f) => f.name));
  const others = tables.filter((t) => !factSet.has(t.name));

  // If no explicit fact detected, treat first table as center
  if (facts.length === 0 && others.length > 0) {
    facts.push(others.shift()!);
  }

  const positions: Record<string, { x: number; y: number }> = {};

  // Split dimensions/others evenly between left column and right column around center facts
  const leftTables: TabularTable[] = [];
  const rightTables: TabularTable[] = [];
  others.forEach((t, idx) => {
    if (idx % 2 === 0) leftTables.push(t);
    else rightTables.push(t);
  });

  const colGapX = 330;
  const rowGapY = 36;

  // Left column (x = 20)
  let ly = 40;
  for (const t of leftTables) {
    positions[t.name] = { x: 20, y: ly };
    ly += estimateTableHeight(t) + rowGapY;
  }

  // Center column (facts) — vertically centered relative to left/right columns
  const totalFactH = facts.reduce((sum, t) => sum + estimateTableHeight(t) + rowGapY, -rowGapY);
  let ryCheck = 40;
  for (const t of rightTables) ryCheck += estimateTableHeight(t) + rowGapY;
  const sideMaxH = Math.max(ly, ryCheck, 360);
  let fy = Math.max(40, Math.round((sideMaxH - totalFactH) / 2));
  const centerX = leftTables.length > 0 ? 20 + colGapX : 40;
  for (const t of facts) {
    positions[t.name] = { x: centerX, y: fy };
    fy += estimateTableHeight(t) + rowGapY;
  }

  // Right column
  const rightX = centerX + colGapX;
  let ry = 40;
  for (const t of rightTables) {
    positions[t.name] = { x: rightX, y: ry };
    ry += estimateTableHeight(t) + rowGapY;
  }

  return positions;
}

function readSavedPositions(modelKey: string): Record<string, { x: number; y: number }> {
  try {
    const raw = localStorage.getItem(`tabularstudio.diagram.pos.${modelKey}`);
    if (raw) {
      const parsed = JSON.parse(raw);
      if (parsed && typeof parsed === 'object') return parsed;
    }
  } catch { /* ignore */ }
  return {};
}

function savePositions(modelKey: string, nodes: Node[]) {
  try {
    const map: Record<string, { x: number; y: number }> = {};
    for (const n of nodes) {
      map[n.id] = { x: Math.round(n.position.x), y: Math.round(n.position.y) };
    }
    localStorage.setItem(`tabularstudio.diagram.pos.${modelKey}`, JSON.stringify(map));
  } catch { /* ignore */ }
}

interface Props {
  model: TabularModel;
  selected: SelectedItem | null;
  onSelect: (item: SelectedItem) => void;
  onCreateRelationship: (fromTable: string, fromColumn: string, toTable: string, toColumn: string) => void;
  onOpenCreateRelationshipModal: (prefill?: { fromTable?: string; fromColumn?: string; toTable?: string; toColumn?: string }) => void;
  onUpdateRelationship: (id: string, updates: Record<string, unknown>) => void;
  onDeleteRelationship: (id: string) => void;
}

const DiagramCanvasInner: React.FC<Props> = ({
  model,
  selected,
  onSelect,
  onCreateRelationship,
  onOpenCreateRelationshipModal,
  onUpdateRelationship,
  onDeleteRelationship,
}) => {
  const { locale, t } = useI18n();
  const isZh = locale === 'zh-CN';
  const { fitView } = useReactFlow();
  const containerRef = useRef<HTMLDivElement | null>(null);
  const modelKey = model.name || 'default';

  const [nodes, setNodes] = useState<Node<TableNodeData>[]>([]);
  const [showMiniMap, setShowMiniMap] = useState(false);
  const [ctxMenu, setCtxMenu] = useState<ContextMenuState | null>(null);
  const prevTableIdsRef = useRef<string>('');

  // Track which columns on each table participate in relationships
  const linkedByTable = useMemo(() => {
    const map = new Map<string, Set<string>>();
    const add = (tbl: string, col: string) => {
      const k = tbl.toLowerCase();
      if (!map.has(k)) map.set(k, new Set());
      map.get(k)!.add(col.toLowerCase());
    };
    for (const r of model.relationships) {
      add(r.fromTable, r.fromColumn);
      add(r.toTable, r.toColumn);
    }
    return map;
  }, [model.relationships]);

  const handleTableContextMenu = useCallback(
    (e: React.MouseEvent, table: TabularTable) => {
      e.preventDefault();
      e.stopPropagation();
      onSelect({ id: table.id, kind: 'Table', name: table.name, tableName: table.name });
      setCtxMenu({
        x: e.clientX,
        y: e.clientY,
        header: `${isZh ? '表' : 'Table'} · ${table.name}`,
        items: [
          {
            id: 'new-rel-from',
            label: isZh ? `从 ${table.name} 新建关系...` : `New Relationship from ${table.name}...`,
            icon: <GitBranch size={13} color="#3fb950" />,
            onClick: () => onOpenCreateRelationshipModal({ fromTable: table.name }),
          },
          {
            id: 'new-rel-to',
            label: isZh ? `新建指向 ${table.name} 的关系...` : `New Relationship to ${table.name}...`,
            icon: <GitBranch size={13} color="#2ea8ff" />,
            onClick: () => onOpenCreateRelationshipModal({ toTable: table.name }),
          },
        ],
      });
    },
    [isZh, onSelect, onOpenCreateRelationshipModal],
  );

  // Sync nodes with model.tables while strictly preserving user-dragged positions
  useEffect(() => {
    const tableKey = `${modelKey}::${model.tables.map((tb) => tb.name).join('|')}`;
    const autoPos = computeStarLayout(model.tables, model.relationships);
    const savedPos = readSavedPositions(modelKey);

    setNodes((prev) => {
      const prevMap = new Map(prev.map((n) => [n.id, n.position]));
      return model.tables.map((tbl) => {
        const pos = prevMap.get(tbl.name) ?? savedPos[tbl.name] ?? autoPos[tbl.name] ?? { x: 80, y: 80 };
        return {
          id: tbl.name,
          type: 'tabularTable',
          position: pos,
          draggable: true,
          data: {
            table: tbl,
            modelDefaultMode: model.defaultMode,
            linkedColumns: linkedByTable.get(tbl.name.toLowerCase()) ?? new Set<string>(),
            isSelectedNode: selected?.kind === 'Table' && selected.id === tbl.id,
            onSelect,
            onTableContextMenu: handleTableContextMenu,
          },
        };
      });
    });

    if (prevTableIdsRef.current !== tableKey) {
      prevTableIdsRef.current = tableKey;
      window.setTimeout(() => {
        fitView({ padding: 0.14, duration: 220, minZoom: 0.25, maxZoom: 1.1 });
      }, 60);
    }
  }, [modelKey, model.defaultMode, model.tables, model.relationships, linkedByTable, selected?.id, selected?.kind, onSelect, handleTableContextMenu, fitView]);

  // Refit cleanly if the center pane is resized (e.g., user drags sidebar splitter)
  useEffect(() => {
    const el = containerRef.current;
    if (!el || typeof ResizeObserver === 'undefined') return;
    let timer: number | null = null;
    const ro = new ResizeObserver(() => {
      if (timer) window.clearTimeout(timer);
      timer = window.setTimeout(() => {
        fitView({ padding: 0.14, duration: 150, minZoom: 0.25, maxZoom: 1.1 });
      }, 120);
    });
    ro.observe(el);
    return () => {
      if (timer) window.clearTimeout(timer);
      ro.disconnect();
    };
  }, [fitView]);

  const onNodesChange = useCallback(
    (changes: NodeChange<Node<TableNodeData>>[]) => {
      setNodes((nds) => {
        const next = applyNodeChanges(changes, nds);
        if (changes.some((c) => c.type === 'position' && c.dragging === false)) {
          savePositions(modelKey, next);
        }
        return next;
      });
    },
    [modelKey],
  );

  // Dynamically compute nearest-side orthogonal smoothstep edges based on LIVE node positions!
  const edges: Edge[] = useMemo(() => {
    const nodePos = new Map(nodes.map((n) => [n.id.toLowerCase(), n.position]));

    return model.relationships.map((r) => {
      const isSelected = selected?.kind === 'Relationship' && selected.id === r.id;
      const fromCardSym = r.fromCardinality === 'Many' ? '*' : '1';
      const toCardSym = r.toCardinality === 'Many' ? '*' : '1';

      // Standard Tabular DAX filter flows from the One (1) dimension side -> Many (*) fact side
      const invertFlow = r.fromCardinality === 'Many' && r.toCardinality === 'One';
      const srcTable = invertFlow ? r.toTable : r.fromTable;
      const srcCol = invertFlow ? r.toColumn : r.fromColumn;
      const tgtTable = invertFlow ? r.fromTable : r.toTable;
      const tgtCol = invertFlow ? r.fromColumn : r.toColumn;
      const srcCard = invertFlow ? toCardSym : fromCardSym;
      const tgtCard = invertFlow ? fromCardSym : toCardSym;

      const pSrc = nodePos.get(srcTable.toLowerCase());
      const pTgt = nodePos.get(tgtTable.toLowerCase());

      let srcSide: 'L' | 'R' = 'R';
      let tgtSide: 'L' | 'R' = 'L';
      if (pSrc && pTgt) {
        const cxSrc = pSrc.x + NODE_WIDTH / 2;
        const cxTgt = pTgt.x + NODE_WIDTH / 2;
        if (cxTgt > cxSrc + 70) {
          srcSide = 'R';
          tgtSide = 'L';
        } else if (cxSrc > cxTgt + 70) {
          srcSide = 'L';
          tgtSide = 'R';
        } else {
          // Stacked vertically: route cleanly along the outer right flank
          srcSide = 'R';
          tgtSide = 'R';
        }
      }

      const isBiDir = r.crossFilteringBehavior === 'BothDirections';
      const strokeColor = isSelected ? '#f2cc60' : r.isActive ? '#38a1ff' : '#6e788a';
      const dirArrow = isBiDir ? '↔' : '→';

      return {
        id: r.id,
        type: 'smoothstep',
        pathOptions: { borderRadius: 12, offset: 28 },
        source: srcTable,
        sourceHandle: `${srcSide}:${srcCol}`,
        target: tgtTable,
        targetHandle: `${tgtSide}:${tgtCol}`,
        label: `${srcCard} ${dirArrow} ${tgtCard}`,
        animated: !r.isActive,
        zIndex: isSelected ? 20 : 10,
        style: {
          stroke: strokeColor,
          strokeWidth: isSelected ? 3 : 2,
          strokeDasharray: r.isActive ? undefined : '6 4',
          cursor: 'pointer',
        },
        labelStyle: {
          fill: isSelected ? '#0d1117' : '#e6edf3',
          fontSize: 11,
          fontWeight: 700,
        },
        labelBgPadding: [6, 3] as [number, number],
        labelBgBorderRadius: 4,
        labelBgStyle: {
          fill: isSelected ? '#f2cc60' : '#161b26',
          stroke: isSelected ? '#f2cc60' : '#30374b',
          strokeWidth: 1,
        },
        markerEnd: {
          type: MarkerType.ArrowClosed,
          width: 16,
          height: 16,
          color: strokeColor,
        },
        ...(isBiDir
          ? {
              markerStart: {
                type: MarkerType.ArrowClosed,
                width: 16,
                height: 16,
                color: strokeColor,
              },
            }
          : {}),
      };
    });
  }, [model.relationships, nodes, selected?.id, selected?.kind]);

  const handleConnect = useCallback(
    (conn: Connection) => {
      if (!conn.source || !conn.target || !conn.sourceHandle || !conn.targetHandle) return;
      if (conn.source === conn.target) return;
      const colA = conn.sourceHandle.replace(/^[LR]:/, '');
      const colB = conn.targetHandle.replace(/^[LR]:/, '');

      // Smart orientation: if user dragged from a Dimension/Key table to a Fact table, keep Fact as FromTable (*) and Dim as ToTable (1)
      const tblA = model.tables.find((tb) => tb.name === conn.source);
      const tblB = model.tables.find((tb) => tb.name === conn.target);
      const aIsDim = tblA?.tableGroup?.toLowerCase().includes('dim') || tblA?.columns.find((c) => c.name === colA)?.isKey;
      const bIsFact = tblB?.tableGroup?.toLowerCase().includes('fact') || (tblB?.measures.length ?? 0) >= 3;

      if (aIsDim && bIsFact) {
        onCreateRelationship(conn.target, colB, conn.source, colA);
      } else {
        onCreateRelationship(conn.source, colA, conn.target, colB);
      }
    },
    [model.tables, onCreateRelationship],
  );

  const handleAutoLayout = useCallback(() => {
    const autoPos = computeStarLayout(model.tables, model.relationships);
    setNodes((nds) => {
      const next = nds.map((n) => ({ ...n, position: autoPos[n.id] ?? n.position }));
      savePositions(modelKey, next);
      return next;
    });
    window.setTimeout(() => {
      fitView({ padding: 0.14, duration: 280, minZoom: 0.25, maxZoom: 1.1 });
    }, 30);
  }, [model.tables, model.relationships, modelKey, fitView]);

  const handleEdgeClick = useCallback(
    (_: React.MouseEvent, edge: Edge) => {
      const r = model.relationships.find((x) => x.id === edge.id);
      if (r) {
        onSelect({ id: r.id, kind: 'Relationship', name: `${r.fromTable} → ${r.toTable}` });
      }
    },
    [model.relationships, onSelect],
  );

  const handleEdgeContextMenu = useCallback(
    (e: React.MouseEvent, edge: Edge) => {
      e.preventDefault();
      e.stopPropagation();
      const r = model.relationships.find((x) => x.id === edge.id);
      if (!r) return;
      onSelect({ id: r.id, kind: 'Relationship', name: `${r.fromTable} → ${r.toTable}` });
      setCtxMenu({
        x: e.clientX,
        y: e.clientY,
        header: `${r.fromTable}[${r.fromColumn}] → ${r.toTable}[${r.toColumn}]`,
        items: [
          {
            id: 'toggle-active',
            label: r.isActive ? t.ctxDeactivateRel : t.ctxActivateRel,
            icon: <Power size={13} />,
            onClick: () => onUpdateRelationship(r.id, { isActive: !r.isActive }),
          },
          {
            id: 'toggle-bidir',
            label: t.ctxToggleBiDir,
            icon: <ArrowLeftRight size={13} />,
            onClick: () =>
              onUpdateRelationship(r.id, {
                crossFilteringBehavior: r.crossFilteringBehavior === 'BothDirections' ? 'OneDirection' : 'BothDirections',
              }),
          },
          {
            id: 'edit-props',
            label: isZh ? '在右侧属性面板编辑' : 'Edit in Properties Panel',
            icon: <Sliders size={13} />,
            onClick: () => onSelect({ id: r.id, kind: 'Relationship', name: `${r.fromTable} → ${r.toTable}` }),
          },
          { id: 'sep', separator: true },
          {
            id: 'del-rel',
            label: t.ctxDeleteObj,
            icon: <Trash2 size={13} />,
            danger: true,
            onClick: () => onDeleteRelationship(r.id),
          },
        ],
      });
    },
    [model.relationships, isZh, t, onSelect, onUpdateRelationship, onDeleteRelationship],
  );

  const handlePaneContextMenu = useCallback(
    (e: MouseEvent | React.MouseEvent) => {
      e.preventDefault();
      setCtxMenu({
        x: e.clientX,
        y: e.clientY,
        header: isZh ? '模型关系图' : 'Model Diagram',
        items: [
          {
            id: 'new-rel',
            label: t.ctxCreateRelationship,
            icon: <Plus size={13} color="#3fb950" />,
            onClick: () => onOpenCreateRelationshipModal(),
          },
          {
            id: 'auto-layout',
            label: isZh ? '自动排列布局' : 'Auto-Layout Star Schema',
            icon: <LayoutGrid size={13} color="#2ea8ff" />,
            onClick: handleAutoLayout,
          },
          {
            id: 'fit-view',
            label: isZh ? '适应画布窗口' : 'Fit to View',
            icon: <Maximize2 size={13} />,
            onClick: () => fitView({ padding: 0.14, duration: 240, minZoom: 0.25, maxZoom: 1.1 }),
          },
        ],
      });
    },
    [isZh, t, onOpenCreateRelationshipModal, handleAutoLayout, fitView],
  );

  return (
    <div ref={containerRef} style={{ width: '100%', height: '100%', position: 'relative' }}>
      {/* Floating Diagram Toolbar */}
      <div
        style={{
          position: 'absolute',
          top: 10,
          left: 12,
          right: 12,
          zIndex: 10,
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          gap: 8,
          pointerEvents: 'none',
        }}
      >
        <div
          style={{
            display: 'inline-flex',
            alignItems: 'center',
            gap: 6,
            padding: '4px 6px',
            borderRadius: 6,
            background: 'rgba(21, 24, 33, 0.92)',
            border: '1px solid var(--border)',
            pointerEvents: 'auto',
          }}
        >
          <button
            className="btn btn-primary"
            style={{ height: 24, fontSize: 11.5, padding: '0 8px' }}
            onClick={() => onOpenCreateRelationshipModal()}
          >
            <GitBranch size={12} /> {t.ctxCreateRelationship}
          </button>
          <button
            className="btn"
            style={{ height: 24, fontSize: 11.5, padding: '0 8px' }}
            onClick={handleAutoLayout}
            title={isZh ? '按星型架构重新排列全部表卡片' : 'Reset to star-schema layout'}
          >
            <LayoutGrid size={12} /> {isZh ? '自动排列' : 'Auto Layout'}
          </button>
          <button
            className="btn"
            style={{ height: 24, fontSize: 11.5, padding: '0 8px' }}
            onClick={() => fitView({ padding: 0.14, duration: 240, minZoom: 0.25, maxZoom: 1.1 })}
            title={isZh ? '缩放到适应当前画布大小' : 'Fit all tables in view'}
          >
            <Maximize2 size={12} /> {isZh ? '适应画布' : 'Fit'}
          </button>
          <button
            className={`btn ${showMiniMap ? 'btn-primary' : ''}`}
            style={{ height: 24, fontSize: 11.5, padding: '0 8px' }}
            onClick={() => setShowMiniMap((v) => !v)}
            title={isZh ? '显示/隐藏右下角缩略小地图' : 'Toggle MiniMap'}
          >
            <MapIcon size={12} /> {isZh ? '小地图' : 'Map'}
          </button>
        </div>

        <div
          style={{
            background: 'rgba(21, 24, 33, 0.88)',
            border: '1px solid var(--border)',
            borderRadius: 6,
            padding: '4px 10px',
            fontSize: 11.5,
            color: 'var(--text-secondary)',
            pointerEvents: 'auto',
            whiteSpace: 'nowrap',
            overflow: 'hidden',
            textOverflow: 'ellipsis',
            maxWidth: 420,
          }}
          title={t.diagramHint}
        >
          {t.diagramHint}
        </div>
      </div>

      <ReactFlow
        nodes={nodes}
        edges={edges}
        nodeTypes={nodeTypes}
        onNodesChange={onNodesChange}
        onConnect={handleConnect}
        onEdgeClick={handleEdgeClick}
        onEdgeContextMenu={handleEdgeContextMenu}
        onPaneContextMenu={handlePaneContextMenu}
        connectionMode={ConnectionMode.Loose}
        nodesDraggable
        nodesConnectable
        elementsSelectable
        fitView
        fitViewOptions={{ padding: 0.14, minZoom: 0.25, maxZoom: 1.1 }}
        minZoom={0.2}
        maxZoom={1.8}
        colorMode="dark"
        proOptions={{ hideAttribution: true }}
      >
        <Background color="#252b3b" gap={20} />
        <Controls position="bottom-left" />
        {showMiniMap && (
          <MiniMap
            position="bottom-right"
            pannable
            zoomable
            style={{ background: '#151821', border: '1px solid #30374b', width: 150, height: 100 }}
            maskColor="rgba(13, 17, 23, 0.65)"
            nodeColor={(n) => {
              const tbl = (n.data as TableNodeData | undefined)?.table;
              if (tbl?.calculationGroup) return '#d29922';
              if (tbl?.tableGroup?.toLowerCase().includes('fact') || (tbl?.measures.length ?? 0) >= 3) return '#2ea8ff';
              return '#3fb950';
            }}
          />
        )}
      </ReactFlow>

      <ContextMenu menu={ctxMenu} onClose={() => setCtxMenu(null)} />
    </div>
  );
};

export const DiagramView: React.FC<Props> = (props) => (
  <ReactFlowProvider>
    <DiagramCanvasInner {...props} />
  </ReactFlowProvider>
);
