<script setup lang="ts">
import { computed, ref } from 'vue'
import CodeExpressionInput from './CodeExpressionInput.vue'
import { shortId } from '../protocol/ids'
import type { ExpressionCompletionOption } from '../expressions/completions'
import type {
  DecisionTableConfig,
  DecisionTableInputColumn,
  DecisionTableOutputColumn,
  DecisionTableRow,
  ValidationIssue,
} from '../types/graph'

const props = withDefaults(
  defineProps<{
    config: DecisionTableConfig
    issues?: ValidationIssue[]
    hitRowIndex?: number | null
    hitRowIds?: string[] | null
    completions?: ExpressionCompletionOption[]
    errorRowId?: string | null
    errorColumnId?: string | null
  }>(),
  {
    issues: () => [],
    hitRowIndex: null,
    hitRowIds: () => [],
    completions: () => [],
    errorRowId: null,
    errorColumnId: null,
  },
)

const emit = defineEmits<{
  (e: 'change', config: DecisionTableConfig): void
  (e: 'edit-column', payload: { kind: 'input' | 'output'; index: number }): void
}>()

interface GridRow {
  __key: string
  raw: DecisionTableRow
  __index: number
}

interface EditingCell {
  rowIndex: number
  kind: 'input' | 'output'
  columnId: string
}

const inputColumns = computed<DecisionTableInputColumn[]>(() => props.config.inputs ?? [])
const outputColumns = computed<DecisionTableOutputColumn[]>(() => props.config.outputs ?? [])
const rows = computed<DecisionTableRow[]>(() => props.config.rows ?? [])

const tableRows = computed<GridRow[]>(() =>
  rows.value.map((row, index) => ({
    __key: row.id ? `id:${row.id}` : `idx:${index}`,
    raw: row,
    __index: index,
  })),
)

const editing = ref<EditingCell | null>(null)
const editingValue = ref('')

const draggingIndex = ref<number | null>(null)
const dragOverIndex = ref<number | null>(null)

const hitRowIdSet = computed(() => new Set((props.hitRowIds ?? []).filter((id): id is string => typeof id === 'string')))
const nodeIssues = computed(() => (props.issues ?? []).filter((issue) => !issue.rowId && !issue.columnId))

function columnIssues(columnId: string): ValidationIssue[] {
  return (props.issues ?? []).filter(
    (issue) => issue.columnId === columnId && !issue.rowId && issue.severity === 'error',
  )
}

function cellIssues(row: DecisionTableRow, columnId: string): ValidationIssue[] {
  if (!row.id) {
    return []
  }
  return (props.issues ?? []).filter(
    (issue) => issue.columnId === columnId && issue.rowId === row.id && issue.severity === 'error',
  )
}

function issueTitle(issues: ValidationIssue[]): string {
  return issues.map((issue) => `[${issue.code}] ${issue.message}`).join('\n')
}

function isHitRow(row: GridRow): boolean {
  if (props.hitRowIndex !== null && props.hitRowIndex !== undefined && props.hitRowIndex === row.__index) {
    return true
  }
  return row.raw.id ? hitRowIdSet.value.has(row.raw.id) : false
}

function rowClassName({ row }: { row: GridRow }): string {
  const classes: string[] = []
  if (isHitRow(row)) {
    classes.push('dt-hit-row')
  }
  if (draggingIndex.value !== null && dragOverIndex.value === row.__index) {
    classes.push('dt-drag-over-row')
  }
  if (draggingIndex.value === row.__index) {
    classes.push('dt-dragging-row')
  }
  if (editing.value?.rowIndex === row.__index) {
    classes.push('dt-editing-row')
  }
  if (props.errorRowId && row.raw.id === props.errorRowId) {
    classes.push('dt-error-row')
  }
  return classes.join(' ')
}

function cellClassName({ row, column }: { row: GridRow; column: { field?: string } }): string {
  const field = column.field ?? ''
  const separator = field.indexOf(':')
  if (separator < 0) {
    return ''
  }
  const columnId = field.slice(separator + 1)
  if (cellIssues(row.raw, columnId).length > 0) {
    return 'dt-error-cell'
  }
  if (props.errorRowId && row.raw.id === props.errorRowId && props.errorColumnId === columnId) {
    return 'dt-runtime-error-cell'
  }
  return ''
}

function cellValue(row: DecisionTableRow, kind: 'input' | 'output', columnId: string): string {
  const map = kind === 'input' ? row.inputs : row.outputs
  const value = map?.[columnId]
  return typeof value === 'string' ? value : ''
}

function displayCell(row: DecisionTableRow, kind: 'input' | 'output', columnId: string): string {
  const value = cellValue(row, kind, columnId)
  if (value.length > 0) {
    return value
  }
  return kind === 'input' ? '-' : '∅'
}

function isEditing(rowIndex: number, kind: 'input' | 'output', columnId: string): boolean {
  const current = editing.value
  return current !== null && current.rowIndex === rowIndex && current.kind === kind && current.columnId === columnId
}

function startEdit(rowIndex: number, kind: 'input' | 'output', columnId: string): void {
  const current = editing.value
  if (current && current.rowIndex === rowIndex && current.kind === kind && current.columnId === columnId) {
    return
  }
  if (current) {
    commitEdit()
  }
  const row = rows.value[rowIndex]
  if (!row) {
    return
  }
  editing.value = { rowIndex, kind, columnId }
  editingValue.value = cellValue(row, kind, columnId)
}

function onEditingValue(value: string): void {
  editingValue.value = value
}

function commitEdit(): void {
  const current = editing.value
  if (!current) {
    return
  }
  const row = rows.value[current.rowIndex]
  const nextValue = editingValue.value
  editing.value = null
  if (!row) {
    return
  }
  if (cellValue(row, current.kind, current.columnId) === nextValue) {
    return
  }
  updateCell(current.rowIndex, current.kind, current.columnId, nextValue)
}

function cancelEdit(): void {
  editing.value = null
}

function onEditorBlur(): void {
  commitEdit()
}

function updateCell(
  rowIndex: number,
  kind: 'input' | 'output',
  columnId: string,
  value: string,
): void {
  const nextRows = rows.value.map((row, index) => {
    if (index !== rowIndex) {
      return row
    }
    if (kind === 'input') {
      const inputs = { ...(row.inputs ?? {}) }
      inputs[columnId] = value
      return { ...row, inputs }
    }
    const outputs = { ...(row.outputs ?? {}) }
    outputs[columnId] = value
    return { ...row, outputs }
  })
  emit('change', { ...props.config, rows: nextRows })
}

function nextRowId(): string {
  const used = new Set(rows.value.map((row) => row.id).filter(Boolean))
  let id = `r_${shortId(6)}`
  while (used.has(id)) {
    id = `r_${shortId(6)}`
  }
  return id
}

function createRow(): DecisionTableRow {
  const inputs: Record<string, string> = {}
  for (const column of inputColumns.value) {
    inputs[column.id] = '-'
  }
  const outputs: Record<string, string> = {}
  for (const column of outputColumns.value) {
    outputs[column.id] = '0m'
  }
  return { id: nextRowId(), inputs, outputs }
}

function addRow(): void {
  cancelEdit()
  emit('change', { ...props.config, rows: [...rows.value, createRow()] })
}

function duplicateRow(rowIndex: number): void {
  cancelEdit()
  const source = rows.value[rowIndex]
  if (!source) {
    return
  }
  const clone: DecisionTableRow = {
    ...source,
    id: nextRowId(),
    inputs: { ...(source.inputs ?? {}) },
    outputs: { ...(source.outputs ?? {}) },
  }
  const nextRows = [...rows.value]
  nextRows.splice(rowIndex + 1, 0, clone)
  emit('change', { ...props.config, rows: nextRows })
}

function deleteRow(rowIndex: number): void {
  cancelEdit()
  const nextRows = rows.value.filter((_, index) => index !== rowIndex)
  emit('change', { ...props.config, rows: nextRows })
}

function onHandleDragStart(event: DragEvent, rowIndex: number): void {
  cancelEdit()
  draggingIndex.value = rowIndex
  if (event.dataTransfer) {
    event.dataTransfer.effectAllowed = 'move'
    event.dataTransfer.setData('text/plain', String(rowIndex))
  }
}

function onHandleDragOver(event: DragEvent, rowIndex: number): void {
  if (draggingIndex.value === null) {
    return
  }
  event.preventDefault()
  if (event.dataTransfer) {
    event.dataTransfer.dropEffect = 'move'
  }
  dragOverIndex.value = rowIndex
}

function onHandleDrop(event: DragEvent, targetIndex: number): void {
  event.preventDefault()
  const fromIndex = draggingIndex.value
  resetDragState()
  if (fromIndex === null || fromIndex === targetIndex) {
    return
  }
  const nextRows = [...rows.value]
  const [moved] = nextRows.splice(fromIndex, 1)
  if (!moved) {
    return
  }
  const insertIndex = Math.min(Math.max(targetIndex, 0), nextRows.length)
  nextRows.splice(insertIndex, 0, moved)
  emit('change', { ...props.config, rows: nextRows })
}

function resetDragState(): void {
  draggingIndex.value = null
  dragOverIndex.value = null
}

function onHandleDragEnd(): void {
  resetDragState()
}

defineExpose({ cancelEdit })
</script>

<template>
  <div class="decision-table-grid">
    <div class="grid-toolbar">
      <div class="grid-hint">
        点击单元格编辑；拖拽左侧手柄调整行优先级（FIRST 从第 1 行开始匹配，点击表头编辑列）
      </div>
      <q-btn dense flat no-caps color="primary" icon="add" label="添加行" @click="addRow" />
    </div>

    <div v-if="nodeIssues.length > 0" class="grid-node-issues">
      <div
        v-for="(issue, index) in nodeIssues"
        :key="`${issue.code}-${index}`"
        class="grid-node-issue"
        :class="issue.severity === 'error' ? 'is-error' : 'is-warning'"
      >
        [{{ issue.code }}] {{ issue.message }}
      </div>
    </div>

    <vxe-table
      :data="tableRows"
      border
      size="small"
      :row-config="{ keyField: '__key', isHover: true }"
      :row-class-name="rowClassName"
      :cell-class-name="cellClassName"
      :max-height="520"
      :show-header-overflow="false"
      :show-overflow="false"
      empty-text="暂无规则行，点击右上角“添加行”。"
    >
      <vxe-column field="__drag" width="44" align="center" title="" fixed="left">
        <template #header>
          <q-icon name="drag_indicator" size="16px" />
        </template>
        <template #default="{ row }">
          <span
            class="drag-handle"
            draggable="true"
            title="拖拽调整行顺序"
            @dragstart="onHandleDragStart($event, row.__index)"
            @dragover="onHandleDragOver($event, row.__index)"
            @drop="onHandleDrop($event, row.__index)"
            @dragend="onHandleDragEnd"
          >
            <q-icon name="drag_indicator" size="18px" />
          </span>
        </template>
      </vxe-column>

      <vxe-column field="__index" width="56" align="center" title="#" fixed="left">
        <template #default="{ row }">
          <span class="row-number" :class="{ 'is-hit': isHitRow(row) }">{{ row.__index + 1 }}</span>
        </template>
      </vxe-column>

      <vxe-column
        v-for="(column, columnIndex) in inputColumns"
        :key="`in:${column.id}`"
        :field="`in:${column.id}`"
        min-width="180"
      >
        <template #header>
          <div class="column-header is-input">
            <div class="column-header-text">
              <span class="column-label">{{ column.label || `输入 ${columnIndex + 1}` }}</span>
              <span class="column-meta" :title="column.expr || '未配置 expr（单元格使用整表达式）'">
                {{ column.expr || '整表达式' }}
              </span>
            </div>
            <span
              v-if="columnIssues(column.id).length > 0"
              class="column-error"
              :title="issueTitle(columnIssues(column.id))"
            >
              !
            </span>
            <q-btn
              flat
              round
              dense
              size="sm"
              icon="edit"
              title="编辑输入列"
              @click.stop="emit('edit-column', { kind: 'input', index: columnIndex })"
            />
          </div>
        </template>
        <template #default="{ row }">
          <div
            class="dt-cell"
            :class="{
              'is-editing': isEditing(row.__index, 'input', column.id),
              'is-wildcard': !isEditing(row.__index, 'input', column.id) && cellValue(row.raw, 'input', column.id) === '',
            }"
            :title="cellIssues(row.raw, column.id).length ? issueTitle(cellIssues(row.raw, column.id)) : undefined"
            @click="startEdit(row.__index, 'input', column.id)"
          >
            <CodeExpressionInput
              v-if="isEditing(row.__index, 'input', column.id)"
              :model-value="editingValue"
              single-line
              autofocus
              placeholder="- 或表达式"
              :aria-label="`${column.label || column.id} 单元格`"
              :completions="props.completions"
              @update:model-value="onEditingValue"
              @commit="commitEdit"
              @cancel="cancelEdit"
              @blur="onEditorBlur"
            />
            <template v-else>
              <slot
                name="cell-editor"
                :row="row.raw"
                :column="column"
                :kind="'input'"
                :row-index="row.__index"
              >
                <span class="dt-cell-text">{{ displayCell(row.raw, 'input', column.id) }}</span>
              </slot>
              <span
                v-if="cellIssues(row.raw, column.id).length > 0"
                class="dt-cell-error"
                :title="issueTitle(cellIssues(row.raw, column.id))"
              >
                !
              </span>
            </template>
          </div>
        </template>
      </vxe-column>

      <vxe-column
        v-for="(column, columnIndex) in outputColumns"
        :key="`out:${column.id}`"
        :field="`out:${column.id}`"
        min-width="180"
      >
        <template #header>
          <div class="column-header is-output">
            <div class="column-header-text">
              <span class="column-label">{{ column.label || `输出 ${columnIndex + 1}` }}</span>
              <span class="column-meta" title="输出字段名">→ {{ column.field || '(未设字段)' }}</span>
            </div>
            <span
              v-if="columnIssues(column.id).length > 0"
              class="column-error"
              :title="issueTitle(columnIssues(column.id))"
            >
              !
            </span>
            <q-btn
              flat
              round
              dense
              size="sm"
              icon="edit"
              title="编辑输出列"
              @click.stop="emit('edit-column', { kind: 'output', index: columnIndex })"
            />
          </div>
        </template>
        <template #default="{ row }">
          <div
            class="dt-cell is-output"
            :class="{ 'is-editing': isEditing(row.__index, 'output', column.id) }"
            :title="cellIssues(row.raw, column.id).length ? issueTitle(cellIssues(row.raw, column.id)) : undefined"
            @click="startEdit(row.__index, 'output', column.id)"
          >
            <CodeExpressionInput
              v-if="isEditing(row.__index, 'output', column.id)"
              :model-value="editingValue"
              single-line
              autofocus
              placeholder="输出表达式，如 1.2m"
              :aria-label="`${column.label || column.id} 输出单元格`"
              :completions="props.completions"
              @update:model-value="onEditingValue"
              @commit="commitEdit"
              @cancel="cancelEdit"
              @blur="onEditorBlur"
            />
            <template v-else>
              <slot
                name="cell-editor"
                :row="row.raw"
                :column="column"
                :kind="'output'"
                :row-index="row.__index"
              >
                <span class="dt-cell-text">{{ displayCell(row.raw, 'output', column.id) }}</span>
              </slot>
              <span
                v-if="cellIssues(row.raw, column.id).length > 0"
                class="dt-cell-error"
                :title="issueTitle(cellIssues(row.raw, column.id))"
              >
                !
              </span>
            </template>
          </div>
        </template>
      </vxe-column>

      <vxe-column field="__actions" width="92" align="center" title="操作" fixed="right">
        <template #default="{ row }">
          <div class="row-actions">
            <q-btn
              flat
              round
              dense
              size="sm"
              icon="content_copy"
              title="复制行"
              @click.stop="duplicateRow(row.__index)"
            />
            <q-btn
              flat
              round
              dense
              size="sm"
              color="negative"
              icon="delete_outline"
              title="删除行"
              @click.stop="deleteRow(row.__index)"
            />
          </div>
        </template>
      </vxe-column>
    </vxe-table>

    <div v-if="inputColumns.length === 0 || outputColumns.length === 0" class="grid-warning">
      <span v-if="inputColumns.length === 0">尚未配置输入列。</span>
      <span v-if="outputColumns.length === 0">尚未配置输出列（决策表至少需要一个输出列）。</span>
    </div>
  </div>
</template>

<style scoped>
.decision-table-grid {
  display: flex;
  flex-direction: column;
  gap: 8px;
  min-width: 0;
}

.grid-toolbar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
}

.grid-hint {
  font-size: 11px;
  color: #94a3b8;
  line-height: 1.5;
}

.grid-node-issues {
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.grid-node-issue {
  padding: 4px 8px;
  border-radius: 4px;
  font-size: 11px;
  line-height: 1.5;
}

.grid-node-issue.is-error {
  background: #ffebee;
  color: #c62828;
}

.grid-node-issue.is-warning {
  background: #fff8e1;
  color: #b45309;
}

.grid-warning {
  display: flex;
  flex-direction: column;
  gap: 2px;
  font-size: 11px;
  color: #b45309;
}

.column-header {
  display: flex;
  align-items: center;
  gap: 4px;
  width: 100%;
  min-width: 0;
}

.column-header-text {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  line-height: 1.3;
}

.column-label {
  font-size: 12px;
  font-weight: 600;
  color: #1f2937;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.column-meta {
  font-size: 10px;
  color: #64748b;
  font-family: 'JetBrains Mono', Consolas, monospace;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.column-header.is-input .column-label {
  color: #1565c0;
}

.column-header.is-output .column-label {
  color: #2e7d32;
}

.column-error {
  flex: none;
  width: 16px;
  height: 16px;
  border-radius: 50%;
  background: #c62828;
  color: #fff;
  font-size: 11px;
  font-weight: 700;
  line-height: 16px;
  text-align: center;
  cursor: help;
}

.dt-cell {
  display: flex;
  align-items: center;
  gap: 4px;
  min-height: 24px;
  padding: 2px 4px;
  border-radius: 3px;
  cursor: text;
  font-size: 12px;
  line-height: 1.4;
}

.dt-cell:hover {
  background: #f1f5f9;
}

.dt-cell.is-editing {
  padding: 0;
  background: #ffffff;
  box-shadow: 0 0 0 1px #1976d2 inset;
}

.dt-cell.is-wildcard .dt-cell-text {
  color: #94a3b8;
  font-weight: 600;
}

.dt-cell.is-output .dt-cell-text {
  color: #0f766e;
  font-family: 'JetBrains Mono', Consolas, monospace;
}

.dt-cell-text {
  flex: 1;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.dt-cell-error {
  flex: none;
  width: 16px;
  height: 16px;
  border-radius: 50%;
  background: #c62828;
  color: #fff;
  font-size: 11px;
  font-weight: 700;
  line-height: 16px;
  text-align: center;
  cursor: help;
}

.row-number {
  display: inline-block;
  min-width: 20px;
  font-size: 11px;
  color: #64748b;
}

.row-number.is-hit {
  color: #2e7d32;
  font-weight: 700;
}

.row-actions {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 0;
}

.drag-handle {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 24px;
  height: 24px;
  color: #94a3b8;
  cursor: grab;
  user-select: none;
}

.drag-handle:active {
  cursor: grabbing;
  color: #1976d2;
}

:deep(.vxe-table) {
  font-size: 12px;
}

:deep(.vxe-body--row.dt-hit-row) {
  background-color: #e8f5e9 !important;
}

:deep(.vxe-body--row.dt-hit-row:hover) {
  background-color: #dcfce7 !important;
}

:deep(.vxe-body--row.dt-dragging-row) {
  opacity: 0.45;
}

:deep(.vxe-body--row.dt-drag-over-row) {
  box-shadow: 0 2px 0 #1976d2 inset;
}

:deep(.vxe-body--column.dt-error-cell) {
  background-color: #fff5f5 !important;
  box-shadow: 0 0 0 1px rgba(198, 40, 40, 0.35) inset;
}

:deep(.vxe-body--row.dt-error-row) {
  background-color: #fff5f5 !important;
}

:deep(.vxe-body--column.dt-runtime-error-cell) {
  background-color: #ffebee !important;
  box-shadow: 0 0 0 2px rgba(198, 40, 40, 0.55) inset;
}

:deep(.vxe-header--column) {
  padding: 4px 0;
}

:deep(.vxe-cell) {
  padding: 0 6px;
}
</style>
