import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import * as VTable from '@visactor/vtable';
import {
  TableProperties,
  Download,
  FileSpreadsheet,
  Code2,
  Play,
  GripVertical,
  Calculator,
  Columns3,
  X,
  ArrowLeftRight,
  Trash2,
  Search,
  PanelLeftClose,
  PanelLeftOpen,
  Plus,
} from 'lucide-react';
import { api } from '../api/client';
import { useI18n } from '../i18n/I18nContext';
import { UiSelect } from './UiSelect';
import type { PivotGridResult, TabularModel } from '../types/tabular';

interface Props {
  model: TabularModel;
}

interface DimField {
  tableName: string;
  columnName: string;
  dataType: string;
}

interface DragPayload {
  kind: 'dimension' | 'measure';
  source: 'pool' | 'rows' | 'columns' | 'values';
  tableName?: string;
  columnName?: string;
  measureName?: string;
  index?: number;
}

const isSystemRowNumber = (name: string, colType?: string) =>
  colType === 'RowNumber' || name.startsWith('RowNumber-');

const dimKey = (f: { tableName: string; columnName: string }) => `${f.tableName}.${f.columnName}`;

export const PivotGridWorkspace: React.FC<Props> = ({ model }) => {
  const { locale, t, localizeDomain } = useI18n();

  const dimFields: DimField[] = useMemo(() => {
    const raw = model.tables
      .filter((tb) => !tb.calculationGroup)
      .flatMap((tb) =>
        tb.columns
          .filter(
            (c) =>
              !c.isHidden &&
              !isSystemRowNumber(c.name, c.columnType) &&
              c.dataType !== 'Decimal' &&
              c.dataType !== 'Double' &&
              !c.isKey &&
              !c.name.endsWith('Key') &&
              !c.name.endsWith('Id'),
          )
          .map((c) => ({ tableName: tb.name, columnName: c.name, dataType: c.dataType })),
      );
    const score = (col: string) =>
      /category/i.test(col) ? 0 : /region|country/i.test(col) ? 1 : /year/i.test(col) ? 2 : /segment|subcategory|quarter/i.test(col) ? 3 : 4;
    return raw.sort((a, b) => score(a.columnName) - score(b.columnName));
  }, [model]);

  const allMeasures = useMemo(() => model.tables.flatMap((tb) => tb.measures.map((m) => m.name)), [model]);

  const pickDefaultRows = useCallback(() => {
    return dimFields.length > 0 ? [{ tableName: dimFields[0].tableName, columnName: dimFields[0].columnName }] : [];
  }, [dimFields]);

  const pickDefaultCols = useCallback(() => {
    if (dimFields.length < 2) return [];
    const second = dimFields.find((f) => f.tableName !== dimFields[0].tableName) ?? dimFields[1];
    return second ? [{ tableName: second.tableName, columnName: second.columnName }] : [];
  }, [dimFields]);

  const pickDefaultMeasures = useCallback(() => {
    const preferred = allMeasures.filter((m) => /sales|profit|margin|amount|order/i.test(m));
    return (preferred.length > 0 ? preferred : allMeasures).slice(0, 2);
  }, [allMeasures]);

  const [selectedRows, setSelectedRows] = useState<{ tableName: string; columnName: string }[]>(pickDefaultRows);
  const [selectedCols, setSelectedCols] = useState<{ tableName: string; columnName: string }[]>(pickDefaultCols);
  const [selectedMeasures, setSelectedMeasures] = useState<string[]>(pickDefaultMeasures);
  const [condFmt, setCondFmt] = useState<'bars' | 'heat' | 'none'>('bars');
  const [indicatorsAsCol, setIndicatorsAsCol] = useState(true);
  const [showTotals, setShowTotals] = useState(true);
  const [showDax, setShowDax] = useState(false);
  const [showFields, setShowFields] = useState(true);
  const [fieldFilter, setFieldFilter] = useState('');
  const [dragOverZone, setDragOverZone] = useState<'rows' | 'columns' | 'values' | null>(null);
  const [result, setResult] = useState<PivotGridResult | null>(null);
  const [error, setError] = useState<string | null>(null);

  const vtableHostRef = useRef<HTMLDivElement | null>(null);
  const vtableInstanceRef = useRef<VTable.PivotTable | null>(null);

  // Reset shelves when active semantic model switches
  useEffect(() => {
    setSelectedRows(pickDefaultRows());
    setSelectedCols(pickDefaultCols());
    setSelectedMeasures(pickDefaultMeasures());
  }, [model.id, model.name, pickDefaultRows, pickDefaultCols, pickDefaultMeasures]);

  const validRows = useMemo(
    () => selectedRows.filter((r) => dimFields.some((f) => f.tableName === r.tableName && f.columnName === r.columnName)),
    [selectedRows, dimFields],
  );
  const validCols = useMemo(
    () => selectedCols.filter((c) => dimFields.some((f) => f.tableName === c.tableName && f.columnName === c.columnName)),
    [selectedCols, dimFields],
  );
  const validMeasures = useMemo(
    () => selectedMeasures.filter((m) => allMeasures.includes(m)),
    [selectedMeasures, allMeasures],
  );

  const runPivot = useCallback(async () => {
    if (validMeasures.length === 0) {
      setResult(null);
      return;
    }
    setError(null);
    try {
      const res = await api.runPivotQuery(validRows, validCols, validMeasures);
      setResult(res);
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    }
  }, [validRows, validCols, validMeasures]);

  useEffect(() => {
    runPivot();
  }, [runPivot, model.id]);

  // Build VTable PivotTable options & render onto HTML5 Canvas
  useEffect(() => {
    const host = vtableHostRef.current;
    if (!host) return;

    if (vtableInstanceRef.current) {
      vtableInstanceRef.current.release();
      vtableInstanceRef.current = null;
    }

    if (!result || validMeasures.length === 0) return;

    const allDims = [...validRows, ...validCols];
    const records: Record<string, unknown>[] = result.dataRows.map((row) => {
      const rec: Record<string, unknown> = {};
      allDims.forEach((d, idx) => {
        rec[dimKey(d)] = row[idx] == null ? '' : String(row[idx]);
      });
      validMeasures.forEach((m, idx) => {
        const raw = row[allDims.length + idx];
        const num = typeof raw === 'number' ? raw : raw == null ? null : Number(raw);
        rec[m] = num !== null && !Number.isNaN(num) ? num : raw;
      });
      return rec;
    });

    // Compute per-measure max for Data Bars / Heat Map normalization
    const measureMax: Record<string, number> = {};
    for (const m of validMeasures) {
      let mx = 0;
      for (const rec of records) {
        const v = Number(rec[m]);
        if (!Number.isNaN(v) && Math.abs(v) > mx) mx = Math.abs(v);
      }
      measureMax[m] = mx || 1;
    }

    const formatCellVal = (m: string, val: unknown): string => {
      if (val === null || val === undefined || val === '') return '';
      const n = Number(val);
      if (Number.isNaN(n)) return String(val);
      if (m.includes('%')) {
        // Handle both ratio (0.48) and already-percentage (48.0) gracefully
        const pct = Math.abs(n) <= 2 ? n * 100 : n;
        return `${pct.toFixed(1)}%`;
      }
      return n.toLocaleString(locale === 'zh-CN' ? 'zh-CN' : 'en-US', { maximumFractionDigits: 2 });
    };

    const indicators: VTable.TYPES.IIndicator[] = validMeasures.map((m) => {
      const base: VTable.TYPES.IIndicator = {
        indicatorKey: m,
        title: m,
        width: 'auto',
        minWidth: 108,
        showSort: true,
        format: (val: unknown) => formatCellVal(m, val),
        headerStyle: {
          color: '#a5d6ff',
          fontWeight: 'bold',
          textAlign: 'right',
        },
        style: {
          textAlign: 'right',
          fontFamily: 'Cascadia Code, JetBrains Mono, Consolas, monospace',
          fontSize: 12.5,
          bgColor:
            condFmt === 'heat'
              ? (args) => {
                  const v = Number(args.dataValue);
                  if (Number.isNaN(v)) return '#0f1218';
                  const ratio = Math.max(0, Math.min(1, Math.abs(v) / measureMax[m]));
                  return `rgba(46, 168, 255, ${(0.06 + ratio * 0.36).toFixed(2)})`;
                }
              : undefined,
        },
      };

      if (condFmt === 'bars') {
        return {
          ...base,
          cellType: 'progressbar',
          min: 0,
          max: measureMax[m],
          barType: 'default',
          style: {
            ...base.style,
            barColor: 'rgba(46, 168, 255, 0.28)',
            barHeight: 20,
            barBottom: 5,
            barAxisColor: 'transparent',
            showBar: true,
          },
        } as VTable.TYPES.IIndicator;
      }
      return base;
    });

    const aggregationRules: VTable.TYPES.AggregationRules = validMeasures.map((m) => ({
      indicatorKey: m,
      field: m,
      aggregationType: m.includes('%') ? VTable.TYPES.AggregationType.AVG : VTable.TYPES.AggregationType.SUM,
    }));

    const rowsCfg: VTable.TYPES.IDimension[] = validRows.map((r) => ({
      dimensionKey: dimKey(r),
      title: `${r.tableName}.${r.columnName}`,
      width: 'auto',
      minWidth: 110,
      headerStyle: {
        color: '#e6edf3',
        fontWeight: 600,
      },
    }));

    const colsCfg: VTable.TYPES.IDimension[] = validCols.map((c) => ({
      dimensionKey: dimKey(c),
      title: `${c.tableName}.${c.columnName}`,
      width: 'auto',
      minWidth: 100,
      headerStyle: {
        color: '#e2c8ff',
        fontWeight: 600,
        textAlign: 'center',
      },
    }));

    const darkTheme = VTable.themes.DARK.extends({
      underlayBackgroundColor: '#0f1218',
      defaultStyle: {
        fontFamily: 'Segoe UI, Microsoft YaHei, Inter, sans-serif',
        fontSize: 12.5,
        color: '#e6edf3',
        bgColor: '#0f1218',
        borderColor: '#262c38',
        borderLineWidth: 1,
      },
      headerStyle: {
        bgColor: '#161a22',
        color: '#c9d1d9',
        fontSize: 12.5,
        fontWeight: 'bold',
        borderColor: '#2d3544',
        hover: { cellBgColor: '#1f2633' },
      },
      rowHeaderStyle: {
        bgColor: '#141821',
        color: '#e6edf3',
        fontSize: 12.5,
        borderColor: '#262c38',
        hover: { cellBgColor: '#1f2633' },
      },
      cornerHeaderStyle: {
        bgColor: '#1a202c',
        color: '#8b949e',
        fontSize: 12,
        fontWeight: 'bold',
        borderColor: '#2d3544',
      },
      bodyStyle: {
        bgColor: (args) => (args.row % 2 === 0 ? '#0f1218' : '#12161e'),
        color: '#e6edf3',
        borderColor: '#222834',
        hover: {
          cellBgColor: '#1d2a3d',
          inlineRowBgColor: 'rgba(46, 168, 255, 0.08)',
          inlineColumnBgColor: 'rgba(46, 168, 255, 0.06)',
        },
      },
      selectionStyle: {
        cellBorderColor: '#2ea8ff',
        cellBorderLineWidth: 1.5,
        cellBgColor: 'rgba(46, 168, 255, 0.14)',
      },
      frameStyle: {
        borderColor: '#262c38',
        borderLineWidth: 1,
      },
      scrollStyle: {
        visible: 'scrolling',
        scrollRailColor: 'rgba(22, 26, 34, 0.6)',
        scrollSliderColor: 'rgba(139, 148, 158, 0.45)',
        width: 8,
      },
    });

    const option: VTable.PivotTableConstructorOptions = {
      records,
      rows: rowsCfg,
      columns: colsCfg,
      indicators,
      indicatorsAsCol,
      hideIndicatorName: false,
      indicatorTitle: t.pivotDropValues,
      corner: {
        titleOnDimension: validRows.length > 0 ? 'row' : 'column',
      },
      dataConfig: {
        aggregationRules,
        totals: showTotals
          ? {
              row: {
                showGrandTotals: validRows.length > 0,
                showSubTotals: validRows.length > 1,
                subTotalsDimensions: validRows.slice(0, -1).map(dimKey),
                grandTotalLabel: t.pivotGrandTotal,
                subTotalLabel: t.pivotSubTotal,
              },
              column: {
                showGrandTotals: validCols.length > 0,
                showSubTotals: validCols.length > 1,
                subTotalsDimensions: validCols.slice(0, -1).map(dimKey),
                grandTotalLabel: t.pivotGrandTotal,
                subTotalLabel: t.pivotSubTotal,
              },
            }
          : undefined,
      },
      widthMode: 'autoWidth',
      autoFillWidth: true,
      defaultRowHeight: 32,
      defaultHeaderRowHeight: 34,
      columnResizeMode: 'all',
      hover: { highlightMode: 'cross' },
      theme: darkTheme,
    };

    const instance = new VTable.PivotTable(host, option);
    vtableInstanceRef.current = instance;

    const ro = new ResizeObserver(() => {
      try {
        instance.resize();
      } catch {
        // ignore disposed resize callback
      }
    });
    ro.observe(host);

    return () => {
      ro.disconnect();
      instance.release();
      vtableInstanceRef.current = null;
    };
  }, [result, validRows, validCols, validMeasures, condFmt, indicatorsAsCol, showTotals, locale, t.pivotDropValues, t.pivotGrandTotal, t.pivotSubTotal]);

  // Drag & Drop Helpers
  const handleDragStart = (e: React.DragEvent, payload: DragPayload) => {
    e.dataTransfer.setData('application/x-tabular-pivot', JSON.stringify(payload));
    e.dataTransfer.effectAllowed = 'move';
  };

  const handleDropOnZone = (e: React.DragEvent, targetZone: 'rows' | 'columns' | 'values') => {
    e.preventDefault();
    setDragOverZone(null);
    const raw = e.dataTransfer.getData('application/x-tabular-pivot');
    if (!raw) return;
    let payload: DragPayload;
    try {
      payload = JSON.parse(raw) as DragPayload;
    } catch {
      return;
    }

    if (targetZone === 'values') {
      if (payload.kind !== 'measure' || !payload.measureName) return;
      const mName = payload.measureName;
      setSelectedMeasures((prev) => (prev.includes(mName) ? prev : [...prev, mName]));
      return;
    }

    if (payload.kind !== 'dimension' || !payload.tableName || !payload.columnName) return;
    const item = { tableName: payload.tableName, columnName: payload.columnName };
    const k = dimKey(item);

    if (targetZone === 'rows') {
      setSelectedCols((prev) => prev.filter((x) => dimKey(x) !== k));
      setSelectedRows((prev) => (prev.some((x) => dimKey(x) === k) ? prev : [...prev, item]));
    } else if (targetZone === 'columns') {
      setSelectedRows((prev) => prev.filter((x) => dimKey(x) !== k));
      setSelectedCols((prev) => (prev.some((x) => dimKey(x) === k) ? prev : [...prev, item]));
    }
  };

  const handleSwapAxes = () => {
    const r = [...selectedRows];
    const c = [...selectedCols];
    setSelectedRows(c);
    setSelectedCols(r);
  };

  const handleClearAxes = () => {
    setSelectedRows([]);
    setSelectedCols([]);
    setSelectedMeasures([]);
    setResult(null);
  };

  const quickAddDim = (f: DimField, target: 'rows' | 'columns') => {
    const k = dimKey(f);
    if (target === 'rows') {
      setSelectedCols((prev) => prev.filter((x) => dimKey(x) !== k));
      setSelectedRows((prev) => (prev.some((x) => dimKey(x) === k) ? prev : [...prev, { tableName: f.tableName, columnName: f.columnName }]));
    } else {
      setSelectedRows((prev) => prev.filter((x) => dimKey(x) !== k));
      setSelectedCols((prev) => (prev.some((x) => dimKey(x) === k) ? prev : [...prev, { tableName: f.tableName, columnName: f.columnName }]));
    }
  };

  const quickAddMeasure = (name: string) => {
    setSelectedMeasures((prev) => (prev.includes(name) ? prev : [...prev, name]));
  };

  const downloadFile = async (format: 'xlsx' | 'csv') => {
    const resp = await fetch(`/api/pivot/export/${format}`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ rows: validRows, columns: validCols, measures: validMeasures }),
    });
    const blob = await resp.blob();
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `${model.databaseName}_Pivot.${format}`;
    a.click();
    URL.revokeObjectURL(url);
  };

  const q = fieldFilter.trim().toLowerCase();
  const visibleDims = q ? dimFields.filter((d) => `${d.tableName}.${d.columnName}`.toLowerCase().includes(q)) : dimFields;
  const visibleMeasures = q ? allMeasures.filter((m) => m.toLowerCase().includes(q)) : allMeasures;

  const usedDimKeys = new Set([...validRows, ...validCols].map(dimKey));
  const usedMeasures = new Set(validMeasures);

  return (
    <div className="pivot-workbench">
      {/* Top Pivot Toolbar */}
      <div className="panel-header" style={{ background: 'var(--bg-elevated)', flexWrap: 'wrap', height: 'auto', padding: '5px 10px', gap: 6 }}>
        <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
          <button className="btn" style={{ height: 26, fontSize: 12 }} onClick={() => setShowFields((s) => !s)}>
            {showFields ? <PanelLeftClose size={13} /> : <PanelLeftOpen size={13} />}
            {showFields ? t.pivotHideFields : t.pivotShowFields}
          </button>
          <TableProperties size={14} color="#2ea8ff" />
          <span>{t.pivotGrid} (VTable)</span>
          {result && (
            <span style={{ fontSize: 11.5, color: result.executionMode.startsWith('Live') ? 'var(--success)' : 'var(--text-muted)', fontWeight: result.executionMode.startsWith('Live') ? 600 : 400 }}>
              {localizeDomain(result.executionMode)} · {result.dataRows.length} · {result.elapsedMilliseconds}ms
            </span>
          )}
        </div>
        <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap', alignItems: 'center' }}>
          <UiSelect
            value={condFmt}
            onChange={(v) => setCondFmt(v as 'bars' | 'heat' | 'none')}
            style={{ height: 26, minWidth: 128 }}
            options={[
              { value: 'bars', label: t.condFmtBars },
              { value: 'heat', label: t.condFmtHeat },
              { value: 'none', label: t.condFmtNone },
            ]}
          />
          <button className="btn" style={{ height: 26 }} onClick={() => setIndicatorsAsCol((v) => !v)}>
            {indicatorsAsCol ? t.pivotIndicatorsCol : t.pivotIndicatorsRow}
          </button>
          <label style={{ display: 'inline-flex', alignItems: 'center', gap: 4, fontSize: 12, color: 'var(--text-secondary)', cursor: 'pointer' }}>
            <input type="checkbox" checked={showTotals} onChange={(e) => setShowTotals(e.target.checked)} />
            {t.pivotShowTotals}
          </label>
          <button className="btn" style={{ height: 26 }} onClick={handleSwapAxes} title={t.pivotSwapAxes}>
            <ArrowLeftRight size={12} /> {t.pivotSwapAxes}
          </button>
          <button className="btn" style={{ height: 26 }} onClick={() => setShowDax((s) => !s)}><Code2 size={12} /> DAX</button>
          <button className="btn" style={{ height: 26 }} onClick={() => downloadFile('xlsx')}><FileSpreadsheet size={12} color="#3fb950" /> {t.exportXlsx}</button>
          <button className="btn" style={{ height: 26 }} onClick={() => downloadFile('csv')}><Download size={12} /> {t.exportCsv}</button>
          <button className="btn btn-primary" style={{ height: 26 }} onClick={runPivot}><Play size={12} /> {t.refresh}</button>
        </div>
      </div>

      <div className="pivot-body">
        {/* Left: Draggable Model Fields Panel */}
        {showFields && (
          <aside className="pivot-fields-panel">
            <div style={{ padding: '7px 8px', borderBottom: '1px solid var(--border)', display: 'flex', alignItems: 'center', gap: 6 }}>
              <Search size={13} color="var(--text-muted)" />
              <input
                className="input"
                style={{ width: '100%', padding: '3px 7px', fontSize: 12 }}
                placeholder={t.pivotFieldSearch}
                value={fieldFilter}
                onChange={(e) => setFieldFilter(e.target.value)}
              />
            </div>
            <div className="panel-scroll" style={{ padding: 8, display: 'flex', flexDirection: 'column', gap: 10 }}>
              {/* Dimensions */}
              <div>
                <div style={{ fontSize: 11, fontWeight: 700, color: 'var(--text-muted)', marginBottom: 5 }}>
                  {t.pivotDimsGroup}
                </div>
                <div style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
                  {visibleDims.map((f) => {
                    const k = dimKey(f);
                    const inUse = usedDimKeys.has(k);
                    return (
                      <div
                        key={k}
                        draggable
                        onDragStart={(e) => handleDragStart(e, { kind: 'dimension', source: 'pool', tableName: f.tableName, columnName: f.columnName })}
                        className={`pivot-field-chip ${inUse ? 'in-use' : ''}`}
                        title={`${f.tableName}.${f.columnName}`}
                      >
                        <GripVertical size={12} color="var(--text-muted)" style={{ flexShrink: 0 }} />
                        <Columns3 size={12} color="#56b6ff" style={{ flexShrink: 0 }} />
                        <span style={{ flex: 1, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                          <span style={{ color: 'var(--text-muted)' }}>{f.tableName}.</span>
                          {f.columnName}
                        </span>
                        <button
                          type="button"
                          className="pivot-pill-remove"
                          title={`+ ${t.pivotDropRows}`}
                          style={{ fontSize: 10, padding: '0 3px', color: '#a5d6ff' }}
                          onClick={() => quickAddDim(f, 'rows')}
                        >
                          R
                        </button>
                        <button
                          type="button"
                          className="pivot-pill-remove"
                          title={`+ ${t.pivotDropCols}`}
                          style={{ fontSize: 10, padding: '0 3px', color: '#e2c8ff' }}
                          onClick={() => quickAddDim(f, 'columns')}
                        >
                          C
                        </button>
                      </div>
                    );
                  })}
                </div>
              </div>

              {/* Measures */}
              <div>
                <div style={{ fontSize: 11, fontWeight: 700, color: 'var(--text-muted)', marginBottom: 5 }}>
                  {t.pivotMeasuresGroup}
                </div>
                <div style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
                  {visibleMeasures.map((m) => {
                    const inUse = usedMeasures.has(m);
                    return (
                      <div
                        key={m}
                        draggable
                        onDragStart={(e) => handleDragStart(e, { kind: 'measure', source: 'pool', measureName: m })}
                        className={`pivot-field-chip ${inUse ? 'in-use' : ''}`}
                        title={m}
                      >
                        <GripVertical size={12} color="var(--text-muted)" style={{ flexShrink: 0 }} />
                        <Calculator size={12} color="#3fb950" style={{ flexShrink: 0 }} />
                        <span style={{ flex: 1, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{m}</span>
                        <button
                          type="button"
                          className="pivot-pill-remove"
                          title={`+ ${t.pivotDropValues}`}
                          style={{ color: '#8ee69c' }}
                          onClick={() => quickAddMeasure(m)}
                        >
                          <Plus size={12} />
                        </button>
                      </div>
                    );
                  })}
                </div>
              </div>
            </div>
          </aside>
        )}

        {/* Right: Drop Shelves (Rows / Columns / Values) + VTable Canvas */}
        <div className="pivot-main">
          <div className="pivot-shelves">
            {/* ROWS SHELF */}
            <div
              className={`pivot-shelf ${dragOverZone === 'rows' ? 'drag-over' : ''}`}
              data-drop-zone="rows"
              onDragOver={(e) => { e.preventDefault(); setDragOverZone('rows'); }}
              onDragLeave={() => setDragOverZone((z) => (z === 'rows' ? null : z))}
              onDrop={(e) => handleDropOnZone(e, 'rows')}
            >
              <div className="pivot-shelf-header">
                <span>{t.pivotDropRows} ({validRows.length})</span>
              </div>
              <div className="pivot-shelf-pills">
                {validRows.length === 0 && (
                  <span style={{ fontSize: 11.5, color: 'var(--text-muted)' }}>{t.pivotDropHintDim}</span>
                )}
                {validRows.map((r, idx) => (
                  <span
                    key={dimKey(r)}
                    draggable
                    onDragStart={(e) => handleDragStart(e, { kind: 'dimension', source: 'rows', tableName: r.tableName, columnName: r.columnName, index: idx })}
                    className="pivot-pill row-pill"
                  >
                    <GripVertical size={11} />
                    {r.tableName}.{r.columnName}
                    <button
                      type="button"
                      className="pivot-pill-remove"
                      onClick={() => setSelectedRows((prev) => prev.filter((x) => dimKey(x) !== dimKey(r)))}
                    >
                      <X size={11} />
                    </button>
                  </span>
                ))}
              </div>
            </div>

            {/* COLUMNS SHELF */}
            <div
              className={`pivot-shelf ${dragOverZone === 'columns' ? 'drag-over' : ''}`}
              data-drop-zone="columns"
              onDragOver={(e) => { e.preventDefault(); setDragOverZone('columns'); }}
              onDragLeave={() => setDragOverZone((z) => (z === 'columns' ? null : z))}
              onDrop={(e) => handleDropOnZone(e, 'columns')}
            >
              <div className="pivot-shelf-header">
                <span>{t.pivotDropCols} ({validCols.length})</span>
              </div>
              <div className="pivot-shelf-pills">
                {validCols.length === 0 && (
                  <span style={{ fontSize: 11.5, color: 'var(--text-muted)' }}>{t.pivotDropHintDim}</span>
                )}
                {validCols.map((c, idx) => (
                  <span
                    key={dimKey(c)}
                    draggable
                    onDragStart={(e) => handleDragStart(e, { kind: 'dimension', source: 'columns', tableName: c.tableName, columnName: c.columnName, index: idx })}
                    className="pivot-pill col-pill"
                  >
                    <GripVertical size={11} />
                    {c.tableName}.{c.columnName}
                    <button
                      type="button"
                      className="pivot-pill-remove"
                      onClick={() => setSelectedCols((prev) => prev.filter((x) => dimKey(x) !== dimKey(c)))}
                    >
                      <X size={11} />
                    </button>
                  </span>
                ))}
              </div>
            </div>

            {/* VALUES SHELF */}
            <div
              className={`pivot-shelf ${dragOverZone === 'values' ? 'drag-over' : ''}`}
              data-drop-zone="values"
              onDragOver={(e) => { e.preventDefault(); setDragOverZone('values'); }}
              onDragLeave={() => setDragOverZone((z) => (z === 'values' ? null : z))}
              onDrop={(e) => handleDropOnZone(e, 'values')}
            >
              <div className="pivot-shelf-header">
                <span>{t.pivotDropValues} ({validMeasures.length})</span>
                {(validRows.length > 0 || validCols.length > 0 || validMeasures.length > 0) && (
                  <button
                    type="button"
                    className="pivot-pill-remove"
                    title={t.pivotClearAxes}
                    onClick={handleClearAxes}
                  >
                    <Trash2 size={11} />
                  </button>
                )}
              </div>
              <div className="pivot-shelf-pills">
                {validMeasures.length === 0 && (
                  <span style={{ fontSize: 11.5, color: 'var(--text-muted)' }}>{t.pivotDropHintVal}</span>
                )}
                {validMeasures.map((m, idx) => (
                  <span
                    key={m}
                    draggable
                    onDragStart={(e) => handleDragStart(e, { kind: 'measure', source: 'values', measureName: m, index: idx })}
                    className="pivot-pill val-pill"
                  >
                    <GripVertical size={11} />
                    {m}
                    <button
                      type="button"
                      className="pivot-pill-remove"
                      onClick={() => setSelectedMeasures((prev) => prev.filter((x) => x !== m))}
                    >
                      <X size={11} />
                    </button>
                  </span>
                ))}
              </div>
            </div>
          </div>

          {error && (
            <div className="sev-error" style={{ padding: '8px 12px', borderBottom: '1px solid var(--border)', fontSize: 12 }}>
              {error}
            </div>
          )}

          {showDax && result && (
            <pre className="mono" style={{ margin: 0, padding: '8px 12px', background: '#0b0d12', borderBottom: '1px solid var(--border)', fontSize: 12, color: '#a5d6ff', maxHeight: 120, overflow: 'auto', flexShrink: 0 }}>
              {result.generatedDax}
            </pre>
          )}

          {/* VisActor VTable PivotTable Canvas Host */}
          <div className="vtable-host">
            {validMeasures.length === 0 ? (
              <div style={{ height: '100%', display: 'flex', alignItems: 'center', justifyContent: 'center', color: 'var(--text-muted)', padding: 24, textAlign: 'center' }}>
                {t.pivotEmptyState}
              </div>
            ) : (
              <div ref={vtableHostRef} style={{ width: '100%', height: '100%' }} />
            )}
          </div>
        </div>
      </div>
    </div>
  );
};
