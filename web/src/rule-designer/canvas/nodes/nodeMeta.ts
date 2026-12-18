import type { NodeType } from '../../types/graph'

export interface NodeTypeMeta {
  type: NodeType
  label: string
  description: string
  icon: string
  color: string
  defaultName: string
  createDefaultConfig: () => Record<string, unknown>
}

export const nodeMetaList: NodeTypeMeta[] = [
  {
    type: 'inputNode',
    label: '输入参数',
    description: '规则入口，接收订单与主数据字段',
    icon: 'login',
    color: '#1976d2',
    defaultName: '输入参数',
    createDefaultConfig: () => ({ inputSchema: [] }),
  },
  {
    type: 'decisionTable',
    label: '决策表',
    description: '按行优先级匹配条件并输出字段',
    icon: 'table_chart',
    color: '#2e7d32',
    defaultName: '决策表',
    createDefaultConfig: () => ({
      hitPolicy: 'FIRST',
      inputs: [{ id: 'col_1', label: '条件', expr: 'input.value' }],
      outputs: [{ id: 'out_1', label: '结果', field: 'result' }],
      rows: [{ id: 'r1', inputs: { col_1: '-' }, outputs: { out_1: '0m' } }],
    }),
  },
  {
    type: 'expressionNode',
    label: '表达式',
    description: '顺序计算字段，用于打折、封顶、汇总',
    icon: 'functions',
    color: '#ed6c02',
    defaultName: '表达式',
    createDefaultConfig: () => ({
      assignments: [{ targetField: 'result', expression: '0m' }],
    }),
  },
  {
    type: 'outputNode',
    label: '输出结果',
    description: '选择要输出的节点字段路径',
    icon: 'logout',
    color: '#7b1fa2',
    defaultName: '输出结果',
    createDefaultConfig: () => ({ outputFields: [] }),
  },
]

export const nodeMetaMap: Record<string, NodeTypeMeta> = Object.fromEntries(
  nodeMetaList.map((meta) => [meta.type, meta]),
)

export function getNodeMeta(type: string): NodeTypeMeta | undefined {
  return nodeMetaMap[type]
}

export function isKnownNodeType(type: string): type is NodeType {
  return type in nodeMetaMap
}
