import {
  getDecisionTableConfig,
  getExpressionConfig,
  getInputConfig,
  type InputFieldSchema,
  type RuleEdge,
  type RuleNode,
} from '../types/graph'

/** Statically declared output fields for a node (used by completion and output picker). */
export function getNodeOutputFields(node: RuleNode): string[] {
  switch (node.type) {
    case 'decisionTable':
      return (getDecisionTableConfig(node).outputs ?? [])
        .map((output) => output.field)
        .filter((field): field is string => typeof field === 'string' && field.length > 0)
    case 'expressionNode':
      return (getExpressionConfig(node).assignments ?? [])
        .map((assignment) => assignment.targetField)
        .filter((field): field is string => typeof field === 'string' && field.length > 0)
    case 'inputNode':
      return getNodeInputFields(node)
        .map((field) => field.key)
        .filter((field): field is string => typeof field === 'string' && field.length > 0)
    default:
      return []
  }
}

export function getNodeInputFields(node: RuleNode): InputFieldSchema[] {
  if (node.type !== 'inputNode') {
    return []
  }
  return getInputConfig(node).inputSchema ?? []
}

export function getInputNode(nodes: readonly RuleNode[]): RuleNode | undefined {
  return nodes.find((node) => node.type === 'inputNode')
}

/** All nodes that can reach `nodeId` through edges (transitive predecessors). */
export function getAncestorIds(nodeId: string, edges: readonly RuleEdge[]): Set<string> {
  const predecessors = new Map<string, string[]>()
  for (const edge of edges) {
    const list = predecessors.get(edge.target)
    if (list) {
      list.push(edge.source)
    } else {
      predecessors.set(edge.target, [edge.source])
    }
  }

  const visited = new Set<string>()
  const queue: string[] = [nodeId]
  while (queue.length > 0) {
    const current = queue.shift()!
    for (const previous of predecessors.get(current) ?? []) {
      if (!visited.has(previous)) {
        visited.add(previous)
        queue.push(previous)
      }
    }
  }
  return visited
}

/** Ancestor nodes in the original `nodes` array order. */
export function getAncestorNodes(nodeId: string, nodes: readonly RuleNode[], edges: readonly RuleEdge[]): RuleNode[] {
  const ids = getAncestorIds(nodeId, edges)
  return nodes.filter((node) => ids.has(node.id))
}

export interface OutputPathOption {
  path: string
  nodeId: string
  nodeName: string
  nodeType: string
  field: string
}

/** All `nodeId.field` paths an output node may reference (declared fields of ancestors). */
export function getOutputPathOptions(nodeId: string, nodes: readonly RuleNode[], edges: readonly RuleEdge[]): OutputPathOption[] {
  const options: OutputPathOption[] = []
  for (const node of getAncestorNodes(nodeId, nodes, edges)) {
    if (node.type === 'outputNode') {
      continue
    }
    for (const field of getNodeOutputFields(node)) {
      options.push({
        path: `${node.id}.${field}`,
        nodeId: node.id,
        nodeName: node.name,
        nodeType: node.type,
        field,
      })
    }
  }
  return options
}
