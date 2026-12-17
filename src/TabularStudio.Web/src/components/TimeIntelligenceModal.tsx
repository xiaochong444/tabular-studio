import React, { useMemo, useState } from 'react';
import { X, Calendar, Sparkles, AlertTriangle } from 'lucide-react';
import { api } from '../api/client';
import { useI18n } from '../i18n/I18nContext';
import { UiSelect } from './UiSelect';
import type { TabularMeasure, TabularModel } from '../types/tabular';

type TiMetricKey = 'YTD' | 'QTD' | 'MTD' | 'PY' | 'YoY' | 'YoY %' | 'PM' | 'MoM' | 'MoM %';

interface TiMetricSpec {
  key: TiMetricKey;
  enSuffix: string;
  zhSuffix: string;
  group: 'cum' | 'yoy' | 'mom';
  isPercent?: boolean;
  buildDax: (baseExpr: string, dateRef: string) => string;
}

const TI_METRICS: TiMetricSpec[] = [
  {
    key: 'YTD',
    enSuffix: 'YTD',
    zhSuffix: '年初至今',
    group: 'cum',
    buildDax: (b, d) => `CALCULATE(${b}, DATESYTD(${d}))`,
  },
  {
    key: 'QTD',
    enSuffix: 'QTD',
    zhSuffix: '季初至今',
    group: 'cum',
    buildDax: (b, d) => `CALCULATE(${b}, DATESQTD(${d}))`,
  },
  {
    key: 'MTD',
    enSuffix: 'MTD',
    zhSuffix: '月初至今',
    group: 'cum',
    buildDax: (b, d) => `CALCULATE(${b}, DATESMTD(${d}))`,
  },
  {
    key: 'PY',
    enSuffix: 'PY',
    zhSuffix: '去年同期',
    group: 'yoy',
    buildDax: (b, d) => `CALCULATE(${b}, SAMEPERIODLASTYEAR(${d}))`,
  },
  {
    key: 'YoY',
    enSuffix: 'YoY',
    zhSuffix: '同比增减',
    group: 'yoy',
    buildDax: (b, d) =>
      `VAR _Curr = ${b}\nVAR _PY = CALCULATE(${b}, SAMEPERIODLASTYEAR(${d}))\nRETURN IF(NOT ISBLANK(_Curr) && NOT ISBLANK(_PY), _Curr - _PY)`,
  },
  {
    key: 'YoY %',
    enSuffix: 'YoY %',
    zhSuffix: '同比增长率',
    group: 'yoy',
    isPercent: true,
    buildDax: (b, d) =>
      `VAR _Curr = ${b}\nVAR _PY = CALCULATE(${b}, SAMEPERIODLASTYEAR(${d}))\nRETURN DIVIDE(_Curr - _PY, _PY)`,
  },
  {
    key: 'PM',
    enSuffix: 'PM',
    zhSuffix: '上月同期',
    group: 'mom',
    buildDax: (b, d) => `CALCULATE(${b}, DATEADD(${d}, -1, MONTH))`,
  },
  {
    key: 'MoM',
    enSuffix: 'MoM',
    zhSuffix: '环比增减',
    group: 'mom',
    buildDax: (b, d) =>
      `VAR _Curr = ${b}\nVAR _PM = CALCULATE(${b}, DATEADD(${d}, -1, MONTH))\nRETURN IF(NOT ISBLANK(_Curr) && NOT ISBLANK(_PM), _Curr - _PM)`,
  },
  {
    key: 'MoM %',
    enSuffix: 'MoM %',
    zhSuffix: '环比增长率',
    group: 'mom',
    isPercent: true,
    buildDax: (b, d) =>
      `VAR _Curr = ${b}\nVAR _PM = CALCULATE(${b}, DATEADD(${d}, -1, MONTH))\nRETURN DIVIDE(_Curr - _PM, _PM)`,
  },
];

interface Props {
  model: TabularModel;
  initialMeasure?: TabularMeasure | null;
  initialMode?: 'measures' | 'calcgroup';
  onClose: () => void;
  onGenerated: () => Promise<void>;
  onToast: (msg: string) => void;
}

const csEscape = (s: string) => s.replace(/\\/g, '\\\\').replace(/"/g, '\\"').replace(/\r?\n/g, '\\n');

export const TimeIntelligenceModal: React.FC<Props> = ({
  model,
  initialMeasure,
  initialMode = 'measures',
  onClose,
  onGenerated,
  onToast,
}) => {
  const { locale, t, fmt } = useI18n();

  const dateCols = useMemo(() => {
    const list = model.tables.flatMap((tb) =>
      tb.columns
        .filter((c) => c.dataType === 'DateTime')
        .map((c) => ({
          ref: `'${tb.name}'[${c.name}]`,
          label: `'${tb.name}'[${c.name}]${tb.dataCategory === 'Time' || /date/i.test(tb.name) ? ' ★' : ''}`,
          isDateTable: tb.dataCategory === 'Time' || /date/i.test(tb.name),
        })),
    );
    return list.sort((a, b) => Number(b.isDateTable) - Number(a.isDateTable));
  }, [model]);

  const allMeasures = useMemo(
    () => model.tables.flatMap((tb) => tb.measures.map((m) => ({ ...m, tableName: tb.name }))),
    [model],
  );

  const [mode, setMode] = useState<'measures' | 'calcgroup'>(
    initialMode === 'calcgroup' || allMeasures.length === 0 ? 'calcgroup' : 'measures',
  );
  const [measureId, setMeasureId] = useState(initialMeasure?.id ?? allMeasures[0]?.id ?? '');
  const [dateRef, setDateRef] = useState(dateCols[0]?.ref ?? '');
  const [suffixStyle, setSuffixStyle] = useState<'en' | 'zh'>(locale === 'zh-CN' ? 'en' : 'en');
  const [selectedKeys, setSelectedKeys] = useState<TiMetricKey[]>(TI_METRICS.map((x) => x.key));
  const [cgName, setCgName] = useState('Time Intelligence');
  const [running, setRunning] = useState(false);
  const [err, setErr] = useState('');

  const activeMeasure = allMeasures.find((m) => m.id === measureId) ?? allMeasures[0];

  const toggleMetric = (k: TiMetricKey) => {
    setSelectedKeys((prev) => (prev.includes(k) ? prev.filter((x) => x !== k) : [...prev, k]));
  };

  const chosenSpecs = TI_METRICS.filter((spec) => selectedKeys.includes(spec.key));

  const previewText = useMemo(() => {
    if (!dateRef || chosenSpecs.length === 0) return '';
    const sample = chosenSpecs.find((s) => s.key === 'YoY %') ?? chosenSpecs[0];
    const base = mode === 'calcgroup' ? 'SELECTEDMEASURE()' : `[${activeMeasure?.name ?? 'Net Sales'}]`;
    const suffix = suffixStyle === 'zh' ? sample.zhSuffix : sample.enSuffix;
    const title = mode === 'calcgroup' ? suffix : `${activeMeasure?.name ?? 'Net Sales'} ${suffix}`;
    return `${title} =\n${sample.buildDax(base, dateRef)}`;
  }, [dateRef, chosenSpecs, mode, activeMeasure, suffixStyle]);

  const handleGenerate = async () => {
    if (!dateRef || chosenSpecs.length === 0) return;
    setRunning(true);
    setErr('');
    try {
      let script = '';
      let txName = '';

      if (mode === 'measures') {
        if (!activeMeasure) return;
        const folder = activeMeasure.displayFolder
          ? `${activeMeasure.displayFolder}\\Time Intelligence`
          : 'Time Intelligence';
        const numFmt = activeMeasure.formatString || '#,0.00';
        const lines = chosenSpecs.map((spec) => {
          const suffix = suffixStyle === 'zh' ? spec.zhSuffix : spec.enSuffix;
          const mName = `${activeMeasure.name} ${suffix}`;
          const dax = spec.buildDax(`[${activeMeasure.name}]`, dateRef);
          const fmtStr = spec.isPercent ? '+0.0%;-0.0%;0.0%' : numFmt;
          return `Add("${csEscape(mName)}", "${csEscape(dax)}", "${csEscape(fmtStr)}");`;
        });

        txName = `Time Intelligence Measures for [${activeMeasure.name}]`;
        script = `
var tbl = Model.GetTable("${csEscape(activeMeasure.tableName)}");
if (tbl == null) return;
int created = 0;
void Add(string name, string dax, string fmt)
{
    if (tbl.Measures.Any(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return;
    tbl.AddMeasure(name, FormatDax(dax), "${csEscape(folder)}", fmt);
    created++;
}
${lines.join('\n')}
Info($"Created {created} measure(s).");
`;
      } else {
        const cleanCg = cgName.trim() || 'Time Intelligence';
        const lines = chosenSpecs.map((spec) => {
          const itemLabel = suffixStyle === 'zh' ? spec.zhSuffix : spec.enSuffix;
          const dax = spec.buildDax('SELECTEDMEASURE()', dateRef);
          const fmtArg = spec.isPercent ? ', formatStringExpression: "\\"+0.0%;-0.0%;0.0%\\""' : '';
          return `if (!cg.CalculationItems.Any(i => i.Name.Equals("${csEscape(itemLabel)}", StringComparison.OrdinalIgnoreCase))) { cg.AddItem("${csEscape(itemLabel)}", FormatDax("${csEscape(dax)}")${fmtArg}); created++; }`;
        });
        txName = `Time Intelligence Calculation Group '${cleanCg}'`;
        script = `
Model.DiscourageImplicitMeasures = true;
var cgTable = Model.GetTable("${csEscape(cleanCg)}") ?? Model.AddCalculationGroup("${csEscape(cleanCg)}", precedence: 10, columnName: "Time Calculation");
cgTable.TableGroup = "Calculation Groups";
var cg = cgTable.CalculationGroup!;
int created = 0;
if (!cg.CalculationItems.Any(i => i.Name.Equals("Current", StringComparison.OrdinalIgnoreCase))) { cg.AddItem("Current", "SELECTEDMEASURE()"); created++; }
${lines.join('\n')}
Info($"Updated Calculation Group with {created} item(s).");
`;
      }

      const res = await api.executeScript(script, activeMeasure ? [activeMeasure.id] : [], txName);
      if (!res.success) {
        setErr(res.runtimeError || res.compileErrors.map((e) => e.message).join('; ') || 'Generation failed.');
        return;
      }

      const addedCount = res.diff?.addedCount ?? chosenSpecs.length;
      await onGenerated();
      onToast(fmt(t.toastTiGenerated, addedCount));
      onClose();
    } catch (e) {
      setErr(e instanceof Error ? e.message : String(e));
    } finally {
      setRunning(false);
    }
  };

  return (
    <div className="modal-backdrop" onClick={onClose}>
      <div className="modal-card" style={{ width: 660 }} onClick={(e) => e.stopPropagation()}>
        <div className="panel-header">
          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
            <Calendar size={15} color="#2ea8ff" /> {t.modalTiTitle}
          </span>
          <button className="btn-ghost" style={{ border: 'none', cursor: 'pointer' }} onClick={onClose}><X size={16} /></button>
        </div>

        <div className="modal-body">
          {/* Mode Switch */}
          <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
            <button
              type="button"
              className={`btn ${mode === 'measures' ? 'btn-primary' : ''}`}
              disabled={allMeasures.length === 0}
              onClick={() => setMode('measures')}
            >
              <Sparkles size={13} /> {t.tiModeExplicit}
            </button>
            <button
              type="button"
              className={`btn ${mode === 'calcgroup' ? 'btn-primary' : ''}`}
              onClick={() => setMode('calcgroup')}
            >
              <Calendar size={13} /> {t.tiModeCalcGroup}
            </button>
          </div>

          {dateCols.length === 0 && (
            <div style={{ padding: '8px 10px', borderRadius: 5, background: 'rgba(210, 153, 34, 0.12)', border: '1px solid rgba(210, 153, 34, 0.4)', color: 'var(--warning)', fontSize: 12, display: 'flex', alignItems: 'center', gap: 8 }}>
              <AlertTriangle size={14} style={{ flexShrink: 0 }} />
              <span>{t.tiNoDateColWarn}</span>
            </div>
          )}

          {mode === 'measures' ? (
            <div className="prop-row">
              <span className="prop-label">{t.tiBaseMeasureLabel}</span>
              <UiSelect
                value={measureId}
                onChange={setMeasureId}
                style={{ width: '100%' }}
                options={allMeasures.map((m) => ({ value: m.id, label: `${m.tableName}[${m.name}]` }))}
              />
            </div>
          ) : (
            <div className="prop-row">
              <span className="prop-label">{t.propName}</span>
              <input className="input" value={cgName} onChange={(e) => setCgName(e.target.value)} />
            </div>
          )}

          <div className="prop-row">
            <span className="prop-label">{t.tiDateColLabel}</span>
            <UiSelect
              value={dateRef}
              onChange={setDateRef}
              style={{ width: '100%' }}
              options={dateCols.map((d) => ({ value: d.ref, label: d.label }))}
            />
          </div>

          <div className="prop-row">
            <span className="prop-label">{t.tiSuffixStyleLabel}</span>
            <UiSelect
              value={suffixStyle}
              onChange={(v) => setSuffixStyle(v as 'en' | 'zh')}
              style={{ width: '100%' }}
              options={[
                { value: 'en', label: t.tiStyleEn },
                { value: 'zh', label: t.tiStyleZh },
              ]}
            />
          </div>

          {/* Metric Checkboxes + Quick Presets */}
          <div style={{ padding: 10, borderRadius: 6, border: '1px solid var(--border)', background: 'var(--bg-canvas)', display: 'flex', flexDirection: 'column', gap: 8 }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 6 }}>
              <span style={{ fontSize: 12, fontWeight: 700, color: 'var(--text-secondary)' }}>{t.tiSelectMetricsLabel}</span>
              <div style={{ display: 'flex', gap: 5 }}>
                <button type="button" className="btn" style={{ height: 22, fontSize: 11.5 }} onClick={() => setSelectedKeys(TI_METRICS.map((x) => x.key))}>
                  {t.tiPresetAll}
                </button>
                <button type="button" className="btn" style={{ height: 22, fontSize: 11.5 }} onClick={() => setSelectedKeys(['YTD', 'QTD', 'MTD'])}>
                  {t.tiPresetCumulative}
                </button>
                <button type="button" className="btn" style={{ height: 22, fontSize: 11.5 }} onClick={() => setSelectedKeys(['PY', 'YoY', 'YoY %', 'PM', 'MoM', 'MoM %'])}>
                  {t.tiPresetGrowth}
                </button>
              </div>
            </div>

            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, minmax(0, 1fr))', gap: 6 }}>
              {TI_METRICS.map((spec) => {
                const checked = selectedKeys.includes(spec.key);
                return (
                  <label
                    key={spec.key}
                    style={{
                      display: 'flex',
                      alignItems: 'center',
                      gap: 7,
                      padding: '5px 8px',
                      borderRadius: 5,
                      border: `1px solid ${checked ? 'rgba(46, 168, 255, 0.45)' : 'var(--border)'}`,
                      background: checked ? 'rgba(46, 168, 255, 0.1)' : 'var(--bg-panel)',
                      fontSize: 12,
                      cursor: 'pointer',
                    }}
                  >
                    <input type="checkbox" checked={checked} onChange={() => toggleMetric(spec.key)} />
                    <span>
                      <strong>{spec.enSuffix}</strong>{' '}
                      <span style={{ color: 'var(--text-secondary)', fontSize: 11.5 }}>({spec.zhSuffix})</span>
                    </span>
                  </label>
                );
              })}
            </div>
          </div>

          {previewText && (
            <div>
              <div style={{ fontSize: 11.5, color: 'var(--text-secondary)', marginBottom: 4 }}>{t.tiPreviewLabel}</div>
              <pre className="mono" style={{ margin: 0, padding: '8px 10px', borderRadius: 5, background: '#0b0d12', border: '1px solid var(--border)', color: '#7ee787', fontSize: 12, overflow: 'auto', maxHeight: 115 }}>
                {previewText}
              </pre>
            </div>
          )}

          {err && <div className="sev-error" style={{ fontSize: 12 }}>{err}</div>}
        </div>

        <div className="modal-footer">
          <button className="btn" onClick={onClose}>{t.cancel}</button>
          <button
            className="btn btn-primary"
            disabled={running || !dateRef || chosenSpecs.length === 0}
            onClick={handleGenerate}
          >
            <Sparkles size={13} /> {running ? t.running : `${t.tiGenerateBtn} (${chosenSpecs.length})`}
          </button>
        </div>
      </div>
    </div>
  );
};
