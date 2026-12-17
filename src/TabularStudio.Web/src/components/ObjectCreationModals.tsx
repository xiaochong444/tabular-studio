import React, { useEffect, useRef, useState } from 'react';
import Editor, { type OnMount } from '@monaco-editor/react';
import type * as Monaco from 'monaco-editor';
import {
  X,
  Table2,
  Calculator,
  Columns3,
  FolderTree,
  Layers,
  Code2,
  Database,
  FunctionSquare,
  Edit3,
  Plus,
  Trash2,
  ArrowUp,
  ArrowDown,
  Folder,
  Wand2,
  AlertCircle,
  AlertTriangle,
  BookOpen,
} from 'lucide-react';
import { api } from '../api/client';
import { useI18n } from '../i18n/I18nContext';
import { registerTabularLanguages } from '../monaco/daxLanguage';
import { UiSelect } from './UiSelect';
import { FormatStringPicker } from './FormatStringPicker';
import { DaxReferenceDrawer } from './DaxReferenceDrawer';
import type { DaxDiagnostic, TabularModel } from '../types/tabular';

/* Compact Monaco Editor with full DAX IntelliSense, live diagnostics & offline formatting for creation modals */
const ModalFormulaEditor: React.FC<{
  value: string;
  onChange: (val: string) => void;
  language: 'dax' | 'powerquery' | 'sql';
  contextTable?: string;
  compatibilityLevel?: number;
  height?: number;
}> = ({ value, onChange, language, contextTable, compatibilityLevel = 1600, height = 165 }) => {
  const { locale, localizeDiagnostic } = useI18n();
  const isZh = locale === 'zh-CN';
  const editorRef = useRef<Monaco.editor.IStandaloneCodeEditor | null>(null);
  const monacoRef = useRef<typeof Monaco | null>(null);
  const formatRef = useRef<() => void>(() => {});
  const [diagnostics, setDiagnostics] = useState<DaxDiagnostic[]>([]);
  const [pickerTab, setPickerTab] = useState<'functions' | 'snippets' | null>(null);

  const insertSnippetAtCursor = (snippet: string) => {
    const ed = editorRef.current;
    if (ed) {
      const sel = ed.getSelection();
      if (sel) {
        ed.executeEdits('dax-modal-ref', [{ range: sel, text: snippet, forceMoveMarkers: true }]);
        ed.focus();
        return;
      }
    }
    onChange(value && value.trim() !== '0' ? `${value}\n${snippet}` : snippet);
  };

  const handleFormat = async () => {
    if (language !== 'dax') return;
    try {
      const { formatted } = await api.formatDax(value);
      onChange(formatted);
    } catch { /* ignore */ }
  };
  formatRef.current = () => { void handleFormat(); };

  useEffect(() => {
    if (language !== 'dax') {
      setDiagnostics([]);
      return;
    }
    const timer = setTimeout(async () => {
      try {
        const res = await api.analyzeDax(value, contextTable);
        setDiagnostics(res.analysis.diagnostics);
        if (editorRef.current && monacoRef.current) {
          const edModel = editorRef.current.getModel();
          if (edModel) {
            const markers: Monaco.editor.IMarkerData[] = res.analysis.diagnostics.map((d) => ({
              startLineNumber: Math.max(1, d.line),
              startColumn: Math.max(1, d.column),
              endLineNumber: Math.max(1, d.line),
              endColumn: Math.max(2, d.column + Math.max(1, d.length)),
              message: `[${d.code}] ${localizeDiagnostic(d.code, d.message)}`,
              severity:
                d.severity === 'Error'
                  ? monacoRef.current!.MarkerSeverity.Error
                  : d.severity === 'Warning'
                    ? monacoRef.current!.MarkerSeverity.Warning
                    : monacoRef.current!.MarkerSeverity.Info,
            }));
            monacoRef.current.editor.setModelMarkers(edModel, 'dax-modal-analyzer', markers);
          }
        }
      } catch { /* ignore transient typing errors */ }
    }, 260);
    return () => clearTimeout(timer);
  }, [value, language, contextTable, locale, localizeDiagnostic]);

  const handleMount: OnMount = (editor, monaco) => {
    registerTabularLanguages(monaco);
    monaco.editor.setTheme('tabular-studio-dark');
    editorRef.current = editor;
    monacoRef.current = monaco;
    editor.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyMod.Shift | monaco.KeyCode.KeyF, () => {
      formatRef.current();
    });
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
      <div
        style={{
          height,
          border: '1px solid var(--border-strong)',
          borderRadius: 5,
          overflow: 'hidden',
          background: '#0f1117',
        }}
      >
        <Editor
          height="100%"
          language={language}
          value={value}
          onChange={(v) => onChange(v ?? '')}
          onMount={handleMount}
          theme="tabular-studio-dark"
          options={{
            minimap: { enabled: false },
            fontSize: 13,
            fontFamily: "'Cascadia Code', 'JetBrains Mono', Consolas, monospace",
            lineNumbers: 'on',
            lineNumbersMinChars: 3,
            glyphMargin: false,
            folding: false,
            scrollBeyondLastLine: false,
            automaticLayout: true,
            wordWrap: 'on',
            fixedOverflowWidgets: true,
            quickSuggestions: { other: true, comments: false, strings: false },
            suggestOnTriggerCharacters: true,
            padding: { top: 6, bottom: 6 },
            tabSize: 4,
          }}
        />
      </div>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 8, minHeight: 20 }}>
        <div style={{ display: 'flex', alignItems: 'center', gap: 6, flex: 1, minWidth: 0, overflow: 'hidden' }}>
          {language === 'dax' && diagnostics.length > 0 ? (
            <span
              style={{
                display: 'inline-flex',
                alignItems: 'center',
                gap: 4,
                fontSize: 11,
                color: diagnostics[0].severity === 'Error' ? '#ff7b72' : '#e5c07b',
                overflow: 'hidden',
                textOverflow: 'ellipsis',
                whiteSpace: 'nowrap',
              }}
              title={diagnostics.map((d) => `[${d.code}] ${localizeDiagnostic(d.code, d.message)}`).join('\n')}
            >
              {diagnostics[0].severity === 'Error' ? <AlertCircle size={12} /> : <AlertTriangle size={12} />}
              [{diagnostics[0].code}] {localizeDiagnostic(diagnostics[0].code, diagnostics[0].message)}
              {diagnostics.length > 1 ? ` (+${diagnostics.length - 1})` : ''}
            </span>
          ) : (
            <span style={{ fontSize: 11, color: 'var(--text-muted)' }}>
              {language === 'dax'
                ? (isZh ? '支持 DAX 函数、表/列/度量值智能提示（输入 [、\' 或按 Ctrl+Space 触发）' : 'DAX IntelliSense active (type [, \', or press Ctrl+Space)')
                : (isZh ? 'Monaco 语法高亮编辑器' : 'Monaco syntax-highlighted editor')}
            </span>
          )}
        </div>
        {language === 'dax' && (
          <div style={{ display: 'flex', gap: 4, flexShrink: 0 }}>
            <button
              type="button"
              className={`btn ${pickerTab === 'functions' ? 'btn-primary' : ''}`}
              style={{ height: 21, fontSize: 11, padding: '0 6px' }}
              onClick={() => setPickerTab((cur) => (cur === 'functions' ? null : 'functions'))}
            >
              <BookOpen size={11} color={pickerTab === 'functions' ? undefined : '#e5c07b'} /> {isZh ? '函数速查' : 'Docs'}
            </button>
            <button
              type="button"
              className={`btn ${pickerTab === 'snippets' ? 'btn-primary' : ''}`}
              style={{ height: 21, fontSize: 11, padding: '0 6px' }}
              onClick={() => setPickerTab((cur) => (cur === 'snippets' ? null : 'snippets'))}
            >
              <Code2 size={11} color={pickerTab === 'snippets' ? undefined : '#3fb950'} /> {isZh ? '常用片段' : 'Snippets'}
            </button>
            <button
              type="button"
              className="btn"
              style={{ height: 21, fontSize: 11, padding: '0 6px' }}
              title="Ctrl+Shift+F"
              onClick={() => void handleFormat()}
            >
              <Wand2 size={11} color="#2ea8ff" /> {isZh ? '格式化' : 'Format'}
            </button>
          </div>
        )}
      </div>
      {language === 'dax' && pickerTab && (
        <div style={{ height: 250, marginTop: 2 }}>
          <DaxReferenceDrawer
            initialTab={pickerTab}
            compatibilityLevel={compatibilityLevel}
            currentCode={value}
            compact
            onInsert={insertSnippetAtCursor}
            onReplace={(snippet) => { onChange(snippet); editorRef.current?.focus(); }}
            onClose={() => setPickerTab(null)}
          />
        </div>
      )}
    </div>
  );
};

export type ObjectModalSpec =
  | { kind: 'rename'; objectId: string; currentName: string }
  | { kind: 'batch-folder'; objectIds: string[] }
  | { kind: 'table' }
  | { kind: 'measure'; tableName?: string }
  | { kind: 'column'; tableName?: string; isCalculated?: boolean }
  | { kind: 'hierarchy'; tableName?: string }
  | { kind: 'calcgroup' }
  | { kind: 'calcitem'; tableName?: string }
  | { kind: 'partition'; tableName?: string }
  | { kind: 'datasource' }
  | { kind: 'udf' }
  | { kind: 'expression' };

interface Props {
  spec: ObjectModalSpec;
  model: TabularModel;
  onClose: () => void;
  onDone: (created?: { id: string; kind: string; name: string; tableName?: string }) => Promise<void>;
  onToast: (msg: string) => void;
}

export const ObjectCreationModal: React.FC<Props> = ({ spec, model, onClose, onDone, onToast }) => {
  const { locale, t } = useI18n();
  const isZh = locale === 'zh-CN';
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState('');

  // Shared / per-kind state
  const defaultTable =
    ('tableName' in spec && spec.tableName) ||
    model.tables.find((tb) => !tb.calculationGroup)?.name ||
    model.tables[0]?.name ||
    '';

  const calcGroupTables = model.tables.filter((tb) => !!tb.calculationGroup);
  const defaultCgTable =
    (spec.kind === 'calcitem' && spec.tableName) || calcGroupTables[0]?.name || '';

  const [name, setName] = useState(() => {
    switch (spec.kind) {
      case 'rename': return spec.currentName;
      case 'batch-folder': return '';
      case 'table': return 'NewTable';
      case 'measure': return 'New Measure';
      case 'column': return spec.isCalculated ? 'CalculatedCol' : 'NewColumn';
      case 'hierarchy': return 'Calendar Hierarchy';
      case 'calcgroup': return 'Time Intelligence';
      case 'calcitem': return 'New Item';
      case 'partition': return `${defaultTable || 'Table'}_Partition`;
      case 'datasource': return 'SqlServer_Source';
      case 'udf': return 'Custom.MyFunction';
      case 'expression': return 'ServerParam';
    }
  });

  const [tableName, setTableName] = useState(spec.kind === 'calcitem' ? defaultCgTable : defaultTable);
  const [tableGroup, setTableGroup] = useState('Dimensions');
  const [displayFolder, setDisplayFolder] = useState('');
  const [formatString, setFormatString] = useState('#,0.00');
  const [description, setDescription] = useState('');
  const [dataType, setDataType] = useState('String');
  const [isCalculated, setIsCalculated] = useState(spec.kind === 'column' ? !!spec.isCalculated : false);
  const [isHidden, setIsHidden] = useState(false);
  const [sourceColumn, setSourceColumn] = useState('');
  const [expression, setExpression] = useState(() => {
    if (spec.kind === 'measure') return '0';
    if (spec.kind === 'column') return 'BLANK()';
    if (spec.kind === 'calcitem') return 'SELECTEDMEASURE()';
    if (spec.kind === 'udf') return '(x : DOUBLE, y : DOUBLE) => DIVIDE(x, y, 0)';
    if (spec.kind === 'expression') return '"localhost" meta [IsParameterQuery=true, Type="Text", IsParameterQueryRequired=true]';
    if (spec.kind === 'partition') return `SELECT * FROM [dbo].[${defaultTable || 'Table'}]`;
    return '';
  });
  const [formatExpr, setFormatExpr] = useState('');
  const [precedence, setPrecedence] = useState('10');
  const [attrColName, setAttrColName] = useState('Calculation Item');
  const [partSourceType, setPartSourceType] = useState('Query');
  const [partMode, setPartMode] = useState('Import');
  const [partDsName, setPartDsName] = useState(model.dataSources[0]?.name ?? '');
  const [dsServer, setDsServer] = useState('localhost');
  const [dsDatabase, setDsDatabase] = useState('master');
  const [dsUser, setDsUser] = useState('');
  const [dsPassword, setDsPassword] = useState('');
  const [levelCols, setLevelCols] = useState<string[]>(() => {
    const tbl = model.tables.find((tb) => tb.name === defaultTable);
    return (tbl?.columns ?? [])
      .filter((c) => c.columnType !== 'RowNumber' && !c.name.startsWith('RowNumber-'))
      .slice(0, 2)
      .map((c) => c.name);
  });

  const activeTable = model.tables.find((tb) => tb.name === tableName);
  const activeCols = (activeTable?.columns ?? []).filter(
    (c) => c.columnType !== 'RowNumber' && !c.name.startsWith('RowNumber-'),
  );
  const existingFolders = Array.from(
    new Set((activeTable?.measures ?? []).map((m) => m.displayFolder).filter((f): f is string => !!f)),
  );

  const submit = async () => {
    const trimmed = name.trim();
    if (spec.kind !== 'batch-folder' && !trimmed) {
      setErr(isZh ? '请输入名称。' : 'Name is required.');
      return;
    }
    setBusy(true);
    setErr('');
    try {
      switch (spec.kind) {
        case 'rename':
          await api.updateObject(spec.objectId, { name: trimmed });
          onToast(isZh ? `已重命名为「${trimmed}」` : `Renamed to "${trimmed}"`);
          await onDone({ id: spec.objectId, kind: 'Model', name: trimmed });
          break;

        case 'batch-folder': {
          const res = await api.batchUpdateObjects(spec.objectIds, { displayFolder: trimmed });
          onToast(isZh ? `已更新 ${res.updatedCount} 个对象的显示文件夹` : `Updated Display Folder on ${res.updatedCount} object(s)`);
          await onDone();
          break;
        }

        case 'table': {
          const res = await api.addTable(trimmed, tableGroup, description.trim() || undefined);
          onToast(`+ ${trimmed}`);
          await onDone({ id: res.created.id, kind: 'Table', name: trimmed, tableName: trimmed });
          break;
        }

        case 'measure': {
          const res = await api.addMeasure(
            tableName,
            trimmed,
            expression.trim() || '0',
            displayFolder.trim() || undefined,
            formatString || undefined,
            description.trim() || undefined,
          );
          onToast(`+ [${trimmed}]`);
          await onDone({ id: res.created.id, kind: 'Measure', name: trimmed, tableName });
          break;
        }

        case 'column': {
          const res = await api.addColumn(
            tableName,
            trimmed,
            dataType,
            isCalculated,
            isCalculated ? (expression.trim() || 'BLANK()') : undefined,
            isCalculated ? undefined : (sourceColumn.trim() || trimmed),
            isHidden,
            formatString || undefined,
          );
          onToast(`+ '${tableName}'[${trimmed}]`);
          await onDone({ id: res.created.id, kind: 'Column', name: trimmed, tableName });
          break;
        }

        case 'hierarchy': {
          if (levelCols.length === 0) {
            setErr(isZh ? '请至少添加 1 个层级列。' : 'Add at least one level column.');
            setBusy(false);
            return;
          }
          const res = await api.addHierarchy(tableName, trimmed, levelCols, displayFolder.trim() || undefined, description.trim() || undefined);
          onToast(isZh ? `已新建层次结构「${trimmed}」` : `Created hierarchy "${trimmed}"`);
          await onDone({ id: res.created.id, kind: 'Hierarchy', name: trimmed, tableName });
          break;
        }

        case 'calcgroup': {
          const res = await api.addCalculationGroup(trimmed, attrColName.trim() || 'Calculation Item', Number(precedence) || 10);
          onToast(isZh ? `已新建计算组「${trimmed}」` : `Created Calculation Group "${trimmed}"`);
          await onDone({ id: res.created.id, kind: 'Table', name: trimmed, tableName: trimmed });
          break;
        }

        case 'calcitem': {
          const res = await api.addCalculationItem(tableName, trimmed, expression.trim() || 'SELECTEDMEASURE()', formatExpr.trim() || undefined);
          onToast(isZh ? `已新建计算项「${trimmed}」` : `Created Calculation Item "${trimmed}"`);
          await onDone({ id: res.created.id, kind: 'CalculationItem', name: trimmed, tableName });
          break;
        }

        case 'partition': {
          const res = await api.addPartition(tableName, trimmed, partSourceType, expression, partMode, partDsName || undefined);
          onToast(isZh ? `已新建分区「${trimmed}」` : `Created partition "${trimmed}"`);
          await onDone({ id: res.created.id, kind: 'Partition', name: trimmed, tableName });
          break;
        }

        case 'datasource': {
          const auth = dsUser.trim()
            ? `User ID=${dsUser.trim()};Password=${dsPassword}`
            : 'Integrated Security=True';
          const cs = `Data Source=${dsServer.trim() || 'localhost'};Initial Catalog=${dsDatabase.trim() || 'master'};${auth};TrustServerCertificate=True;`;
          const res = await api.addDataSource(trimmed, cs);
          onToast(`+ ${trimmed}`);
          await onDone({ id: res.created.id, kind: 'DataSource', name: trimmed });
          break;
        }

        case 'udf': {
          const res = await api.addFunction(trimmed, expression.trim() || '(x : DOUBLE) => x', description.trim() || undefined);
          onToast(`+ ${trimmed}`);
          await onDone({ id: res.created.id, kind: 'Function', name: trimmed });
          break;
        }

        case 'expression': {
          const res = await api.addNamedExpression(trimmed, expression, 'm', undefined, description.trim() || undefined);
          onToast(`+ ${trimmed}`);
          await onDone({ id: res.created.id, kind: 'NamedExpression', name: trimmed });
          break;
        }
      }
      onClose();
    } catch (e) {
      setErr(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  };

  const titleMap: Record<ObjectModalSpec['kind'], { icon: React.ReactNode; zh: string; en: string }> = {
    rename: { icon: <Edit3 size={15} color="#2ea8ff" />, zh: '重命名对象', en: 'Rename Object' },
    'batch-folder': { icon: <Folder size={15} color="#e5c07b" />, zh: `批量设置显示文件夹 (${spec.kind === 'batch-folder' ? spec.objectIds.length : 0} 项)`, en: 'Set Display Folder (Batch)' },
    table: { icon: <Table2 size={15} color="#2ea8ff" />, zh: '新建表', en: 'New Table' },
    measure: { icon: <Calculator size={15} color="#56b6ff" />, zh: '新建度量值', en: 'New Measure' },
    column: { icon: <Columns3 size={15} color="#d2a8ff" />, zh: isCalculated ? '新建计算列 (DAX)' : '新建列', en: isCalculated ? 'New Calculated Column' : 'New Column' },
    hierarchy: { icon: <FolderTree size={15} color="#3fb950" />, zh: '新建层次结构', en: 'New Hierarchy' },
    calcgroup: { icon: <Layers size={15} color="#e5c07b" />, zh: '新建计算组', en: 'New Calculation Group' },
    calcitem: { icon: <Layers size={15} color="#e5c07b" />, zh: '新建计算项', en: 'New Calculation Item' },
    partition: { icon: <Code2 size={15} color="#7ee787" />, zh: '新建分区', en: 'New Partition' },
    datasource: { icon: <Database size={15} color="#f2a365" />, zh: '新建数据源', en: 'New Data Source' },
    udf: { icon: <FunctionSquare size={15} color="#d2a8ff" />, zh: '新建自定义函数 (DAX UDF)', en: 'New DAX UDF' },
    expression: { icon: <Code2 size={15} color="#7ee787" />, zh: '新建共享表达式 (M)', en: 'New Shared Expression (M)' },
  };

  const meta = titleMap[spec.kind];
  const hasFormulaEditor =
    spec.kind === 'measure' ||
    (spec.kind === 'column' && isCalculated) ||
    spec.kind === 'calcitem' ||
    spec.kind === 'partition' ||
    spec.kind === 'udf' ||
    spec.kind === 'expression';

  return (
    <div className="modal-backdrop" onClick={onClose}>
      <div
        className="modal-card"
        style={{ width: spec.kind === 'rename' || spec.kind === 'batch-folder' ? 420 : hasFormulaEditor ? 660 : 540 }}
        onClick={(e) => e.stopPropagation()}
        onKeyDown={(e) => {
          const targetEl = e.target as HTMLElement | null;
          const inMonaco = targetEl?.closest('.monaco-editor') !== null;
          if (e.key === 'Escape') {
            if (!inMonaco) onClose();
            return;
          }
          if (e.key === 'Enter' && !inMonaco && targetEl?.tagName !== 'TEXTAREA') {
            e.preventDefault();
            submit();
          }
        }}
      >
        <div className="panel-header">
          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
            {meta.icon} {isZh ? meta.zh : meta.en}
          </span>
          <button className="btn-ghost" style={{ border: 'none', cursor: 'pointer' }} onClick={onClose}><X size={16} /></button>
        </div>

        <div className="modal-body" style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
          {/* Target Table selector when applicable */}
          {(spec.kind === 'measure' || spec.kind === 'column' || spec.kind === 'hierarchy' || spec.kind === 'partition' || spec.kind === 'calcitem') && (
            <div>
              <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>
                {spec.kind === 'calcitem' ? (isZh ? '目标计算组' : 'Calculation Group') : (isZh ? '所属表' : 'Target Table')}
              </div>
              <UiSelect
                value={tableName}
                onChange={(v) => {
                  setTableName(v);
                  if (spec.kind === 'hierarchy') {
                    const cols = (model.tables.find((tb) => tb.name === v)?.columns ?? [])
                      .filter((c) => c.columnType !== 'RowNumber' && !c.name.startsWith('RowNumber-'))
                      .slice(0, 2)
                      .map((c) => c.name);
                    setLevelCols(cols);
                  }
                }}
                style={{ width: '100%' }}
                options={(spec.kind === 'calcitem' ? calcGroupTables : model.tables).map((tb) => ({ value: tb.name, label: tb.name }))}
              />
            </div>
          )}

          {/* Primary Name / Folder Input */}
          <div>
            <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>
              {spec.kind === 'batch-folder'
                ? (isZh ? '显示文件夹路径（留空则清除文件夹，支持 \\ 嵌套）' : 'Display Folder (blank to clear, supports \\ nesting)')
                : (isZh ? '名称' : 'Name')}
            </div>
            <input
              autoFocus
              className="input"
              style={{ width: '100%' }}
              value={name}
              placeholder={spec.kind === 'batch-folder' ? 'e.g. Revenue\\KPIs' : ''}
              onChange={(e) => setName(e.target.value)}
            />
          </div>

          {/* Table specific */}
          {spec.kind === 'table' && (
            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 10 }}>
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '表分组' : 'Table Group'}</div>
                <UiSelect
                  value={tableGroup}
                  onChange={setTableGroup}
                  style={{ width: '100%' }}
                  options={[
                    { value: 'Facts', label: isZh ? '事实表 (Facts)' : 'Facts' },
                    { value: 'Dimensions', label: isZh ? '维度表 (Dimensions)' : 'Dimensions' },
                    { value: 'Bridge', label: isZh ? '桥接表 (Bridge)' : 'Bridge' },
                    { value: 'Parameters', label: isZh ? '参数表 (Parameters)' : 'Parameters' },
                    { value: 'Metrics', label: isZh ? '指标表 (Metrics)' : 'Metrics' },
                    { value: 'Other', label: isZh ? '其他 (Other)' : 'Other' },
                  ]}
                />
              </div>
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '描述（可选）' : 'Description'}</div>
                <input className="input" style={{ width: '100%' }} value={description} onChange={(e) => setDescription(e.target.value)} />
              </div>
            </div>
          )}

          {/* Measure specific */}
          {spec.kind === 'measure' && (
            <>
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '显示文件夹（可选，支持 \\ 嵌套）' : 'Display Folder (optional)'}</div>
                <input
                  className="input"
                  style={{ width: '100%' }}
                  placeholder={existingFolders[0] || 'Revenue'}
                  value={displayFolder}
                  onChange={(e) => setDisplayFolder(e.target.value)}
                />
                {existingFolders.length > 0 && (
                  <div style={{ display: 'flex', flexWrap: 'wrap', gap: 4, marginTop: 4 }}>
                    {existingFolders.slice(0, 5).map((f) => (
                      <button key={f} type="button" className="btn" style={{ height: 20, fontSize: 10.5, padding: '0 6px' }} onClick={() => setDisplayFolder(f)}>
                        {f}
                      </button>
                    ))}
                  </div>
                )}
              </div>
              <FormatStringPicker label={isZh ? '格式字符串' : 'Format String'} value={formatString} onCommit={setFormatString} />
              <div>
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 4 }}>
                  <span style={{ fontSize: 11.5, color: 'var(--text-muted)' }}>{isZh ? 'DAX 表达式' : 'DAX Expression'}</span>
                  <div style={{ display: 'flex', gap: 4 }}>
                    <button type="button" className="btn" style={{ height: 20, fontSize: 10.5, padding: '0 6px' }} onClick={() => setExpression(`SUM('${tableName}'[${activeCols[0]?.name ?? 'Amount'}])`)}>SUM</button>
                    <button type="button" className="btn" style={{ height: 20, fontSize: 10.5, padding: '0 6px' }} onClick={() => setExpression(`COUNTROWS('${tableName}')`)}>COUNTROWS</button>
                    <button type="button" className="btn" style={{ height: 20, fontSize: 10.5, padding: '0 6px' }} onClick={() => setExpression('DIVIDE([Numerator], [Denominator])')}>DIVIDE</button>
                  </div>
                </div>
                <ModalFormulaEditor
                  value={expression}
                  onChange={setExpression}
                  language="dax"
                  contextTable={tableName}
                  compatibilityLevel={model.compatibilityLevel}
                  height={175}
                />
              </div>
            </>
          )}

          {/* Column specific */}
          {spec.kind === 'column' && (
            <>
              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 10 }}>
                <div>
                  <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '列类型' : 'Column Kind'}</div>
                  <UiSelect
                    value={isCalculated ? 'calc' : 'data'}
                    onChange={(v) => setIsCalculated(v === 'calc')}
                    style={{ width: '100%' }}
                    options={[
                      { value: 'data', label: isZh ? '数据列 (源列映射)' : 'Data Column' },
                      { value: 'calc', label: isZh ? '计算列 (DAX 公式)' : 'Calculated Column (DAX)' },
                    ]}
                  />
                </div>
                <div>
                  <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '数据类型' : 'Data Type'}</div>
                  <UiSelect
                    value={dataType}
                    onChange={setDataType}
                    style={{ width: '100%' }}
                    options={[
                      { value: 'String', label: isZh ? '文本 (String)' : 'String' },
                      { value: 'Int64', label: isZh ? '整数 (Int64)' : 'Int64' },
                      { value: 'Decimal', label: isZh ? '定点小数 / 货币 (Decimal)' : 'Decimal' },
                      { value: 'Double', label: isZh ? '浮点小数 (Double)' : 'Double' },
                      { value: 'DateTime', label: isZh ? '日期时间 (DateTime)' : 'DateTime' },
                      { value: 'Boolean', label: isZh ? '布尔 (Boolean)' : 'Boolean' },
                    ]}
                  />
                </div>
              </div>
              {isCalculated ? (
                <div>
                  <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? 'DAX 计算列公式' : 'DAX Expression'}</div>
                  <ModalFormulaEditor
                    value={expression}
                    onChange={setExpression}
                    language="dax"
                    contextTable={tableName}
                    compatibilityLevel={model.compatibilityLevel}
                    height={150}
                  />
                </div>
              ) : (
                <div>
                  <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '源列名（留空则与列名一致）' : 'Source Column (defaults to name)'}</div>
                  <input className="input" style={{ width: '100%' }} value={sourceColumn} placeholder={name} onChange={(e) => setSourceColumn(e.target.value)} />
                </div>
              )}
              <label style={{ display: 'inline-flex', alignItems: 'center', gap: 6, fontSize: 12.5, cursor: 'pointer' }}>
                <input type="checkbox" checked={isHidden} onChange={(e) => setIsHidden(e.target.checked)} />
                <span>{isZh ? '隐藏此列（外键/中间列建议隐藏）' : 'Hide column from report view'}</span>
              </label>
            </>
          )}

          {/* Hierarchy specific */}
          {spec.kind === 'hierarchy' && (
            <>
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>
                  {isZh ? '层级顺序（从顶层向下钻取）' : 'Hierarchy Levels (Top to Bottom)'}
                </div>
                <div style={{ display: 'flex', flexDirection: 'column', gap: 5, padding: 8, borderRadius: 6, background: 'var(--bg-canvas)', border: '1px solid var(--border)' }}>
                  {levelCols.map((col, idx) => (
                    <div key={`${col}-${idx}`} style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
                      <span className="mono" style={{ fontSize: 11, color: 'var(--text-muted)', width: 22 }}>L{idx + 1}</span>
                      <UiSelect
                        value={col}
                        onChange={(v) => setLevelCols((prev) => prev.map((x, i) => (i === idx ? v : x)))}
                        style={{ flex: 1 }}
                        options={activeCols.map((c) => ({ value: c.name, label: `${c.name} (${c.dataType})` }))}
                      />
                      <button type="button" className="btn" style={{ height: 24, padding: '0 5px' }} disabled={idx === 0} onClick={() => setLevelCols((prev) => { const n = [...prev]; [n[idx - 1], n[idx]] = [n[idx], n[idx - 1]]; return n; })}><ArrowUp size={11} /></button>
                      <button type="button" className="btn" style={{ height: 24, padding: '0 5px' }} disabled={idx === levelCols.length - 1} onClick={() => setLevelCols((prev) => { const n = [...prev]; [n[idx + 1], n[idx]] = [n[idx], n[idx + 1]]; return n; })}><ArrowDown size={11} /></button>
                      <button type="button" className="btn" style={{ height: 24, padding: '0 5px', color: '#ff7b72' }} onClick={() => setLevelCols((prev) => prev.filter((_, i) => i !== idx))}><Trash2 size={11} /></button>
                    </div>
                  ))}
                  <button
                    type="button"
                    className="btn"
                    style={{ alignSelf: 'flex-start', height: 24, fontSize: 11.5 }}
                    disabled={activeCols.length === 0}
                    onClick={() => {
                      const unused = activeCols.find((c) => !levelCols.includes(c.name))?.name ?? activeCols[0]?.name;
                      if (unused) setLevelCols((prev) => [...prev, unused]);
                    }}
                  >
                    <Plus size={11} /> {isZh ? '添加层级列' : 'Add Level'}
                  </button>
                </div>
              </div>
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '显示文件夹（可选）' : 'Display Folder (optional)'}</div>
                <input className="input" style={{ width: '100%' }} value={displayFolder} onChange={(e) => setDisplayFolder(e.target.value)} />
              </div>
            </>
          )}

          {/* Calculation Group specific */}
          {spec.kind === 'calcgroup' && (
            <div style={{ display: 'grid', gridTemplateColumns: '1fr 120px', gap: 10 }}>
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '计算组属性列名' : 'Attribute Column Name'}</div>
                <input className="input" style={{ width: '100%' }} value={attrColName} onChange={(e) => setAttrColName(e.target.value)} />
              </div>
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '优先级' : 'Precedence'}</div>
                <input type="number" className="input mono" style={{ width: '100%' }} value={precedence} onChange={(e) => setPrecedence(e.target.value)} />
              </div>
            </div>
          )}

          {/* Calculation Item specific */}
          {spec.kind === 'calcitem' && (
            <>
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? 'DAX 表达式（使用 SELECTEDMEASURE()）' : 'DAX Expression (using SELECTEDMEASURE())'}</div>
                <ModalFormulaEditor
                  value={expression}
                  onChange={setExpression}
                  language="dax"
                  contextTable={tableName}
                  compatibilityLevel={model.compatibilityLevel}
                  height={155}
                />
              </div>
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '动态格式字符串表达式（可选，如 "+0.0%;-0.0%;0.0%"）' : 'Dynamic Format String Expression (optional)'}</div>
                <input className="input mono" style={{ width: '100%' }} value={formatExpr} onChange={(e) => setFormatExpr(e.target.value)} />
              </div>
            </>
          )}

          {/* Partition specific */}
          {spec.kind === 'partition' && (
            <>
              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 10 }}>
                <div>
                  <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '来源类型' : 'Source Type'}</div>
                  <UiSelect
                    value={partSourceType}
                    onChange={setPartSourceType}
                    style={{ width: '100%' }}
                    options={[
                      { value: 'Query', label: isZh ? 'SQL 查询 (Query)' : 'SQL Query' },
                      { value: 'M', label: 'Power Query (M)' },
                      { value: 'Calculated', label: isZh ? 'DAX 计算表 (Calculated)' : 'Calculated (DAX)' },
                      { value: 'Entity', label: 'Direct Lake (Entity)' },
                    ]}
                  />
                </div>
                <div>
                  <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '存储模式' : 'Storage Mode'}</div>
                  <UiSelect
                    value={partMode}
                    onChange={setPartMode}
                    style={{ width: '100%' }}
                    options={[
                      { value: 'Import', label: isZh ? '导入 (Import)' : 'Import' },
                      { value: 'DirectQuery', label: 'DirectQuery' },
                      { value: 'Dual', label: 'Dual' },
                      { value: 'DirectLake', label: 'DirectLake' },
                    ]}
                  />
                </div>
              </div>
              {partSourceType === 'Query' && (
                <div>
                  <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '绑定数据源' : 'Data Source'}</div>
                  <UiSelect
                    value={partDsName}
                    onChange={setPartDsName}
                    style={{ width: '100%' }}
                    options={[
                      { value: '', label: isZh ? '(未绑定)' : '(None)' },
                      ...model.dataSources.map((d) => ({ value: d.name, label: d.name })),
                    ]}
                  />
                </div>
              )}
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '分区查询 / M / DAX 表达式' : 'Partition Expression'}</div>
                <ModalFormulaEditor
                  value={expression}
                  onChange={setExpression}
                  language={partSourceType === 'Calculated' ? 'dax' : partSourceType === 'M' ? 'powerquery' : 'sql'}
                  contextTable={tableName}
                  compatibilityLevel={model.compatibilityLevel}
                  height={155}
                />
              </div>
            </>
          )}

          {/* DataSource specific */}
          {spec.kind === 'datasource' && (
            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 10 }}>
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? 'SQL 服务器地址' : 'SQL Server Host'}</div>
                <input className="input" style={{ width: '100%' }} value={dsServer} onChange={(e) => setDsServer(e.target.value)} />
              </div>
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '数据库名称' : 'Database'}</div>
                <input className="input" style={{ width: '100%' }} value={dsDatabase} onChange={(e) => setDsDatabase(e.target.value)} />
              </div>
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '用户名（留空=Windows集成认证）' : 'Username (blank = Integrated)'}</div>
                <input className="input" style={{ width: '100%' }} value={dsUser} onChange={(e) => setDsUser(e.target.value)} />
              </div>
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '密码' : 'Password'}</div>
                <input type="password" className="input" style={{ width: '100%' }} value={dsPassword} onChange={(e) => setDsPassword(e.target.value)} />
              </div>
            </div>
          )}

          {/* UDF / Named Expression specific */}
          {(spec.kind === 'udf' || spec.kind === 'expression') && (
            <>
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>
                  {spec.kind === 'udf' ? (isZh ? 'DAX 函数体' : 'DAX Function Body') : (isZh ? 'Power Query (M) 表达式' : 'Power Query (M) Expression')}
                </div>
                <ModalFormulaEditor
                  value={expression}
                  onChange={setExpression}
                  language={spec.kind === 'udf' ? 'dax' : 'powerquery'}
                  compatibilityLevel={model.compatibilityLevel}
                  height={155}
                />
              </div>
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--text-muted)', marginBottom: 4 }}>{isZh ? '描述（可选）' : 'Description (optional)'}</div>
                <input className="input" style={{ width: '100%' }} value={description} onChange={(e) => setDescription(e.target.value)} />
              </div>
            </>
          )}

          {err && <div className="sev-error" style={{ fontSize: 12 }}>{err}</div>}
        </div>

        <div className="modal-footer">
          <button className="btn" onClick={onClose}>{t.close}</button>
          <button className="btn btn-primary" disabled={busy} onClick={submit}>
            {busy ? (isZh ? '处理中...' : 'Saving...') : (spec.kind === 'rename' || spec.kind === 'batch-folder' ? (isZh ? '确定' : 'Apply') : (isZh ? '创建' : 'Create'))}
          </button>
        </div>
      </div>
    </div>
  );
};
