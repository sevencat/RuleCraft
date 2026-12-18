import type { RuleEdge, RuleGraph, RuleNode, XYPosition } from '../types/graph'
import { createNodeId, shortId } from './ids'

const KNOWN_NODE_TYPES = new Set(['inputNode', 'decisionTable', 'expressionNode', 'outputNode'])

const FALLBACK_NODE_NAMES: Record<string, string> = {
  inputNode: '输入参数',
  decisionTable: '决策表',
  expressionNode: '表达式',
  outputNode: '输出结果',
}

const VUE_FLOW_NODE_KEYS = new Set([
  'data',
  'computedPosition',
  'dimensions',
  'selected',
  'dragging',
  'resizing',
  'draggable',
  'selectable',
  'connectable',
  'sourcePosition',
  'targetPosition',
  'handleBounds',
  'zIndex',
  'events',
  'isParent',
  'parentNode',
  'width',
  'height',
  'positionAbsolute',
])

const VUE_FLOW_EDGE_KEYS = new Set([
  'data',
  'selected',
  'animated',
  'updatable',
  'markerStart',
  'markerEnd',
  'sourceX',
  'sourceY',
  'targetX',
  'targetY',
  'sourcePosition',
  'targetPosition',
  'interactionWidth',
])

function isPlainObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function cloneJson<T>(value: T): T {
  if (value === undefined) {
    return value
  }
  return JSON.parse(JSON.stringify(value)) as T
}

function readPosition(value: unknown): XYPosition | undefined {
  if (!isPlainObject(value)) {
    return undefined
  }
  const x = value.x
  const y = value.y
  if (typeof x !== 'number' || typeof y !== 'number' || !Number.isFinite(x) || !Number.isFinite(y)) {
    return undefined
  }
  return { x, y }
}

function fallbackName(type: string): string {
  return FALLBACK_NODE_NAMES[type] ?? type
}

/**
 * Validates and normalizes a raw parsed rule graph while preserving all unknown
 * extension fields. Missing node ids/names are generated, missing positions are
 * left absent so the canvas can auto-layout without mutating the protocol data.
 */
export function normalizeGraph(input: unknown): RuleGraph {
  if (!isPlainObject(input)) {
    throw new Error('规则文件顶层必须是 JSON 对象。')
  }

  const rawNodes = input.nodes ?? []
  const rawEdges = input.edges ?? []
  if (!Array.isArray(rawNodes)) {
    throw new Error('规则文件字段 nodes 必须是数组。')
  }
  if (!Array.isArray(rawEdges)) {
    throw new Error('规则文件字段 edges 必须是数组。')
  }

  const nodes: RuleNode[] = []
  const usedIds = new Set<string>()
  rawNodes.forEach((rawNode, index) => {
    if (!isPlainObject(rawNode)) {
      throw new Error(`第 ${index + 1} 个节点不是对象。`)
    }

    const rawType = rawNode.type
    if (typeof rawType !== 'string' || !KNOWN_NODE_TYPES.has(rawType)) {
      throw new Error(`节点类型 "${String(rawType ?? '')}" 不受支持（第 ${index + 1} 个节点）。`)
    }

    let id = typeof rawNode.id === 'string' && rawNode.id.trim().length > 0 ? rawNode.id : createNodeId(rawType)
    if (usedIds.has(id)) {
      if (typeof rawNode.id === 'string' && rawNode.id.trim().length > 0) {
        throw new Error(`节点 id "${id}" 重复。`)
      }
      id = createNodeId(rawType)
    }
    usedIds.add(id)

    const rawName = rawNode.name
    const name = typeof rawName === 'string' && rawName.trim().length > 0 ? rawName : fallbackName(rawType)

    const node: RuleNode = {
      ...rawNode,
      id,
      type: rawType,
      name,
    }

    const position = readPosition(rawNode.position)
    if (position) {
      node.position = position
    } else {
      delete node.position
    }

    nodes.push(node)
  })

  const edges: RuleEdge[] = []
  rawEdges.forEach((rawEdge, index) => {
    if (!isPlainObject(rawEdge)) {
      throw new Error(`第 ${index + 1} 条连线不是对象。`)
    }

    const source = rawEdge.source
    const target = rawEdge.target
    if (typeof source !== 'string' || source.length === 0 || typeof target !== 'string' || target.length === 0) {
      throw new Error(`第 ${index + 1} 条连线缺少 source 或 target。`)
    }
    if (!usedIds.has(source) || !usedIds.has(target)) {
      throw new Error(`第 ${index + 1} 条连线引用了不存在的节点（${source} -> ${target}）。`)
    }

    const edge: RuleEdge = { ...rawEdge, source, target }
    if (typeof rawEdge.id !== 'string' || rawEdge.id.trim().length === 0) {
      delete edge.id
    }
    if (edge.sourceHandle !== null && typeof edge.sourceHandle !== 'string') {
      delete edge.sourceHandle
    }

    edges.push(edge)
  })

  return {
    ...input,
    nodes,
    edges,
  }
}

function cleanNode(node: RuleNode): Record<string, unknown> {
  const out: Record<string, unknown> = {}
  for (const [key, value] of Object.entries(node)) {
    if (value === undefined || VUE_FLOW_NODE_KEYS.has(key)) {
      continue
    }
    if (key === 'position') {
      const position = readPosition(value)
      if (position) {
        out.position = position
      }
      continue
    }
    out[key] = cloneJson(value)
  }
  return out
}

function cleanEdge(edge: RuleEdge): Record<string, unknown> {
  const out: Record<string, unknown> = {}
  for (const [key, value] of Object.entries(edge)) {
    if (value === undefined || VUE_FLOW_EDGE_KEYS.has(key)) {
      continue
    }
    out[key] = cloneJson(value)
  }
  return out
}

export function buildExportObject(graph: RuleGraph): Record<string, unknown> {
  const out: Record<string, unknown> = {}
  const schemaVersion =
    typeof graph.schemaVersion === 'string' && graph.schemaVersion.trim().length > 0 ? graph.schemaVersion : '1.0'
  out.schemaVersion = schemaVersion

  for (const [key, value] of Object.entries(graph)) {
    if (key === 'schemaVersion' || key === 'nodes' || key === 'edges' || value === undefined) {
      continue
    }
    out[key] = cloneJson(value)
  }

  out.nodes = graph.nodes.map(cleanNode)
  out.edges = graph.edges.map(cleanEdge)
  return out
}

export function exportGraphToJson(graph: RuleGraph): string {
  return JSON.stringify(buildExportObject(graph), null, 2)
}

export function cloneGraph(graph: RuleGraph): RuleGraph {
  return normalizeGraph(cloneJson(graph))
}

const RUNTIME_EDGE_ID = Symbol('rulecraftRuntimeEdgeId')
type EdgeWithRuntimeId = RuleEdge & { [RUNTIME_EDGE_ID]?: string }

/**
 * VueFlow requires a stable edge id. Imported edges may omit `id`; the runtime id
 * is stored on a non-enumerated symbol so export/round-trip keeps the original
 * shape without the generated value.
 */
export function getEdgeRuntimeId(edge: RuleEdge): string {
  if (typeof edge.id === 'string' && edge.id.length > 0) {
    return edge.id
  }

  const holder = edge as EdgeWithRuntimeId
  if (!holder[RUNTIME_EDGE_ID]) {
    Object.defineProperty(holder, RUNTIME_EDGE_ID, {
      value: `edge_rt_${Math.random().toString(36).slice(2, 12)}`,
      enumerable: false,
      configurable: true,
      writable: true,
    })
  }
  return holder[RUNTIME_EDGE_ID]!
}

export { shortId }
