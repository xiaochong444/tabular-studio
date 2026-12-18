import type {
  AiStatusResponse,
  BpaAnalysisResult,
  ConnectorMetadata,
  DaxAnalyzeEnvelope,
  DaxDiagnostic,
  DaxOptimizationReport,
  DaxPackageInfo,
  DebugSessionState,
  DependencyGraph,
  GitStatusSnapshot,
  KnowledgeArticle,
  KnowledgeSearchHit,
  MacroDefinition,
  McpStatusResponse,
  PermissionGrants,
  PivotGridResult,
  QueryResultTable,
  SavedRefreshOverrideProfile,
  SchemaDriftItem,
  ScriptExecutionResult,
  ServerSyncResult,
  TabularCalendar,
  VpaSummary,
  WorkspaceResponse,
} from '../types/tabular';

export type AsAuthMode = 'Session' | 'WindowsIntegrated' | 'WindowsCredentials' | 'UsernamePassword' | 'ConnectionString';

export interface AsAuthOptions {
  authMode?: AsAuthMode;
  username?: string;
  password?: string;
}

export type AppUpdateState =
  | 'Idle'
  | 'Checking'
  | 'UpToDate'
  | 'UpdateAvailable'
  | 'Downloading'
  | 'Verifying'
  | 'ReadyToInstall'
  | 'Applying'
  | 'Error';

export interface AppUpdateStatus {
  currentVersion: string;
  repository: string;
  state: AppUpdateState;
  updateAvailable: boolean;
  canAutoApply: boolean;
  installDirectory?: string | null;
  latestVersion?: string | null;
  releaseTag?: string | null;
  releaseName?: string | null;
  releaseUrl?: string | null;
  releaseNotes?: string | null;
  publishedAt?: string | null;
  isPrerelease: boolean;
  assetName?: string | null;
  assetSizeBytes: number;
  downloadUrl?: string | null;
  downloadedBytes: number;
  totalBytes: number;
  progressPercent: number;
  speedBytesPerSec: number;
  sha256Verified: boolean;
  expectedSha256?: string | null;
  actualSha256?: string | null;
  downloadedZipPath?: string | null;
  stagingDirectory?: string | null;
  lastCheckedUtc?: string | null;
  errorMessage?: string | null;
}

async function request<T>(url: string, init?: RequestInit): Promise<T> {
  const res = await fetch(url, {
    headers: { 'Content-Type': 'application/json', ...(init?.headers ?? {}) },
    ...init,
  });
  const text = await res.text();
  if (!res.ok) {
    try {
      const err = JSON.parse(text);
      throw new Error(err.error || err.title || `HTTP ${res.status}`);
    } catch (e) {
      if (e instanceof Error && !text.startsWith('{')) throw new Error(text || `HTTP ${res.status}`);
      throw e;
    }
  }
  return text ? (JSON.parse(text) as T) : (undefined as T);
}

export const api = {
  // Model & Workspace
  getModel: () => request<WorkspaceResponse>('/api/model'),
  getModelVersion: () => request<{ version: number; connectedServer?: string | null; modelName: string; tableCount: number; measureCount: number; relationshipCount: number }>('/api/model/version'),
  loadSample: () => request<WorkspaceResponse>('/api/model/sample', { method: 'POST' }),
  newModel: (name: string, compatibilityLevel = 1600, culture = 'zh-CN') =>
    request<WorkspaceResponse>('/api/model/new', { method: 'POST', body: JSON.stringify({ name, compatibilityLevel, culture }) }),
  openPath: (path: string) =>
    request<WorkspaceResponse>('/api/model/open', { method: 'POST', body: JSON.stringify({ path }) }),
  savePath: (path: string, format: string) =>
    request<{ saved: boolean; path: string; format: string }>('/api/model/save', { method: 'POST', body: JSON.stringify({ path, format }) }),
  browseFs: (path?: string) =>
    request<{
      currentPath: string;
      parentPath: string | null;
      drives: { name: string; fullPath: string }[];
      quickLinks: { label: string; path: string }[];
      directories: { name: string; fullPath: string }[];
      files: { name: string; fullPath: string; sizeBytes: number }[];
    }>(path ? `/api/model/fs-browse?path=${encodeURIComponent(path)}` : '/api/model/fs-browse'),
  mkdirFs: (parentPath: string, folderName: string) =>
    request<{ createdPath: string }>('/api/model/fs-mkdir', { method: 'POST', body: JSON.stringify({ parentPath, folderName }) }),
  exportBim: () => fetch('/api/model/export/bim').then((r) => r.text()),
  exportTmsl: () => fetch('/api/model/export/tmsl').then((r) => r.text()),
  undo: () => request<WorkspaceResponse>('/api/model/undo', { method: 'POST' }),
  redo: () => request<WorkspaceResponse>('/api/model/redo', { method: 'POST' }),
  updateObject: (id: string, updates: Record<string, unknown>) =>
    request<WorkspaceResponse>(`/api/model/object/${encodeURIComponent(id)}`, { method: 'PUT', body: JSON.stringify(updates) }),
  batchUpdateObjects: (ids: string[], updates: Record<string, unknown>) =>
    request<{ updatedCount: number; workspace: WorkspaceResponse }>('/api/model/batch-update', {
      method: 'POST',
      body: JSON.stringify({ ids, updates }),
    }),
  deleteObject: (id: string) =>
    request<WorkspaceResponse>(`/api/model/object/${encodeURIComponent(id)}`, { method: 'DELETE' }),
  addTable: (name: string, tableGroup?: string, description?: string) =>
    request<{ created: { id: string } }>('/api/model/table', { method: 'POST', body: JSON.stringify({ name, tableGroup, description, isCalculated: false }) }),
  addMeasure: (tableName: string, name: string, expression = '0', displayFolder?: string, formatString?: string, description?: string) =>
    request<{ created: { id: string } }>('/api/model/measure', { method: 'POST', body: JSON.stringify({ tableName, name, expression, displayFolder, formatString, description }) }),
  addColumn: (tableName: string, name: string, dataType = 'String', isCalculated = false, expression?: string, sourceColumn?: string, isHidden = false, formatString?: string) =>
    request<{ created: { id: string } }>('/api/model/column', { method: 'POST', body: JSON.stringify({ tableName, name, dataType, isCalculated, expression, sourceColumn, isHidden, formatString }) }),
  addRelationship: (
    fromTable: string,
    fromColumn: string,
    toTable: string,
    toColumn: string,
    options?: {
      fromCardinality?: string;
      toCardinality?: string;
      crossFilteringBehavior?: string;
      securityFilteringBehavior?: string;
      isActive?: boolean;
      relyOnReferentialIntegrity?: boolean;
    },
  ) =>
    request<{ created: { id: string } }>('/api/model/relationship', {
      method: 'POST',
      body: JSON.stringify({ fromTable, fromColumn, toTable, toColumn, ...(options ?? {}) }),
    }),
  addFunction: (name: string, expression: string, description?: string) =>
    request<{ created: { id: string } }>('/api/model/function', { method: 'POST', body: JSON.stringify({ name, expression, description }) }),
  addPerspective: (name: string) =>
    request<{ created: { id: string } }>('/api/model/perspective', { method: 'POST', body: JSON.stringify({ name }) }),
  addDataSource: (name: string, connectionString?: string) =>
    request<{ created: { id: string } }>('/api/model/datasource', {
      method: 'POST',
      body: JSON.stringify({ name, type: 'provider', provider: 'System.Data.SqlClient', connectionString, impersonationMode: 'impersonateServiceAccount' }),
    }),
  addHierarchy: (tableName: string, name: string, levelColumns: string[], displayFolder?: string, description?: string) =>
    request<{ created: { id: string } }>('/api/model/hierarchy', {
      method: 'POST',
      body: JSON.stringify({ tableName, name, levelColumns, displayFolder, description }),
    }),
  addCalculationGroup: (name: string, attributeColumnName = 'Calculation Item', precedence = 10) =>
    request<{ created: { id: string } }>('/api/model/calculation-group', {
      method: 'POST',
      body: JSON.stringify({ name, attributeColumnName, precedence }),
    }),
  addCalculationItem: (tableName: string, name: string, expression = 'SELECTEDMEASURE()', formatStringExpression?: string, ordinal?: number) =>
    request<{ created: { id: string } }>('/api/model/calculation-item', {
      method: 'POST',
      body: JSON.stringify({ tableName, name, expression, formatStringExpression, ordinal }),
    }),
  addPartition: (tableName: string, name: string, sourceType: string, expression: string, mode = 'Import', dataSourceName?: string) =>
    request<{ created: { id: string } }>('/api/model/partition', {
      method: 'POST',
      body: JSON.stringify({ tableName, name, sourceType, expression, mode, dataSourceName }),
    }),
  addNamedExpression: (name: string, expression: string, kind = 'm', queryGroup?: string, description?: string) =>
    request<{ created: { id: string } }>('/api/model/expression', {
      method: 'POST',
      body: JSON.stringify({ name, expression, kind, queryGroup, description }),
    }),
  togglePerspective: (perspectiveName: string, memberType: string, memberKey: string, included: boolean) =>
    request<WorkspaceResponse>('/api/model/perspective/toggle', { method: 'PUT', body: JSON.stringify({ perspectiveName, memberType, memberKey, included }) }),
  upsertTranslation: (cultureName: string, objectKey: string, translatedCaption?: string, translatedDescription?: string, translatedDisplayFolder?: string) =>
    request<WorkspaceResponse>('/api/model/translation', { method: 'PUT', body: JSON.stringify({ cultureName, objectKey, translatedCaption, translatedDescription, translatedDisplayFolder }) }),
  batchRename: (targetType: string, find: string, replace: string, useRegex: boolean) =>
    request<{ renamedCount: number }>('/api/model/batch-rename', { method: 'POST', body: JSON.stringify({ targetType, find, replace, useRegex }) }),

  // DAX & M
  analyzeDax: (expression: string, contextTable?: string) =>
    request<DaxAnalyzeEnvelope>('/api/dax/analyze', { method: 'POST', body: JSON.stringify({ expression, contextTable }) }),
  getModelDiagnostics: () => request<DaxDiagnostic[]>('/api/dax/diagnostics'),
  formatDax: (expression: string) =>
    request<{ formatted: string }>('/api/dax/format', { method: 'POST', body: JSON.stringify({ expression }) }),
  getDependencies: (focus?: string) =>
    request<DependencyGraph>(focus ? `/api/dax/dependencies?focus=${encodeURIComponent(focus)}` : '/api/dax/dependencies'),
  getMeasureScript: (tableName: string) =>
    request<{ tableName: string; script: string }>(`/api/dax/script/${encodeURIComponent(tableName)}`),
  applyMeasureScript: (expression: string) =>
    request<{ updatedCount: number }>('/api/dax/script/apply', { method: 'POST', body: JSON.stringify({ expression }) }),
  getDaxCompletions: () =>
    request<{ label: string; kind: string; insertText: string; detail: string }[]>('/api/dax/completions'),

  // BPA, VertiPaq, DaxLib
  runBpa: () => request<BpaAnalysisResult>('/api/bpa/analyze'),
  applyBpaFix: (ruleId: string, objectId: string) =>
    request<ScriptExecutionResult>('/api/bpa/fix', { method: 'POST', body: JSON.stringify({ ruleId, objectId }) }),
  applyAllBpaFixes: () =>
    request<{ fixedCount: number; remainingViolations: number; errors: string[] }>('/api/bpa/fix-all', { method: 'POST' }),
  getVpaxStats: () => request<VpaSummary>('/api/vpax/stats'),
  searchDaxLib: (q = '') => request<DaxPackageInfo[]>(`/api/daxlib/search?q=${encodeURIComponent(q)}`),
  installDaxPackage: (packageId: string) =>
    request<{ installedFunctions: number }>('/api/daxlib/install', { method: 'POST', body: JSON.stringify({ packageId }) }),
  uninstallDaxPackage: (packageId: string) =>
    request<{ removedFunctions: number }>('/api/daxlib/uninstall', { method: 'POST', body: JSON.stringify({ packageId }) }),

  // Scripting & Macros
  validateScript: (code: string) =>
    request<{ line: number; column: number; id: string; message: string; severity: string }[]>('/api/scripting/validate', { method: 'POST', body: JSON.stringify({ code }) }),
  executeScript: (code: string, selectedObjectIds: string[] = [], transactionName?: string) =>
    request<ScriptExecutionResult>('/api/scripting/execute', { method: 'POST', body: JSON.stringify({ code, selectedObjectIds, transactionName }) }),
  listMacros: () => request<MacroDefinition[]>('/api/scripting/macros'),
  saveMacro: (macro: Partial<MacroDefinition>) =>
    request<MacroDefinition>('/api/scripting/macros', { method: 'POST', body: JSON.stringify(macro) }),
  runMacro: (id: string, selectedObjectIds: string[] = []) =>
    request<ScriptExecutionResult>(`/api/scripting/macros/${encodeURIComponent(id)}/run`, { method: 'POST', body: JSON.stringify({ selectedObjectIds }) }),

  // Connectivity & Semantic Bridge
  discoverPbiInstances: () =>
    request<{ displayName: string; connectionString: string; port: number; processId: number }[]>('/api/connect/pbi-instances'),
  listDatabases: (connectionString: string, auth?: AsAuthOptions) =>
    request<{ name: string; compatibilityLevel: number; estimatedSizeBytes: number }[]>('/api/connect/databases', {
      method: 'POST',
      body: JSON.stringify({
        connectionString,
        authMode: auth?.authMode,
        username: auth?.username,
        password: auth?.password,
      }),
    }),
  openFromServer: (connectionString: string, databaseName?: string, auth?: AsAuthOptions) =>
    request<WorkspaceResponse>('/api/connect/open-server', {
      method: 'POST',
      body: JSON.stringify({
        connectionString,
        databaseName,
        authMode: auth?.authMode,
        username: auth?.username,
        password: auth?.password,
      }),
    }),
  saveMetadataToServer: (force = false) =>
    request<ServerSyncResult>('/api/connect/save-server', { method: 'POST', body: JSON.stringify({ force }) }),
  runDaxQuery: (query: string, maxRows = 500) =>
    request<QueryResultTable>('/api/connect/query', { method: 'POST', body: JSON.stringify({ query, maxRows }) }),
  previewTable: (tableName: string, topN = 100) =>
    request<QueryResultTable>('/api/connect/preview', { method: 'POST', body: JSON.stringify({ tableName, topN }) }),
  listConnectorPlugins: () => request<ConnectorMetadata[]>('/api/connect/plugins'),
  testConnectorPlugin: (providerId: string, settings: Record<string, string>) =>
    request<{ success: boolean; message: string }>(`/api/connect/plugins/${encodeURIComponent(providerId)}/test`, { method: 'POST', body: JSON.stringify(settings) }),
  browseConnectorPlugin: (providerId: string, settings: Record<string, string>) =>
    request<{
      schema: string;
      name: string;
      objectType: string;
      alreadyInModel?: boolean;
      existingTableName?: string | null;
      columns: { name: string; providerType: string }[];
    }[]>(
      `/api/connect/plugins/${encodeURIComponent(providerId)}/browse`,
      { method: 'POST', body: JSON.stringify(settings) },
    ),
  importTablesFromPlugin: (
    providerId: string,
    settings: Record<string, string>,
    tables?: string[],
    dataSourceName?: string,
    storageMode?: string,
  ) =>
    request<{ importedCount: number; importedTables: string[]; skippedCount?: number; skippedTables?: string[] }>(
      `/api/connect/plugins/${encodeURIComponent(providerId)}/import-tables`,
      { method: 'POST', body: JSON.stringify({ settings, tables, useMPartition: false, dataSourceName, storageMode }) },
    ),
  importMetricView: (yaml: string, hostname: string, httpPath: string, overrideTableName?: string) =>
    request<{ result: { success: boolean; tableName: string; columnsAdded: number; measuresAdded: number; relationshipsAdded: number; diagnostics: { severity: string; message: string }[] } }>(
      '/api/bridge/databricks/import',
      { method: 'POST', body: JSON.stringify({ yaml, hostname, httpPath, overrideTableName }) }
    ),

  // AI & MCP & Governance
  getAiStatus: () => request<AiStatusResponse>('/api/ai/status'),
  updateAiSettings: (settings: { provider?: string; apiKey?: string; endpoint?: string; modelName?: string; permissions?: PermissionGrants }) =>
    request<AiStatusResponse>('/api/ai/settings', { method: 'PUT', body: JSON.stringify(settings) }),
  updatePolicy: (policy: { disableAi: boolean; disableMcpServer: boolean; requireMcpAccessToken: boolean; blockUnsafeScripts: boolean }) =>
    request<AiStatusResponse>('/api/ai/policy', { method: 'PUT', body: JSON.stringify(policy) }),
  sendAiChat: (message: string, skillId?: string, locale?: string) =>
    request<{ assistantMessage: AiStatusResponse['history'][0]; modelWasModified: boolean; promptTokens: number; completionTokens: number }>(
      '/api/ai/chat',
      { method: 'POST', body: JSON.stringify({ message, skillId, locale }) }
    ),
  clearAiChat: () => request<{ cleared: boolean }>('/api/ai/clear', { method: 'POST' }),
  getMcpStatus: () => request<McpStatusResponse>('/api/mcp/status'),
  updateMcpConfig: (config: { isEnabled?: boolean; requireAccessToken?: boolean; permissions?: PermissionGrants }) =>
    request<McpStatusResponse>('/api/mcp/config', { method: 'PUT', body: JSON.stringify(config) }),
  regenerateMcpToken: () => request<McpStatusResponse>('/api/mcp/regenerate-token', { method: 'POST' }),

  // Git
  getGitStatus: (path?: string) =>
    request<GitStatusSnapshot>(path ? `/api/git/status?path=${encodeURIComponent(path)}` : '/api/git/status'),
  stageGitFile: (filePath: string) =>
    request<{ success: boolean }>('/api/git/stage', { method: 'POST', body: JSON.stringify({ filePath }) }),
  unstageGitFile: (filePath: string) =>
    request<{ success: boolean }>('/api/git/unstage', { method: 'POST', body: JSON.stringify({ filePath }) }),
  commitGit: (message: string, stageAll = true) =>
    request<{ success: boolean; output: string; error: string }>('/api/git/commit', { method: 'POST', body: JSON.stringify({ message, stageAll }) }),
  getGitDiff: (filePath?: string) =>
    request<{ success: boolean; output: string }>(filePath ? `/api/git/diff?filePath=${encodeURIComponent(filePath)}` : '/api/git/diff'),

  // Phase 2: DAX Debugger
  startDebugger: (expression?: string, measureName?: string) =>
    request<DebugSessionState>('/api/debugger/start', { method: 'POST', body: JSON.stringify({ expression, measureName }) }),
  debugStepInto: (sessionId: string) =>
    request<DebugSessionState>(`/api/debugger/${encodeURIComponent(sessionId)}/step-into`, { method: 'POST' }),
  debugStepOver: (sessionId: string) =>
    request<DebugSessionState>(`/api/debugger/${encodeURIComponent(sessionId)}/step-over`, { method: 'POST' }),
  debugJump: (sessionId: string, nodeId: string) =>
    request<DebugSessionState>(`/api/debugger/${encodeURIComponent(sessionId)}/jump`, { method: 'POST', body: JSON.stringify({ nodeId }) }),
  debugToggleFilter: (sessionId: string, filterId: string, enabled: boolean) =>
    request<DebugSessionState>(`/api/debugger/${encodeURIComponent(sessionId)}/toggle-filter`, { method: 'POST', body: JSON.stringify({ filterId, enabled }) }),
  debugAddFilter: (sessionId: string, tableName: string, columnName: string, filterExpression: string) =>
    request<DebugSessionState>(`/api/debugger/${encodeURIComponent(sessionId)}/add-filter`, { method: 'POST', body: JSON.stringify({ tableName, columnName, filterExpression }) }),
  debugWatch: (sessionId: string, expression: string) =>
    request<DebugSessionState>(`/api/debugger/${encodeURIComponent(sessionId)}/watch`, { method: 'POST', body: JSON.stringify({ expression }) }),

  // Phase 2: Local DAX Optimizer
  runOptimizer: () => request<DaxOptimizationReport>('/api/optimizer/analyze'),
  applyOptimization: (objectId: string, ruleCode: string, suggestedExpression: string) =>
    request<{ applied: boolean; report: DaxOptimizationReport }>('/api/optimizer/apply', {
      method: 'POST',
      body: JSON.stringify({ objectId, ruleCode, suggestedExpression }),
    }),

  // Phase 2: Pivot Grid & Streaming XLSX/CSV Export
  runPivotQuery: (rows: { tableName: string; columnName: string }[], columns: { tableName: string; columnName: string }[], measures: string[]) =>
    request<PivotGridResult>('/api/pivot/query', { method: 'POST', body: JSON.stringify({ rows, columns, measures }) }),

  // Phase 2: Refresh Profiles, Schema Compare, Deployment, Multi-Calendar, RLS/OLS
  listRefreshProfiles: () =>
    request<{ profiles: SavedRefreshOverrideProfile[]; jobs: { jobId: string; target: string; refreshType: string; status: string; startedAt: string; errorMessage?: string }[] }>('/api/advanced/refresh-profiles'),
  saveRefreshProfile: (profile: Partial<SavedRefreshOverrideProfile>) =>
    request<SavedRefreshOverrideProfile>('/api/advanced/refresh-profiles', { method: 'POST', body: JSON.stringify(profile) }),
  runRefreshProfile: (id: string) =>
    request<{ message?: string; status?: string }>(`/api/advanced/refresh-profiles/${encodeURIComponent(id)}/run`, { method: 'POST' }),
  compareTableSchema: (tableName: string) =>
    request<{ tableName: string; hasDrift: boolean; drifts: SchemaDriftItem[] }>('/api/advanced/schema/compare', { method: 'POST', body: JSON.stringify({ tableName }) }),
  syncTableSchema: (tableName: string, drifts: SchemaDriftItem[]) =>
    request<{ appliedCount: number }>('/api/advanced/schema/sync', { method: 'POST', body: JSON.stringify({ tableName, drifts }) }),
  deployModel: (
    connectionString: string,
    databaseName: string,
    execute: boolean,
    opts?: {
      deployPartitions?: boolean;
      deployRoles?: boolean;
      deployDataSources?: boolean;
      force?: boolean;
      authMode?: AsAuthMode;
      username?: string;
      password?: string;
    },
  ) =>
    request<ServerSyncResult>('/api/connect/deploy', {
      method: 'POST',
      body: JSON.stringify({
        connectionString,
        databaseName,
        deployPartitions: opts?.deployPartitions ?? true,
        deployRoles: opts?.deployRoles ?? true,
        deployDataSources: opts?.deployDataSources ?? true,
        execute,
        force: opts?.force ?? false,
        authMode: opts?.authMode,
        username: opts?.username,
        password: opts?.password,
      }),
    }),
  refreshModel: (tableName: string | null = null, refreshType = 'Full') =>
    request<{ jobId: string; target: string; refreshType: string; status: string; errorMessage?: string }>('/api/connect/refresh', {
      method: 'POST',
      body: JSON.stringify({ tableName, refreshType }),
    }),
  upsertCalendar: (tableName: string, calendar: TabularCalendar) =>
    request<unknown>(`/api/modeling/calendars/${encodeURIComponent(tableName)}`, { method: 'POST', body: JSON.stringify(calendar) }),
  deleteCalendar: (tableName: string, calendarId: string) =>
    request<unknown>(`/api/modeling/calendars/${encodeURIComponent(tableName)}/${encodeURIComponent(calendarId)}`, { method: 'DELETE' }),
  addRole: (name: string, modelPermission = 'Read', description = '') =>
    request<unknown>('/api/model/role', { method: 'POST', body: JSON.stringify({ name, modelPermission, description }) }),
  upsertRolePermission: (roleId: string, tableName: string, filterExpression: string, metadataPermission = 'Default') =>
    request<unknown>(`/api/modeling/roles/${encodeURIComponent(roleId)}/permission`, {
      method: 'PUT',
      body: JSON.stringify({ tableName, filterExpression, metadataPermission }),
    }),
  addRoleMember: (roleId: string, memberName: string, identityProvider = 'AzureAD') =>
    request<unknown>(`/api/modeling/roles/${encodeURIComponent(roleId)}/member`, {
      method: 'POST',
      body: JSON.stringify({ memberName, identityProvider }),
    }),

  // Phase 2: Knowledge Base & ADMX/VPAX
  searchKb: (q: string) => request<{ databasePath: string; hits: KnowledgeSearchHit[] }>(`/api/kb/search?q=${encodeURIComponent(q)}`),
  getKbArticle: (id: string) => request<KnowledgeArticle>(`/api/kb/article/${encodeURIComponent(id)}`),
  getAdmxTemplate: () => fetch('/api/governance/admx').then((r) => r.text()),
  getAdmlTemplate: () => fetch('/api/governance/adml').then((r) => r.text()),
  previewVpaxObfuscation: () => request<{ fileName: string; archiveSizeBytes: number; dictionaryJson: string }>('/api/vpax/obfuscation-preview'),

  // Auto-Update (GitHub Releases)
  getUpdateStatus: () => request<AppUpdateStatus>('/api/update/status'),
  checkForUpdates: (includePrerelease = false) =>
    request<AppUpdateStatus>('/api/update/check', {
      method: 'POST',
      body: JSON.stringify({ includePrerelease }),
    }),
  startUpdateDownload: () =>
    request<AppUpdateStatus>('/api/update/download', { method: 'POST' }),
  cancelUpdateDownload: () =>
    request<AppUpdateStatus>('/api/update/cancel', { method: 'POST' }),
  applyUpdate: () =>
    request<{ started: boolean; message: string; logPath?: string; status: AppUpdateStatus }>('/api/update/apply', {
      method: 'POST',
    }),
  openUpdateDownloadDir: () =>
    request<{ opened: boolean; path: string }>('/api/update/open-download-dir', { method: 'POST' }),
};
