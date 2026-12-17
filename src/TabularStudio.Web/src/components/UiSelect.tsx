import React, { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { ChevronDown, Check, Search } from 'lucide-react';

export interface UiSelectOption {
  value: string;
  label: string;
}

interface Props {
  value: string;
  options: UiSelectOption[];
  onChange: (value: string) => void;
  placeholder?: string;
  style?: React.CSSProperties;
  className?: string;
  disabled?: boolean;
  searchable?: boolean;
  ariaLabel?: string;
}

export const UiSelect: React.FC<Props> = ({
  value,
  options,
  onChange,
  placeholder = '',
  style,
  className = '',
  disabled = false,
  searchable,
  ariaLabel,
}) => {
  const triggerRef = useRef<HTMLButtonElement | null>(null);
  const menuRef = useRef<HTMLDivElement | null>(null);
  const searchRef = useRef<HTMLInputElement | null>(null);
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState('');
  const [highlightIdx, setHighlightIdx] = useState(-1);
  const [pos, setPos] = useState<{ left: number; top: number; minWidth: number; maxHeight: number }>({
    left: 0,
    top: 0,
    minWidth: 140,
    maxHeight: 260,
  });

  const showSearch = searchable ?? options.length >= 9;

  const filtered = useMemo(() => {
    const q = query.trim().toLowerCase();
    if (!q) return options;
    return options.filter((o) => o.label.toLowerCase().includes(q) || o.value.toLowerCase().includes(q));
  }, [options, query]);

  const current = options.find((o) => o.value === value);

  useLayoutEffect(() => {
    if (!open || !triggerRef.current) return;
    const rect = triggerRef.current.getBoundingClientRect();
    const spaceBelow = window.innerHeight - rect.bottom - 10;
    const spaceAbove = rect.top - 10;
    const desiredHeight = Math.min(280, Math.max(120, filtered.length * 30 + (showSearch ? 44 : 12)));
    const openUp = spaceBelow < Math.min(desiredHeight, 180) && spaceAbove > spaceBelow;
    const maxHeight = Math.max(110, Math.min(280, openUp ? spaceAbove : spaceBelow));
    const menuWidth = Math.max(rect.width, 160);
    const left = Math.max(8, Math.min(rect.left, window.innerWidth - menuWidth - 8));
    const actualHeight = Math.min(desiredHeight, maxHeight);
    const top = openUp ? Math.max(8, rect.top - actualHeight - 4) : rect.bottom + 4;
    setPos({ left, top, minWidth: menuWidth, maxHeight });
  }, [open, filtered.length, showSearch]);

  useEffect(() => {
    if (!open) {
      setQuery('');
      setHighlightIdx(-1);
      return;
    }
    const idx = filtered.findIndex((o) => o.value === value);
    setHighlightIdx(idx >= 0 ? idx : 0);
    if (showSearch) {
      setTimeout(() => searchRef.current?.focus(), 0);
    }

    const onDown = (e: MouseEvent) => {
      const target = e.target as Node;
      if (triggerRef.current?.contains(target) || menuRef.current?.contains(target)) return;
      setOpen(false);
    };
    const onResize = () => setOpen(false);
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        e.preventDefault();
        setOpen(false);
        triggerRef.current?.focus();
      } else if (e.key === 'ArrowDown') {
        e.preventDefault();
        setHighlightIdx((i) => Math.min(filtered.length - 1, i + 1));
      } else if (e.key === 'ArrowUp') {
        e.preventDefault();
        setHighlightIdx((i) => Math.max(0, i - 1));
      } else if (e.key === 'Enter' && highlightIdx >= 0 && highlightIdx < filtered.length) {
        e.preventDefault();
        onChange(filtered[highlightIdx].value);
        setOpen(false);
        triggerRef.current?.focus();
      }
    };

    window.addEventListener('mousedown', onDown, true);
    window.addEventListener('resize', onResize);
    window.addEventListener('keydown', onKey);
    return () => {
      window.removeEventListener('mousedown', onDown, true);
      window.removeEventListener('resize', onResize);
      window.removeEventListener('keydown', onKey);
    };
  }, [open, filtered, highlightIdx, onChange, showSearch, value]);

  return (
    <>
      <button
        ref={triggerRef}
        type="button"
        role="combobox"
        aria-expanded={open}
        aria-haspopup="listbox"
        aria-label={ariaLabel}
        disabled={disabled}
        className={`ui-select-trigger ${open ? 'open' : ''} ${className}`}
        style={style}
        onClick={() => !disabled && setOpen((o) => !o)}
      >
        <span className="ui-select-value">{current ? current.label : placeholder}</span>
        <ChevronDown size={13} className={`ui-select-caret ${open ? 'open' : ''}`} />
      </button>

      {open &&
        createPortal(
          <div
            ref={menuRef}
            className="ui-select-menu"
            role="listbox"
            style={{ left: pos.left, top: pos.top, minWidth: pos.minWidth, maxHeight: pos.maxHeight }}
          >
            {showSearch && (
              <div className="ui-select-search">
                <Search size={12} color="var(--text-muted)" />
                <input
                  ref={searchRef}
                  className="ui-select-search-input"
                  value={query}
                  onChange={(e) => {
                    setQuery(e.target.value);
                    setHighlightIdx(0);
                  }}
                  placeholder="..."
                />
              </div>
            )}
            <div className="ui-select-list">
              {filtered.map((opt, idx) => {
                const isSelected = opt.value === value;
                const isHighlighted = idx === highlightIdx;
                return (
                  <button
                    key={opt.value}
                    type="button"
                    role="option"
                    aria-selected={isSelected}
                    className={`ui-select-option ${isSelected ? 'selected' : ''} ${isHighlighted ? 'highlighted' : ''}`}
                    onMouseEnter={() => setHighlightIdx(idx)}
                    onClick={() => {
                      onChange(opt.value);
                      setOpen(false);
                    }}
                  >
                    <span className="ui-select-option-label">{opt.label}</span>
                    {isSelected && <Check size={13} color="#2ea8ff" style={{ flexShrink: 0 }} />}
                  </button>
                );
              })}
              {filtered.length === 0 && <div className="ui-select-empty">—</div>}
            </div>
          </div>,
          document.body,
        )}
    </>
  );
};
