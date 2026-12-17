export interface TabularObjectBase {
  id: string;
  name: string;
  description?: string | null;
  lineageTag?: string | null;
  objectType: string;
  annotations?: Record<string, string>;
}

export interface TabularColumn extends TabularObjectBase {
  tableName: string;
  columnType: 'Data' | 'Calculated' | 'RowNumber' | 'CalculatedTableColumn';
  dataType: string;
  sourceColumn?: string | null;
  expression?: string | null;
  formatString?: string | null;
  displayFolder?: string | null;
  dataCategory?: string | null;
  sortByColumn?: string | null;
  summarizeBy: string;
  encodingHint?: string | null;
  isHidden: boolean;
  isKey: boolean;
  isUnique?: boolean;
  isNullable?: boolean;
  isAvailableInMdx: boolean;
}

export interface TabularMeasure extends TabularObjectBase {
  tableName: string;
  expression: string;
  formatString?: string | null;
  formatStringExpression?: string | null;
  displayFolder?: string | null;
  detailRowsExpression?: string | null;
  isHidden: boolean;
}

export interface TabularHierarchy extends TabularObjectBase {
  tableName: string;
  displayFolder?: string | null;
  isHidden: boolean;
  levels: { id: string; name: string; columnName: string; ordinal: number }[];
}

export interface TabularPartition extends TabularObjectBase {
  tableName: string;
  mode: string;
  sourceType: string;
  expression: string;
  dataSourceName?: string | null;
  entityName?: string | null;
  schemaName?: string | null;
}

export interface TabularCalculationItem extends TabularObjectBase {
  tableName: string;
  expression: string;
  ordinal: number;
  formatStringExpression?: string | null;
}

export interface TabularCalculationGroup extends TabularObjectBase {
  tableName: string;
  precedence: number;
  calculationItems: TabularCalculationItem[];
}

export interface TabularCalendar extends TabularObjectBase {
  tableName: string;
  mappings: { timeUnit: string; primaryColumn: string; associatedColumns: string[] }[];
}

export interface TabularTable extends TabularObjectBase {
  isHidden: boolean;
  isPrivate: boolean;
  dataCategory?: string | null;
  tableGroup?: string | null;
  columns: TabularColumn[];
  measures: TabularMeasure[];
  hierarchies: TabularHierarchy[];
  partitions: TabularPartition[];
  calendars: TabularCalendar[];
  calculationGroup?: TabularCalculationGroup | null;
}

export interface TabularRelationship extends TabularObjectBase {
  fromTable: string;
  fromColumn: string;
  toTable: string;
  toColumn: string;
  fromCardinality: 'One' | 'Many';
  toCardinality: 'One' | 'Many';
  crossFilteringBehavior: 'OneDirection' | 'BothDirections' | 'Automatic';
  securityFilteringBehavior?: 'OneDirection' | 'BothDirections' | 'None';
  isActive: boolean;
  relyOnReferentialIntegrity?: boolean;
}

export interface TabularDataSource extends TabularObjectBase {
  type: string;
  provider?: string | null;
  connectionString?: string | null;
  protocol?: string | null;
  impersonationMode?: string | null;
  address?: Record<string, string>;
}

export interface TabularNamedExpression extends TabularObjectBase {
  kind: string;
  expression: string;
  queryGroup?: string | null;
}

export interface TabularRole extends TabularObjectBase {
  modelPermission: string;
  tablePermissions: { id: string; tableName: string; filterExpression?: string | null; metadataPermission: string }[];
  members: { memberName: string; identityProvider: string }[];
}

export interface TabularPerspective extends TabularObjectBase {
  includedTables: string[];
  includedColumns: string[];
  includedMeasures: string[];
  includedHierarchies: string[];
}

export interface TabularCulture extends TabularObjectBase {
  translations: Record<string, { translatedCaption?: string; translatedDescription?: string; translatedDisplayFolder?: string }>;
}

export interface TabularDaxFunction extends TabularObjectBase {
  expression: string;
  packageId?: string | null;
  packageVersion?: string | null;
}

export interface TabularModel extends TabularObjectBase {
  databaseName: string;
  compatibilityLevel: number;
  culture: string;
  defaultMode: string;
  directLakeBehavior?: string;
  discourageImplicitMeasures: boolean;
  sourcePath?: string | null;
  serverName?: string | null;
  serverLastSchemaUpdateUtc?: string | null;
  serverCompatibilityLevel?: number | null;
  sourceType: string;
  saveFormat: string;
  dataSources: TabularDataSource[];
  tables: TabularTable[];
  relationships: TabularRelationship[];
  expressions: TabularNamedExpression[];
  roles: TabularRole[];
  perspectives: TabularPerspective[];
  cultures: TabularCulture[];
  functions: TabularDaxFunction[];
}

export interface ServerVersionCheck {
  hasConflict: boolean;
  isSchemaOutdated: boolean;
  isCompatLevelLower: boolean;
  isCompatLevelCapped: boolean;
  localBaselineSchemaUpdateUtc?: string | null;
  serverLastSchemaUpdateUtc?: string | null;
  localCompatibilityLevel: number;
  serverDatabaseCompatibilityLevel?: number | null;
  serverMaxSupportedCompatibilityLevel?: number | null;
  reasons: string[];
}

export interface ServerSyncResult {
  success: boolean;
  message: string;
  generatedTmsl?: string;
  warnings?: string[];
  requiresConfirmation?: boolean;
  versionCheck?: ServerVersionCheck | null;
  newServerLastSchemaUpdateUtc?: string | null;
  newServerCompatibilityLevel?: number | null;
}

export interface WorkspaceResponse {
  version: number;
  connectedServer?: string | null;
  canUndo: boolean;
  canRedo: boolean;
  nextUndo?: string | null;
  nextRedo?: string | null;
  model: TabularModel;
}

export interface DaxDiagnostic {
  code: string;
  severity: 'Info' | 'Warning' | 'Error';
  message: string;
  line: number;
  column: number;
  startOffset: number;
  length: number;
  objectPath?: string | null;
}

export interface DaxCodeAction {
  id: string;
  title: string;
  category: string;
  description: string;
  refactoredExpression: string;
}

export interface DaxAnalyzeEnvelope {
  analysis: {
    diagnostics: DaxDiagnostic[];
    declaredVariables: string[];
    unusedVariables: string[];
    hasErrors: boolean;
  };
  codeActions: DaxCodeAction[];
}

export interface BpaViolation {
  ruleId: string;
  ruleName: string;
  category: string;
  severity: number;
  description: string;
  objectId: string;
  objectName: string;
  objectType: string;
  objectPath: string;
  tableName?: string | null;
  hasAutoFix: boolean;
}

export interface BpaAnalysisResult {
  violations: BpaViolation[];
  errors: { ruleId: string; message: string }[];
  rulesEvaluated: number;
  analyzedAt: string;
}

export interface DiffChange {
  action: 'Added' | 'Removed' | 'Modified';
  objectType: string;
  objectPath: string;
  propertyName?: string | null;
  oldValue?: string | null;
  newValue?: string | null;
}

export interface ScriptExecutionResult {
  success: boolean;
  returnValue?: string | null;
  elapsedMilliseconds: number;
  messages: { level: string; text: string; timestamp: string }[];
  compileErrors: { line: number; column: number; id: string; message: string; severity: string }[];
  diff?: { changes: DiffChange[]; hasChanges: boolean; addedCount: number; removedCount: number; modifiedCount: number } | null;
  runtimeError?: string | null;
}

export interface MacroDefinition {
  id: string;
  name: string;
  category: string;
  description: string;
  validContexts: string;
  code: string;
  isBuiltIn: boolean;
}

export interface DependencyGraph {
  nodes: { id: string; name: string; objectType: string; tableName?: string | null }[];
  edges: { fromId: string; toId: string; referenceKind: string }[];
}

export interface VpaSummary {
  modelName: string;
  totalSizeBytes: number;
  tableCount: number;
  columnCount: number;
  relationshipCount: number;
  source: string;
  tables: { tableName: string; rowCount: number; totalSizeBytes: number; percentOfModel: number; columnCount: number; partitionCount: number }[];
  columns: { tableName: string; columnName: string; dataType: string; cardinality: number; totalSizeBytes: number; percentOfModel: number; encoding: string }[];
}

export interface PermissionGrants {
  modelMetadata: 'Deny' | 'Read' | 'Write';
  modelData: 'Deny' | 'Read' | 'Write';
  bpa: 'Deny' | 'Read' | 'Write';
  documents: 'Deny' | 'Read' | 'Write';
  macros: 'Deny' | 'Read' | 'Write';
}

export interface AiStatusResponse {
  provider: string;
  endpoint: string;
  modelName: string;
  hasApiKey: boolean;
  permissions: PermissionGrants;
  policy: {
    disableAi: boolean;
    disableMcpServer: boolean;
    requireMcpAccessToken: boolean;
    blockUnsafeScripts: boolean;
  };
  skills: { id: string; name: string; description: string }[];
  history: { role: string; content: string; timestamp: string; toolTraces?: { toolName: string; success: boolean; outputPreview: string; mutatedModel: boolean }[] }[];
  recentAudit: { timestampUtc: string; surface: string; eventType: string; toolName: string; outcome: string; summary?: string }[];
  auditDirectory: string;
}

export interface McpToolCatalogItem {
  name: string;
  title: string;
  category: string;
  description: string;
  resource: string;
  access: string;
  readOnly: boolean;
  destructive: boolean;
  allowed: boolean;
}

export interface McpResourceSpec {
  uri: string;
  name: string;
  description: string;
  mimeType: string;
}

export interface McpPromptSpec {
  name: string;
  title: string;
  description: string;
  arguments: { name: string; description: string; required: boolean }[];
}

export interface McpCapabilityCatalog {
  protocolVersion: string;
  toolCount: number;
  allowedToolCount: number;
  resourceCount: number;
  promptCount: number;
  instructions: string;
  tools: McpToolCatalogItem[];
  resources: McpResourceSpec[];
  prompts: McpPromptSpec[];
}

export interface McpStatusResponse {
  isEnabled: boolean;
  serverUri: string;
  accessToken: string;
  requireAccessToken: boolean;
  permissions: PermissionGrants;
  snippets: Record<string, string>;
  catalog?: McpCapabilityCatalog;
}

export interface GitStatusSnapshot {
  isGitRepository: boolean;
  repositoryRoot?: string | null;
  currentBranch?: string | null;
  ahead: number;
  behind: number;
  files: { path: string; indexStatus: string; workTreeStatus: string; isStaged: boolean; isUntracked: boolean }[];
  error?: string | null;
}

export interface DaxPackageInfo {
  id: string;
  version: string;
  authors: string;
  description: string;
  tags: string[];
  functions: { fullName: string; expression: string; description: string }[];
}

export interface QueryResultTable {
  columns: string[];
  rows: (string | number | boolean | null)[][];
  elapsedMilliseconds: number;
  totalRowsReturned: number;
  executedQuery?: string | null;
}

export interface ConnectorMetadata {
  providerId: string;
  displayName: string;
  category: string;
  isNativeBuiltIn: boolean;
  description: string;
  connectionFields: { key: string; label: string; required: boolean; isSecret: boolean; placeholder?: string }[];
}

export interface SelectedItem {
  id: string;
  kind: 'Model' | 'Table' | 'Column' | 'Measure' | 'Hierarchy' | 'Partition' | 'CalculationItem' | 'Relationship' | 'Role' | 'Perspective' | 'Culture' | 'NamedExpression' | 'Function' | 'DataSource';
  name: string;
  tableName?: string;
}

export interface DebugFilterEntry {
  id: string;
  tableName: string;
  columnName: string;
  filterExpression: string;
  isEnabled: boolean;
}

export interface DebugCallTreeNode {
  nodeId: string;
  label: string;
  expression: string;
  evaluatedValue?: string | null;
  line: number;
  children: DebugCallTreeNode[];
}

export interface DebugSessionState {
  sessionId: string;
  entryExpression: string;
  currentNodeId: string;
  callTree: DebugCallTreeNode;
  context: {
    filterContext: DebugFilterEntry[];
    rowContext: Record<string, string>;
  };
  locals: { name: string; value: string; dataType: string }[];
  watches: Record<string, string>;
}

export interface DaxOptimizationIssue {
  issueId: string;
  ruleCode: string;
  title: string;
  priority: 'High' | 'Medium' | 'Low';
  impactCategory: string;
  objectId: string;
  objectType: string;
  objectPath: string;
  explanation: string;
  recommendation: string;
  originalExpression: string;
  suggestedExpression?: string | null;
}

export interface DaxOptimizationReport {
  modelName: string;
  healthScore: number;
  totalMeasuresAnalyzed: number;
  totalCalcItemsAnalyzed: number;
  totalRlsAnalyzed: number;
  highPriorityCount: number;
  mediumPriorityCount: number;
  lowPriorityCount: number;
  analyzedAt: string;
  issues: DaxOptimizationIssue[];
}

export interface PivotGridResult {
  headers: string[];
  dataRows: (string | number | boolean | null)[][];
  grandTotalRow: (string | number | boolean | null)[];
  generatedDax: string;
  executionMode: string;
  elapsedMilliseconds: number;
}

export interface SavedRefreshOverrideProfile {
  id: string;
  name: string;
  description?: string | null;
  defaultRefreshType: string;
  tableOverrides: { tableName: string; partitionName?: string | null; overrideExpression?: string | null; refreshType?: string | null }[];
}

export interface SchemaDriftItem {
  driftKind: 'AddedColumn' | 'RemovedColumn' | 'TypeChanged';
  tableName: string;
  columnName: string;
  modelType?: string | null;
  sourceType?: string | null;
  suggestedDataType: string;
}

export interface KnowledgeSearchHit {
  id: string;
  category: string;
  title: string;
  snippet: string;
  tags: string;
}

export interface KnowledgeArticle {
  id: string;
  category: string;
  title: string;
  summary: string;
  body: string;
  tags: string;
}

