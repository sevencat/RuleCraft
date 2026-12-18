import { builtinFunctions } from '../constants/functions'
import { getAncestorNodes, getInputNode, getNodeInputFields, getNodeOutputFields } from '../protocol/fields'
import type { RuleEdge, RuleNode, RuleParameter } from '../types/graph'

export interface ExpressionCompletionOption {
  label: string
  detail?: string
  info?: string
  type?: string
  apply?: string
  boost?: number
}

export interface ExpressionCompletionParams {
  nodeId?: string | null
  nodes: readonly RuleNode[]
  edges: readonly RuleEdge[]
  locals?: readonly string[]
  parameters?: readonly RuleParameter[]
}

/**
 * Builds completion options for a RuleCraft expression:
 * `input.<key>`, `params.<key>`, `<ancestorNodeId>.<field>`, local target fields,
 * `fn.*`, `Math.*` and keywords. Function metadata mirrors BuiltinFunctions.Metadata.
 */
export function buildExpressionCompletions(params: ExpressionCompletionParams): ExpressionCompletionOption[] {
  const { nodeId, nodes, edges, locals = [], parameters = [] } = params
  const options: ExpressionCompletionOption[] = []
  const seen = new Set<string>()

  const push = (option: ExpressionCompletionOption): void => {
    if (seen.has(option.label)) {
      return
    }
    seen.add(option.label)
    options.push(option)
  }

  const inputNode = getInputNode(nodes)
  if (inputNode) {
    for (const field of getNodeInputFields(inputNode)) {
      if (!field.key) {
        continue
      }
      const labelParts = [field.label, field.description].filter((part) => typeof part === 'string' && part.length > 0)
      push({
        label: `input.${field.key}`,
        detail: field.type || 'input',
        info: labelParts.length > 0 ? labelParts.join('：') : undefined,
        type: 'variable',
      })
    }
  }

  push({ label: 'input', detail: '输入参数对象', type: 'namespace' })

  push({ label: 'params', detail: '规则参数对象（模板变量）', type: 'namespace' })
  for (const parameter of parameters) {
    if (!parameter || typeof parameter.key !== 'string' || !parameter.key) {
      continue
    }
    const parts = [parameter.label, parameter.description].filter((part) => typeof part === 'string' && part.length > 0)
    push({
      label: `params.${parameter.key}`,
      detail: parameter.type || 'param',
      info: parts.length > 0 ? parts.join('：') : undefined,
      type: 'variable',
    })
  }

  if (nodeId) {
    for (const node of getAncestorNodes(nodeId, nodes, edges)) {
      if (node.type === 'outputNode') {
        continue
      }
      const fields = getNodeOutputFields(node)
      push({
        label: node.id,
        detail: `祖先节点：${node.name}`,
        info: '节点结果对象（可用于 fn.SumField 等）',
        type: 'namespace',
      })
      if (fields.length === 0) {
        push({
          label: `${node.id}.`,
          detail: `${node.name}（未声明字段）`,
          info: '该节点未声明静态字段，继续手写字段名',
          type: 'property',
        })
      } else {
        for (const field of fields) {
          push({
            label: `${node.id}.${field}`,
            detail: node.name,
            info: `来自节点 ${node.id}`,
            type: 'property',
          })
        }
      }
    }
  }

  for (const name of locals) {
    if (!name) {
      continue
    }
    push({
      label: name,
      detail: '本节点局部变量',
      info: '同一表达式节点中前面赋值的字段',
      type: 'variable',
    })
  }

  for (const fn of builtinFunctions) {
    push({
      label: fn.name,
      detail: fn.signature,
      info: fn.description,
      type: 'function',
      apply: `${fn.name}(`,
    })
  }

  for (const keyword of ['true', 'false', 'null']) {
    push({ label: keyword, detail: '关键字', type: 'keyword' })
  }

  return options
}
