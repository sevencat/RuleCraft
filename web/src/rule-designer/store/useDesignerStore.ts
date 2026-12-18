import { computed, inject, provide, ref, type ComputedRef, type InjectionKey, type Ref } from 'vue'
import { MarkerType, type Connection, type Edge, type Node } from '@vue-flow/core'
import {
  normalizeGraph,
  cloneGraph,
  exportGraphToJson,
  getEdgeRuntimeId,
} from '../protocol/serialize'
import { computeAutoLayout } from '../protocol/autoLayout'
import { createEdgeId, createNodeId } from '../protocol/ids'
import { getNodeMeta } from '../canvas/nodes/nodeMeta'
import type {
  NodeTrace,
  RuleEdge,
  RuleGraph,
  RuleNode,
  RuleParameter,
  SimulationResult,
  ValidationIssue,
  ValidationResult,
  XYPosition,
} from '../types/graph'

const DESIGNER_KEY: InjectionKey<DesignerStore> = Symbol('RuleDesignerStore')

export interface ConnectCheck {
  ok: boolean
  reason?: string
}

export interface AddNodeResult extends ConnectCheck {
  nodeId?: string
}

export interface DesignerStore {
  document: Ref<RuleGraph>
  dirty: Ref<boolean>
  selectedNodeId: Ref<string | null>
  selectedEdgeId: Ref<string | null>
  activeDrawerNodeId: Ref<string | null>
  validationResult: Ref<ValidationResult | null>
  simulationResult: Ref<SimulationResult | null>
  simulationInput: Ref<string>
  simulationParams: Ref<string>
  simulatorOpen: Ref<boolean>
  parameters: ComputedRef<RuleParameter[]>

  effectivePositions: ComputedRef<Map<string, XYPosition>>
  hasValidationErrors: ComputedRef<boolean>
  validationErrorCount: ComputedRef<number>
  validationWarningCount: ComputedRef<number>
  flowNodes: ComputedRef<Node[]>
  flowEdges: ComputedRef<Edge[]>
  hasInputNode: ComputedRef<boolean>
  hasOutputNode: ComputedRef<boolean>
  traceByNodeId: ComputedRef<Record<string, NodeTrace>>
  issuesByNodeId: ComputedRef<Record<string, ValidationIssue[]>>

  nodeById: (id: string) => RuleNode | undefined
  addNode: (type: string, position?: XYPosition) => AddNodeResult
  removeNode: (id: string) => void
  removeEdge: (runtimeEdgeId: string) => void
  canConnect: (source: string, target: string, sourceHandle?: string | null) => ConnectCheck
  connect: (connection: Pick<Connection, 'source' | 'target' | 'sourceHandle'>) => ConnectCheck
  updateNodePosition: (id: string, position: XYPosition) => void
  renameNode: (id: string, name: string) => void
  updateNodeConfig: (id: string, config: Record<string, unknown>) => void
  setParameters: (parameters: RuleParameter[]) => void
  selectNode: (id: string | null) => void
  selectEdge: (runtimeEdgeId: string | null) => void
  openDrawer: (id: string) => void
  closeDrawer: () => void
  importJson: (json: string) => void
  loadGraph: (graph: RuleGraph) => void
  exportJson: () => string
  autoLayout: () => void
  setValidationResult: (result: ValidationResult | null) => void
  setSimulationResult: (result: SimulationResult | null) => void
  setSimulationInput: (input: string) => void
  setSimulationParams: (params: string) => void
  clearSimulation: () => void
  openSimulator: () => void
  closeSimulator: () => void
}

function emptyGraph(): RuleGraph {
  return { schemaVersion: '1.0', nodes: [], edges: [] }
}

function canReach(from: string, target: string, edges: readonly RuleEdge[]): boolean {
  if (from === target) {
    return true
  }
  const adjacency = new Map<string, string[]>()
  for (const edge of edges) {
    const list = adjacency.get(edge.source)
    if (list) {
      list.push(edge.target)
    } else {
      adjacency.set(edge.source, [edge.target])
    }
  }
  const visited = new Set<string>([from])
  const queue: string[] = [from]
  while (queue.length > 0) {
    const current = queue.shift()!
    for (const next of adjacency.get(current) ?? []) {
      if (next === target) {
        return true
      }
      if (!visited.has(next)) {
        visited.add(next)
        queue.push(next)
      }
    }
  }
  return false
}

export function createDesignerStore(initial?: RuleGraph | null): DesignerStore {
  const document = ref<RuleGraph>(
    initial ? cloneGraph(initial) : emptyGraph(),
  ) as Ref<RuleGraph>
  const dirty = ref(false)
  const selectedNodeId = ref<string | null>(null)
  const selectedEdgeId = ref<string | null>(null)
  const activeDrawerNodeId = ref<string | null>(null)
  const validationResult = ref<ValidationResult | null>(null)
  const simulationResult = ref<SimulationResult | null>(null)
  const simulationInput = ref('{}')
  const simulationParams = ref('{}')
  const simulatorOpen = ref(false)

  const parameters = computed<RuleParameter[]>(() =>
    Array.isArray(document.value.parameters) ? document.value.parameters : [],
  )

  const validationErrorCount = computed(
    () => (validationResult.value?.issues ?? []).filter((issue) => issue.severity === 'error').length,
  )
  const validationWarningCount = computed(
    () => (validationResult.value?.issues ?? []).filter((issue) => issue.severity !== 'error').length,
  )
  const hasValidationErrors = computed(() => validationErrorCount.value > 0)

  const effectivePositions = computed<Map<string, XYPosition>>(() => {
    const doc = document.value
    const auto = computeAutoLayout(doc.nodes, doc.edges)
    const map = new Map<string, XYPosition>()
    for (const node of doc.nodes) {
      map.set(node.id, node.position ?? auto.get(node.id) ?? { x: 80, y: 80 })
    }
    return map
  })

  const flowNodes = computed<Node[]>(() =>
    document.value.nodes.map((node) => ({
      id: node.id,
      type: node.type,
      position: effectivePositions.value.get(node.id) ?? { x: 80, y: 80 },
      data: { nodeId: node.id },
      draggable: true,
      selectable: true,
      connectable: true,
    })),
  )

  const flowEdges = computed<Edge[]>(() =>
    document.value.edges.map((edge) => ({
      id: getEdgeRuntimeId(edge),
      source: edge.source,
      target: edge.target,
      sourceHandle: edge.sourceHandle ?? undefined,
      type: 'smoothstep',
      animated: false,
      selectable: true,
      markerEnd: MarkerType.ArrowClosed,
    })),
  )

  const hasInputNode = computed(() => document.value.nodes.some((node) => node.type === 'inputNode'))
  const hasOutputNode = computed(() => document.value.nodes.some((node) => node.type === 'outputNode'))

  const traceByNodeId = computed<Record<string, NodeTrace>>(() => {
    const map: Record<string, NodeTrace> = {}
    for (const trace of simulationResult.value?.trace ?? []) {
      map[trace.nodeId] = trace
    }
    return map
  })

  const issuesByNodeId = computed<Record<string, ValidationIssue[]>>(() => {
    const map: Record<string, ValidationIssue[]> = {}
    for (const issue of validationResult.value?.issues ?? []) {
      if (!issue.nodeId) {
        continue
      }
      const list = map[issue.nodeId]
      if (list) {
        list.push(issue)
      } else {
        map[issue.nodeId] = [issue]
      }
    }
    return map
  })

  function nodeById(id: string): RuleNode | undefined {
    return document.value.nodes.find((node) => node.id === id)
  }

  function setNodes(nodes: RuleNode[]): void {
    document.value = { ...document.value, nodes }
  }

  function setEdges(edges: RuleEdge[]): void {
    document.value = { ...document.value, edges }
  }

  function defaultNewPosition(): XYPosition {
    const positions = [...effectivePositions.value.values()]
    if (positions.length === 0) {
      return { x: 80, y: 120 }
    }
    const maxX = Math.max(...positions.map((p) => p.x))
    const minY = Math.min(...positions.map((p) => p.y))
    return { x: Math.round(maxX + 340), y: Math.round(minY + (document.value.nodes.length % 4) * 36) }
  }

  function addNode(type: string, position?: XYPosition): AddNodeResult {
    const meta = getNodeMeta(type)
    if (!meta) {
      return { ok: false, reason: `不支持的节点类型：${type}` }
    }
    if (type === 'inputNode' && hasInputNode.value) {
      return { ok: false, reason: '规则图只能有一个输入节点。' }
    }
    if (type === 'outputNode' && hasOutputNode.value) {
      return { ok: false, reason: '规则图只能有一个输出节点。' }
    }

    const existingCount = document.value.nodes.filter((node) => node.type === type).length
    const name = existingCount > 0 ? `${meta.defaultName} ${existingCount + 1}` : meta.defaultName
    const id = createNodeId(type)
    const node: RuleNode = {
      id,
      type,
      name,
      position: position
        ? { x: Math.round(position.x), y: Math.round(position.y) }
        : defaultNewPosition(),
      config: meta.createDefaultConfig(),
    }

    setNodes([...document.value.nodes, node])
    selectedNodeId.value = id
    selectedEdgeId.value = null
    dirty.value = true
    return { ok: true, nodeId: id }
  }

  function removeNode(id: string): void {
    const doc = document.value
    if (!doc.nodes.some((node) => node.id === id)) {
      return
    }
    setNodes(doc.nodes.filter((node) => node.id !== id))
    setEdges(doc.edges.filter((edge) => edge.source !== id && edge.target !== id))
    if (selectedNodeId.value === id) {
      selectedNodeId.value = null
    }
    if (activeDrawerNodeId.value === id) {
      activeDrawerNodeId.value = null
    }
    dirty.value = true
  }

  function removeEdge(runtimeEdgeId: string): void {
    const doc = document.value
    const next = doc.edges.filter((edge) => getEdgeRuntimeId(edge) !== runtimeEdgeId)
    if (next.length === doc.edges.length) {
      return
    }
    setEdges(next)
    if (selectedEdgeId.value === runtimeEdgeId) {
      selectedEdgeId.value = null
    }
    dirty.value = true
  }

  function canConnect(source: string, target: string, sourceHandle?: string | null): ConnectCheck {
    const doc = document.value
    const sourceNode = doc.nodes.find((node) => node.id === source)
    const targetNode = doc.nodes.find((node) => node.id === target)
    if (!sourceNode || !targetNode) {
      return { ok: false, reason: '连线必须连接两个存在的节点。' }
    }
    if (source === target) {
      return { ok: false, reason: '节点不能连接到自身。' }
    }
    if (sourceNode.type === 'outputNode') {
      return { ok: false, reason: '输出节点不能作为连线起点。' }
    }
    if (targetNode.type === 'inputNode') {
      return { ok: false, reason: '输入节点不能作为连线终点。' }
    }

    const normalizedHandle = sourceHandle ?? null
    const duplicate = doc.edges.some(
      (edge) =>
        edge.source === source &&
        edge.target === target &&
        (edge.sourceHandle ?? null) === normalizedHandle,
    )
    if (duplicate) {
      return { ok: false, reason: '已存在相同的连线。' }
    }

    if (canReach(target, source, doc.edges)) {
      return { ok: false, reason: '该连线会形成环路。' }
    }

    return { ok: true }
  }

  function connect(connection: Pick<Connection, 'source' | 'target' | 'sourceHandle'>): ConnectCheck {
    const check = canConnect(connection.source, connection.target, connection.sourceHandle)
    if (!check.ok) {
      return check
    }

    const edge: RuleEdge = {
      id: createEdgeId(),
      source: connection.source,
      target: connection.target,
    }
    if (connection.sourceHandle) {
      edge.sourceHandle = connection.sourceHandle
    }
    setEdges([...document.value.edges, edge])
    dirty.value = true
    return { ok: true }
  }

  function updateNodePosition(id: string, position: XYPosition): void {
    let changed = false
    const next = document.value.nodes.map((node) => {
      if (node.id !== id) {
        return node
      }
      const x = Math.round(position.x)
      const y = Math.round(position.y)
      if (node.position?.x === x && node.position?.y === y) {
        return node
      }
      changed = true
      return { ...node, position: { x, y } }
    })
    if (changed) {
      setNodes(next)
      dirty.value = true
    }
  }

  function renameNode(id: string, name: string): void {
    const trimmed = name.trim()
    if (!trimmed) {
      return
    }
    setNodes(document.value.nodes.map((node) => (node.id === id ? { ...node, name: trimmed } : node)))
    dirty.value = true
  }

  function updateNodeConfig(id: string, config: Record<string, unknown>): void {
    setNodes(document.value.nodes.map((node) => (node.id === id ? { ...node, config } : node)))
    dirty.value = true
  }

  function setParameters(next: RuleParameter[]): void {
    const doc = { ...document.value }
    if (next.length === 0) {
      delete doc.parameters
    } else {
      doc.parameters = next
    }
    document.value = doc
    dirty.value = true
  }

  function selectNode(id: string | null): void {
    selectedNodeId.value = id
    if (id !== null) {
      selectedEdgeId.value = null
    }
  }

  function selectEdge(runtimeEdgeId: string | null): void {
    selectedEdgeId.value = runtimeEdgeId
    if (runtimeEdgeId !== null) {
      selectedNodeId.value = null
    }
  }

  function openDrawer(id: string): void {
    activeDrawerNodeId.value = id
    selectNode(id)
  }

  function closeDrawer(): void {
    activeDrawerNodeId.value = null
  }

  function resetTransientState(): void {
    selectedNodeId.value = null
    selectedEdgeId.value = null
    activeDrawerNodeId.value = null
    validationResult.value = null
    simulationResult.value = null
    simulationParams.value = '{}'
    simulatorOpen.value = false
  }

  function loadGraph(graph: RuleGraph): void {
    document.value = cloneGraph(graph)
    resetTransientState()
    dirty.value = false
  }

  function importJson(json: string): void {
    let parsed: unknown
    try {
      parsed = JSON.parse(json)
    } catch (error) {
      throw new Error(`JSON 解析失败：${error instanceof Error ? error.message : String(error)}`)
    }
    const normalized = normalizeGraph(parsed)
    document.value = normalized
    resetTransientState()
    dirty.value = false
  }

  function exportJson(): string {
    const text = exportGraphToJson(document.value)
    dirty.value = false
    return text
  }

  function autoLayout(): void {
    const doc = document.value
    if (doc.nodes.length === 0) {
      return
    }
    const positions = computeAutoLayout(doc.nodes, doc.edges)
    setNodes(
      doc.nodes.map((node) => {
        const position = positions.get(node.id)
        return position ? { ...node, position } : node
      }),
    )
    dirty.value = true
  }

  function setValidationResult(result: ValidationResult | null): void {
    validationResult.value = result
  }

  function setSimulationResult(result: SimulationResult | null): void {
    simulationResult.value = result
  }

  function setSimulationInput(input: string): void {
    simulationInput.value = input
  }

  function setSimulationParams(params: string): void {
    simulationParams.value = params
  }

  function clearSimulation(): void {
    simulationResult.value = null
  }

  function openSimulator(): void {
    simulatorOpen.value = true
  }

  function closeSimulator(): void {
    simulatorOpen.value = false
  }

  const store: DesignerStore = {
    document,
    dirty,
    selectedNodeId,
    selectedEdgeId,
    activeDrawerNodeId,
    validationResult,
    simulationResult,
    simulationInput,
    simulationParams,
    simulatorOpen,
    parameters,
    effectivePositions,
    hasValidationErrors,
    validationErrorCount,
    validationWarningCount,
    flowNodes,
    flowEdges,
    hasInputNode,
    hasOutputNode,
    traceByNodeId,
    issuesByNodeId,
    nodeById,
    addNode,
    removeNode,
    removeEdge,
    canConnect,
    connect,
    updateNodePosition,
    renameNode,
    updateNodeConfig,
    setParameters,
    selectNode,
    selectEdge,
    openDrawer,
    closeDrawer,
    importJson,
    loadGraph,
    exportJson,
    autoLayout,
    setValidationResult,
    setSimulationResult,
    setSimulationInput,
    setSimulationParams,
    clearSimulation,
    openSimulator,
    closeSimulator,
  }

  provide(DESIGNER_KEY, store)
  return store
}

export function useDesignerStore(): DesignerStore {
  const store = inject(DESIGNER_KEY)
  if (!store) {
    throw new Error('useDesignerStore must be used within RuleDesigner')
  }
  return store
}
