export type ExpressionTokenKind = 'number' | 'string' | 'identifier' | 'operator' | 'punct' | 'unknown'

export interface ExpressionToken {
  kind: ExpressionTokenKind
  text: string
  from: number
  to: number
}

const OPERATORS = ['==', '!=', '>=', '<=', '&&', '||', '>', '<', '+', '-', '*', '/', '%', '!', '?', ':', '.']
const PUNCTUATION = ['(', ')', '[', ']', ',']
export const EXPRESSION_KEYWORDS = new Set(['true', 'false', 'null'])

/**
 * Tokenizes one line of the RuleCraft expression language for syntax
 * highlighting. This is intentionally a lightweight scanner: semantic
 * validation lives in the C# RuleValidator.
 */
export function tokenizeExpression(line: string): ExpressionToken[] {
  const tokens: ExpressionToken[] = []
  let i = 0

  while (i < line.length) {
    const ch = line[i]

    if (/\s/.test(ch)) {
      i++
      continue
    }

    const start = i

    if (/[0-9]/.test(ch)) {
      i++
      while (i < line.length && /[0-9]/.test(line[i])) {
        i++
      }
      if (i < line.length && line[i] === '.' && i + 1 < line.length && /[0-9]/.test(line[i + 1])) {
        i++
        while (i < line.length && /[0-9]/.test(line[i])) {
          i++
        }
      }
      if (i < line.length && (line[i] === 'm' || line[i] === 'M')) {
        i++
      }
      tokens.push({ kind: 'number', text: line.slice(start, i), from: start, to: i })
      continue
    }

    if (ch === '"') {
      i++
      while (i < line.length) {
        if (line[i] === '\\') {
          i += 2
          continue
        }
        if (line[i] === '"') {
          i++
          break
        }
        i++
      }
      tokens.push({ kind: 'string', text: line.slice(start, i), from: start, to: i })
      continue
    }

    if (/[A-Za-z_]/.test(ch)) {
      i++
      while (i < line.length && /[A-Za-z0-9_]/.test(line[i])) {
        i++
      }
      tokens.push({ kind: 'identifier', text: line.slice(start, i), from: start, to: i })
      continue
    }

    const operator = OPERATORS.find((candidate) => line.startsWith(candidate, start))
    if (operator) {
      i += operator.length
      tokens.push({ kind: 'operator', text: operator, from: start, to: i })
      continue
    }

    if (PUNCTUATION.includes(ch)) {
      i++
      tokens.push({ kind: 'punct', text: ch, from: start, to: i })
      continue
    }

    i++
    tokens.push({ kind: 'unknown', text: ch, from: start, to: i })
  }

  return tokens
}

export function nextNonSpaceChar(line: string, index: number): string {
  let i = index
  while (i < line.length && /\s/.test(line[i])) {
    i++
  }
  return i < line.length ? line[i] : ''
}

export function previousNonSpaceChar(line: string, index: number): string {
  let i = index - 1
  while (i >= 0 && /\s/.test(line[i])) {
    i--
  }
  return i >= 0 ? line[i] : ''
}
