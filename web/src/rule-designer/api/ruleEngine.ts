import type { RuleGraph, SimulationResult, ValidationResult } from '../types/graph'
import { simulateGraph, validateGraph } from '../mock/engine'

export interface RuleEngineApi {
  validate(graph: RuleGraph, signal?: AbortSignal): Promise<ValidationResult>
  simulate(
    graph: RuleGraph,
    input: Record<string, unknown>,
    params?: Record<string, unknown>,
    signal?: AbortSignal,
  ): Promise<SimulationResult>
}

export class RuleEngineHttpError extends Error {
  readonly status: number

  constructor(message: string, status: number) {
    super(message)
    this.name = 'RuleEngineHttpError'
    this.status = status
  }
}

/** 嵌入宿主（如 HubWMS）时由宿主通过 postMessage 注入的登录令牌，随规则校验/仿真请求带 Authorization 头。 */
let ruleEngineToken = ''

export function setRuleEngineToken(token?: string | null): void {
  ruleEngineToken = token ?? ''
}

async function postJson<T>(url: string, body: unknown, signal?: AbortSignal): Promise<T> {
  const headers: Record<string, string> = { 'Content-Type': 'application/json' }
  if (ruleEngineToken) {
    headers.Authorization = `Bearer ${ruleEngineToken}`
  }

  const response = await fetch(url, {
    method: 'POST',
    headers,
    body: JSON.stringify(body),
    signal,
  })

  if (!response.ok) {
    throw new RuleEngineHttpError(`规则引擎接口请求失败：HTTP ${response.status}`, response.status)
  }

  return (await response.json()) as T
}

/** Default API: POST /api/rule-engine/validate and /api/rule-engine/simulate. */
export function createHttpRuleEngineApi(baseUrl = ''): RuleEngineApi {
  const base = baseUrl.replace(/\/+$/, '')

  return {
    validate(graph, signal) {
      return postJson<ValidationResult>(`${base}/api/rule-engine/validate`, { graph }, signal)
    },
    simulate(graph, input, params, signal) {
      return postJson<SimulationResult>(`${base}/api/rule-engine/simulate`, { graph, input, params: params ?? {} }, signal)
    },
  }
}

/**
 * Offline mock implementation that mirrors RuleCraft.Core semantics closely
 * enough for demos and UI development. Never use in production; the C# engine
 * remains the single source of truth.
 */
export function createMockRuleEngineApi(): RuleEngineApi {
  return {
    async validate(graph, signal) {
      if (signal?.aborted) {
        throw new DOMException('Aborted', 'AbortError')
      }
      return validateGraph(graph)
    },
    async simulate(graph, input, params, signal) {
      if (signal?.aborted) {
        throw new DOMException('Aborted', 'AbortError')
      }
      return simulateGraph(graph, input, params ?? {})
    },
  }
}

export const mockRuleEngineApi: RuleEngineApi = createMockRuleEngineApi()
