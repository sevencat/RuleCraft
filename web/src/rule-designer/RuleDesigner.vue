<script setup lang="ts">
import { computed, nextTick, ref } from 'vue'
import { Notify } from 'quasar'
import { createDesignerStore } from './store/useDesignerStore'
import RuleCanvas from './canvas/RuleCanvas.vue'
import NodePalette from './canvas/NodePalette.vue'
import NodeBasicDrawer from './drawers/NodeBasicDrawer.vue'
import DecisionTableDrawer from './drawers/DecisionTableDrawer.vue'
import ExpressionDrawer from './drawers/ExpressionDrawer.vue'
import InputDrawer from './drawers/InputDrawer.vue'
import OutputDrawer from './drawers/OutputDrawer.vue'
import SimulatorDrawer from './simulator/SimulatorDrawer.vue'
import ValidationIssuesDialog from './components/ValidationIssuesDialog.vue'
import ParametersDialog from './components/ParametersDialog.vue'
import { createHttpRuleEngineApi, mockRuleEngineApi, type RuleEngineApi } from './api/ruleEngine'
import type { RuleGraph } from './types/graph'

const props = defineProps<{
  initialGraph?: RuleGraph | null
  /** Optional pre-built API (e.g. injected by the host). Defaults to HTTP /api/rule-engine/*. */
  api?: RuleEngineApi
  /** Base URL used with the default HTTP API. */
  apiBaseUrl?: string
}>()

const emit = defineEmits<{
  (e: 'save', payload: { graph: RuleGraph; json: string }): void
}>()

const store = createDesignerStore(props.initialGraph ?? null)

const canvasRef = ref<InstanceType<typeof RuleCanvas> | null>(null)
const importDialogOpen = ref(false)
const importText = ref('')
const importFile = ref<File | null>(null)
const validating = ref(false)
const issuesDialogOpen = ref(false)
const parametersDialogOpen = ref(false)
const mockMode = ref(false)
const parameterCount = computed(() => store.parameters.value.length)

const activeApi = computed<RuleEngineApi>(() => {
  if (props.api) {
    return props.api
  }
  return mockMode.value ? mockRuleEngineApi : createHttpRuleEngineApi(props.apiBaseUrl ?? '')
})

const nodeCount = computed(() => store.document.value.nodes.length)
const edgeCount = computed(() => store.document.value.edges.length)
const hasSelection = computed(() => store.selectedNodeId.value !== null || store.selectedEdgeId.value !== null)

function fitCanvas(): void {
  canvasRef.value?.fitView({ padding: 0.2 })
}

function openImportDialog(): void {
  importText.value = ''
  importFile.value = null
  importDialogOpen.value = true
}

async function confirmImport(): Promise<void> {
  try {
    const text = importFile.value ? await importFile.value.text() : importText.value
    if (!text.trim()) {
      Notify.create({ type: 'warning', message: '请选择 JSON 文件或粘贴规则 JSON。' })
      return
    }
    store.importJson(text)
    importDialogOpen.value = false
    Notify.create({ type: 'positive', message: `已导入规则：${nodeCount.value} 个节点，${edgeCount.value} 条连线` })
    await nextTick()
    fitCanvas()
  } catch (error) {
    Notify.create({
      type: 'negative',
      message: error instanceof Error ? error.message : String(error),
      timeout: 5000,
    })
  }
}

function downloadGraph(): void {
  const text = store.exportJson()
  const blob = new Blob([text], { type: 'application/json;charset=utf-8' })
  const url = URL.createObjectURL(blob)
  const anchor = document.createElement('a')
  anchor.href = url
  anchor.download = 'rulecraft-graph.json'
  document.body.appendChild(anchor)
  anchor.click()
  document.body.removeChild(anchor)
  URL.revokeObjectURL(url)
}

function exportJson(): void {
  downloadGraph()
  Notify.create({ type: 'positive', message: '已导出规则 JSON' })
}

async function validateGraph(silent = false): Promise<boolean> {
  validating.value = true
  try {
    const result = await activeApi.value.validate(store.document.value)
    store.setValidationResult(result)
    const errors = result.issues.filter((issue) => issue.severity === 'error').length
    const warnings = result.issues.filter((issue) => issue.severity !== 'error').length
    if (!silent) {
      if (result.valid) {
        Notify.create({
          type: 'positive',
          message: warnings > 0 ? `校验通过（${warnings} 个警告）` : '校验通过',
        })
      } else {
        Notify.create({
          type: 'negative',
          message: `校验失败：${errors} 个错误${warnings > 0 ? `，${warnings} 个警告` : ''}`,
          timeout: 5000,
        })
      }
    }
    if (!result.valid) {
      issuesDialogOpen.value = true
    }
    return result.valid
  } catch (error) {
    store.setValidationResult(null)
    Notify.create({
      type: 'negative',
      message: error instanceof Error ? error.message : String(error),
      timeout: 5000,
    })
    return false
  } finally {
    validating.value = false
  }
}

async function saveGraph(): Promise<void> {
  const ok = await validateGraph(true)
  if (!ok) {
    issuesDialogOpen.value = true
    return
  }
  const json = store.exportJson()
  emit('save', { graph: JSON.parse(json) as RuleGraph, json })
}

function openSimulator(): void {
  store.openSimulator()
}

function handleAutoLayout(): void {
  store.autoLayout()
  void nextTick(() => fitCanvas())
}

function deleteSelection(): void {
  if (store.selectedNodeId.value) {
    store.removeNode(store.selectedNodeId.value)
  } else if (store.selectedEdgeId.value) {
    store.removeEdge(store.selectedEdgeId.value)
  }
}
</script>

<template>
  <div class="rule-designer">
    <q-toolbar class="rule-toolbar" dense>
      <div class="toolbar-brand">
        <q-icon name="account_tree" size="20px" />
        <span class="brand-title">RuleCraft 规则设计器</span>
        <q-badge v-if="store.dirty.value" color="orange" outline label="未保存" />
      </div>
      <q-space />
      <div class="toolbar-stats">
        <span>节点 {{ nodeCount }}</span>
        <span>连线 {{ edgeCount }}</span>
      </div>
      <q-separator vertical spaced />
      <q-btn flat dense no-caps icon="upload_file" label="导入" @click="openImportDialog" />
      <q-btn flat dense no-caps icon="download" label="导出" @click="exportJson" />
      <q-btn
        flat
        dense
        no-caps
        icon="fact_check"
        label="校验"
        :loading="validating"
        @click="validateGraph()"
      />
      <q-btn flat dense no-caps icon="play_circle_outline" label="仿真" @click="openSimulator" />
      <q-btn
        flat
        dense
        no-caps
        icon="tune"
        :label="parameterCount > 0 ? `参数 ${parameterCount}` : '参数'"
        @click="parametersDialogOpen = true"
      >
        <q-tooltip>规则参数（模板变量）：声明后可在表达式中用 params.&lt;key&gt; 引用，由外部输入覆盖默认值</q-tooltip>
      </q-btn>
      <q-btn
        flat
        dense
        no-caps
        icon="save"
        label="保存"
        :disable="store.hasValidationErrors.value || validating"
        @click="saveGraph"
      >
        <q-tooltip>校验通过后导出保存；存在校验错误时禁用</q-tooltip>
      </q-btn>
      <q-btn flat dense no-caps icon="auto_fix_high" label="自动布局" @click="handleAutoLayout" />
      <q-btn flat dense no-caps icon="fit_screen" label="适配视图" @click="fitCanvas" />
      <q-btn
        flat
        dense
        no-caps
        color="negative"
        icon="delete_outline"
        label="删除选中"
        :disable="!hasSelection"
        @click="deleteSelection"
      />
      <div v-if="!props.api" class="mock-toggle">
        <q-toggle v-model="mockMode" dense size="sm" color="primary" label="Mock" />
        <q-tooltip>开启后使用浏览器内 Mock 引擎；关闭时请求 /api/rule-engine/validate|simulate</q-tooltip>
      </div>
      <div
        v-if="store.validationResult.value"
        class="validation-summary"
        title="点击查看校验结果"
        @click="issuesDialogOpen = true"
      >
        <q-badge
          v-if="store.validationErrorCount.value === 0"
          color="positive"
          label="校验通过"
        />
        <q-badge v-else color="negative" :label="`错误 ${store.validationErrorCount.value}`" />
        <q-badge
          v-if="store.validationWarningCount.value > 0"
          color="orange"
          :label="`警告 ${store.validationWarningCount.value}`"
        />
      </div>
    </q-toolbar>

    <div class="rule-workspace">
      <NodePalette />
      <div class="rule-canvas-wrap">
        <RuleCanvas ref="canvasRef" />
        <div class="canvas-empty-tip" :class="{ 'is-hidden': nodeCount > 0 }">
          画布为空：从左侧节点库拖拽节点开始，或点击工具栏“导入”加载已有规则 JSON。
        </div>
      </div>
    </div>

    <NodeBasicDrawer />
    <DecisionTableDrawer />
    <ExpressionDrawer />
    <InputDrawer />
    <OutputDrawer />
    <SimulatorDrawer :api="activeApi" />
    <ValidationIssuesDialog v-model="issuesDialogOpen" />
    <ParametersDialog v-model="parametersDialogOpen" />

    <q-dialog v-model="importDialogOpen">
      <q-card class="import-dialog-card">
        <q-card-section class="import-header">
          <div class="import-title">导入规则 JSON</div>
          <q-btn flat round dense icon="close" @click="importDialogOpen = false" />
        </q-card-section>
        <q-separator />
        <q-card-section>
          <div class="import-label">选择 JSON 文件</div>
          <q-file v-model="importFile" dense outlined clearable accept=".json,application/json" label="选择规则文件" />
          <div class="import-or">或粘贴 JSON</div>
          <q-input
            v-model="importText"
            type="textarea"
            outlined
            input-class="import-textarea"
            placeholder='粘贴规则 JSON，例如 {"nodes": [...], "edges": [...]}'
          />
        </q-card-section>
        <q-separator />
        <q-card-actions align="right">
          <q-btn flat label="取消" @click="importDialogOpen = false" />
          <q-btn unelevated color="primary" label="导入" @click="confirmImport" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<style scoped>
.rule-designer {
  display: flex;
  flex-direction: column;
  width: 100%;
  height: 100%;
  min-height: 0;
  background: #f8fafc;
  box-sizing: border-box;
}

.rule-toolbar {
  flex: none;
  flex-wrap: wrap;
  gap: 4px;
  min-height: 46px;
  padding: 2px 8px;
  background: #ffffff;
  border-bottom: 1px solid #e2e8f0;
  color: #1f2937;
}

.mock-toggle {
  display: flex;
  align-items: center;
  padding: 0 4px;
}

.validation-summary {
  display: flex;
  align-items: center;
  gap: 4px;
  padding: 0 4px;
  cursor: pointer;
}

.toolbar-brand {
  display: flex;
  align-items: center;
  gap: 8px;
  color: #1976d2;
  white-space: nowrap;
}

.brand-title {
  font-size: 14px;
  font-weight: 600;
  color: #1f2937;
  white-space: nowrap;
}

.toolbar-stats {
  display: flex;
  gap: 12px;
  font-size: 12px;
  color: #64748b;
  white-space: nowrap;
}

.rule-workspace {
  flex: 1;
  display: flex;
  min-height: 0;
}

.rule-canvas-wrap {
  position: relative;
  flex: 1;
  min-width: 0;
  min-height: 0;
}

.canvas-empty-tip {
  position: absolute;
  top: 50%;
  left: 50%;
  transform: translate(-50%, -50%);
  padding: 10px 16px;
  border-radius: 8px;
  background: rgba(255, 255, 255, 0.92);
  border: 1px dashed #cbd5e1;
  color: #64748b;
  font-size: 12px;
  pointer-events: none;
  transition: opacity 0.2s ease;
}

.canvas-empty-tip.is-hidden {
  opacity: 0;
}

.import-dialog-card {
  width: 620px;
  max-width: 92vw;
}

.import-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
}

.import-title {
  font-size: 15px;
  font-weight: 600;
}

.import-label {
  font-size: 12px;
  font-weight: 600;
  color: #475569;
  margin-bottom: 6px;
}

.import-or {
  margin: 12px 0 6px;
  font-size: 12px;
  color: #94a3b8;
}

:deep(.import-textarea) {
  font-family: 'JetBrains Mono', Consolas, monospace;
  font-size: 12px;
  min-height: 200px;
}
</style>
