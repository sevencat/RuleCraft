<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue'
import { Notify } from 'quasar'
import { useDesignerStore } from '../store/useDesignerStore'
import { getInputNode, getNodeInputFields } from '../protocol/fields'
import type { RuleEngineApi } from '../api/ruleEngine'
import type { InputFieldSchema, NodeTrace, RuleParameter } from '../types/graph'

const props = defineProps<{
  api: RuleEngineApi
}>()

const store = useDesignerStore()

const open = computed({
  get: () => store.simulatorOpen.value,
  set: (value: boolean) => {
    if (value) {
      store.openSimulator()
    } else {
      store.closeSimulator()
    }
  },
})

const inputNode = computed(() => getInputNode(store.document.value.nodes))
const schema = computed<InputFieldSchema[]>(() => {
  const node = inputNode.value
  return node ? getNodeInputFields(node) : []
})
const paramSchema = computed<RuleParameter[]>(() =>
  Array.isArray(store.document.value.parameters) ? store.document.value.parameters : [],
)

function buildDefaultParams(): Record<string, unknown> {
  const result: Record<string, unknown> = {}
  for (const parameter of paramSchema.value) {
    if (parameter && typeof parameter.key === 'string' && parameter.key) {
      result[parameter.key] = Object.prototype.hasOwnProperty.call(parameter, 'defaultValue')
        ? parameter.defaultValue
        : null
    }
  }
  return result
}

function initParamsText(): void {
  if (paramSchema.value.length === 0) {
    store.setSimulationParams('{}')
    return
  }
  const current = (store.simulationParams.value ?? '').trim()
  if (current === '' || current === '{}') {
    store.setSimulationParams(JSON.stringify(buildDefaultParams(), null, 2))
  }
}

function parseParamsText(text: string): Record<string, unknown> {
  const trimmed = (text ?? '').trim()
  if (!trimmed) {
    return {}
  }
  const parsed: unknown = JSON.parse(trimmed)
  if (!isRecord(parsed)) {
    throw new Error('规则参数必须是 JSON 对象。')
  }
  return parsed
}

const mode = ref<'form' | 'json'>('form')
const formValues = reactive<Record<string, unknown>>({})
const preserved = ref<Record<string, unknown>>({})
const running = ref(false)
const requestError = ref<string | null>(null)

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function defaultValue(field: InputFieldSchema): unknown {
  switch (field.type) {
    case 'boolean':
      return false
    case 'number':
      return 0
    case 'string[]':
      return []
    default:
      return ''
  }
}

function applyParsedInput(parsed: Record<string, unknown>): void {
  for (const key of Object.keys(formValues)) {
    delete formValues[key]
  }
  const extra: Record<string, unknown> = {}
  const schemaKeys = new Set(schema.value.map((field) => field.key))
  for (const field of schema.value) {
    if (!field.key) {
      continue
    }
    formValues[field.key] = Object.prototype.hasOwnProperty.call(parsed, field.key)
      ? parsed[field.key]
      : defaultValue(field)
  }
  for (const [key, value] of Object.entries(parsed)) {
    if (!schemaKeys.has(key)) {
      extra[key] = value
    }
  }
  preserved.value = extra
}

function parseInputText(text: string): Record<string, unknown> {
  const trimmed = (text ?? '').trim()
  if (!trimmed) {
    return {}
  }
  const parsed: unknown = JSON.parse(trimmed)
  if (!isRecord(parsed)) {
    throw new Error('输入必须是 JSON 对象。')
  }
  return parsed
}

function initForm(): void {
  let parsed: Record<string, unknown> = {}
  try {
    parsed = parseInputText(store.simulationInput.value)
  } catch {
    parsed = {}
  }
  applyParsedInput(parsed)
  requestError.value = null
}

function buildInput(): Record<string, unknown> {
  const result: Record<string, unknown> = { ...preserved.value }
  for (const field of schema.value) {
    if (!field.key) {
      continue
    }
    result[field.key] = formValues[field.key]
  }
  return result
}

function setArrayDraft(key: string, raw: string | number | null): void {
  const parts = String(raw ?? '')
    .split(',')
    .map((part) => part.trim())
    .filter((part) => part.length > 0)
  formValues[key] = parts
}

function arrayDraft(key: string): string {
  const value = formValues[key]
  return Array.isArray(value) ? value.map((item) => String(item)).join(', ') : ''
}

function numberValue(key: string): number {
  const value = formValues[key]
  return typeof value === 'number' && Number.isFinite(value) ? value : Number(value ?? 0) || 0
}

function stringValue(key: string): string {
  const value = formValues[key]
  return value === null || value === undefined ? '' : String(value)
}

watch(
  open,
  (isOpen) => {
    if (isOpen) {
      mode.value = 'form'
      initForm()
      initParamsText()
    }
  },
  { immediate: true },
)

watch(
  formValues,
  () => {
    if (mode.value !== 'form' || !store.simulatorOpen.value) {
      return
    }
    store.setSimulationInput(JSON.stringify(buildInput(), null, 2))
  },
  { deep: true },
)

function switchMode(next: 'form' | 'json'): void {
  if (next === mode.value) {
    return
  }
  if (next === 'form') {
    try {
      const parsed = parseInputText(store.simulationInput.value)
      applyParsedInput(parsed)
      mode.value = 'form'
    } catch (error) {
      Notify.create({
        type: 'warning',
        message: error instanceof Error ? error.message : 'JSON 解析失败，请先修正输入 JSON。',
      })
    }
  } else {
    store.setSimulationInput(JSON.stringify(buildInput(), null, 2))
    mode.value = 'json'
  }
}

const result = computed(() => store.simulationResult.value)
const simulationError = computed(() => result.value?.error ?? null)
const traceList = computed<NodeTrace[]>(() =>
  [...(result.value?.trace ?? [])].sort((a, b) => a.order - b.order),
)
const prettyOutput = computed(() => {
  if (!result.value) {
    return ''
  }
  try {
    return JSON.stringify(result.value.output ?? null, null, 2)
  } catch {
    return String(result.value.output)
  }
})

function traceHitText(trace: NodeTrace): string {
  if (trace.hitRowIndex !== null && trace.hitRowIndex !== undefined) {
    const id = trace.hitRowIds && trace.hitRowIds.length > 0 ? trace.hitRowIds[0] : ''
    return id ? `命中行 #${trace.hitRowIndex + 1}（${id}）` : `命中行 #${trace.hitRowIndex + 1}`
  }
  if (trace.hitRowIds && trace.hitRowIds.length > 0) {
    return `命中行：${trace.hitRowIds.join(', ')}`
  }
  return ''
}

function prettyTraceOutput(trace: NodeTrace): string {
  try {
    return JSON.stringify(trace.output ?? null, null, 2)
  } catch {
    return String(trace.output)
  }
}

async function runSimulation(): Promise<void> {
  requestError.value = null
  let input: Record<string, unknown>
  if (mode.value === 'json') {
    try {
      input = parseInputText(store.simulationInput.value)
    } catch (error) {
      requestError.value = error instanceof Error ? error.message : '输入 JSON 解析失败。'
      Notify.create({ type: 'warning', message: requestError.value })
      return
    }
  } else {
    input = buildInput()
    store.setSimulationInput(JSON.stringify(input, null, 2))
  }

  let params: Record<string, unknown>
  try {
    params = paramSchema.value.length > 0 ? parseParamsText(store.simulationParams.value) : {}
  } catch (error) {
    requestError.value = error instanceof Error ? error.message : '规则参数 JSON 解析失败。'
    Notify.create({ type: 'warning', message: requestError.value })
    return
  }

  running.value = true
  try {
    const simulation = await props.api.simulate(store.document.value, input, params)
    store.setSimulationResult(simulation)
    if (simulation.success) {
      Notify.create({
        type: 'positive',
        message: `仿真完成：${(simulation.elapsedMs ?? 0).toFixed(2)} ms`,
      })
    } else {
      Notify.create({
        type: 'warning',
        message: `仿真失败：${simulation.error?.message ?? '未知错误'}`,
      })
    }
  } catch (error) {
    requestError.value = error instanceof Error ? error.message : String(error)
    store.setSimulationResult(null)
    Notify.create({ type: 'negative', message: requestError.value, timeout: 5000 })
  } finally {
    running.value = false
  }
}

function locateNode(nodeId?: string | null): void {
  if (!nodeId) {
    return
  }
  store.closeSimulator()
  store.openDrawer(nodeId)
}

function clearResult(): void {
  store.clearSimulation()
  requestError.value = null
}

function traceIcon(trace: NodeTrace): string {
  return trace.success ? 'check_circle' : 'error'
}

function traceColor(trace: NodeTrace): string {
  return trace.success ? 'positive' : 'negative'
}
</script>

<template>
  <q-dialog
    v-model="open"
    position="right"
    full-height
    transition-show="slide-left"
    transition-hide="slide-right"
  >
    <q-card class="simulator-card">
      <q-card-section class="simulator-header">
        <div class="simulator-heading">
          <q-icon name="play_circle_outline" size="22px" color="primary" />
          <div>
            <div class="simulator-title">仿真调试</div>
            <div class="simulator-subtitle">输入测试数据执行规则图，查看输出与节点轨迹</div>
          </div>
        </div>
        <q-btn flat round dense icon="close" @click="store.closeSimulator()" />
      </q-card-section>

      <q-separator />

      <q-card-section class="simulator-input-section">
        <div class="section-bar">
          <span class="section-label">测试输入</span>
          <q-btn-toggle
            :model-value="mode"
            dense
            unelevated
            toggle-color="primary"
            :options="[
              { label: '表单', value: 'form' },
              { label: 'JSON', value: 'json' },
            ]"
            @update:model-value="(value: string | number | null) => switchMode(value === 'json' ? 'json' : 'form')"
          />
          <q-space />
          <q-btn dense unelevated color="primary" icon="play_arrow" label="运行" :loading="running" @click="runSimulation" />
        </div>

        <div v-if="mode === 'form'" class="form-grid">
          <div v-if="schema.length === 0" class="empty-hint">
            输入节点未声明 inputSchema。请在输入节点抽屉中添加字段，或切换到“JSON”直接粘贴输入对象。
          </div>
          <template v-else>
            <div v-for="field in schema" :key="field.key" class="form-row">
              <div class="form-label">
                <span class="form-key">{{ field.key }}</span>
                <span v-if="field.label" class="form-caption">{{ field.label }}</span>
                <span v-if="field.type" class="form-type">{{ field.type }}</span>
              </div>
              <div class="form-control">
                <q-toggle
                  v-if="field.type === 'boolean'"
                  :model-value="Boolean(formValues[field.key])"
                  color="primary"
                  @update:model-value="(value: boolean) => (formValues[field.key] = value)"
                />
                <q-input
                  v-else-if="field.type === 'number'"
                  :model-value="numberValue(field.key)"
                  type="number"
                  dense
                  outlined
                  @update:model-value="(value: string | number | null) => (formValues[field.key] = value === null || value === '' ? 0 : Number(value))"
                />
                <q-input
                  v-else-if="field.type === 'string[]'"
                  :model-value="arrayDraft(field.key)"
                  dense
                  outlined
                  placeholder="多个值用逗号分隔，如 SKU_VIP, SKU_COLD"
                  @update:model-value="(value: string | number | null) => setArrayDraft(field.key, value)"
                />
                <q-input
                  v-else
                  :model-value="stringValue(field.key)"
                  dense
                  outlined
                  @update:model-value="(value: string | number | null) => (formValues[field.key] = String(value ?? ''))"
                />
              </div>
            </div>
          </template>
        </div>

        <div v-else class="json-editor">
          <q-input
            :model-value="store.simulationInput.value"
            type="textarea"
            outlined
            input-class="json-textarea"
            placeholder='{"isPromo": true, "carrier": "YTO", "skus": ["SKU_VIP"], "weight": 3.5, "province": "浙江"}'
            @update:model-value="(value: string | number | null) => store.setSimulationInput(String(value ?? ''))"
          />
        </div>

        <div v-if="paramSchema.length > 0" class="params-editor">
          <div class="params-head">
            <span class="section-label">规则参数（params）</span>
            <span class="params-hint">留空或省略的键使用规则声明的默认值</span>
          </div>
          <q-input
            :model-value="store.simulationParams.value"
            type="textarea"
            outlined
            input-class="json-textarea params-textarea"
            placeholder='{"tierSpec": "0-1:3.0, 1-5:1.5, 5-9999:1.0", "minFee": 6}'
            @update:model-value="(value: string | number | null) => store.setSimulationParams(String(value ?? ''))"
          />
        </div>

        <div v-if="requestError" class="request-error">
          <q-icon name="error_outline" size="16px" />
          <span>{{ requestError }}</span>
        </div>
      </q-card-section>

      <q-separator />

      <q-card-section class="simulator-result-section">
        <div class="section-bar">
          <span class="section-label">执行结果</span>
          <q-space />
          <q-btn v-if="result" flat dense no-caps size="sm" icon="clear_all" label="清空结果" @click="clearResult" />
        </div>

        <div v-if="!result" class="empty-hint">点击“运行”执行仿真。</div>

        <template v-else>
          <div class="result-summary">
            <q-badge :color="result.success ? 'positive' : 'negative'">
              {{ result.success ? '执行成功' : '执行失败' }}
            </q-badge>
            <q-badge color="blue-grey" outline :label="`耗时 ${(result.elapsedMs ?? 0).toFixed(2)} ms`" />
            <q-badge color="blue-grey" outline :label="`执行节点 ${traceList.length}`" />
            <q-badge v-if="!result.success && simulationError && simulationError.code === 'VALIDATION_FAILED'" color="orange" outline label="校验未通过" />
          </div>

          <div v-if="simulationError" class="error-box">
            <div class="error-head">
              <q-icon name="report_problem" size="18px" />
              <span class="error-code">{{ simulationError.code }}</span>
              <q-space />
              <q-btn
                v-if="simulationError.nodeId"
                flat
                dense
                no-caps
                size="sm"
                color="primary"
                icon="my_location"
                label="定位节点"
                @click="locateNode(simulationError.nodeId)"
              />
            </div>
            <div class="error-message">{{ simulationError.message }}</div>
            <div class="error-locations">
              <span v-if="simulationError.nodeId" class="loc-chip">nodeId: {{ simulationError.nodeId }}</span>
              <span v-if="simulationError.rowId" class="loc-chip">rowId: {{ simulationError.rowId }}</span>
              <span v-if="simulationError.columnId" class="loc-chip">columnId: {{ simulationError.columnId }}</span>
              <span v-if="simulationError.assignment" class="loc-chip">assignment: {{ simulationError.assignment }}</span>
              <span v-if="simulationError.paramKey" class="loc-chip">paramKey: {{ simulationError.paramKey }}</span>
            </div>
          </div>

          <div class="output-block">
            <div class="block-title">输出（output）</div>
            <pre class="json-pre">{{ prettyOutput }}</pre>
          </div>

          <div class="trace-block">
            <div class="block-title">节点轨迹（trace）</div>
            <div v-if="traceList.length === 0" class="empty-hint">没有可展示的执行节点。</div>
            <div
              v-for="trace in traceList"
              :key="`${trace.nodeId}-${trace.order}`"
              class="trace-item"
              :class="trace.success ? 'is-ok' : 'is-fail'"
            >
              <div class="trace-head">
                <q-icon :name="traceIcon(trace)" :color="traceColor(trace)" size="18px" />
                <div class="trace-name">
                  <span class="trace-node-name">{{ trace.name || trace.nodeId }}</span>
                  <span class="trace-node-id">{{ trace.nodeId }}</span>
                </div>
                <q-badge v-if="traceHitText(trace)" color="teal" outline :label="traceHitText(trace)" />
                <q-badge color="blue-grey" outline :label="`${trace.elapsedMs.toFixed(2)} ms`" />
                <q-btn
                  flat
                  round
                  dense
                  size="sm"
                  icon="my_location"
                  title="打开节点"
                  @click="locateNode(trace.nodeId)"
                />
              </div>
              <div v-if="trace.error" class="trace-error">{{ trace.error }}</div>
              <details class="trace-output">
                <summary>输出快照</summary>
                <pre class="json-pre">{{ prettyTraceOutput(trace) }}</pre>
              </details>
            </div>
          </div>
        </template>
      </q-card-section>
    </q-card>
  </q-dialog>
</template>

<style scoped>
.simulator-card {
  width: 620px;
  max-width: 96vw;
  display: flex;
  flex-direction: column;
}

.simulator-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
}

.simulator-heading {
  display: flex;
  align-items: center;
  gap: 10px;
  min-width: 0;
}

.simulator-title {
  font-size: 14px;
  font-weight: 600;
  color: #1f2937;
}

.simulator-subtitle {
  margin-top: 2px;
  font-size: 11px;
  color: #94a3b8;
}

.simulator-input-section,
.simulator-result-section {
  padding: 10px 16px;
  display: flex;
  flex-direction: column;
  gap: 10px;
}

.simulator-input-section {
  flex: none;
  max-height: 45vh;
  overflow: auto;
}

.simulator-result-section {
  flex: 1;
  min-height: 0;
  overflow: auto;
}

.section-bar {
  display: flex;
  align-items: center;
  gap: 8px;
}

.section-label {
  font-size: 12px;
  font-weight: 600;
  color: #475569;
  white-space: nowrap;
}

.form-grid {
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.form-row {
  display: flex;
  align-items: center;
  gap: 8px;
}

.form-label {
  width: 170px;
  flex: none;
  display: flex;
  flex-wrap: wrap;
  align-items: baseline;
  gap: 4px;
  min-width: 0;
}

.form-key {
  font-family: 'JetBrains Mono', Consolas, monospace;
  font-size: 12px;
  color: #0369a1;
  font-weight: 600;
  word-break: break-all;
}

.form-caption {
  font-size: 11px;
  color: #94a3b8;
}

.form-type {
  font-size: 10px;
  color: #64748b;
  background: #f1f5f9;
  border-radius: 3px;
  padding: 0 4px;
}

.form-control {
  flex: 1;
  min-width: 0;
}

.json-editor :deep(.json-textarea) {
  font-family: 'JetBrains Mono', Consolas, monospace;
  font-size: 12px;
  min-height: 160px;
}

.request-error {
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 6px 8px;
  border-radius: 6px;
  background: #ffebee;
  color: #c62828;
  font-size: 12px;
}

.params-editor {
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.params-head {
  display: flex;
  align-items: baseline;
  gap: 8px;
}

.params-hint {
  font-size: 11px;
  color: #94a3b8;
}

.params-editor :deep(.params-textarea) {
  min-height: 72px;
}

.empty-hint {
  font-size: 12px;
  color: #94a3b8;
  line-height: 1.6;
}

.result-summary {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
}

.error-box {
  display: flex;
  flex-direction: column;
  gap: 4px;
  padding: 8px 10px;
  border-radius: 6px;
  border: 1px solid rgba(198, 40, 40, 0.35);
  background: #fff5f5;
  color: #b71c1c;
  font-size: 12px;
}

.error-head {
  display: flex;
  align-items: center;
  gap: 6px;
}

.error-code {
  font-family: 'JetBrains Mono', Consolas, monospace;
  font-weight: 700;
}

.error-message {
  line-height: 1.5;
  word-break: break-word;
}

.error-locations {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
  margin-top: 2px;
}

.loc-chip {
  padding: 1px 6px;
  border-radius: 3px;
  background: #ffebee;
  border: 1px solid rgba(198, 40, 40, 0.25);
  font-family: 'JetBrains Mono', Consolas, monospace;
  font-size: 11px;
  color: #b71c1c;
}

.block-title {
  font-size: 12px;
  font-weight: 600;
  color: #475569;
  margin-bottom: 4px;
}

.output-block,
.trace-block {
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.json-pre {
  margin: 0;
  padding: 8px 10px;
  border-radius: 6px;
  background: #0f172a;
  color: #e2e8f0;
  font-family: 'JetBrains Mono', Consolas, monospace;
  font-size: 11px;
  line-height: 1.5;
  overflow: auto;
  max-height: 220px;
  white-space: pre-wrap;
  word-break: break-word;
}

.trace-item {
  border: 1px solid #e2e8f0;
  border-left: 3px solid #2e7d32;
  border-radius: 6px;
  background: #f8fafc;
  padding: 6px 8px;
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.trace-item.is-fail {
  border-left-color: #c62828;
  background: #fff7f7;
}

.trace-head {
  display: flex;
  align-items: center;
  gap: 6px;
}

.trace-name {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  line-height: 1.3;
}

.trace-node-name {
  font-size: 12px;
  font-weight: 600;
  color: #1f2937;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.trace-node-id {
  font-size: 10px;
  color: #94a3b8;
  font-family: 'JetBrains Mono', Consolas, monospace;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.trace-error {
  font-size: 11px;
  color: #c62828;
  line-height: 1.5;
}

.trace-output summary {
  cursor: pointer;
  font-size: 11px;
  color: #64748b;
  user-select: none;
}

.trace-output .json-pre {
  margin-top: 4px;
  max-height: 160px;
}
</style>
