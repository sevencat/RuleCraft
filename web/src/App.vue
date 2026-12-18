<script setup lang="ts">
import { nextTick, onBeforeUnmount, onMounted, ref } from 'vue'
import { Notify } from 'quasar'
import RuleDesigner from './rule-designer/RuleDesigner.vue'
import { setRuleEngineToken } from './rule-designer/api/ruleEngine'
import sampleGraph from '../../samples/basic-billing.json'
import type { RuleGraph } from './rule-designer/types/graph'

/**
 * 独立页面 / 嵌入宿主（iframe）两用：
 * - 独立打开：加载基准样例；工具栏「保存」校验通过后下载规则 JSON（与原行为一致）。
 * - 嵌入（如 HubWMS 计费模板页 iframe）：页面加载后向父窗口 postMessage ready；
 *   宿主回 rulecraft:init（{ graph, token }）载入模板现有规则并注入登录令牌；
 *   编辑器「保存」时向宿主 postMessage rulecraft:save（{ graph, json }），由宿主写回模板/表单。
 */
const embedded = typeof window !== 'undefined' && window.parent !== window

const initialGraph = ref<RuleGraph | null>(
  embedded ? null : (sampleGraph as unknown as RuleGraph),
)
const designerKey = ref(0)

function downloadGraph(json: string): void {
  const blob = new Blob([json], { type: 'application/json;charset=utf-8' })
  const url = URL.createObjectURL(blob)
  const anchor = document.createElement('a')
  anchor.href = url
  anchor.download = 'rulecraft-graph.json'
  document.body.appendChild(anchor)
  anchor.click()
  document.body.removeChild(anchor)
  URL.revokeObjectURL(url)
}

function handleSave(payload: { graph: RuleGraph; json: string }): void {
  if (embedded) {
    window.parent.postMessage(
      { type: 'rulecraft:save', graph: payload.graph, json: payload.json },
      '*',
    )
    Notify.create({ type: 'positive', message: '校验通过，已提交到模板' })
    return
  }
  downloadGraph(payload.json)
  Notify.create({ type: 'positive', message: '校验通过，已保存（导出）规则 JSON' })
}

function handleMessage(event: MessageEvent): void {
  if (!embedded) {
    return
  }
  const data = event.data as
    | { type?: string; graph?: unknown; token?: unknown }
    | null
    | undefined
  if (!data || typeof data !== 'object' || data.type !== 'rulecraft:init') {
    return
  }

  if (typeof data.token === 'string') {
    setRuleEngineToken(data.token)
  }

  let graph: RuleGraph | null = null
  if (data.graph && typeof data.graph === 'object') {
    graph = data.graph as RuleGraph
  } else if (typeof data.graph === 'string' && data.graph.trim()) {
    try {
      graph = JSON.parse(data.graph) as RuleGraph
    } catch {
      graph = null
    }
  }

  initialGraph.value = graph
  designerKey.value += 1
  void nextTick(() => {
    window.parent.postMessage({ type: 'rulecraft:loaded' }, '*')
  })
}

onMounted(() => {
  if (!embedded) {
    return
  }
  window.addEventListener('message', handleMessage)
  window.parent.postMessage({ type: 'rulecraft:ready' }, '*')
})

onBeforeUnmount(() => {
  window.removeEventListener('message', handleMessage)
})
</script>

<template>
  <div class="app-shell">
    <RuleDesigner :key="designerKey" :initial-graph="initialGraph" @save="handleSave" />
  </div>
</template>
