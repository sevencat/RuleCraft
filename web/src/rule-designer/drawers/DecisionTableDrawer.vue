<script setup lang="ts">
import { computed, reactive, ref } from 'vue'
import { Notify } from 'quasar'
import DecisionTableGrid from '../components/DecisionTableGrid.vue'
import NodeNameInput from '../components/NodeNameInput.vue'
import { useDesignerStore } from '../store/useDesignerStore'
import { buildExpressionCompletions } from '../expressions/completions'
import type { ExpressionCompletionOption } from '../expressions/completions'
import { getDecisionTableConfig } from '../types/graph'
import type {
  DecisionTableConfig,
  DecisionTableInputColumn,
  DecisionTableOutputColumn,
  DecisionTableRow,
} from '../types/graph'
import { shortId } from '../protocol/ids'

const store = useDesignerStore()

const node = computed(() => {
  const id = store.activeDrawerNodeId.value
  const current = id ? store.nodeById(id) : undefined
  return current && current.type === 'decisionTable' ? current : undefined
})

const open = computed({
  get: () => node.value !== undefined,
  set: (value: boolean) => {
    if (!value) {
      store.closeDrawer()
    }
  },
})

const config = computed<DecisionTableConfig>(() => (node.value ? getDecisionTableConfig(node.value) : {}))
const inputColumns = computed<DecisionTableInputColumn[]>(() => config.value.inputs ?? [])
const outputColumns = computed<DecisionTableOutputColumn[]>(() => config.value.outputs ?? [])
const rows = computed<DecisionTableRow[]>(() => config.value.rows ?? [])

const hitPolicy = computed<'FIRST' | 'COLLECT'>(() => {
  const raw = (config.value.hitPolicy ?? 'FIRST').toString().toUpperCase()
  return raw === 'COLLECT' ? 'COLLECT' : 'FIRST'
})

const trace = computed(() => (node.value ? store.traceByNodeId.value[node.value.id] : undefined))
const simulationError = computed(() => {
  const current = node.value
  const error = store.simulationResult.value?.error
  return current && error && error.nodeId === current.id ? error : null
})
const nodeIssues = computed(() => (node.value ? store.issuesByNodeId.value[node.value.id] ?? [] : []))
const errorCount = computed(() => nodeIssues.value.filter((issue) => issue.severity === 'error').length)
const gridCompletions = computed<ExpressionCompletionOption[]>(() => {
  const current = node.value
  if (!current) {
    return []
  }
  return buildExpressionCompletions({
    nodeId: current.id,
    nodes: store.document.value.nodes,
    edges: store.document.value.edges,
    parameters: store.document.value.parameters ?? [],
  })
})

function applyConfig(next: DecisionTableConfig): void {
  const current = node.value
  if (!current) {
    return
  }
  store.updateNodeConfig(current.id, next as Record<string, unknown>)
}

function setHitPolicy(value: 'FIRST' | 'COLLECT'): void {
  applyConfig({ ...config.value, hitPolicy: value })
}

function uniqueId(prefix: string, existing: (string | undefined)[]): string {
  const used = new Set(existing.filter((id): id is string => typeof id === 'string' && id.length > 0))
  let id = `${prefix}_${shortId(6)}`
  while (used.has(id)) {
    id = `${prefix}_${shortId(6)}`
  }
  return id
}

function uniqueOutputField(): string {
  const used = new Set(outputColumns.value.map((column) => column.field).filter(Boolean))
  let index = outputColumns.value.length + 1
  let field = `field${index}`
  while (used.has(field)) {
    index++
    field = `field${index}`
  }
  return field
}

function addInputColumn(): void {
  const id = uniqueId('col', inputColumns.value.map((column) => column.id))
  const column: DecisionTableInputColumn = {
    id,
    label: `条件 ${inputColumns.value.length + 1}`,
    expr: '',
  }
  const nextRows = rows.value.map((row) => ({
    ...row,
    inputs: { ...(row.inputs ?? {}), [id]: '-' },
  }))
  applyConfig({
    ...config.value,
    inputs: [...inputColumns.value, column],
    rows: nextRows,
  })
}

function addOutputColumn(): void {
  const id = uniqueId('out', outputColumns.value.map((column) => column.id))
  const column: DecisionTableOutputColumn = {
    id,
    label: `输出 ${outputColumns.value.length + 1}`,
    field: uniqueOutputField(),
  }
  const nextRows = rows.value.map((row) => ({
    ...row,
    outputs: { ...(row.outputs ?? {}), [id]: '0m' },
  }))
  applyConfig({
    ...config.value,
    outputs: [...outputColumns.value, column],
    rows: nextRows,
  })
}

function removeInputColumn(index: number): void {
  const column = inputColumns.value[index]
  if (!column) {
    return
  }
  const nextInputs = inputColumns.value.filter((_, i) => i !== index)
  const nextRows = rows.value.map((row) => {
    const inputs = { ...(row.inputs ?? {}) }
    delete inputs[column.id]
    return { ...row, inputs }
  })
  applyConfig({ ...config.value, inputs: nextInputs, rows: nextRows })
}

function removeOutputColumn(index: number): void {
  const column = outputColumns.value[index]
  if (!column) {
    return
  }
  const nextOutputs = outputColumns.value.filter((_, i) => i !== index)
  const nextRows = rows.value.map((row) => {
    const outputs = { ...(row.outputs ?? {}) }
    delete outputs[column.id]
    return { ...row, outputs }
  })
  applyConfig({ ...config.value, outputs: nextOutputs, rows: nextRows })
}

const columnDialogOpen = ref(false)
const columnDialogKind = ref<'input' | 'output'>('input')
const columnDialogIndex = ref(0)
const columnDraft = reactive({
  id: '',
  label: '',
  expr: '',
  field: '',
})

const columnDialogExistingIssues = computed(() =>
  nodeIssues.value.filter((issue) => issue.columnId === columnDraft.id),
)

function openColumnEditor(payload: { kind: 'input' | 'output'; index: number }): void {
  columnDialogKind.value = payload.kind
  columnDialogIndex.value = payload.index
  if (payload.kind === 'input') {
    const column = inputColumns.value[payload.index]
    if (!column) {
      return
    }
    columnDraft.id = column.id
    columnDraft.label = column.label ?? ''
    columnDraft.expr = column.expr ?? ''
    columnDraft.field = ''
  } else {
    const column = outputColumns.value[payload.index]
    if (!column) {
      return
    }
    columnDraft.id = column.id
    columnDraft.label = column.label ?? ''
    columnDraft.expr = ''
    columnDraft.field = column.field ?? ''
  }
  columnDialogOpen.value = true
}

function saveColumn(): void {
  if (columnDialogKind.value === 'input') {
    const index = columnDialogIndex.value
    const column = inputColumns.value[index]
    if (!column) {
      return
    }
    const nextInputs = inputColumns.value.map((item, i) =>
      i === index
        ? { ...item, label: columnDraft.label, expr: columnDraft.expr }
        : item,
    )
    applyConfig({ ...config.value, inputs: nextInputs })
  } else {
    const index = columnDialogIndex.value
    const column = outputColumns.value[index]
    if (!column) {
      return
    }
    const field = columnDraft.field.trim()
    if (!field) {
      Notify.create({ type: 'warning', message: '输出字段名不能为空。' })
      return
    }
    const duplicate = outputColumns.value.some((item, i) => i !== index && item.field === field)
    if (duplicate) {
      Notify.create({ type: 'warning', message: `输出字段名 "${field}" 已被其他输出列使用。` })
      return
    }
    const nextOutputs = outputColumns.value.map((item, i) =>
      i === index ? { ...item, label: columnDraft.label, field } : item,
    )
    applyConfig({ ...config.value, outputs: nextOutputs })
  }
  columnDialogOpen.value = false
}

function deleteColumnFromDialog(): void {
  const index = columnDialogIndex.value
  columnDialogOpen.value = false
  if (columnDialogKind.value === 'input') {
    removeInputColumn(index)
  } else {
    removeOutputColumn(index)
  }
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
    <q-card v-if="node" class="decision-drawer-card">
      <q-card-section class="drawer-header">
        <div class="drawer-heading">
          <q-icon name="table_chart" size="20px" color="primary" />
          <div class="drawer-heading-text">
            <div class="drawer-title">{{ node.name }}</div>
            <div class="drawer-subtitle">决策表 · 节点 id：{{ node.id }}</div>
          </div>
        </div>
        <q-btn flat round dense icon="close" @click="store.closeDrawer()" />
      </q-card-section>

      <q-separator />

      <q-card-section class="drawer-controls">
        <div class="control-row">
          <span class="control-label">节点名称</span>
          <NodeNameInput :node-id="node.id" class="name-input" />
        </div>
        <div class="control-row">
          <span class="control-label">命中策略</span>
          <q-btn-toggle
            :model-value="hitPolicy"
            dense
            unelevated
            toggle-color="primary"
            :options="[
              { label: 'FIRST（首行命中）', value: 'FIRST' },
              { label: 'COLLECT（累积命中）', value: 'COLLECT' },
            ]"
            @update:model-value="(value: string | number | null) => setHitPolicy(value === 'COLLECT' ? 'COLLECT' : 'FIRST')"
          />
          <q-space />
          <q-btn dense outline color="primary" icon="add" label="添加输入列" @click="addInputColumn" />
          <q-btn dense outline color="primary" icon="add" label="添加输出列" @click="addOutputColumn" />
        </div>
        <div class="control-row is-wrap">
          <q-badge color="blue-grey" outline :label="`输入列 ${inputColumns.length}`" />
          <q-badge color="green" outline :label="`输出列 ${outputColumns.length}`" />
          <q-badge color="teal" outline :label="`规则行 ${rows.length}`" />
          <q-badge v-if="errorCount > 0" color="negative" :label="`校验错误 ${errorCount}`" />
          <q-badge
            v-if="trace"
            :color="trace.success ? 'positive' : 'negative'"
            :label="trace.success ? `仿真耗时 ${trace.elapsedMs.toFixed(2)} ms` : '仿真执行失败'"
          />
        </div>
      </q-card-section>

      <q-separator />

      <q-card-section class="drawer-body">
        <div v-if="simulationError" class="runtime-error-banner">
          <q-icon name="error_outline" size="16px" />
          <span>
            [{{ simulationError.code }}] {{ simulationError.message }}
            <template v-if="simulationError.rowId || simulationError.columnId">
              （行 {{ simulationError.rowId || '-' }} / 列 {{ simulationError.columnId || '-' }}）
            </template>
          </span>
        </div>
        <DecisionTableGrid
          :config="config"
          :issues="nodeIssues"
          :hit-row-index="trace?.hitRowIndex ?? null"
          :hit-row-ids="trace?.hitRowIds ?? []"
          :completions="gridCompletions"
          :error-row-id="simulationError?.rowId ?? null"
          :error-column-id="simulationError?.columnId ?? null"
          @change="applyConfig"
          @edit-column="openColumnEditor"
        />

        <div v-if="nodeIssues.length > 0" class="issue-list">
          <div class="issue-list-title">校验问题（{{ nodeIssues.length }}）</div>
          <div
            v-for="(issue, index) in nodeIssues"
            :key="`${issue.code}-${index}`"
            class="issue-line"
            :class="issue.severity === 'error' ? 'is-error' : 'is-warning'"
          >
            <span class="issue-code">{{ issue.code }}</span>
            <span class="issue-message">{{ issue.message }}</span>
            <span v-if="issue.rowId || issue.columnId" class="issue-loc">
              {{ issue.rowId || '?' }} / {{ issue.columnId || '?' }}
            </span>
          </div>
        </div>
      </q-card-section>

      <q-separator />

      <q-card-actions align="right" class="drawer-actions">
        <q-btn flat color="primary" label="关闭" @click="store.closeDrawer()" />
      </q-card-actions>
    </q-card>
  </q-dialog>

  <q-dialog v-model="columnDialogOpen">
    <q-card class="column-dialog-card">
      <q-card-section class="column-dialog-header">
        <div class="column-dialog-title">
          {{ columnDialogKind === 'input' ? '编辑输入列' : '编辑输出列' }}
        </div>
        <q-btn flat round dense icon="close" @click="columnDialogOpen = false" />
      </q-card-section>
      <q-separator />
      <q-card-section class="column-dialog-body">
        <div class="field-label">列 id</div>
        <div class="field-readonly">{{ columnDraft.id }}</div>

        <div class="field-label">显示名称（label）</div>
        <q-input v-model="columnDraft.label" dense outlined placeholder="如：计费重" />

        <template v-if="columnDialogKind === 'input'">
          <div class="field-label">左值表达式（expr）</div>
          <q-input
            v-model="columnDraft.expr"
            dense
            outlined
            placeholder="如：input.weight（留空则单元格只能写整表达式）"
          />
          <div class="field-tip">
            单元格以 ==、!=、&gt;、&gt;=、&lt;、&lt;= 开头时与 expr 比较；填 "-" 或留空表示通配。
          </div>
        </template>

        <template v-else>
          <div class="field-label">输出字段名（field）</div>
          <q-input v-model="columnDraft.field" dense outlined placeholder="如：fee" />
          <div class="field-tip">输出字段名在节点内必须唯一，下游用 nodeId.field 引用。</div>
        </template>

        <div v-if="columnDialogExistingIssues.length > 0" class="column-dialog-issues">
          <div
            v-for="(issue, index) in columnDialogExistingIssues"
            :key="`${issue.code}-${index}`"
            class="column-dialog-issue"
            :class="issue.severity === 'error' ? 'is-error' : 'is-warning'"
          >
            [{{ issue.code }}] {{ issue.message }}
          </div>
        </div>
      </q-card-section>
      <q-separator />
      <q-card-actions align="right" class="column-dialog-actions">
        <q-btn
          flat
          color="negative"
          icon="delete_outline"
          label="删除列"
          @click="deleteColumnFromDialog"
        />
        <q-space />
        <q-btn flat label="取消" @click="columnDialogOpen = false" />
        <q-btn unelevated color="primary" label="保存" @click="saveColumn" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<style scoped>
.decision-drawer-card {
  width: 920px;
  max-width: 96vw;
  display: flex;
  flex-direction: column;
}

.drawer-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
}

.drawer-heading {
  display: flex;
  align-items: center;
  gap: 10px;
  min-width: 0;
}

.drawer-heading-text {
  min-width: 0;
}

.drawer-title {
  font-size: 14px;
  font-weight: 600;
  color: #1f2937;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.drawer-subtitle {
  margin-top: 2px;
  font-size: 11px;
  color: #94a3b8;
}

.drawer-controls {
  padding: 10px 16px;
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.control-row {
  display: flex;
  align-items: center;
  gap: 8px;
}

.control-row.is-wrap {
  flex-wrap: wrap;
  gap: 6px;
}

.control-label {
  font-size: 12px;
  font-weight: 600;
  color: #475569;
  white-space: nowrap;
}

.name-input {
  width: 320px;
  max-width: 100%;
}

.drawer-body {
  flex: 1;
  min-height: 0;
  overflow: auto;
  padding: 12px 16px;
}

.runtime-error-banner {
  display: flex;
  align-items: flex-start;
  gap: 6px;
  margin-bottom: 8px;
  padding: 6px 8px;
  border-radius: 6px;
  border: 1px solid rgba(198, 40, 40, 0.35);
  background: #fff5f5;
  color: #b71c1c;
  font-size: 12px;
  line-height: 1.5;
  word-break: break-word;
}

.issue-list {
  margin-top: 12px;
  border-radius: 6px;
  background: #f8fafc;
  border: 1px solid #e2e8f0;
  padding: 8px 10px;
}

.issue-list-title {
  font-size: 12px;
  font-weight: 600;
  color: #475569;
  margin-bottom: 4px;
}

.issue-line {
  display: flex;
  flex-wrap: wrap;
  align-items: baseline;
  gap: 6px;
  font-size: 11px;
  line-height: 1.6;
}

.issue-line.is-error {
  color: #c62828;
}

.issue-line.is-warning {
  color: #b45309;
}

.issue-code {
  font-family: 'JetBrains Mono', Consolas, monospace;
  font-weight: 600;
}

.issue-loc {
  color: #64748b;
}

.drawer-actions {
  padding: 8px 16px;
}

.column-dialog-card {
  width: 520px;
  max-width: 92vw;
}

.column-dialog-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
}

.column-dialog-title {
  font-size: 14px;
  font-weight: 600;
}

.column-dialog-body {
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.field-label {
  margin: 6px 0 4px;
  font-size: 12px;
  font-weight: 600;
  color: #475569;
}

.field-readonly {
  padding: 6px 8px;
  border-radius: 4px;
  background: #f1f5f9;
  color: #475569;
  font-family: 'JetBrains Mono', Consolas, monospace;
  font-size: 12px;
}

.field-tip {
  margin-top: 4px;
  font-size: 11px;
  color: #94a3b8;
  line-height: 1.5;
}

.column-dialog-issues {
  margin-top: 10px;
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.column-dialog-issue {
  font-size: 11px;
  line-height: 1.5;
  padding: 4px 6px;
  border-radius: 4px;
}

.column-dialog-issue.is-error {
  background: #ffebee;
  color: #c62828;
}

.column-dialog-issue.is-warning {
  background: #fff8e1;
  color: #b45309;
}

.column-dialog-actions {
  padding: 8px 16px;
}
</style>
