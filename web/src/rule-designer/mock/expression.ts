import { tokenizeExpression, type ExpressionToken } from '../expressions/tokenizer'

export type MockExpr =
  | { kind: 'lit'; value: unknown }
  | { kind: 'name'; name: string }
  | { kind: 'member'; target: MockExpr; member: string }
  | { kind: 'index'; target: MockExpr; index: MockExpr }
  | { kind: 'unary'; op: string; operand: MockExpr }
  | { kind: 'binary'; op: string; left: MockExpr; right: MockExpr }
  | { kind: 'cond'; condition: MockExpr; whenTrue: MockExpr; whenFalse: MockExpr }
  | { kind: 'call'; callee: MockExpr; args: MockExpr[] }

export class MockSyntaxError extends Error {
  readonly position: number

  constructor(message: string, position: number) {
    super(`${message}（位置 ${position}）`)
    this.name = 'MockSyntaxError'
    this.position = position
  }
}

function decodeString(raw: string): string {
  const inner = raw.slice(1, -1)
  let result = ''
  for (let i = 0; i < inner.length; i++) {
    const ch = inner[i]
    if (ch !== '\\') {
      result += ch
      continue
    }
    i++
    const escaped = inner[i]
    switch (escaped) {
      case '"':
        result += '"'
        break
      case '\\':
        result += '\\'
        break
      case 'n':
        result += '\n'
        break
      case 'r':
        result += '\r'
        break
      case 't':
        result += '\t'
        break
      case 'u': {
        const code = parseInt(inner.slice(i + 1, i + 5), 16)
        result += String.fromCharCode(Number.isNaN(code) ? 0 : code)
        i += 4
        break
      }
      default:
        result += escaped ?? ''
    }
  }
  return result
}

class Parser {
  private index = 0

  constructor(private readonly tokens: ExpressionToken[], private readonly length: number) {}

  private get current(): ExpressionToken | undefined {
    return this.tokens[this.index]
  }

  private position(): number {
    return this.current?.from ?? this.length
  }

  private matchText(text: string): boolean {
    if (this.current?.text === text) {
      this.index++
      return true
    }
    return false
  }

  private expectText(text: string, message: string): void {
    if (!this.matchText(text)) {
      throw new MockSyntaxError(message, this.position())
    }
  }

  parse(): MockExpr {
    const expr = this.parseConditional()
    if (this.current) {
      throw new MockSyntaxError(`意外的符号 '${this.current.text}'`, this.current.from)
    }
    return expr
  }

  private parseConditional(): MockExpr {
    const condition = this.parseBinary(0)
    if (this.matchText('?')) {
      const whenTrue = this.parseConditional()
      this.expectText(':', "三目表达式缺少 ':'")
      const whenFalse = this.parseConditional()
      return { kind: 'cond', condition, whenTrue, whenFalse }
    }
    return condition
  }

  private static readonly PRECEDENCE: Record<string, number> = {
    '||': 1,
    '&&': 2,
    '==': 3,
    '!=': 3,
    '>': 4,
    '>=': 4,
    '<': 4,
    '<=': 4,
    '+': 5,
    '-': 5,
    '*': 6,
    '/': 6,
    '%': 6,
  }

  private parseBinary(minPrecedence: number): MockExpr {
    let left = this.parseUnary()
    for (;;) {
      const token = this.current
      if (!token || token.kind !== 'operator') {
        return left
      }
      const precedence = Parser.PRECEDENCE[token.text]
      if (precedence === undefined || precedence < minPrecedence) {
        return left
      }
      this.index++
      const right = this.parseBinary(precedence + 1)
      left = { kind: 'binary', op: token.text, left, right }
    }
  }

  private parseUnary(): MockExpr {
    if (this.matchText('!')) {
      return { kind: 'unary', op: '!', operand: this.parseUnary() }
    }
    if (this.matchText('-')) {
      return { kind: 'unary', op: '-', operand: this.parseUnary() }
    }
    return this.parsePostfix()
  }

  private parsePostfix(): MockExpr {
    let expr = this.parsePrimary()
    for (;;) {
      if (this.matchText('.')) {
        const member = this.current
        if (!member || member.kind !== 'identifier') {
          throw new MockSyntaxError("'.' 后应为字段名", this.position())
        }
        this.index++
        expr = { kind: 'member', target: expr, member: member.text }
      } else if (this.matchText('[')) {
        const index = this.parseConditional()
        this.expectText(']', "下标访问缺少 ']'")
        expr = { kind: 'index', target: expr, index }
      } else if (this.matchText('(')) {
        const args: MockExpr[] = []
        if (this.current?.text !== ')') {
          args.push(this.parseConditional())
          while (this.matchText(',')) {
            args.push(this.parseConditional())
          }
        }
        this.expectText(')', "函数调用缺少 ')'")
        expr = { kind: 'call', callee: expr, args }
      } else {
        return expr
      }
    }
  }

  private parsePrimary(): MockExpr {
    const token = this.current
    if (!token) {
      throw new MockSyntaxError('表达式不完整', this.length)
    }
    if (token.kind === 'number') {
      this.index++
      const text = token.text.replace(/[mM]$/, '')
      return { kind: 'lit', value: Number(text) }
    }
    if (token.kind === 'string') {
      this.index++
      return { kind: 'lit', value: decodeString(token.text) }
    }
    if (token.kind === 'identifier') {
      this.index++
      if (token.text === 'true') {
        return { kind: 'lit', value: true }
      }
      if (token.text === 'false') {
        return { kind: 'lit', value: false }
      }
      if (token.text === 'null') {
        return { kind: 'lit', value: null }
      }
      return { kind: 'name', name: token.text }
    }
    if (this.matchText('(')) {
      const inner = this.parseConditional()
      this.expectText(')', "括号未闭合，缺少 ')'")
      return inner
    }
    throw new MockSyntaxError(`意外的符号 '${token.text}'`, token.from)
  }
}

export function parseExpressionText(text: string): MockExpr {
  if (!text || !text.trim()) {
    throw new MockSyntaxError('表达式不能为空', 0)
  }
  const tokens = tokenizeExpression(text)
  for (const token of tokens) {
    if (token.kind === 'unknown') {
      throw new MockSyntaxError(`不支持的字符 '${token.text}'`, token.from)
    }
  }
  return new Parser(tokens, text.length).parse()
}

export interface StaticFunctionName {
  name: string
  call: Extract<MockExpr, { kind: 'call' }>
}

export function getStaticFunctionName(callee: MockExpr): string | null {
  if (callee.kind === 'member' && callee.target.kind === 'name' && (callee.target.name === 'fn' || callee.target.name === 'Math')) {
    return `${callee.target.name}.${callee.member}`
  }
  return null
}

export function collectExpressionUsage(expr: MockExpr): {
  names: string[]
  calls: Extract<MockExpr, { kind: 'call' }>[]
  paramRefs: string[]
} {
  const names = new Set<string>()
  const calls: Extract<MockExpr, { kind: 'call' }>[] = []
  const paramRefs = new Set<string>()

  function walk(node: MockExpr): void {
    switch (node.kind) {
      case 'lit':
        return
      case 'name':
        names.add(node.name)
        return
      case 'member':
        if (node.target.kind === 'name' && (node.target.name === 'fn' || node.target.name === 'Math')) {
          return
        }
        if (node.target.kind === 'name' && node.target.name === 'params') {
          paramRefs.add(node.member)
          return
        }
        walk(node.target)
        return
      case 'index':
        walk(node.target)
        walk(node.index)
        return
      case 'unary':
        walk(node.operand)
        return
      case 'binary':
        walk(node.left)
        walk(node.right)
        return
      case 'cond':
        walk(node.condition)
        walk(node.whenTrue)
        walk(node.whenFalse)
        return
      case 'call':
        calls.push(node)
        for (const arg of node.args) {
          walk(arg)
        }
        return
    }
  }

  walk(expr)
  return { names: [...names], calls, paramRefs: [...paramRefs] }
}
