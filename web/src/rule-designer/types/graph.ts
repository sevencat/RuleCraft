export type NodeType = 'inputNode' | 'decisionTable' | 'expressionNode' | 'outputNode'

export interface XYPosition {
  x: number
  y: number
}

/** 规则参数（模板变量）声明：表达式中通过 params.<key> 引用，可由外部输入覆盖默认值。 */
export interface RuleParameter {
  key: string
  label?: string
  type?: string
  defaultValue?: unknown
  required?: boolean
  description?: string
  [key: string]: unknown
}

export interface RuleGraph {
  schemaVersion?: string
  nodes: RuleNode[]
  edges: RuleEdge[]
  parameters?: RuleParameter[]
  [key: string]: unknown
}

export interface RuleNode {
  id: string
  type: NodeType | string
  name: string
  position?: XYPosition
  config?: Record<string, unknown>
  [key: string]: unknown
}

export interface RuleEdge {
  id?: string
  source: string
  target: string
  sourceHandle?: string | null
  [key: string]: unknown
}

export interface InputFieldSchema {
  key: string
  label?: string
  type?: string
  description?: string
  [key: string]: unknown
}

export interface InputNodeConfig {
  inputSchema?: InputFieldSchema[]
  [key: string]: unknown
}

export interface DecisionTableInputColumn {
  id: string
  label?: string
  expr?: string
  [key: string]: unknown
}

export interface DecisionTableOutputColumn {
  id: string
  label?: string
  field: string
  [key: string]: unknown
}

export interface DecisionTableRow {
  id: string
  inputs?: Record<string, string>
  outputs?: Record<string, string>
  comment?: string
  [key: string]: unknown
}

export interface DecisionTableConfig {
  hitPolicy?: string
  inputs?: DecisionTableInputColumn[]
  outputs?: DecisionTableOutputColumn[]
  rows?: DecisionTableRow[]
  [key: string]: unknown
}

export interface AssignmentConfig {
  targetField: string
  expression: string
  [key: string]: unknown
}

export interface ExpressionNodeConfig {
  assignments?: AssignmentConfig[]
  [key: string]: unknown
}

export interface OutputNodeConfig {
  outputFields?: string[]
  [key: string]: unknown
}

export function getInputConfig(node: RuleNode): InputNodeConfig {
  return (node.config ?? {}) as unknown as InputNodeConfig
}

export function getDecisionTableConfig(node: RuleNode): DecisionTableConfig {
  return (node.config ?? {}) as unknown as DecisionTableConfig
}

export function getExpressionConfig(node: RuleNode): ExpressionNodeConfig {
  return (node.config ?? {}) as unknown as ExpressionNodeConfig
}

export function getOutputConfig(node: RuleNode): OutputNodeConfig {
  return (node.config ?? {}) as unknown as OutputNodeConfig
}

export interface ValidationIssue {
  severity: 'error' | 'warning' | string
  code: string
  message: string
  nodeId?: string | null
  rowId?: string | null
  columnId?: string | null
  assignment?: string | null
  paramKey?: string | null
}

export interface ValidationResult {
  valid: boolean
  issues: ValidationIssue[]
}

export interface NodeTrace {
  nodeId: string
  name?: string
  type?: string
  order: number
  success: boolean
  elapsedMs: number
  output?: unknown
  hitRowIndex?: number | null
  hitRowIds?: string[] | null
  error?: string | null
}

export interface SimulationError {
  code: string
  message: string
  nodeId?: string | null
  rowId?: string | null
  columnId?: string | null
  assignment?: string | null
  paramKey?: string | null
}

export interface SimulationResult {
  success: boolean
  output?: unknown
  elapsedMs?: number
  trace: NodeTrace[]
  error?: SimulationError | null
}
