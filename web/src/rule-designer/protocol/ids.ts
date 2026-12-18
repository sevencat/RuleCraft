export function shortId(length = 8): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID().replace(/-/g, '').slice(0, length)
  }

  let result = ''
  while (result.length < length) {
    result += Math.random().toString(36).slice(2)
  }
  return result.slice(0, length)
}

export function createNodeId(type: string): string {
  return `node_${type}_${shortId()}`
}

export function createEdgeId(): string {
  return `edge_${shortId(10)}`
}
