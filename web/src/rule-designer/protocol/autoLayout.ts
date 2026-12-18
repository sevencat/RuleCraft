import type { RuleEdge, RuleNode, XYPosition } from '../types/graph'

export interface AutoLayoutOptions {
  marginX?: number
  marginY?: number
  colGap?: number
  rowGap?: number
  nodeWidth?: number
  nodeHeight?: number
}

/**
 * Layered auto layout for position-less nodes.
 * layer(node) = 0 when it has no predecessors, otherwise 1 + max(layer(pred)).
 * Cycles are tolerated by breaking back edges.
 */
export function computeAutoLayout(
  nodes: readonly RuleNode[],
  edges: readonly RuleEdge[],
  options: AutoLayoutOptions = {},
): Map<string, XYPosition> {
  const marginX = options.marginX ?? 60
  const marginY = options.marginY ?? 60
  const colGap = options.colGap ?? 90
  const rowGap = options.rowGap ?? 36
  const nodeWidth = options.nodeWidth ?? 260
  const nodeHeight = options.nodeHeight ?? 96

  const ids = nodes.map((node) => node.id)
  const idSet = new Set(ids)
  const predecessors = new Map<string, string[]>(ids.map((id) => [id, []]))
  for (const edge of edges) {
    if (!idSet.has(edge.source) || !idSet.has(edge.target) || edge.source === edge.target) {
      continue
    }
    predecessors.get(edge.target)!.push(edge.source)
  }

  const layers = new Map<string, number>()
  const visiting = new Set<string>()

  function layerOf(id: string): number {
    const cached = layers.get(id)
    if (cached !== undefined) {
      return cached
    }
    if (visiting.has(id)) {
      return 0
    }

    visiting.add(id)
    let layer = 0
    for (const predecessor of predecessors.get(id) ?? []) {
      layer = Math.max(layer, layerOf(predecessor) + 1)
    }
    visiting.delete(id)
    layers.set(id, layer)
    return layer
  }

  for (const id of ids) {
    layerOf(id)
  }

  const groups = new Map<number, string[]>()
  for (const id of ids) {
    const layer = layers.get(id) ?? 0
    const group = groups.get(layer)
    if (group) {
      group.push(id)
    } else {
      groups.set(layer, [id])
    }
  }

  const maxColumnCount = Math.max(1, ...[...groups.values()].map((group) => group.length))
  const columnHeight = maxColumnCount * nodeHeight + (maxColumnCount - 1) * rowGap

  const positions = new Map<string, XYPosition>()
  for (const [layer, group] of groups) {
    const groupHeight = group.length * nodeHeight + (group.length - 1) * rowGap
    const startY = marginY + (columnHeight - groupHeight) / 2
    group.forEach((id, index) => {
      positions.set(id, {
        x: Math.round(marginX + layer * (nodeWidth + colGap)),
        y: Math.round(startY + index * (nodeHeight + rowGap)),
      })
    })
  }

  return positions
}
