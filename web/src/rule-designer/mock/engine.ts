import { builtinFunctions, functionMetadataByName } from '../constants/functions'
import type {
  DecisionTableConfig,
  DecisionTableInputColumn,
  DecisionTableOutputColumn,
  DecisionTableRow,
  ExpressionNodeConfig,
  InputFieldSchema,
  InputNodeConfig,
  NodeTrace,
  OutputNodeConfig,
  RuleEdge,
  RuleGraph,
  RuleNode,
  SimulationResult,
  ValidationIssue,
  ValidationResult,
} from '../types/graph'
import {
  collectExpressionUsage,
  getStaticFunctionName,
  MockSyntaxError,
  parseExpressionText,
  type MockExpr,
} from './expression'

const RESERVED_NAMES = new Set(['input', 'fn', 'Math', 'params'])
const CURRENT_SCHEMA_VERSION = '1.0'
const KNOWN_TYPES = new Set(['inputNode', 'decisionTable', 'expressionNode', 'outputNode'])

class MockRuleError extends Error {
  code = 'EXPR_TYPE'
  nodeId?: string
  rowId?: string
  columnId?: string
  assignment?: string
  paramKey?: string

  constructor(code: string, message: string) {
    super(message)
    this.name = 'MockRuleError'
    this.code = code
  }

  withLocation(loc: EvalLocation): this {
    this.nodeId = loc.nodeId
    this.rowId = loc.rowId
    this.columnId = loc.columnId
    this.assignment = loc.assignment
    this.paramKey = loc.paramKey
    return this
  }
}

interface EvalLocation {
  nodeId?: string
  rowId?: string
  columnId?: string
  assignment?: string
  paramKey?: string
}

interface EvalContext extends EvalLocation {
  input: Record<string, unknown>
  params: Record<string, unknown>
  nodes: Record<string, unknown>
  locals: Record<string, unknown>
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function configOf(node: RuleNode): Record<string, unknown> {
  return isRecord(node.config) ? node.config : {}
}

function arrayOf<T>(value: unknown): T[] {
  return Array.isArray(value) ? (value as T[]) : []
}

function fail(ctx: EvalContext, code: string, message: string): never {
  throw new MockRuleError(code, message).withLocation(ctx)
}

function valueEquals(left: unknown, right: unknown): boolean {
  if (left === null || left === undefined || right === null || right === undefined) {
    return (left ?? null) === (right ?? null)
  }
  if (typeof left === 'number' && typeof right === 'number') {
    return left === right
  }
  if (typeof left === 'string' && typeof right === 'string') {
    return left === right
  }
  if (typeof left === 'boolean' && typeof right === 'boolean') {
    return left === right
  }
  return false
}

function describeValue(value: unknown): string {
  if (value === null || value === undefined) {
    return 'null'
  }
  if (typeof value === 'number') {
    return `number(${value})`
  }
  if (typeof value === 'string') {
    return `string("${value}")`
  }
  if (typeof value === 'boolean') {
    return `bool(${value})`
  }
  if (Array.isArray(value)) {
    return '数组'
  }
  return '对象'
}

function asBool(value: unknown, ctx: EvalContext, usage: string): boolean {
  if (typeof value === 'boolean') {
    return value
  }
  if (value === null || value === undefined) {
    return false
  }
  fail(ctx, 'EXPR_TYPE', `${usage} 需要布尔值，实际为 ${describeValue(value)}。`)
}

function asNumber(value: unknown, ctx: EvalContext, usage: string): number {
  if (typeof value === 'number') {
    return value
  }
  fail(ctx, 'EXPR_TYPE', `${usage} 需要数值，实际为 ${describeValue(value)}。`)
}

function compareOrdered(left: unknown, right: unknown, ctx: EvalContext, op: string): number {
  if (typeof left === 'number' && typeof right === 'number') {
    return left - right
  }
  if (typeof left === 'string' && typeof right === 'string') {
    return left < right ? -1 : left > right ? 1 : 0
  }
  fail(ctx, 'EXPR_TYPE', `比较运算 '${op}' 要求两侧同为数值或同为字符串，实际为 ${describeValue(left)} 与 ${describeValue(right)}。`)
}

function roundHalfAwayFromZero(value: number, digits: number): number {
  const factor = 10 ** digits
  const scaled = Number((Math.abs(value) * factor).toPrecision(12))
  const rounded = Math.floor(scaled + 0.5) / factor
  return value < 0 ? -rounded : rounded
}

function expandCollection(value: unknown): unknown[] {
  if (value === null || value === undefined) {
    return []
  }
  return Array.isArray(value) ? value : [value]
}

function parseTierSpec(spec: unknown, ctx: EvalContext): Array<{ from: number; to: number; rate: number }> {
  if (typeof spec !== 'string' || !spec.trim()) {
    fail(ctx, 'FN_ARG_INVALID', 'fn.CalcProgressiveTier 的阶梯定义必须是非空字符串。')
  }
  const segments: Array<{ from: number; to: number; rate: number }> = []
  for (const rawPart of spec.split(',').map((part) => part.trim()).filter((part) => part.length > 0)) {
    const colon = rawPart.split(':')
    if (colon.length !== 2) {
      fail(ctx, 'FN_ARG_INVALID', `阶梯定义片段 '${rawPart}' 格式应为 起-止:费率。`)
    }
    const range = colon[0].trim().split('-')
    if (range.length !== 2) {
      fail(ctx, 'FN_ARG_INVALID', `阶梯区间 '${colon[0].trim()}' 格式应为 起-止。`)
    }
    const from = Number(range[0].trim())
    const to = Number(range[1].trim())
    const rate = Number(colon[1].trim())
    if (!Number.isFinite(from) || !Number.isFinite(to) || !Number.isFinite(rate)) {
      fail(ctx, 'FN_ARG_INVALID', `阶梯定义片段 '${rawPart}' 包含无效数值。`)
    }
    if (from >= to) {
      fail(ctx, 'FN_ARG_INVALID', `阶梯区间 '${colon[0].trim()}' 的起点必须小于终点。`)
    }
    if (rate < 0) {
      fail(ctx, 'FN_ARG_INVALID', `阶梯费率不能为负：'${rawPart}'。`)
    }
    segments.push({ from, to, rate })
  }
  if (segments.length === 0) {
    fail(ctx, 'FN_ARG_INVALID', '阶梯定义不能为空。')
  }
  if (segments[0].from !== 0) {
    fail(ctx, 'FN_ARG_INVALID', '阶梯定义必须从 0 开始。')
  }
  for (let i = 1; i < segments.length; i++) {
    if (segments[i].from !== segments[i - 1].to) {
      fail(ctx, 'FN_ARG_INVALID', `阶梯定义必须连续：第 ${i} 段起点应等于上一段终点 ${segments[i - 1].to}。`)
    }
  }
  return segments
}

function invokeFunction(name: string, args: unknown[], ctx: EvalContext): unknown {
  const metadata = functionMetadataByName[name]
  if (!metadata) {
    fail(ctx, 'EXPR_UNKNOWN_NAME', `未知函数 '${name}'。`)
  }
  if (args.length < metadata.minArgs || args.length > metadata.maxArgs) {
    fail(ctx, 'FN_ARG_INVALID', `函数 ${name} 需要 ${metadata.minArgs} 个参数，实际传入 ${args.length} 个。`)
  }

  switch (name) {
    case 'fn.ContainsAny': {
      const left = expandCollection(args[0])
      const right = expandCollection(args[1])
      for (const l of left) {
        for (const r of right) {
          if (valueEquals(l, r)) {
            return true
          }
        }
      }
      return false
    }
    case 'fn.SumField': {
      const field = args[1]
      if (typeof field !== 'string' || !field.trim()) {
        fail(ctx, 'FN_ARG_INVALID', 'fn.SumField 的第二个参数必须是非空字段名字符串。')
      }
      const sum = (obj: Record<string, unknown>): number => {
        const value = obj[field]
        if (value === null || value === undefined) {
          return 0
        }
        if (typeof value === 'number') {
          return value
        }
        fail(ctx, 'FN_ARG_INVALID', `fn.SumField 字段 '${field}' 的值不是数值：${describeValue(value)}。`)
      }
      const target = args[0]
      if (target === null || target === undefined) {
        return 0
      }
      if (isRecord(target)) {
        return sum(target)
      }
      if (Array.isArray(target)) {
        let total = 0
        for (const item of target) {
          if (item === null || item === undefined) {
            continue
          }
          if (!isRecord(item)) {
            fail(ctx, 'FN_ARG_INVALID', `fn.SumField 期望对象或对象数组，元素实际为 ${describeValue(item)}。`)
          }
          total += sum(item)
        }
        return total
      }
      fail(ctx, 'FN_ARG_INVALID', `fn.SumField 的第一个参数必须是节点结果对象或对象数组，实际为 ${describeValue(target)}。`)
      break
    }
    case 'fn.CalcProgressiveTier': {
      const value = asNumber(args[0], ctx, 'fn.CalcProgressiveTier 的 value')
      const segments = parseTierSpec(args[1], ctx)
      if (value <= 0) {
        return 0
      }
      let total = 0
      for (let i = 0; i < segments.length; i++) {
        const { from, to, rate } = segments[i]
        const isLast = i === segments.length - 1
        const width = isLast ? Math.max(0, value - from) : Math.max(0, Math.min(value, to) - from)
        total += width * rate
      }
      return total
    }
    case 'Math.Round': {
      const value = asNumber(args[0], ctx, 'Math.Round 的第一个参数')
      const digitsValue = asNumber(args[1], ctx, 'Math.Round 的第二个参数')
      if (!Number.isInteger(digitsValue) || digitsValue < 0 || digitsValue > 28) {
        fail(ctx, 'FN_ARG_INVALID', `Math.Round 的小数位数必须是 0~28 的整数，实际为 ${digitsValue}。`)
      }
      return roundHalfAwayFromZero(value, digitsValue)
    }
    case 'Math.Min':
      return Math.min(asNumber(args[0], ctx, name), asNumber(args[1], ctx, name))
    case 'Math.Max':
      return Math.max(asNumber(args[0], ctx, name), asNumber(args[1], ctx, name))
    case 'Math.Abs':
      return Math.abs(asNumber(args[0], ctx, name))
    case 'Math.Floor':
      return Math.floor(asNumber(args[0], ctx, name))
    case 'Math.Ceiling':
      return Math.ceil(asNumber(args[0], ctx, name))
    case 'Math.Truncate':
      return Math.trunc(asNumber(args[0], ctx, name))
    default:
      fail(ctx, 'EXPR_UNKNOWN_NAME', `未知函数 '${name}'。`)
  }
}

function evalExpr(expr: MockExpr, ctx: EvalContext): unknown {
  switch (expr.kind) {
    case 'lit':
      return expr.value
    case 'name': {
      if (expr.name === 'input') {
        return ctx.input
      }
      if (expr.name === 'params') {
        return ctx.params
      }
      if (Object.prototype.hasOwnProperty.call(ctx.locals, expr.name)) {
        return ctx.locals[expr.name]
      }
      if (Object.prototype.hasOwnProperty.call(ctx.nodes, expr.name)) {
        return ctx.nodes[expr.name]
      }
      fail(ctx, 'EXPR_UNKNOWN_NAME', `未知标识符 '${expr.name}'。`)
      break
    }
    case 'member': {
      if (expr.target.kind === 'name' && (expr.target.name === 'fn' || expr.target.name === 'Math')) {
        fail(ctx, 'EXPR_UNKNOWN_NAME', `命名空间 '${expr.member}' 只能用于函数调用。`)
      }
      const target = evalExpr(expr.target, ctx)
      if (target === null || target === undefined) {
        return null
      }
      if (isRecord(target)) {
        return Object.prototype.hasOwnProperty.call(target, expr.member) ? target[expr.member] : null
      }
      fail(ctx, 'EXPR_TYPE', `不能对 ${describeValue(target)} 访问属性 '${expr.member}'。`)
      break
    }
    case 'index': {
      const target = evalExpr(expr.target, ctx)
      const index = evalExpr(expr.index, ctx)
      if (target === null || target === undefined) {
        return null
      }
      if (Array.isArray(target)) {
        if (typeof index !== 'number' || !Number.isInteger(index)) {
          fail(ctx, 'EXPR_TYPE', `数组下标必须是整数，实际为 ${describeValue(index)}。`)
        }
        return index >= 0 && index < target.length ? target[index] : null
      }
      if (isRecord(target)) {
        if (typeof index !== 'string') {
          fail(ctx, 'EXPR_TYPE', `对象下标必须是字符串，实际为 ${describeValue(index)}。`)
        }
        return Object.prototype.hasOwnProperty.call(target, index) ? target[index] : null
      }
      fail(ctx, 'EXPR_TYPE', `不能对 ${describeValue(target)} 使用下标访问。`)
      break
    }
    case 'unary': {
      if (expr.op === '!') {
        return !asBool(evalExpr(expr.operand, ctx), ctx, "逻辑非 '!'")
      }
      return -asNumber(evalExpr(expr.operand, ctx), ctx, "一元负号 '-'")
    }
    case 'cond': {
      const condition = asBool(evalExpr(expr.condition, ctx), ctx, '三目条件')
      return condition ? evalExpr(expr.whenTrue, ctx) : evalExpr(expr.whenFalse, ctx)
    }
    case 'binary': {
      const op = expr.op
      if (op === '&&') {
        const left = asBool(evalExpr(expr.left, ctx), ctx, "逻辑与 '&&'")
        return left && asBool(evalExpr(expr.right, ctx), ctx, "逻辑与 '&&'")
      }
      if (op === '||') {
        const left = asBool(evalExpr(expr.left, ctx), ctx, "逻辑或 '||'")
        return left || asBool(evalExpr(expr.right, ctx), ctx, "逻辑或 '||'")
      }
      const left = evalExpr(expr.left, ctx)
      const right = evalExpr(expr.right, ctx)
      switch (op) {
        case '==':
          return valueEquals(left, right)
        case '!=':
          return !valueEquals(left, right)
        case '>':
          return compareOrdered(left, right, ctx, op) > 0
        case '>=':
          return compareOrdered(left, right, ctx, op) >= 0
        case '<':
          return compareOrdered(left, right, ctx, op) < 0
        case '<=':
          return compareOrdered(left, right, ctx, op) <= 0
        case '+':
          if (typeof left === 'string' && typeof right === 'string') {
            return left + right
          }
          return asNumber(left, ctx, "'+' 左侧") + asNumber(right, ctx, "'+' 右侧")
        case '-':
          return asNumber(left, ctx, "'-' 左侧") - asNumber(right, ctx, "'-' 右侧")
        case '*':
          return asNumber(left, ctx, "'*' 左侧") * asNumber(right, ctx, "'*' 右侧")
        case '/': {
          const denominator = asNumber(right, ctx, "'/' 右侧")
          if (denominator === 0) {
            fail(ctx, 'EXPR_DIVIDE_ZERO', '除数不能为 0。')
          }
          return asNumber(left, ctx, "'/' 左侧") / denominator
        }
        case '%': {
          const denominator = asNumber(right, ctx, "'%' 右侧")
          if (denominator === 0) {
            fail(ctx, 'EXPR_DIVIDE_ZERO', '取模运算的除数不能为 0。')
          }
          return asNumber(left, ctx, "'%' 左侧") % denominator
        }
        default:
          fail(ctx, 'EXPR_INTERNAL', `未知运算符 '${op}'。`)
      }
      break
    }
    case 'call': {
      const name = getStaticFunctionName(expr.callee)
      if (!name) {
        fail(ctx, 'EXPR_UNKNOWN_NAME', '仅支持调用 fn.* 或 Math.* 函数。')
      }
      const args = expr.args.map((arg) => evalExpr(arg, ctx))
      return invokeFunction(name, args, ctx)
    }
  }
}

// ---------------------------------------------------------------------------
// Static validation (mirrors RuleValidator semantics for offline/mock mode)
// ---------------------------------------------------------------------------

interface ValidationContext {
  nodeById: Map<string, RuleNode>
  ancestors: Map<string, Set<string>> | null
  issues: ValidationIssue[]
  parameterKeys: Set<string>
}

function pushIssue(
  ctx: ValidationContext,
  severity: 'error' | 'warning',
  code: string,
  message: string,
  loc: EvalLocation = {},
): void {
  ctx.issues.push({
    severity,
    code,
    message,
    nodeId: loc.nodeId ?? null,
    rowId: loc.rowId ?? null,
    columnId: loc.columnId ?? null,
    assignment: loc.assignment ?? null,
    paramKey: loc.paramKey ?? null,
  })
}

function validateExpression(
  ctx: ValidationContext,
  text: string,
  node: RuleNode,
  ancestors: Set<string> | undefined,
  locals: Set<string>,
  loc: EvalLocation,
): MockExpr | null {
  const fullLoc: EvalLocation = { nodeId: node.id, ...loc }
  let expr: MockExpr
  try {
    expr = parseExpressionText(text)
  } catch (error) {
    const message = error instanceof MockSyntaxError ? error.message : String(error)
    pushIssue(ctx, 'error', 'EXPR_SYNTAX', `表达式语法错误：${message}`, fullLoc)
    return null
  }

  const usage = collectExpressionUsage(expr)
  for (const call of usage.calls) {
    const name = getStaticFunctionName(call.callee)
    if (!name) {
      pushIssue(ctx, 'error', 'EXPR_UNKNOWN_NAME', '仅支持调用 fn.* 或 Math.* 函数。', fullLoc)
      continue
    }
    const metadata = functionMetadataByName[name]
    if (!metadata) {
      pushIssue(ctx, 'error', 'EXPR_UNKNOWN_NAME', `未知函数 '${name}'。`, fullLoc)
      continue
    }
    if (call.args.length < metadata.minArgs || call.args.length > metadata.maxArgs) {
      pushIssue(
        ctx,
        'error',
        'FN_ARG_INVALID',
        `函数 ${name} 需要 ${metadata.minArgs} 个参数，实际传入 ${call.args.length} 个。`,
        fullLoc,
      )
    }
  }

  for (const param of usage.paramRefs) {
    if (!ctx.parameterKeys.has(param)) {
      pushIssue(ctx, 'error', 'PARAM_UNKNOWN', `未声明的规则参数 'params.${param}'。`, { ...fullLoc, paramKey: param })
    }
  }

  const seen = new Set<string>()
  for (const name of usage.names) {
    if (seen.has(name)) {
      continue
    }
    seen.add(name)
    if (name === 'input' || name === 'params' || locals.has(name)) {
      continue
    }
    if (ctx.nodeById.has(name)) {
      if (ancestors && !ancestors.has(name)) {
        pushIssue(ctx, 'error', 'EXPR_NON_ANCESTOR', `表达式引用了非祖先节点 '${name}'。`, fullLoc)
      }
      continue
    }
    pushIssue(ctx, 'error', 'EXPR_UNKNOWN_NAME', `未知标识符 '${name}'。`, fullLoc)
  }
  return expr
}

function isWildcard(cell: unknown): boolean {
  if (cell === null || cell === undefined) {
    return true
  }
  const text = String(cell)
  return text.trim().length === 0 || text.trim() === '-'
}

const COMPARATORS = ['==', '!=', '>=', '<=', '>', '<']

function parseComparator(cell: unknown): { op: string; rhs: string } | null {
  if (cell === null || cell === undefined) {
    return null
  }
  const text = String(cell).trimStart()
  for (const op of COMPARATORS) {
    if (text.startsWith(op)) {
      return { op, rhs: text.slice(op.length).trim() }
    }
  }
  return null
}

function declaredFields(node: RuleNode): { known: boolean; fields: string[] } {
  switch (node.type) {
    case 'decisionTable': {
      const config = configOf(node) as unknown as DecisionTableConfig
      return {
        known: true,
        fields: arrayOf<DecisionTableOutputColumn>(config.outputs)
          .map((column) => column.field)
          .filter((field): field is string => typeof field === 'string' && field.length > 0),
      }
    }
    case 'expressionNode': {
      const config = configOf(node) as unknown as ExpressionNodeConfig
      return {
        known: true,
        fields: arrayOf<{ targetField?: string }>(config.assignments)
          .map((assignment) => assignment.targetField ?? '')
          .filter((field) => field.length > 0),
      }
    }
    case 'inputNode': {
      const config = configOf(node) as unknown as InputNodeConfig
      if (!Array.isArray(config.inputSchema)) {
        return { known: false, fields: [] }
      }
      return {
        known: true,
        fields: arrayOf<InputFieldSchema>(config.inputSchema)
          .map((field) => field.key)
          .filter((field): field is string => typeof field === 'string' && field.length > 0),
      }
    }
    default:
      return { known: false, fields: [] }
  }
}

function computeTopologicalOrder(nodes: RuleNode[], edges: RuleEdge[]): string[] {
  const order = nodes.map((node) => node.id)
  const indexByNode = new Map(order.map((id, index) => [id, index]))
  const adjacency = new Map<string, string[]>(order.map((id) => [id, []]))
  const indegree = new Map<string, number>(order.map((id) => [id, 0]))
  for (const edge of edges) {
    if (!adjacency.has(edge.source) || !indegree.has(edge.target)) {
      continue
    }
    adjacency.get(edge.source)!.push(edge.target)
    indegree.set(edge.target, (indegree.get(edge.target) ?? 0) + 1)
  }
  const ready = order.filter((id) => indegree.get(id) === 0).sort((a, b) => indexByNode.get(a)! - indexByNode.get(b)!)
  const result: string[] = []
  while (ready.length > 0) {
    const id = ready.shift()!
    result.push(id)
    for (const next of adjacency.get(id) ?? []) {
      const remaining = (indegree.get(next) ?? 0) - 1
      indegree.set(next, remaining)
      if (remaining === 0) {
        ready.push(next)
        ready.sort((a, b) => indexByNode.get(a)! - indexByNode.get(b)!)
      }
    }
  }
  return result
}

const PARAM_KEY_PATTERN = /^[A-Za-z_][A-Za-z0-9_]*$/

export function validateGraph(graph: RuleGraph): ValidationResult {
  const issues: ValidationIssue[] = []
  const ctx: ValidationContext = { nodeById: new Map(), ancestors: null, issues, parameterKeys: new Set() }

  const report = (severity: 'error' | 'warning', code: string, message: string, loc?: EvalLocation): void => {
    pushIssue(ctx, severity, code, message, loc)
  }

  if (graph.schemaVersion && graph.schemaVersion !== CURRENT_SCHEMA_VERSION) {
    report('error', 'SCHEMA_VERSION_UNSUPPORTED', `不支持的 schemaVersion '${graph.schemaVersion}'，当前支持 ${CURRENT_SCHEMA_VERSION}。`)
  }

  const rawParameters = Array.isArray(graph.parameters) ? graph.parameters : []
  for (const parameter of rawParameters) {
    if (!isRecord(parameter)) {
      continue
    }
    const key = typeof parameter.key === 'string' ? parameter.key.trim() : ''
    if (!key) {
      report('error', 'PARAM_KEY_REQUIRED', '规则参数缺少 key。')
      continue
    }
    if (RESERVED_NAMES.has(key)) {
      report('error', 'PARAM_KEY_RESERVED', `规则参数 key '${key}' 与保留名冲突。`, { paramKey: key })
      continue
    }
    if (!PARAM_KEY_PATTERN.test(key)) {
      report('error', 'PARAM_KEY_INVALID', `规则参数 key '${key}' 只能包含字母、数字、下划线且不能以数字开头。`, { paramKey: key })
      continue
    }
    if (ctx.parameterKeys.has(key)) {
      report('error', 'PARAM_KEY_DUPLICATE', `规则参数 key '${key}' 重复。`, { paramKey: key })
      continue
    }
    ctx.parameterKeys.add(key)
  }

  const nodes = Array.isArray(graph.nodes) ? graph.nodes : []
  const edges = Array.isArray(graph.edges) ? graph.edges : []

  for (const node of nodes) {
    if (!node.id || typeof node.id !== 'string') {
      report('error', 'NODE_ID_REQUIRED', '节点缺少 id。')
    } else if (ctx.nodeById.has(node.id)) {
      report('error', 'NODE_ID_DUPLICATE', `节点 id '${node.id}' 重复。`, { nodeId: node.id })
    } else {
      ctx.nodeById.set(node.id, node)
    }
    if (!KNOWN_TYPES.has(node.type)) {
      report('error', 'NODE_TYPE_UNKNOWN', `不支持的节点类型 '${node.type}'。`, { nodeId: node.id })
    }
    if (!node.name || !node.name.trim()) {
      report('error', 'NODE_NAME_REQUIRED', '节点 name 不能为空。', { nodeId: node.id })
    }
  }

  const inputNodes = nodes.filter((node) => node.type === 'inputNode')
  const outputNodes = nodes.filter((node) => node.type === 'outputNode')
  if (inputNodes.length !== 1) {
    report('error', 'INPUT_NODE_COUNT', `规则图必须恰好有 1 个 inputNode，实际为 ${inputNodes.length} 个。`)
  }
  if (outputNodes.length !== 1) {
    report('error', 'OUTPUT_NODE_COUNT', `规则图必须恰好有 1 个 outputNode，实际为 ${outputNodes.length} 个。`)
  }

  const adjacency = new Map<string, Set<string>>([...ctx.nodeById.keys()].map((id) => [id, new Set<string>()]))
  const predecessors = new Map<string, Set<string>>([...ctx.nodeById.keys()].map((id) => [id, new Set<string>()]))

  for (const edge of edges) {
    if (!edge.source || !edge.target) {
      report('error', 'EDGE_NODE_MISSING', '边缺少 source 或 target。')
      continue
    }
    if (!ctx.nodeById.has(edge.source) || !ctx.nodeById.has(edge.target)) {
      report('error', 'EDGE_NODE_MISSING', `边 ${edge.source} -> ${edge.target} 引用了不存在的节点。`)
      continue
    }
    if (edge.source === edge.target) {
      report('error', 'EDGE_SELF_LOOP', `节点 '${edge.source}' 不能连接到自身。`, { nodeId: edge.source })
      continue
    }
    adjacency.get(edge.source)!.add(edge.target)
    predecessors.get(edge.target)!.add(edge.source)
  }

  const topo = computeTopologicalOrder(nodes, edges)
  const acyclic = topo.length === nodes.length
  if (!acyclic) {
    const cyclic = nodes.map((node) => node.id).filter((id) => !topo.includes(id))
    report('error', 'GRAPH_CYCLE', `规则图中存在环路，涉及节点：${cyclic.join(', ')}。`, { nodeId: cyclic[0] })
  }

  if (acyclic) {
    const ancestorMap = new Map<string, Set<string>>()
    for (const id of topo) {
      const set = new Set<string>()
      for (const pred of predecessors.get(id) ?? []) {
        set.add(pred)
        for (const ancestor of ancestorMap.get(pred) ?? []) {
          set.add(ancestor)
        }
      }
      ancestorMap.set(id, set)
    }
    ctx.ancestors = ancestorMap

    const bfs = (start: string | undefined, adj: Map<string, Set<string>>): Set<string> => {
      const visited = new Set<string>()
      if (!start) {
        return visited
      }
      const queue = [start]
      visited.add(start)
      while (queue.length > 0) {
        const current = queue.shift()!
        for (const next of adj.get(current) ?? []) {
          if (!visited.has(next)) {
            visited.add(next)
            queue.push(next)
          }
        }
      }
      return visited
    }
    const inputId = inputNodes[0]?.id
    const outputId = outputNodes[0]?.id
    const fromInput = bfs(inputId, adjacency)
    const toOutput = bfs(outputId, predecessors)
    for (const id of topo) {
      if (inputId && !fromInput.has(id)) {
        report('warning', 'NODE_UNREACHABLE', `节点 '${id}' 从 inputNode 不可达。`, { nodeId: id })
      }
      if (outputId && !toOutput.has(id)) {
        report('warning', 'NODE_CANNOT_REACH_OUTPUT', `节点 '${id}' 无法到达 outputNode。`, { nodeId: id })
      }
    }
  }

  for (const node of nodes) {
    if (!node.id || !ctx.nodeById.has(node.id)) {
      continue
    }
    const ancestors = ctx.ancestors?.get(node.id)
    switch (node.type) {
      case 'inputNode':
        validateInputNode(ctx, node)
        break
      case 'decisionTable':
        validateDecisionTable(ctx, node, ancestors)
        break
      case 'expressionNode':
        validateExpressionNode(ctx, node, ancestors)
        break
      case 'outputNode':
        validateOutputNode(ctx, node, ancestors)
        break
      default:
        break
    }
  }

  return { valid: issues.every((issue) => issue.severity !== 'error'), issues }
}

function validateInputNode(ctx: ValidationContext, node: RuleNode): void {
  const config = configOf(node) as unknown as InputNodeConfig
  if (!Array.isArray(config.inputSchema)) {
    return
  }
  const keys = new Set<string>()
  for (const field of arrayOf<InputFieldSchema>(config.inputSchema)) {
    if (!field.key || !field.key.trim()) {
      pushIssue(ctx, 'error', 'SCHEMA_KEY_REQUIRED', 'inputSchema 字段缺少 key。', { nodeId: node.id })
    } else if (keys.has(field.key)) {
      pushIssue(ctx, 'error', 'SCHEMA_KEY_DUPLICATE', `inputSchema 字段 key '${field.key}' 重复。`, { nodeId: node.id })
    } else {
      keys.add(field.key)
    }
  }
}

function validateDecisionTable(ctx: ValidationContext, node: RuleNode, ancestors: Set<string> | undefined): void {
  const config = configOf(node) as unknown as DecisionTableConfig
  const policyRaw = typeof config.hitPolicy === 'string' && config.hitPolicy.trim() ? config.hitPolicy.trim().toUpperCase() : 'FIRST'
  if (policyRaw !== 'FIRST' && policyRaw !== 'COLLECT') {
    pushIssue(ctx, 'error', 'DT_HIT_POLICY_INVALID', `不支持的 hitPolicy '${config.hitPolicy}'，仅支持 FIRST/COLLECT。`, { nodeId: node.id })
  }

  const inputs = arrayOf<DecisionTableInputColumn>(config.inputs)
  const outputs = arrayOf<DecisionTableOutputColumn>(config.outputs)
  const rows = arrayOf<DecisionTableRow>(config.rows)

  if (outputs.length === 0) {
    pushIssue(ctx, 'error', 'DT_OUTPUT_REQUIRED', '决策表至少需要一个输出列。', { nodeId: node.id })
  }

  const inputIds = new Set<string>()
  for (const input of inputs) {
    if (!input.id || !input.id.trim()) {
      pushIssue(ctx, 'error', 'DT_COLUMN_ID_REQUIRED', '输入列缺少 id。', { nodeId: node.id })
    } else if (inputIds.has(input.id)) {
      pushIssue(ctx, 'error', 'DT_COLUMN_ID_DUPLICATE', `输入列 id '${input.id}' 重复。`, { nodeId: node.id, columnId: input.id })
    } else {
      inputIds.add(input.id)
      if (input.expr && input.expr.trim()) {
        validateExpression(ctx, input.expr, node, ancestors, new Set(), { nodeId: node.id, columnId: input.id })
      }
    }
  }

  const outputIds = new Set<string>()
  const outputFields = new Set<string>()
  for (const output of outputs) {
    if (!output.id || !output.id.trim()) {
      pushIssue(ctx, 'error', 'DT_COLUMN_ID_REQUIRED', '输出列缺少 id。', { nodeId: node.id })
    } else if (outputIds.has(output.id)) {
      pushIssue(ctx, 'error', 'DT_COLUMN_ID_DUPLICATE', `输出列 id '${output.id}' 重复。`, { nodeId: node.id, columnId: output.id })
    } else {
      outputIds.add(output.id)
    }
    if (!output.field || !output.field.trim()) {
      pushIssue(ctx, 'error', 'DT_OUTPUT_FIELD_REQUIRED', `输出列 '${output.id}' 缺少 field。`, { nodeId: node.id, columnId: output.id })
    } else if (outputFields.has(output.field)) {
      pushIssue(ctx, 'error', 'DT_OUTPUT_FIELD_DUPLICATE', `输出字段 '${output.field}' 重复。`, { nodeId: node.id, columnId: output.id })
    } else {
      outputFields.add(output.field)
    }
  }

  const rowIds = new Set<string>()
  let hasFallbackRow = false
  for (const row of rows) {
    if (!row.id || !row.id.trim()) {
      pushIssue(ctx, 'error', 'DT_ROW_ID_REQUIRED', '决策表行缺少 id。', { nodeId: node.id })
    } else if (rowIds.has(row.id)) {
      pushIssue(ctx, 'error', 'DT_ROW_ID_DUPLICATE', `决策表行 id '${row.id}' 重复。`, { nodeId: node.id, rowId: row.id })
    } else {
      rowIds.add(row.id)
    }

    let rowIsUnconditional = true
    const rowInputs = isRecord(row.inputs) ? row.inputs : {}
    for (const column of inputs) {
      const cell = rowInputs[column.id]
      if (isWildcard(cell)) {
        continue
      }
      rowIsUnconditional = false
      const comparator = parseComparator(cell)
      if (comparator) {
        if (!column.expr || !column.expr.trim()) {
          pushIssue(
            ctx,
            'error',
            'DT_WILDCARD_WITHOUT_EXPR',
            `比较符单元格 '${String(cell).trim()}' 所在列 '${column.id}' 未配置 expr。`,
            { nodeId: node.id, rowId: row.id, columnId: column.id },
          )
        }
        if (!comparator.rhs) {
          pushIssue(ctx, 'error', 'EXPR_SYNTAX', `比较符 '${comparator.op}' 后缺少右操作数。`, {
            nodeId: node.id,
            rowId: row.id,
            columnId: column.id,
          })
        } else {
          validateExpression(ctx, comparator.rhs, node, ancestors, new Set(), {
            nodeId: node.id,
            rowId: row.id,
            columnId: column.id,
          })
        }
      } else {
        validateExpression(ctx, String(cell), node, ancestors, new Set(), {
          nodeId: node.id,
          rowId: row.id,
          columnId: column.id,
        })
      }
    }
    if (rowIsUnconditional) {
      hasFallbackRow = true
    }

    const rowOutputs = isRecord(row.outputs) ? row.outputs : {}
    for (const column of outputs) {
      const cell = rowOutputs[column.id]
      if (isWildcard(cell) || !String(cell ?? '').trim()) {
        pushIssue(ctx, 'error', 'DT_OUTPUT_EMPTY', `输出单元格不能为空或通配符（行 '${row.id}'，列 '${column.id}'）。`, {
          nodeId: node.id,
          rowId: row.id,
          columnId: column.id,
        })
        continue
      }
      validateExpression(ctx, String(cell), node, ancestors, new Set(), {
        nodeId: node.id,
        rowId: row.id,
        columnId: column.id,
      })
    }
  }

  if (policyRaw === 'FIRST' && !hasFallbackRow) {
    pushIssue(ctx, 'warning', 'DT_NO_FALLBACK', 'FIRST 决策表没有无条件兜底行（所有输入列均为 - 或空）。', { nodeId: node.id })
  }
}

function validateExpressionNode(ctx: ValidationContext, node: RuleNode, ancestors: Set<string> | undefined): void {
  const config = configOf(node) as unknown as ExpressionNodeConfig
  const assignments = arrayOf<{ targetField?: string; expression?: string }>(config.assignments)
  if (assignments.length === 0) {
    pushIssue(ctx, 'error', 'EXPR_ASSIGNMENTS_REQUIRED', '表达式节点至少需要一条赋值。', { nodeId: node.id })
    return
  }

  const locals = new Set<string>()
  assignments.forEach((assignment, index) => {
    const target = typeof assignment.targetField === 'string' ? assignment.targetField : ''
    const expression = typeof assignment.expression === 'string' ? assignment.expression : ''
    const label = target.trim() || `#${index + 1}`
    if (!target.trim()) {
      pushIssue(ctx, 'error', 'EXPR_TARGET_REQUIRED', `第 ${index + 1} 条赋值缺少 targetField。`, {
        nodeId: node.id,
        assignment: label,
      })
    } else if (RESERVED_NAMES.has(target) || ctx.nodeById.has(target)) {
      pushIssue(ctx, 'error', 'EXPR_TARGET_RESERVED', `targetField '${target}' 与保留名或节点 id 冲突。`, {
        nodeId: node.id,
        assignment: label,
      })
    } else if (locals.has(target)) {
      pushIssue(ctx, 'error', 'EXPR_TARGET_DUPLICATE', `targetField '${target}' 重复。`, {
        nodeId: node.id,
        assignment: label,
      })
    }

    const visibleLocals = new Set(locals)
    visibleLocals.delete(target)
    if (!expression.trim()) {
      pushIssue(ctx, 'error', 'EXPR_SYNTAX', `赋值 '${label}' 的表达式不能为空。`, {
        nodeId: node.id,
        assignment: label,
      })
    } else {
      validateExpression(ctx, expression, node, ancestors, visibleLocals, { nodeId: node.id, assignment: label })
    }
    if (target.trim()) {
      locals.add(target)
    }
  })
}

function validateOutputNode(ctx: ValidationContext, node: RuleNode, ancestors: Set<string> | undefined): void {
  const config = configOf(node) as unknown as OutputNodeConfig
  const fields = arrayOf<string>(config.outputFields)
  if (fields.length === 0) {
    pushIssue(ctx, 'error', 'OUTPUT_FIELDS_REQUIRED', 'outputNode 至少需要一个 outputFields 路径。', { nodeId: node.id })
    return
  }
  for (const rawPath of fields) {
    const path = typeof rawPath === 'string' ? rawPath.trim() : ''
    const dot = path.indexOf('.')
    if (dot <= 0 || dot === path.length - 1 || path.indexOf('.', dot + 1) >= 0) {
      pushIssue(ctx, 'error', 'OUTPUT_PATH_INVALID', `输出路径 '${String(rawPath ?? '')}' 必须为 nodeId.field 格式。`, { nodeId: node.id })
      continue
    }
    const sourceNodeId = path.slice(0, dot)
    const field = path.slice(dot + 1)
    const sourceNode = ctx.nodeById.get(sourceNodeId)
    if (!sourceNode) {
      pushIssue(ctx, 'error', 'OUTPUT_PATH_INVALID', `输出路径 '${rawPath}' 引用了不存在的节点 '${sourceNodeId}'。`, { nodeId: node.id })
      continue
    }
    if (ancestors && !ancestors.has(sourceNodeId)) {
      pushIssue(ctx, 'error', 'OUTPUT_PATH_INVALID', `输出路径 '${rawPath}' 引用的节点 '${sourceNodeId}' 不是当前输出节点的祖先。`, {
        nodeId: node.id,
      })
      continue
    }
    const declared = declaredFields(sourceNode)
    if (declared.known && !declared.fields.includes(field)) {
      pushIssue(ctx, 'error', 'OUTPUT_PATH_INVALID', `节点 '${sourceNodeId}' 不存在输出字段 '${field}'。`, { nodeId: node.id })
    }
  }
}

// ---------------------------------------------------------------------------
// Execution
// ---------------------------------------------------------------------------

function normalizePolicy(raw: unknown): 'FIRST' | 'COLLECT' {
  const value = typeof raw === 'string' ? raw.trim().toUpperCase() : 'FIRST'
  return value === 'COLLECT' ? 'COLLECT' : 'FIRST'
}

function evaluateDecisionTable(
  node: RuleNode,
  ctx: EvalContext,
): { output: unknown; hitRowIndex: number | null; hitRowIds: string[] } {
  const config = configOf(node) as unknown as DecisionTableConfig
  const policy = normalizePolicy(config.hitPolicy)
  const inputs = arrayOf<DecisionTableInputColumn>(config.inputs)
  const outputs = arrayOf<DecisionTableOutputColumn>(config.outputs)
  const rows = arrayOf<DecisionTableRow>(config.rows)

  const rowMatches = (row: DecisionTableRow): boolean => {
    const rowInputs = isRecord(row.inputs) ? row.inputs : {}
    ctx.rowId = row.id
    ctx.columnId = undefined
    ctx.assignment = undefined
    for (const column of inputs) {
      const cell = rowInputs[column.id]
      ctx.columnId = column.id
      if (isWildcard(cell)) {
        continue
      }
      const comparator = parseComparator(cell)
      if (comparator) {
        const leftAst = parseExpressionText(column.expr ?? '')
        const rightAst = parseExpressionText(comparator.rhs)
        const left = evalExpr(leftAst, ctx)
        const right = evalExpr(rightAst, ctx)
        if (!compareWithOp(comparator.op, left, right, ctx)) {
          return false
        }
      } else {
        const ast = parseExpressionText(String(cell))
        const value = evalExpr(ast, ctx)
        if (!asBool(value, ctx, `决策表列 '${column.id}' 的条件`)) {
          return false
        }
      }
    }
    return true
  }

  const evaluateRowOutputs = (row: DecisionTableRow): Record<string, unknown> => {
    const rowOutputs = isRecord(row.outputs) ? row.outputs : {}
    const result: Record<string, unknown> = {}
    ctx.rowId = row.id
    ctx.assignment = undefined
    for (const column of outputs) {
      ctx.columnId = column.id
      const ast = parseExpressionText(String(rowOutputs[column.id] ?? ''))
      const value = evalExpr(ast, ctx)
      result[column.field] = value === undefined ? null : value
    }
    return result
  }

  if (policy === 'FIRST') {
    for (let index = 0; index < rows.length; index++) {
      const row = rows[index]
      if (rowMatches(row)) {
        return { output: evaluateRowOutputs(row), hitRowIndex: index, hitRowIds: [row.id] }
      }
    }
    return { output: {}, hitRowIndex: null, hitRowIds: [] }
  }

  const collected: Record<string, unknown>[] = []
  const hitRowIds: string[] = []
  for (const row of rows) {
    if (rowMatches(row)) {
      collected.push(evaluateRowOutputs(row))
      hitRowIds.push(row.id)
    }
  }
  return { output: collected, hitRowIndex: null, hitRowIds }
}

function compareWithOp(op: string, left: unknown, right: unknown, ctx: EvalContext): boolean {
  switch (op) {
    case '==':
      return valueEquals(left, right)
    case '!=':
      return !valueEquals(left, right)
    case '>':
      return compareOrdered(left, right, ctx, op) > 0
    case '>=':
      return compareOrdered(left, right, ctx, op) >= 0
    case '<':
      return compareOrdered(left, right, ctx, op) < 0
    case '<=':
      return compareOrdered(left, right, ctx, op) <= 0
    default:
      return false
  }
}

function executeGraph(graph: RuleGraph, input: Record<string, unknown>, suppliedParams: Record<string, unknown>): SimulationResult {
  const startedAt = typeof performance !== 'undefined' ? performance.now() : Date.now()
  const validation = validateGraph(graph)
  const firstError = validation.issues.find((issue) => issue.severity === 'error')
  if (firstError) {
    return {
      success: false,
      output: null,
      elapsedMs: 0,
      trace: [],
      error: {
        code: 'VALIDATION_FAILED',
        message: validation.issues
          .filter((issue) => issue.severity === 'error')
          .map((issue) => `[${issue.code}] ${issue.message}`)
          .join('；'),
        nodeId: firstError.nodeId,
        rowId: firstError.rowId,
        columnId: firstError.columnId,
        assignment: firstError.assignment,
        paramKey: firstError.paramKey,
      },
    }
  }

  // 有效规则参数 = 声明默认值 被 外部输入覆盖；必填参数缺失时直接失败。
  const declaredParameters = (Array.isArray(graph.parameters) ? graph.parameters : []).filter(isRecord)
  const effectiveParams: Record<string, unknown> = {}
  for (const parameter of declaredParameters) {
    if (typeof parameter.key === 'string' && parameter.key) {
      if (Object.prototype.hasOwnProperty.call(parameter, 'defaultValue') && parameter.defaultValue !== undefined) {
        effectiveParams[parameter.key] = parameter.defaultValue
      }
    }
  }
  for (const [key, value] of Object.entries(suppliedParams)) {
    effectiveParams[key] = value
  }
  for (const parameter of declaredParameters) {
    if (parameter.required === true && typeof parameter.key === 'string' && parameter.key) {
      const supplied = effectiveParams[parameter.key]
      if (!Object.prototype.hasOwnProperty.call(effectiveParams, parameter.key) || supplied === null || supplied === undefined) {
        const elapsed = (typeof performance !== 'undefined' ? performance.now() : Date.now()) - startedAt
        return {
          success: false,
          output: null,
          elapsedMs: elapsed,
          trace: [],
          error: {
            code: 'PARAM_MISSING',
            message: `缺少必填规则参数 'params.${parameter.key}'。`,
            nodeId: null,
            rowId: null,
            columnId: null,
            assignment: null,
            paramKey: parameter.key,
          },
        }
      }
    }
  }

  const nodes = graph.nodes
  const edges = graph.edges
  const nodeById = new Map(nodes.map((node) => [node.id, node]))
  const topoIds = computeTopologicalOrder(nodes, edges)
  const results: Record<string, unknown> = {}
  const traces: NodeTrace[] = []
  let order = 0

  const fail = (node: RuleNode, error: MockRuleError): SimulationResult => {
    traces.push({
      nodeId: node.id,
      name: node.name,
      type: node.type,
      order: order++,
      success: false,
      elapsedMs: 0,
      error: error.message,
    })
    const elapsed = (typeof performance !== 'undefined' ? performance.now() : Date.now()) - startedAt
    return {
      success: false,
      output: null,
      elapsedMs: elapsed,
      trace: traces,
      error: {
        code: error.code,
        message: error.message,
        nodeId: error.nodeId ?? node.id,
        rowId: error.rowId ?? null,
        columnId: error.columnId ?? null,
        assignment: error.assignment ?? null,
        paramKey: error.paramKey ?? null,
      },
    }
  }

  for (const id of topoIds) {
    const node = nodeById.get(id)
    if (!node) {
      continue
    }
    const nodeStarted = typeof performance !== 'undefined' ? performance.now() : Date.now()
    const ctx: EvalContext = {
      nodeId: node.id,
      input,
      params: effectiveParams,
      nodes: results,
      locals: {},
    }
    try {
      let output: unknown
      let hitRowIndex: number | null = null
      let hitRowIds: string[] | null = null
      switch (node.type) {
        case 'inputNode':
          output = input
          break
        case 'decisionTable': {
          const table = evaluateDecisionTable(node, ctx)
          output = table.output
          hitRowIndex = table.hitRowIndex
          hitRowIds = table.hitRowIds
          break
        }
        case 'expressionNode': {
          const config = configOf(node) as unknown as ExpressionNodeConfig
          const locals: Record<string, unknown> = {}
          ctx.locals = locals
          for (const assignment of arrayOf<{ targetField?: string; expression?: string }>(config.assignments)) {
            const target = assignment.targetField ?? ''
            ctx.rowId = undefined
            ctx.columnId = undefined
            ctx.assignment = target
            const ast = parseExpressionText(assignment.expression ?? '')
            const value = evalExpr(ast, ctx)
            locals[target] = value === undefined ? null : value
          }
          output = locals
          break
        }
        case 'outputNode': {
          const config = configOf(node) as unknown as OutputNodeConfig
          const outputValue: Record<string, Record<string, unknown>> = {}
          for (const rawPath of arrayOf<string>(config.outputFields)) {
            const path = String(rawPath ?? '').trim()
            const dot = path.indexOf('.')
            const sourceNodeId = path.slice(0, dot)
            const field = path.slice(dot + 1)
            if (!Object.prototype.hasOwnProperty.call(results, sourceNodeId)) {
              throw new MockRuleError('OUTPUT_PATH_INVALID', `输出路径 '${path}' 的节点尚未执行或不存在。`).withLocation({
                nodeId: node.id,
              })
            }
            const nodeResult = results[sourceNodeId]
            let value: unknown
            if (isRecord(nodeResult)) {
              value = Object.prototype.hasOwnProperty.call(nodeResult, field) ? nodeResult[field] : null
            } else if (Array.isArray(nodeResult)) {
              value = nodeResult.map((item) => {
                if (item === null || item === undefined) {
                  return null
                }
                if (isRecord(item)) {
                  return Object.prototype.hasOwnProperty.call(item, field) ? item[field] : null
                }
                throw new MockRuleError('OUTPUT_PATH_INVALID', `输出字段 '${field}' 所在的 COLLECT 结果包含非对象元素。`).withLocation({
                  nodeId: node.id,
                })
              })
            } else {
              throw new MockRuleError('OUTPUT_PATH_INVALID', `输出字段 '${field}' 的节点结果不是对象或对象数组。`).withLocation({
                nodeId: node.id,
              })
            }
            if (!outputValue[sourceNodeId]) {
              outputValue[sourceNodeId] = {}
            }
            outputValue[sourceNodeId][field] = value === undefined ? null : value
          }
          output = outputValue
          break
        }
        default:
          throw new MockRuleError('RULE_INTERNAL', `未支持的节点类型：${node.type}`)
      }

      const nodeElapsed = (typeof performance !== 'undefined' ? performance.now() : Date.now()) - nodeStarted
      results[node.id] = output
      traces.push({
        nodeId: node.id,
        name: node.name,
        type: node.type,
        order: order++,
        success: true,
        elapsedMs: nodeElapsed,
        output,
        hitRowIndex,
        hitRowIds,
      })
    } catch (error) {
      if (error instanceof MockRuleError) {
        if (!error.nodeId) {
          error.nodeId = node.id
        }
        return fail(node, error)
      }
      const wrapped = new MockRuleError('RULE_INTERNAL', error instanceof Error ? error.message : String(error)).withLocation({
        nodeId: node.id,
      })
      return fail(node, wrapped)
    }
  }

  const outputNode = nodes.find((node) => node.type === 'outputNode')
  const elapsed = (typeof performance !== 'undefined' ? performance.now() : Date.now()) - startedAt
  return {
    success: true,
    output: outputNode ? results[outputNode.id] : null,
    elapsedMs: elapsed,
    trace: traces,
    error: null,
  }
}

export function simulateGraph(
  graph: RuleGraph,
  input: Record<string, unknown>,
  parameters: Record<string, unknown> = {},
): SimulationResult {
  return executeGraph(graph, input, parameters)
}

export const mockBuiltinFunctionNames = builtinFunctions.map((fn) => fn.name)
