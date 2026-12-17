import type { TabularTable } from '../types/tabular';

export type EffectiveStorageMode = 'Import' | 'DirectQuery' | 'Dual' | 'DirectLake' | 'Mixed' | 'Calculated';

export function getTableStorageMode(table: TabularTable, modelDefaultMode = 'Import'): EffectiveStorageMode {
  if (table.calculationGroup) return 'Calculated';
  const dataParts = table.partitions.filter(
    (p) => p.sourceType !== 'Calculated' && p.sourceType !== 'CalculationGroup',
  );
  if (dataParts.length === 0) return 'Calculated';

  const normalized = Array.from(
    new Set(
      dataParts.map((p) => {
        const m = (p.mode || 'Default').trim();
        return m === 'Default' ? (modelDefaultMode || 'Import') : m;
      }),
    ),
  );
  if (normalized.length > 1) return 'Mixed';
  const mode = normalized[0];
  if (mode === 'DirectQuery' || mode === 'Dual' || mode === 'DirectLake' || mode === 'Import') {
    return mode;
  }
  return 'Import';
}

export interface StorageModeBadgeInfo {
  shortLabel: string;
  bg: string;
  color: string;
  border: string;
  titleZh: string;
  titleEn: string;
}

export function getStorageModeBadge(mode: EffectiveStorageMode): StorageModeBadgeInfo | null {
  switch (mode) {
    case 'DirectQuery':
      return {
        shortLabel: 'DQ',
        bg: 'rgba(240, 136, 62, 0.18)',
        color: '#f0883e',
        border: 'rgba(240, 136, 62, 0.5)',
        titleZh: '直连查询 (DirectQuery) — 实时透传 SQL 查询，不在内存中缓存数据',
        titleEn: 'DirectQuery — live SQL pass-through, no in-memory cache',
      };
    case 'Dual':
      return {
        shortLabel: 'Dual',
        bg: 'rgba(188, 140, 255, 0.18)',
        color: '#d2a8ff',
        border: 'rgba(188, 140, 255, 0.5)',
        titleZh: '混合双模式 (Dual) — 同时支持内存缓存与 DirectQuery 联查（推荐维度表）',
        titleEn: 'Dual — cached for Import queries and DirectQuery-capable for DQ facts',
      };
    case 'DirectLake':
      return {
        shortLabel: 'DL',
        bg: 'rgba(56, 211, 246, 0.16)',
        color: '#56d4f5',
        border: 'rgba(56, 211, 246, 0.45)',
        titleZh: 'Direct Lake — 直接从 OneLake Delta 表按需加载列数据',
        titleEn: 'Direct Lake — loads Delta parquet columns directly from OneLake',
      };
    case 'Mixed':
      return {
        shortLabel: 'Mix',
        bg: 'rgba(229, 192, 123, 0.18)',
        color: '#e5c07b',
        border: 'rgba(229, 192, 123, 0.5)',
        titleZh: '混合分区模式 (Mixed) — 表内不同分区采用了不同的存储模式',
        titleEn: 'Mixed — table contains partitions with different storage modes',
      };
    default:
      return null;
  }
}
