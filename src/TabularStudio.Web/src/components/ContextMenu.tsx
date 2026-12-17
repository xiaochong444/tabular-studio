import React, { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { ChevronRight } from 'lucide-react';

export interface ContextMenuItem {
  id: string;
  label?: string;
  icon?: React.ReactNode;
  shortcut?: string;
  danger?: boolean;
  disabled?: boolean;
  separator?: boolean;
  children?: ContextMenuItem[];
  onClick?: () => void;
}

export interface ContextMenuState {
  x: number;
  y: number;
  header?: string;
  items: ContextMenuItem[];
}

interface Props {
  menu: ContextMenuState | null;
  onClose: () => void;
}

export const ContextMenu: React.FC<Props> = ({ menu, onClose }) => {
  const ref = useRef<HTMLDivElement | null>(null);
  const [pos, setPos] = useState<{ left: number; top: number }>({ left: 0, top: 0 });
  const [openSubId, setOpenSubId] = useState<string | null>(null);

  useLayoutEffect(() => {
    if (!menu) return;
    setOpenSubId(null);
    const el = ref.current;
    const width = el?.offsetWidth || 230;
    const height = el?.offsetHeight || 280;
    const pad = 12;
    const left = Math.max(pad, Math.min(menu.x, window.innerWidth - width - pad));
    const top = Math.max(pad, Math.min(menu.y, window.innerHeight - height - pad));
    setPos({ left, top });
  }, [menu]);

  useEffect(() => {
    if (!menu) return;
    const handlePointer = (e: MouseEvent) => {
      if (ref.current && !ref.current.contains(e.target as Node)) {
        onClose();
      }
    };
    const handleKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    const handleResize = () => onClose();

    window.addEventListener('mousedown', handlePointer, true);
    window.addEventListener('keydown', handleKey);
    window.addEventListener('resize', handleResize);
    return () => {
      window.removeEventListener('mousedown', handlePointer, true);
      window.removeEventListener('keydown', handleKey);
      window.removeEventListener('resize', handleResize);
    };
  }, [menu, onClose]);

  if (!menu) return null;

  const flipSubLeft = pos.left + 480 > window.innerWidth;

  return (
    <div
      ref={ref}
      className="ctx-menu"
      role="menu"
      style={{ left: pos.left, top: pos.top, overflow: 'visible' }}
      onContextMenu={(e) => e.preventDefault()}
    >
      {menu.header && <div className="ctx-menu-header">{menu.header}</div>}
      {menu.items.map((item) =>
        item.separator ? (
          <div key={item.id} className="ctx-menu-sep" />
        ) : item.children && item.children.length > 0 ? (
          <div
            key={item.id}
            className="ctx-submenu-wrap"
            onMouseEnter={() => setOpenSubId(item.id)}
            onMouseLeave={() => setOpenSubId((cur) => (cur === item.id ? null : cur))}
          >
            <button
              type="button"
              role="menuitem"
              aria-haspopup="menu"
              aria-expanded={openSubId === item.id}
              className="ctx-menu-item"
              onClick={() => setOpenSubId((cur) => (cur === item.id ? null : item.id))}
            >
              <span className="ctx-menu-icon">{item.icon}</span>
              <span className="ctx-menu-label">{item.label}</span>
              <ChevronRight size={13} color="var(--text-muted)" />
            </button>

            {openSubId === item.id && (
              <div
                className="ctx-menu ctx-submenu"
                role="menu"
                style={flipSubLeft ? { right: '100%', left: 'auto' } : { left: '100%' }}
              >
                {item.children.map((sub) =>
                  sub.separator ? (
                    <div key={sub.id} className="ctx-menu-sep" />
                  ) : (
                    <button
                      key={sub.id}
                      type="button"
                      role="menuitem"
                      disabled={sub.disabled}
                      className={`ctx-menu-item ${sub.danger ? 'danger' : ''}`}
                      onClick={() => {
                        if (sub.disabled) return;
                        onClose();
                        sub.onClick?.();
                      }}
                    >
                      <span className="ctx-menu-icon">{sub.icon}</span>
                      <span className="ctx-menu-label">{sub.label}</span>
                    </button>
                  ),
                )}
              </div>
            )}
          </div>
        ) : (
          <button
            key={item.id}
            type="button"
            role="menuitem"
            disabled={item.disabled}
            className={`ctx-menu-item ${item.danger ? 'danger' : ''}`}
            onMouseEnter={() => setOpenSubId(null)}
            onClick={() => {
              if (item.disabled) return;
              onClose();
              item.onClick?.();
            }}
          >
            <span className="ctx-menu-icon">{item.icon}</span>
            <span className="ctx-menu-label">{item.label}</span>
            {item.shortcut && <span className="ctx-menu-shortcut">{item.shortcut}</span>}
          </button>
        ),
      )}
    </div>
  );
};
