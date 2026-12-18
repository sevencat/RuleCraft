<script setup lang="ts">
import { computed, ref } from 'vue'
import CodeExpressionInput from '../components/CodeExpressionInput.vue'
import NodeNameInput from '../components/NodeNameInput.vue'
import { useDesignerStore } from '../store/useDesignerStore'
import { buildExpressionCompletions, type ExpressionCompletionOption } from '../expressions/completions'
import { getExpressionConfig } from '../types/graph'
import type { AssignmentConfig, ExpressionNodeConfig } from '../types/graph'

const RESERVED_NAMES = new Set(['input', 'fn', 'Math'])

const store = useDesignerStore()

const node = computed(() => {
  const id = store.activeDrawerNodeId.value
  const current = id ? store.nodeById(id) : undefined
  return current && current.type === 'expressionNode' ? current : undefined
})

const open = computed({
  get: () => node.value !== undefined,
  set: (value: boolean) => {
    if (!value) {
      store.closeDrawer()
    }
  },
})

const config = computed<ExpressionNodeConfig>(() => (node.value ? getExpressionConfig(node.value) : {}))
const assignments = computed<AssignmentConfig[]>(() => config.value.assignments ?? [])
const trace = computed(() => (node.value ? store.traceByNodeId.value[node.value.id] : undefined))
const nodeIssues = computed(() => (node.value ? store.issuesByNodeId.value[node.value.id] ?? [] : []))
const simulationError = computed(() => {
  const current = node.value
  const error = store.simulationResult.value?.error
  return current && error && error.nodeId === current.id ? error : null
})
const errorCount = computed(() => nodeIssues.value.filter((issue) => issue.severity === 'error').length)

function applyAssignments(next: AssignmentConfig[]): void {
  const current = node.value
  if (!current) {
    return
  }
  store.updateNodeConfig(current.id, { ...config.value, assignments: next } as Record<string, unknown>)
}

function targetError(index: number, value: string | undefined): string | null {
  const field = (value ?? '').trim()
  if (!field) {
    return 'targetField 不能为空'
  }
  if (RESERVED_NAMES.has(field)) {
    return `"${field}" 是保留名`
  }
  if (store.document.value.nodes.some((item) => item.id === field)) {
    return '与节点 id 冲突'
  }
  if (assignments.value.some((item, i) => i !== index && item.targetField === field)) {
    return 'targetField 重复'
  }
  return null
}

function assignmentIssues(index: number) {
  const a = assignments.value[index]
  if (!a) {
    return []
  }
  return nodeIssues.value.filter((issue) => issue.assignment === a.targetField)
}

function updateTargetField(index: number, value: string | number | null): void {
  const next = assignments.value.map((item, i) =>
    i === index ? { ...item, targetField: String(value ?? '') } : item,
  )
  applyAssignments(next)
}

function updateExpression(index: number, value: string): void {
  const next = assignments.value.map((item, i) =>
    i === index ? { ...item, expression: value } : item,
  )
  applyAssignments(next)
}

function uniqueTargetField(): string {
  const used = new Set(assignments.value.map((item) => item.targetField))
  let index = assignments.value.length + 1
  let field = `field${index}`
  while (used.has(field) || RESERVED_NAMES.has(field) || store.document.value.nodes.some((n) => n.id === field)) {
    index++
    field = `field${index}`
  }
  return field
}

function addAssignment(): void {
  applyAssignments([...assignments.value, { targetField: uniqueTargetField(), expression: '0m' }])
}

function duplicateAssignment(index: number): void {
  const source = assignments.value[index]
  if (!source) {
    return
  }
  const clone: AssignmentConfig = { ...source, targetField: uniqueTargetField() }
  const next = [...assignments.value]
  next.splice(index + 1, 0, clone)
  applyAssignments(next)
}

function deleteAssignment(index: number): void {
  applyAssignments(assignments.value.filter((_, i) => i !== index))
}

function moveAssignment(index: number, offset: number): void {
  const target = index + offset
  if (target < 0 || target >= assignments.value.length) {
    return
  }
  const next = [...assignments.value]
  const [moved] = next.splice(index, 1)
  if (!moved) {
    return
  }
  next.splice(target, 0, moved)
  applyAssignments(next)
}

const draggingIndex = ref<number | null>(null)
const dragOverIndex = ref<number | null>(null)

function onHandleDragStart(event: DragEvent, index: number): void {
  draggingIndex.value = index
  if (event.dataTransfer) {
    event.dataTransfer.effectAllowed = 'move'
    event.dataTransfer.setData('text/plain', String(index))
  }
}

function onHandleDragOver(event: DragEvent, index: number): void {
  if (draggingIndex.value === null) {
    return
  }
  event.preventDefault()
  if (event.dataTransfer) {
    event.dataTransfer.dropEffect = 'move'
  }
  dragOverIndex.value = index
}

function onHandleDrop(event: DragEvent, targetIndex: number): void {
  event.preventDefault()
  const fromIndex = draggingIndex.value
  resetDragState()
  if (fromIndex === null || fromIndex === targetIndex) {
    return
  }
  const next = [...assignments.value]
  const [moved] = next.splice(fromIndex, 1)
  if (!moved) {
    return
  }
  const insertIndex = Math.min(Math.max(targetIndex, 0), next.length)
  next.splice(insertIndex, 0, moved)
  applyAssignments(next)
}

function resetDragState(): void {
  draggingIndex.value = null
  dragOverIndex.value = null
}

function completionsFor(index: number): ExpressionCompletionOption[] {
  const current = node.value
  if (!current) {
    return []
  }
  const locals = assignments.value
    .slice(0, index)
    .map((item) => item.targetField.trim())
    .filter((name) => name.length > 0)
  return buildExpressionCompletions({
    nodeId: current.id,
    nodes: store.document.value.nodes,
    edges: store.document.value.edges,
    locals,
    parameters: store.document.value.parameters ?? [],
  })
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
    <q-card v-if="node" class="expression-drawer-card">
      <q-card-section class="drawer-header">
        <div class="drawer-heading">
          <q-icon name="functions" size="20px" style="color: #ed6c02" />
          <div class="drawer-heading-text">
            <div class="drawer-title">{{ node.name }}</div>
            <div class="drawer-subtitle">表达式节点 · 节点 id：{{ node.id }}</div>
          </div>
        </div>
        <q-btn flat round dense icon="close" @click="store.closeDrawer()" />
      </q-card-section>

      <q-separator />

      <q-card-section class="drawer-controls">
        <div class="control-row">
          <span class="control-label">节点名称</span>
          <NodeNameInput :node-id="node.id" class="name-input" />
          <q-space />
          <q-btn dense unelevated color="primary" icon="add" label="添加赋值" @click="addAssignment" />
        </div>
        <div class="control-row is-wrap">
          <q-badge color="blue-grey" outline :label="`赋值 ${assignments.length}`" />
          <q-badge v-if="errorCount > 0" color="negative" :label="`校验错误 ${errorCount}`" />
          <q-badge
            v-if="trace"
            :color="trace.success ? 'positive' : 'negative'"
            :label="trace.success ? `仿真耗时 ${trace.elapsedMs.toFixed(2)} ms` : '仿真执行失败'"
          />
        </div>
        <div class="control-tip">按顺序执行；后面的赋值可直接引用前面已赋值的 targetField（无需节点前缀）。</div>
      </q-card-section>

      <q-separator />

      <q-card-section class="drawer-body">
        <div v-if="simulationError" class="runtime-error-banner">
          <q-icon name="error_outline" size="16px" />
          <span>
            [{{ simulationError.code }}] {{ simulationError.message }}
            <template v-if="simulationError.assignment">（赋值 {{ simulationError.assignment }}）</template>
          </span>
        </div>
        <div v-if="assignments.length === 0" class="empty-hint">暂无赋值，点击右上角“添加赋值”。</div>

        <div
          v-for="(assignment, index) in assignments"
          :key="index"
          class="assignment-row"
          :class="{
            'is-dragging': draggingIndex === index,
            'is-drag-over': draggingIndex !== null && dragOverIndex === index && draggingIndex !== index,
            'has-error': assignmentIssues(index).length > 0 || targetError(index, assignment.targetField) !== null,
            'has-sim-error': simulationError?.assignment === assignment.targetField,
          }"
        >
          <span
            class="drag-handle"
            draggable="true"
            title="拖拽调整执行顺序"
            @dragstart="onHandleDragStart($event, index)"
            @dragover="onHandleDragOver($event, index)"
            @drop="onHandleDrop($event, index)"
            @dragend="resetDragState"
          >
            <q-icon name="drag_indicator" size="18px" />
          </span>

          <div class="assignment-main">
            <div class="assignment-head">
              <span class="assignment-index">#{{ index + 1 }}</span>
              <span class="assignment-label">targetField</span>
              <q-input
                class="target-input"
                dense
                outlined
                :model-value="assignment.targetField"
                placeholder="如：finalAmount"
                :error="targetError(index, assignment.targetField) !== null"
                :error-message="targetError(index, assignment.targetField) ?? undefined"
                @update:model-value="(value) => updateTargetField(index, value)"
              />
              <q-btn flat round dense size="sm" icon="keyboard_arrow_up" title="上移" :disable="index === 0" @click="moveAssignment(index, -1)" />
              <q-btn flat round dense size="sm" icon="keyboard_arrow_down" title="下移" :disable="index === assignments.length - 1" @click="moveAssignment(index, 1)" />
              <q-btn flat round dense size="sm" icon="content_copy" title="复制赋值" @click="duplicateAssignment(index)" />
              <q-btn flat round dense size="sm" color="negative" icon="delete_outline" title="删除赋值" @click="deleteAssignment(index)" />
            </div>
            <div class="assignment-expr">
              <div class="expr-label">expression</div>
              <CodeExpressionInput
                :model-value="assignment.expression"
                :completions="completionsFor(index)"
                placeholder="输入表达式，如 node_op_fee.fee + node_tier_fee.fee"
                :aria-label="`${assignment.targetField || '赋值'} 表达式`"
                @update:model-value="(value) => updateExpression(index, value)"
              />
            </div>
            <div v-if="assignmentIssues(index).length > 0" class="assignment-issues">
              <div
                v-for="(issue, issueIndex) in assignmentIssues(index)"
                :key="`${issue.code}-${issueIndex}`"
                class="assignment-issue"
                :class="issue.severity === 'error' ? 'is-error' : 'is-warning'"
              >
                [{{ issue.code }}] {{ issue.message }}
              </div>
            </div>
          </div>
        </div>

        <div v-if="nodeIssues.length > 0 && errorCount > 0" class="issue-list">
          <div class="issue-list-title">校验问题（{{ nodeIssues.length }}）</div>
          <div
            v-for="(issue, index) in nodeIssues"
            :key="`${issue.code}-${index}`"
            class="issue-line"
            :class="issue.severity === 'error' ? 'is-error' : 'is-warning'"
          >
            <span class="issue-code">{{ issue.code }}</span>
            <span class="issue-message">{{ issue.message }}</span>
            <span v-if="issue.assignment" class="issue-loc">赋值：{{ issue.assignment }}</span>
          </div>
        </div>
      </q-card-section>

      <q-separator />

      <q-card-actions align="right" class="drawer-actions">
        <q-btn flat color="primary" label="关闭" @click="store.closeDrawer()" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<style scoped>
.expression-drawer-card {
  width: 760px;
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
  width: 300px;
  max-width: 100%;
}

.control-tip {
  font-size: 11px;
  color: #94a3b8;
  line-height: 1.5;
}

.drawer-body {
  flex: 1;
  min-height: 0;
  overflow: auto;
  padding: 12px 16px;
  display: flex;
  flex-direction: column;
  gap: 10px;
}

.runtime-error-banner {
  display: flex;
  align-items: flex-start;
  gap: 6px;
  padding: 6px 8px;
  border-radius: 6px;
  border: 1px solid rgba(198, 40, 40, 0.35);
  background: #fff5f5;
  color: #b71c1c;
  font-size: 12px;
  line-height: 1.5;
  word-break: break-word;
}

.assignment-row.has-sim-error {
  border-color: #c62828;
  box-shadow: 0 0 0 2px rgba(198, 40, 40, 0.45);
}

.empty-hint {
  font-size: 12px;
  color: #94a3b8;
}

.assignment-row {
  display: flex;
  align-items: stretch;
  gap: 6px;
  padding: 8px;
  border: 1px solid #e2e8f0;
  border-radius: 8px;
  background: #f8fafc;
}

.assignment-row.has-error {
  border-color: rgba(198, 40, 40, 0.45);
  background: #fff7f7;
}

.assignment-row.is-dragging {
  opacity: 0.5;
}

.assignment-row.is-drag-over {
  box-shadow: 0 2px 0 #1976d2 inset;
}

.drag-handle {
  display: inline-flex;
  align-items: flex-start;
  padding-top: 16px;
  color: #94a3b8;
  cursor: grab;
  user-select: none;
}

.drag-handle:active {
  cursor: grabbing;
  color: #1976d2;
}

.assignment-main {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.assignment-head {
  display: flex;
  align-items: center;
  gap: 6px;
}

.assignment-index {
  flex: none;
  font-size: 12px;
  font-weight: 700;
  color: #64748b;
  min-width: 24px;
}

.assignment-label,
.expr-label {
  flex: none;
  font-size: 11px;
  font-weight: 600;
  color: #64748b;
  font-family: 'JetBrains Mono', Consolas, monospace;
}

.target-input {
  flex: 1;
  min-width: 120px;
}

.assignment-expr {
  display: flex;
  align-items: flex-start;
  gap: 8px;
}

.expr-label {
  padding-top: 5px;
  min-width: 64px;
}

.assignment-expr :deep(.code-expression-input) {
  flex: 1;
  min-width: 0;
  padding: 4px 8px;
  min-height: 42px;
}

.assignment-expr :deep(.cm-content) {
  min-height: 32px;
}

.assignment-issues {
  display: flex;
  flex-direction: column;
  gap: 3px;
}

.assignment-issue {
  font-size: 11px;
  line-height: 1.5;
}

.assignment-issue.is-error {
  color: #c62828;
}

.assignment-issue.is-warning {
  color: #b45309;
}

.issue-list {
  margin-top: 4px;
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
</style>
