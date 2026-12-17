import React, { useMemo, useState } from 'react';
import {
  BookOpen,
  Code2,
  Search,
  Copy,
  CornerDownLeft,
  Replace,
  Plus,
  Trash2,
  X,
  ChevronDown,
  ChevronRight,
  Lightbulb,
  BookmarkPlus,
  Check,
} from 'lucide-react';
import { useI18n } from '../i18n/I18nContext';
import {
  BUILTIN_DAX_SNIPPETS,
  DAX_FUNCTIONS,
  DAX_FUNC_CATEGORIES,
  DAX_SNIPPET_CATEGORIES,
  loadCustomSnippets,
  saveCustomSnippets,
  type DaxFuncCategory,
  type DaxSnippetCategory,
  type DaxSnippetItem,
} from '../data/daxCatalog';

interface Props {
  initialTab?: 'functions' | 'snippets';
  compatibilityLevel?: number;
  currentCode?: string;
  compact?: boolean;
  onInsert: (code: string) => void;
  onReplace?: (code: string) => void;
  onClose?: () => void;
}

export const DaxReferenceDrawer: React.FC<Props> = ({
  initialTab = 'functions',
  compatibilityLevel = 1600,
  currentCode,
  compact = false,
  onInsert,
  onReplace,
  onClose,
}) => {
  const { locale } = useI18n();
  const isZh = locale === 'zh-CN';
  const modelCl = compatibilityLevel > 0 ? compatibilityLevel : 1600;

  const [tab, setTab] = useState<'functions' | 'snippets'>(initialTab);
  const [query, setQuery] = useState('');
  const [funcCat, setFuncCat] = useState<DaxFuncCategory | 'all'>('all');
  const [snipCat, setSnipCat] = useState<DaxSnippetCategory | 'all'>('all');
  const [expandedFn, setExpandedFn] = useState<string | null>('CALCULATE');
  const [copiedId, setCopiedId] = useState<string | null>(null);

  const [customSnippets, setCustomSnippets] = useState<DaxSnippetItem[]>(() => loadCustomSnippets());
  const [addingCustom, setAddingCustom] = useState(false);
  const [newTitle, setNewTitle] = useState('');
  const [newDesc, setNewDesc] = useState('');
  const [newPrefix, setNewPrefix] = useState('');
  const [newCode, setNewCode] = useState('');

  React.useEffect(() => {
    setTab(initialTab);
  }, [initialTab]);

  const compatibleFuncs = useMemo(
    () => DAX_FUNCTIONS.filter((f) => f.minCompatLevel <= modelCl),
    [modelCl],
  );
  const hiddenFuncCount = DAX_FUNCTIONS.length - compatibleFuncs.length;

  const compatibleBuiltinSnippets = useMemo(
    () => BUILTIN_DAX_SNIPPETS.filter((s) => s.minCompatLevel <= modelCl),
    [modelCl],
  );
  const hiddenSnippetCount = BUILTIN_DAX_SNIPPETS.length - compatibleBuiltinSnippets.length;

  const allSnippets = useMemo(
    () => [...customSnippets, ...compatibleBuiltinSnippets],
    [customSnippets, compatibleBuiltinSnippets],
  );

  const q = query.trim().toLowerCase();

  const filteredFuncs = useMemo(() => {
    return compatibleFuncs.filter((f) => {
      if (funcCat !== 'all' && f.category !== funcCat) return false;
      if (!q) return true;
      return (
        f.name.toLowerCase().includes(q) ||
        f.syntax.toLowerCase().includes(q) ||
        f.summaryZh.toLowerCase().includes(q) ||
        f.summaryEn.toLowerCase().includes(q) ||
        f.paramsZh.toLowerCase().includes(q)
      );
    });
  }, [compatibleFuncs, funcCat, q]);

  const filteredSnippets = useMemo(() => {
    return allSnippets.filter((s) => {
      if (snipCat !== 'all' && s.category !== snipCat) return false;
      if (!q) return true;
      return (
        s.titleZh.toLowerCase().includes(q) ||
        s.titleEn.toLowerCase().includes(q) ||
        s.descZh.toLowerCase().includes(q) ||
        s.descEn.toLowerCase().includes(q) ||
        s.prefix.toLowerCase().includes(q) ||
        s.code.toLowerCase().includes(q)
      );
    });
  }, [allSnippets, snipCat, q]);

  const copyText = (id: string, text: string) => {
    navigator.clipboard?.writeText(text).catch(() => {});
    setCopiedId(id);
    window.setTimeout(() => setCopiedId((cur) => (cur === id ? null : cur)), 1400);
  };

  const openSaveCurrentAsSnippet = () => {
    setTab('snippets');
    setAddingCustom(true);
    setNewTitle('');
    setNewDesc('');
    setNewPrefix('');
    setNewCode((currentCode ?? '').trim());
  };

  const handleSaveCustomSnippet = () => {
    const title = newTitle.trim();
    const code = newCode.trim();
    if (!title || !code) return;
    const item: DaxSnippetItem = {
      id: `custom-${Date.now()}`,
      category: 'custom',
      minCompatLevel: 1200,
      titleZh: title,
      titleEn: title,
      descZh: newDesc.trim() || (isZh ? '用户自定义 DAX 片段' : 'Custom DAX snippet'),
      descEn: newDesc.trim() || 'Custom DAX snippet',
      prefix: (newPrefix.trim() || title.toLowerCase().replace(/[^a-z0-9]/g, '').slice(0, 12) || 'custom'),
      code,
      isCustom: true,
    };
    const next = [item, ...customSnippets];
    setCustomSnippets(next);
    saveCustomSnippets(next);
    setAddingCustom(false);
    setSnipCat('all');
  };

  const handleDeleteCustomSnippet = (id: string) => {
    const next = customSnippets.filter((x) => x.id !== id);
    setCustomSnippets(next);
    saveCustomSnippets(next);
  };

  return (
    <div
      style={{
        display: 'flex',
        flexDirection: 'column',
        height: '100%',
        background: 'var(--bg-panel)',
        borderLeft: compact ? 'none' : '1px solid var(--border)',
        border: compact ? '1px solid var(--border-strong)' : undefined,
        borderRadius: compact ? 6 : 0,
        overflow: 'hidden',
        minWidth: 0,
      }}
    >
      {/* Top Tab Header */}
      <div
        style={{
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          padding: '6px 8px',
          borderBottom: '1px solid var(--border)',
          background: 'var(--bg-elevated)',
          gap: 6,
          flexShrink: 0,
        }}
      >
        <div style={{ display: 'flex', gap: 4 }}>
          <button
            type="button"
            className={`btn ${tab === 'functions' ? 'btn-primary' : ''}`}
            style={{ height: 25, fontSize: 11.5, padding: '0 8px' }}
            onClick={() => setTab('functions')}
          >
            <BookOpen size={12} /> {isZh ? `函数速查 (${compatibleFuncs.length})` : `Functions (${compatibleFuncs.length})`}
          </button>
          <button
            type="button"
            className={`btn ${tab === 'snippets' ? 'btn-primary' : ''}`}
            style={{ height: 25, fontSize: 11.5, padding: '0 8px' }}
            onClick={() => setTab('snippets')}
          >
            <Code2 size={12} /> {isZh ? `常用片段 (${allSnippets.length})` : `Snippets (${allSnippets.length})`}
          </button>
        </div>
        {onClose && (
          <button type="button" className="btn-ghost" style={{ border: 'none', cursor: 'pointer', padding: 2 }} onClick={onClose} title={isZh ? '收起面板' : 'Close'}>
            <X size={14} />
          </button>
        )}
      </div>

      {/* Compatibility Level Filter Strip */}
      <div
        style={{
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          padding: '4px 9px',
          borderBottom: '1px solid var(--border)',
          background: 'rgba(46, 168, 255, 0.06)',
          fontSize: 11,
          color: 'var(--text-secondary)',
          flexShrink: 0,
        }}
      >
        <span>
          {isZh ? '适配当前模型：' : 'Model Compatibility: '}
          <strong className="mono" style={{ color: '#79c0ff' }}>CL {modelCl}</strong>
        </span>
        <span style={{ color: (tab === 'functions' ? hiddenFuncCount : hiddenSnippetCount) > 0 ? '#e5c07b' : 'var(--text-muted)' }}>
          {tab === 'functions'
            ? hiddenFuncCount > 0
              ? (isZh ? `已隐藏 ${hiddenFuncCount} 个高版本函数` : `${hiddenFuncCount} newer hidden`)
              : (isZh ? '支持全部函数' : 'All supported')
            : hiddenSnippetCount > 0
              ? (isZh ? `已隐藏 ${hiddenSnippetCount} 个高版本片段` : `${hiddenSnippetCount} newer hidden`)
              : (isZh ? '支持全部片段' : 'All supported')}
        </span>
      </div>

      {/* Search Bar & Category Chips */}
      <div style={{ padding: '7px 8px', borderBottom: '1px solid var(--border)', display: 'flex', flexDirection: 'column', gap: 6, flexShrink: 0 }}>
        <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
          <div style={{ position: 'relative', flex: 1, display: 'flex', alignItems: 'center' }}>
            <Search size={12} color="var(--text-muted)" style={{ position: 'absolute', left: 7, pointerEvents: 'none' }} />
            <input
              className="input"
              style={{ width: '100%', height: 26, paddingLeft: 24, fontSize: 12 }}
              placeholder={
                tab === 'functions'
                  ? (isZh ? '搜索函数名或用途（如 CALCULATE / 同比 / 去重）...' : 'Search function name or purpose...')
                  : (isZh ? '搜索常用片段（如 同比 / 排名 / 占比 / 新客）...' : 'Search snippets (YoY, rank, share, cohort)...')
              }
              value={query}
              onChange={(e) => setQuery(e.target.value)}
            />
          </div>
          {tab === 'snippets' && (
            <button
              type="button"
              className="btn"
              style={{ height: 26, fontSize: 11, padding: '0 7px', flexShrink: 0, borderColor: 'rgba(63,185,80,0.45)', color: '#7ee787' }}
              title={isZh ? '将当前公式或新代码保存为个人常用片段' : 'Save custom DAX snippet'}
              onClick={openSaveCurrentAsSnippet}
            >
              <BookmarkPlus size={12} /> {isZh ? '存片段' : 'Save'}
            </button>
          )}
        </div>

        <div style={{ display: 'flex', flexWrap: 'wrap', gap: 4 }}>
          {tab === 'functions'
            ? DAX_FUNC_CATEGORIES.map((c) => (
                <button
                  key={c.id}
                  type="button"
                  className="btn"
                  style={{
                    height: 21,
                    fontSize: 11,
                    padding: '0 6px',
                    background: funcCat === c.id ? 'rgba(46,168,255,0.2)' : undefined,
                    borderColor: funcCat === c.id ? 'var(--accent)' : undefined,
                    color: funcCat === c.id ? '#79c0ff' : 'var(--text-secondary)',
                  }}
                  onClick={() => setFuncCat(c.id)}
                >
                  {isZh ? c.zh : c.en}
                </button>
              ))
            : DAX_SNIPPET_CATEGORIES.map((c) => (
                <button
                  key={c.id}
                  type="button"
                  className="btn"
                  style={{
                    height: 21,
                    fontSize: 11,
                    padding: '0 6px',
                    background: snipCat === c.id ? 'rgba(46,168,255,0.2)' : undefined,
                    borderColor: snipCat === c.id ? 'var(--accent)' : undefined,
                    color: snipCat === c.id ? '#79c0ff' : 'var(--text-secondary)',
                  }}
                  onClick={() => setSnipCat(c.id)}
                >
                  {isZh ? c.zh : c.en}
                  {c.id === 'custom' && customSnippets.length > 0 ? ` (${customSnippets.length})` : ''}
                </button>
              ))}
        </div>
      </div>

      {/* Custom Snippet Creation Form */}
      {tab === 'snippets' && addingCustom && (
        <div style={{ padding: 8, borderBottom: '1px solid var(--border)', background: 'var(--bg-elevated)', display: 'flex', flexDirection: 'column', gap: 6, flexShrink: 0 }}>
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', fontSize: 12, fontWeight: 700, color: '#7ee787' }}>
            <span><Plus size={12} style={{ verticalAlign: -2 }} /> {isZh ? '新建个人 DAX 片段' : 'Save Custom DAX Snippet'}</span>
            <button type="button" className="btn-ghost" style={{ border: 'none', cursor: 'pointer' }} onClick={() => setAddingCustom(false)}><X size={13} /></button>
          </div>
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 90px', gap: 6 }}>
            <input
              className="input"
              style={{ height: 25, fontSize: 12 }}
              placeholder={isZh ? '片段标题（如：近7天转化率）' : 'Snippet title'}
              value={newTitle}
              onChange={(e) => setNewTitle(e.target.value)}
            />
            <input
              className="input mono"
              style={{ height: 25, fontSize: 11.5 }}
              placeholder={isZh ? '简码前缀' : 'Prefix'}
              value={newPrefix}
              onChange={(e) => setNewPrefix(e.target.value)}
            />
          </div>
          <input
            className="input"
            style={{ height: 25, fontSize: 12 }}
            placeholder={isZh ? '简要用途说明（可选）' : 'Short description (optional)'}
            value={newDesc}
            onChange={(e) => setNewDesc(e.target.value)}
          />
          <textarea
            className="input mono"
            rows={4}
            style={{ width: '100%', fontSize: 11.5 }}
            placeholder={isZh ? '粘贴或输入 DAX 模板代码...' : 'Paste or write DAX snippet code...'}
            value={newCode}
            onChange={(e) => setNewCode(e.target.value)}
          />
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 6 }}>
            <button type="button" className="btn" style={{ height: 24, fontSize: 11.5 }} onClick={() => setAddingCustom(false)}>
              {isZh ? '取消' : 'Cancel'}
            </button>
            <button
              type="button"
              className="btn btn-primary"
              style={{ height: 24, fontSize: 11.5 }}
              disabled={!newTitle.trim() || !newCode.trim()}
              onClick={handleSaveCustomSnippet}
            >
              {isZh ? '保存到我的片段' : 'Save Snippet'}
            </button>
          </div>
        </div>
      )}

      {/* Scrollable Catalog List */}
      <div className="panel-scroll" style={{ padding: 8 }}>
        <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
        {tab === 'functions' ? (
          filteredFuncs.length === 0 ? (
            <div style={{ padding: 16, textAlign: 'center', fontSize: 12, color: 'var(--text-muted)' }}>
              {isZh ? '未找到匹配的 DAX 函数' : 'No matching DAX functions'}
            </div>
          ) : (
            filteredFuncs.map((fn) => {
              const isOpen = expandedFn === fn.name;
              const isTable = fn.returns === 'Table';
              return (
                <div
                  key={fn.name}
                  style={{
                    border: `1px solid ${isOpen ? 'rgba(46,168,255,0.45)' : 'var(--border)'}`,
                    borderRadius: 6,
                    background: 'var(--bg-canvas)',
                    overflow: 'hidden',
                    flexShrink: 0,
                  }}
                >
                  <div
                    style={{
                      display: 'flex',
                      alignItems: 'center',
                      gap: 6,
                      padding: '6px 8px',
                      cursor: 'pointer',
                      background: isOpen ? 'rgba(46,168,255,0.07)' : undefined,
                    }}
                    onClick={() => setExpandedFn(isOpen ? null : fn.name)}
                  >
                    {isOpen ? <ChevronDown size={13} color="var(--text-muted)" /> : <ChevronRight size={13} color="var(--text-muted)" />}
                    <span className="mono" style={{ fontWeight: 700, color: '#e5c07b', fontSize: 12.5 }}>{fn.name}</span>
                    <span
                      style={{
                        fontSize: 10,
                        padding: '0 5px',
                        borderRadius: 3,
                        background: isTable ? 'rgba(188,140,255,0.16)' : 'rgba(46,168,255,0.16)',
                        color: isTable ? '#d2a8ff' : '#79c0ff',
                        flexShrink: 0,
                      }}
                    >
                      {isTable ? (isZh ? '表' : 'Table') : (isZh ? '标量' : 'Scalar')}
                    </span>
                    <span
                      className="mono"
                      style={{
                        fontSize: 9.5,
                        padding: '0 4px',
                        borderRadius: 3,
                        background: fn.minCompatLevel >= 1600 ? 'rgba(240,136,62,0.16)' : 'rgba(255,255,255,0.06)',
                        color: fn.minCompatLevel >= 1600 ? '#f0883e' : 'var(--text-muted)',
                        flexShrink: 0,
                      }}
                      title={isZh ? `最低要求兼容级别 CL ${fn.minCompatLevel}` : `Requires Compatibility Level ${fn.minCompatLevel}+`}
                    >
                      {fn.minCompatLevel}+
                    </span>
                    <span
                      style={{
                        flex: 1,
                        fontSize: 11.5,
                        color: 'var(--text-secondary)',
                        overflow: 'hidden',
                        textOverflow: 'ellipsis',
                        whiteSpace: 'nowrap',
                      }}
                    >
                      {isZh ? fn.summaryZh : fn.summaryEn}
                    </span>
                    <button
                      type="button"
                      className="btn"
                      style={{ height: 21, fontSize: 10.5, padding: '0 6px', flexShrink: 0 }}
                      title={isZh ? '插入函数模板到编辑器光标处' : 'Insert template at cursor'}
                      onClick={(e) => {
                        e.stopPropagation();
                        onInsert(fn.insertTemplate);
                      }}
                    >
                      <CornerDownLeft size={10} color="#3fb950" /> {isZh ? '插入' : 'Insert'}
                    </button>
                  </div>

                  {isOpen && (
                    <div style={{ padding: '8px 10px', borderTop: '1px solid var(--border)', display: 'flex', flexDirection: 'column', gap: 6, fontSize: 12 }}>
                      <div className="mono" style={{ fontSize: 11.5, color: '#79c0ff', background: 'var(--bg-panel)', padding: '5px 7px', borderRadius: 4, border: '1px solid var(--border)', wordBreak: 'break-word' }}>
                        {fn.syntax}
                      </div>
                      <div style={{ color: 'var(--text-primary)', lineHeight: 1.5 }}>{isZh ? fn.summaryZh : fn.summaryEn}</div>
                      <div style={{ color: 'var(--text-secondary)', fontSize: 11.5, lineHeight: 1.45 }}>
                        <strong>{isZh ? '参数：' : 'Params: '}</strong>
                        {isZh ? fn.paramsZh : fn.paramsEn}
                      </div>
                      <pre
                        className="mono"
                        style={{
                          margin: 0,
                          padding: '6px 8px',
                          borderRadius: 4,
                          background: '#0b0e14',
                          border: '1px solid var(--border)',
                          color: '#a5d6ff',
                          fontSize: 11.5,
                          overflowX: 'auto',
                          lineHeight: 1.45,
                        }}
                      >
                        {fn.example}
                      </pre>
                      {(fn.pitfallZh || fn.pitfallEn) && (
                        <div style={{ display: 'flex', gap: 6, alignItems: 'flex-start', padding: '5px 7px', borderRadius: 4, background: 'rgba(229,192,123,0.08)', border: '1px solid rgba(229,192,123,0.3)', fontSize: 11.5, color: '#e5c07b', lineHeight: 1.45 }}>
                          <Lightbulb size={13} style={{ flexShrink: 0, marginTop: 2 }} />
                          <span>{isZh ? fn.pitfallZh : fn.pitfallEn}</span>
                        </div>
                      )}
                      <div style={{ display: 'flex', gap: 6, justifyContent: 'flex-end' }}>
                        <button
                          type="button"
                          className="btn"
                          style={{ height: 23, fontSize: 11, padding: '0 7px' }}
                          onClick={() => copyText(`fn-${fn.name}`, fn.example)}
                        >
                          {copiedId === `fn-${fn.name}` ? <Check size={11} color="#3fb950" /> : <Copy size={11} />}
                          {copiedId === `fn-${fn.name}` ? (isZh ? '已复制' : 'Copied') : (isZh ? '复制示例' : 'Copy Example')}
                        </button>
                        <button
                          type="button"
                          className="btn btn-primary"
                          style={{ height: 23, fontSize: 11, padding: '0 8px' }}
                          onClick={() => onInsert(fn.example)}
                        >
                          <CornerDownLeft size={11} /> {isZh ? '插入示例代码' : 'Insert Example'}
                        </button>
                      </div>
                    </div>
                  )}
                </div>
              );
            })
          )
        ) : filteredSnippets.length === 0 ? (
          <div style={{ padding: 16, textAlign: 'center', fontSize: 12, color: 'var(--text-muted)' }}>
            {snipCat === 'custom'
              ? (isZh ? '暂无自定义片段，点击上方「存片段」即可沉淀常用公式！' : 'No custom snippets yet. Click Save above to add one!')
              : (isZh ? '未找到匹配的 DAX 代码片段' : 'No matching DAX snippets')}
          </div>
        ) : (
          filteredSnippets.map((snip) => (
            <div
              key={snip.id}
              style={{
                border: '1px solid var(--border)',
                borderRadius: 6,
                background: 'var(--bg-canvas)',
                padding: '8px 9px',
                display: 'flex',
                flexDirection: 'column',
                gap: 5,
                flexShrink: 0,
              }}
            >
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 6 }}>
                <div style={{ display: 'flex', alignItems: 'center', gap: 6, minWidth: 0 }}>
                  <span style={{ fontWeight: 700, fontSize: 12.5, color: 'var(--text-primary)', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                    {isZh ? snip.titleZh : snip.titleEn}
                  </span>
                  <span className="mono" style={{ fontSize: 10, padding: '0 5px', borderRadius: 3, background: snip.isCustom ? 'rgba(63,185,80,0.16)' : 'rgba(46,168,255,0.14)', color: snip.isCustom ? '#7ee787' : '#79c0ff', flexShrink: 0 }}>
                    {snip.prefix}
                  </span>
                </div>
                {snip.isCustom && (
                  <button
                    type="button"
                    className="btn-ghost"
                    style={{ border: 'none', cursor: 'pointer', color: '#ff7b72', padding: 2 }}
                    title={isZh ? '删除自定义片段' : 'Delete custom snippet'}
                    onClick={() => handleDeleteCustomSnippet(snip.id)}
                  >
                    <Trash2 size={12} />
                  </button>
                )}
              </div>
              <div style={{ fontSize: 11.5, color: 'var(--text-secondary)', lineHeight: 1.4 }}>{isZh ? snip.descZh : snip.descEn}</div>
              <pre
                className="mono"
                style={{
                  margin: 0,
                  padding: '6px 8px',
                  borderRadius: 4,
                  background: '#0b0e14',
                  border: '1px solid var(--border)',
                  color: '#a5d6ff',
                  fontSize: 11,
                  overflowX: 'auto',
                  maxHeight: 115,
                  lineHeight: 1.4,
                }}
              >
                {snip.code}
              </pre>
              <div style={{ display: 'flex', gap: 5, justifyContent: 'flex-end', flexWrap: 'wrap' }}>
                <button
                  type="button"
                  className="btn"
                  style={{ height: 22, fontSize: 11, padding: '0 6px' }}
                  onClick={() => copyText(snip.id, snip.code)}
                >
                  {copiedId === snip.id ? <Check size={11} color="#3fb950" /> : <Copy size={11} />}
                  {copiedId === snip.id ? (isZh ? '已复制' : 'Copied') : (isZh ? '复制' : 'Copy')}
                </button>
                {onReplace && (
                  <button
                    type="button"
                    className="btn"
                    style={{ height: 22, fontSize: 11, padding: '0 6px' }}
                    title={isZh ? '用此片段替换当前编辑器全部公式' : 'Replace entire editor content'}
                    onClick={() => onReplace(snip.code)}
                  >
                    <Replace size={11} color="#e5c07b" /> {isZh ? '替换' : 'Replace'}
                  </button>
                )}
                <button
                  type="button"
                  className="btn btn-primary"
                  style={{ height: 22, fontSize: 11, padding: '0 7px' }}
                  title={isZh ? '插入到当前光标位置' : 'Insert at cursor'}
                  onClick={() => onInsert(snip.code)}
                >
                  <CornerDownLeft size={11} /> {isZh ? '插入' : 'Insert'}
                </button>
              </div>
            </div>
          ))
        )}
        </div>
      </div>
    </div>
  );
};
