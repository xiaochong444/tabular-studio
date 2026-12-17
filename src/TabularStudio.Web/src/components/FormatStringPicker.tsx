import React, { useEffect, useState } from 'react';
import { useI18n } from '../i18n/I18nContext';
import { UiSelect } from './UiSelect';

interface FormatPreset {
  mask: string;
  zhLabel: string;
  enLabel: string;
  sample: string;
  kind: 'number' | 'percent' | 'date';
}

const FORMAT_PRESETS: FormatPreset[] = [
  { mask: '', zhLabel: '(默认 / 自动)', enLabel: '(Default / Auto)', sample: '12345.678', kind: 'number' },
  { mask: 'General', zhLabel: '通用格式 (General)', enLabel: 'General', sample: '12345.68', kind: 'number' },
  { mask: '#,0', zhLabel: '整数千分位 (#,0)', enLabel: 'Whole Number (#,0)', sample: '12,346', kind: 'number' },
  { mask: '#,0.00', zhLabel: '两位小数 (#,0.00)', enLabel: 'Decimal 2 (#,0.00)', sample: '12,345.68', kind: 'number' },
  { mask: '#,0.0', zhLabel: '一位小数 (#,0.0)', enLabel: 'Decimal 1 (#,0.0)', sample: '12,345.7', kind: 'number' },
  { mask: '¥#,0.00;¥-#,0.00;¥0.00', zhLabel: '人民币两位小数 (¥#,0.00)', enLabel: 'CNY Currency (¥#,0.00)', sample: '¥12,345.68', kind: 'number' },
  { mask: '¥#,0;¥-#,0;¥0', zhLabel: '人民币整数 (¥#,0)', enLabel: 'CNY Whole (¥#,0)', sample: '¥12,346', kind: 'number' },
  { mask: '$#,0.00;($#,0.00);$0.00', zhLabel: '美元货币 ($#,0.00)', enLabel: 'USD Currency ($#,0.00)', sample: '$12,345.68', kind: 'number' },
  { mask: '0.0%', zhLabel: '百分比 1 位小数 (0.0%)', enLabel: 'Percentage 1 (0.0%)', sample: '48.0%', kind: 'percent' },
  { mask: '0.00%', zhLabel: '百分比 2 位小数 (0.00%)', enLabel: 'Percentage 2 (0.00%)', sample: '48.04%', kind: 'percent' },
  { mask: '0%', zhLabel: '百分比整数 (0%)', enLabel: 'Percentage Whole (0%)', sample: '48%', kind: 'percent' },
  { mask: '+0.0%;-0.0%;0.0%', zhLabel: '带正负号增长率 (+0.0%;-0.0%;0.0%)', enLabel: 'Signed Growth (+0.0%;-0.0%;0.0%)', sample: '+12.5% / -3.4%', kind: 'percent' },
  { mask: '0.00E+00', zhLabel: '科学计数法 (0.00E+00)', enLabel: 'Scientific (0.00E+00)', sample: '1.23E+04', kind: 'number' },
  { mask: 'yyyy-MM-dd', zhLabel: '标准日期 (yyyy-MM-dd)', enLabel: 'ISO Date (yyyy-MM-dd)', sample: '2026-12-17', kind: 'date' },
  { mask: 'yyyy/MM/dd', zhLabel: '斜杠日期 (yyyy/MM/dd)', enLabel: 'Slash Date (yyyy/MM/dd)', sample: '2026/12/17', kind: 'date' },
  { mask: 'yyyy-MM', zhLabel: '年月 (yyyy-MM)', enLabel: 'Year-Month (yyyy-MM)', sample: '2026-12', kind: 'date' },
  { mask: 'yyyy"年"MM"月"dd"日"', zhLabel: '中文日期 (yyyy年MM月dd日)', enLabel: 'Chinese Date', sample: '2026年12月17日', kind: 'date' },
  { mask: 'yyyy-MM-dd HH:mm:ss', zhLabel: '日期时间 (yyyy-MM-dd HH:mm:ss)', enLabel: 'DateTime (yyyy-MM-dd HH:mm:ss)', sample: '2026-12-17 14:30:00', kind: 'date' },
];

function previewMask(mask: string): string {
  const known = FORMAT_PRESETS.find((p) => p.mask === mask);
  if (known) return known.sample;
  if (!mask) return '12345.678';
  if (/yyyy|mm|dd/i.test(mask) && !mask.includes('#') && !mask.includes('0')) {
    return mask
      .replace(/yyyy/gi, '2026')
      .replace(/MM/g, '12')
      .replace(/dd/gi, '17')
      .replace(/HH/g, '14')
      .replace(/mm/g, '30')
      .replace(/ss/gi, '00')
      .replace(/"/g, '');
  }
  if (mask.includes('%')) {
    const decimals = (mask.split('.')[1]?.match(/0/g) ?? []).length;
    const prefix = mask.startsWith('+') ? '+' : '';
    return `${prefix}${(48.036).toFixed(decimals)}%`;
  }
  const currency = mask.startsWith('¥') ? '¥' : mask.startsWith('$') ? '$' : mask.startsWith('€') ? '€' : '';
  const decimals = (mask.split('.')[1]?.match(/[0#]/g) ?? []).length;
  const formatted = (12345.678).toLocaleString('en-US', {
    minimumFractionDigits: decimals,
    maximumFractionDigits: decimals,
  });
  return `${currency}${formatted}`;
}

interface Props {
  label: string;
  value: string;
  onCommit: (next: string) => void;
}

export const FormatStringPicker: React.FC<Props> = ({ label, value, onCommit }) => {
  const { locale } = useI18n();
  const [draft, setDraft] = useState(value);
  useEffect(() => setDraft(value), [value]);

  const isPreset = FORMAT_PRESETS.some((p) => p.mask === draft);
  const selectValue = isPreset ? draft : '__CUSTOM__';

  const options = [
    ...FORMAT_PRESETS.map((p) => ({
      value: p.mask,
      label: locale === 'zh-CN' ? p.zhLabel : p.enLabel,
    })),
    {
      value: '__CUSTOM__',
      label: locale === 'zh-CN' ? '自定义格式字符串...' : 'Custom Format Mask...',
    },
  ];

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 5, marginBottom: 8 }}>
      <div className="prop-row" style={{ marginBottom: 0 }}>
        <span className="prop-label">{label}</span>
        <UiSelect
          value={selectValue}
          searchable
          style={{ width: '100%' }}
          options={options}
          onChange={(val) => {
            if (val === '__CUSTOM__') return;
            setDraft(val);
            if (val !== value) onCommit(val);
          }}
        />
      </div>

      <div className="prop-row" style={{ marginBottom: 0 }}>
        <span className="prop-label" style={{ fontSize: 11, color: 'var(--text-muted)' }}>
          {locale === 'zh-CN' ? '格式掩码' : 'Mask'}
        </span>
        <input
          className="input mono"
          style={{ fontSize: 11.5 }}
          placeholder={locale === 'zh-CN' ? '如 #,0.00 或 0.0%' : 'e.g. #,0.00 or 0.0%'}
          value={draft}
          onChange={(e) => setDraft(e.target.value)}
          onBlur={() => { if (draft !== value) onCommit(draft); }}
          onKeyDown={(e) => { if (e.key === 'Enter' && draft !== value) onCommit(draft); }}
        />
      </div>

      <div
        style={{
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          padding: '3px 8px',
          borderRadius: 4,
          background: 'var(--bg-canvas)',
          border: '1px solid var(--border)',
          fontSize: 11.5,
        }}
      >
        <span style={{ color: 'var(--text-muted)' }}>{locale === 'zh-CN' ? '效果预览' : 'Preview'}</span>
        <span className="mono" style={{ color: '#7ee787', fontWeight: 600 }}>{previewMask(draft)}</span>
      </div>
    </div>
  );
};
