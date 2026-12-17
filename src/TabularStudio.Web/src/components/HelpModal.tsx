import React, { useEffect, useMemo, useState } from 'react';
import {
  X,
  HelpCircle,
  Search,
  Compass,
  Rocket,
  FolderTree,
  Code2,
  Database,
  Bug,
  Gauge,
  TerminalSquare,
  Bot,
  ArrowRight,
  Languages,
  Lightbulb,
} from 'lucide-react';
import { useI18n } from '../i18n/I18nContext';
import { getHelpChapters, type HelpChapter, type HelpJumpTarget } from '../i18n/helpDocs';

interface Props {
  onClose: () => void;
  onJump: (target: HelpJumpTarget) => void;
}

const renderChapterIcon = (icon: HelpChapter['icon']) => {
  switch (icon) {
    case 'compass': return <Compass size={15} color="#3fb950" />;
    case 'rocket': return <Rocket size={15} color="#2ea8ff" />;
    case 'tree': return <FolderTree size={15} color="#3fb950" />;
    case 'code': return <Code2 size={15} color="#a5d6ff" />;
    case 'database': return <Database size={15} color="#f0883e" />;
    case 'bug': return <Bug size={15} color="#f2a365" />;
    case 'gauge': return <Gauge size={15} color="#3fb950" />;
    case 'terminal': return <TerminalSquare size={15} color="#d2a8ff" />;
    case 'bot': return <Bot size={15} color="#2ea8ff" />;
  }
};

export const HelpModal: React.FC<Props> = ({ onClose, onJump }) => {
  const { locale, toggleLocale, t } = useI18n();
  const chapters = useMemo(() => getHelpChapters(locale), [locale]);
  const [search, setSearch] = useState('');
  const [activeId, setActiveId] = useState(chapters[0].id);

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [onClose]);

  const filtered = useMemo(() => {
    const q = search.trim().toLowerCase();
    if (!q) return chapters;
    return chapters.filter((c) => {
      if (c.title.toLowerCase().includes(q) || c.subtitle.toLowerCase().includes(q)) return true;
      if (c.blocks.some((b) =>
        b.heading.toLowerCase().includes(q) ||
        b.paragraphs?.some((p) => p.toLowerCase().includes(q)) ||
        b.bullets?.some((u) => u.toLowerCase().includes(q)) ||
        b.tip?.toLowerCase().includes(q),
      )) return true;
      if (c.shortcuts?.some((s) => s.keys.toLowerCase().includes(q) || s.action.toLowerCase().includes(q))) return true;
      return false;
    });
  }, [chapters, search]);

  const active = filtered.find((c) => c.id === activeId) ?? filtered[0] ?? null;

  return (
    <div className="modal-backdrop" onClick={onClose}>
      <div className="help-modal-card" role="dialog" aria-label={t.helpModalTitle} onClick={(e) => e.stopPropagation()}>
        {/* Header */}
        <div className="panel-header" style={{ height: 44, padding: '0 14px', background: 'var(--bg-elevated)' }}>
          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 8, fontSize: 14, fontWeight: 700 }}>
            <HelpCircle size={16} color="#2ea8ff" />
            {t.helpModalTitle}
          </span>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <button
              className="btn"
              style={{ height: 26, fontWeight: 600, borderColor: 'var(--accent)', color: 'var(--accent)' }}
              onClick={toggleLocale}
              title="Switch Language / 切换中英文"
            >
              <Languages size={13} /> {locale === 'zh-CN' ? 'EN' : '中文'}
            </button>
            <button className="btn-ghost" style={{ border: 'none', cursor: 'pointer' }} onClick={onClose} title={t.close}>
              <X size={16} />
            </button>
          </div>
        </div>

        {/* Body: Left Nav + Right Content */}
        <div className="help-layout">
          <nav className="help-nav">
            <div style={{ display: 'flex', alignItems: 'center', gap: 6, marginBottom: 4 }}>
              <Search size={13} color="var(--text-muted)" />
              <input
                className="input"
                style={{ width: '100%', padding: '5px 8px', fontSize: 12 }}
                placeholder={t.helpSearchPlaceholder}
                value={search}
                onChange={(e) => setSearch(e.target.value)}
              />
            </div>

            {filtered.map((ch) => (
              <button
                key={ch.id}
                type="button"
                className={`help-nav-btn ${active?.id === ch.id ? 'active' : ''}`}
                onClick={() => setActiveId(ch.id)}
              >
                {renderChapterIcon(ch.icon)}
                <span style={{ flex: 1, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{ch.title}</span>
              </button>
            ))}

            {filtered.length === 0 && (
              <div style={{ padding: 10, fontSize: 12, color: 'var(--text-muted)' }}>{t.helpNoResults}</div>
            )}
          </nav>

          <div className="help-content">
            {active ? (
              <>
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', gap: 12, flexWrap: 'wrap' }}>
                  <div>
                    <h2 style={{ margin: 0, fontSize: 18, display: 'flex', alignItems: 'center', gap: 8 }}>
                      {renderChapterIcon(active.icon)}
                      {active.title}
                    </h2>
                    <p style={{ margin: '6px 0 0', color: 'var(--text-secondary)', fontSize: 13 }}>{active.subtitle}</p>
                  </div>
                  {active.jumpTarget && (
                    <button
                      className="btn btn-primary"
                      onClick={() => {
                        onClose();
                        onJump(active.jumpTarget!);
                      }}
                    >
                      {active.jumpLabel ?? t.helpTryNow} <ArrowRight size={13} />
                    </button>
                  )}
                </div>

                {active.blocks.map((block, idx) => (
                  <div key={idx} className="help-card">
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
                      <div style={{ display: 'inline-flex', alignItems: 'center', gap: 8, fontWeight: 700, fontSize: 14, color: 'var(--text-primary)' }}>
                        {block.stepBadge && (
                          <span
                            style={{
                              fontSize: 11,
                              fontWeight: 700,
                              padding: '1px 7px',
                              borderRadius: 10,
                              background: 'rgba(46, 168, 255, 0.18)',
                              color: '#79c0ff',
                              border: '1px solid rgba(46, 168, 255, 0.42)',
                              flexShrink: 0,
                            }}
                          >
                            {block.stepBadge}
                          </span>
                        )}
                        <span>{block.heading}</span>
                      </div>
                      {block.action && (
                        <button
                          className="btn"
                          style={{ height: 25, fontSize: 11.5, borderColor: 'rgba(46, 168, 255, 0.45)', color: '#79c0ff', flexShrink: 0 }}
                          onClick={() => {
                            onClose();
                            onJump(block.action!.target);
                          }}
                        >
                          {block.action.label} <ArrowRight size={12} />
                        </button>
                      )}
                    </div>
                    {block.paragraphs?.map((p, pi) => (
                      <p key={pi} style={{ margin: 0, color: 'var(--text-secondary)', lineHeight: 1.6 }}>{p}</p>
                    ))}
                    {block.bullets && (
                      <ul style={{ margin: 0, paddingLeft: 18, display: 'flex', flexDirection: 'column', gap: 6, color: 'var(--text-secondary)', lineHeight: 1.55 }}>
                        {block.bullets.map((b, bi) => (
                          <li key={bi}>{b}</li>
                        ))}
                      </ul>
                    )}
                    {block.code && (
                      <pre
                        className="mono"
                        style={{
                          margin: '4px 0 0',
                          padding: '10px 12px',
                          borderRadius: 5,
                          background: 'var(--bg-canvas)',
                          border: '1px solid var(--border)',
                          color: '#a5d6ff',
                          fontSize: 12,
                          overflow: 'auto',
                        }}
                      >
                        {block.code}
                      </pre>
                    )}
                    {block.tip && (
                      <div
                        style={{
                          marginTop: 4,
                          padding: '8px 10px',
                          borderRadius: 5,
                          background: 'rgba(46, 168, 255, 0.08)',
                          border: '1px solid rgba(46, 168, 255, 0.28)',
                          color: 'var(--text-primary)',
                          fontSize: 12.5,
                          display: 'flex',
                          alignItems: 'flex-start',
                          gap: 8,
                        }}
                      >
                        <Lightbulb size={15} color="#2ea8ff" style={{ flexShrink: 0, marginTop: 2 }} />
                        <span>{block.tip}</span>
                      </div>
                    )}
                  </div>
                ))}

                {active.shortcuts && (
                  <div className="help-card">
                    <div style={{ fontWeight: 700, fontSize: 14 }}>
                      {locale === 'zh-CN' ? '常用快捷键与交互操作速查表' : 'Keyboard Shortcuts & Quick Gestures'}
                    </div>
                    <table className="data-table">
                      <thead>
                        <tr>
                          <th style={{ width: 220 }}>{locale === 'zh-CN' ? '快捷键 / 操作' : 'Shortcut / Gesture'}</th>
                          <th>{locale === 'zh-CN' ? '功能说明' : 'Action'}</th>
                        </tr>
                      </thead>
                      <tbody>
                        {active.shortcuts.map((s, si) => (
                          <tr key={si}>
                            <td><span className="help-kbd">{s.keys}</span></td>
                            <td>{s.action}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
              </>
            ) : (
              <div style={{ color: 'var(--text-muted)', padding: 20 }}>{t.helpNoResults}</div>
            )}
          </div>
        </div>

        {/* Footer */}
        <div className="modal-footer" style={{ justifyContent: 'space-between', alignItems: 'center' }}>
          <span style={{ fontSize: 12, color: 'var(--text-muted)' }}>
            {locale === 'zh-CN'
              ? '提示：随时按 F1 可打开或关闭帮助中心，按 Esc 退出。'
              : 'Tip: Press F1 anytime to toggle the Help Center, or Esc to close.'}
          </span>
          <button className="btn btn-primary" onClick={onClose}>{t.close}</button>
        </div>
      </div>
    </div>
  );
};
