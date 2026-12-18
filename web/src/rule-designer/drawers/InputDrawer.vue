<script setup lang="ts">
import { computed } from 'vue'
import NodeNameInput from '../components/NodeNameInput.vue'
import { useDesignerStore } from '../store/useDesignerStore'
import { getInputConfig } from '../types/graph'
import type { InputFieldSchema, InputNodeConfig } from '../types/graph'

const TYPE_OPTIONS = ['string', 'number', 'boolean', 'string[]', 'any']

const store = useDesignerStore()

const node = computed(() => {
  const id = store.activeDrawerNodeId.value
  const current = id ? store.nodeById(id) : undefined
  return current && current.type === 'inputNode' ? current : undefined
})

const open = computed({
  get: () => node.value !== undefined,
  set: (value: boolean) => {
    if (!value) {
      store.closeDrawer()
    }
  },
})

const config = computed<InputNodeConfig>(() => (node.value ? getInputConfig(node.value) : {}))
const fields = computed<InputFieldSchema[]>(() => config.value.inputSchema ?? [])
const trace = computed(() => (node.value ? store.traceByNodeId.value[node.value.id] : undefined))
const nodeIssues = computed(() => (node.value ? store.issuesByNodeId.value[node.value.id] ?? [] : []))
const simulationError = computed(() => {
  const current = node.value
  const error = store.simulationResult.value?.error
  return current && error && error.nodeId === current.id ? error : null
})
const errorCount = computed(() => nodeIssues.value.filter((issue) => issue.severity === 'error').length)

function applyFields(next: InputFieldSchema[]): void {
  const current = node.value
  if (!current) {
    return
  }
  store.updateNodeConfig(current.id, { ...config.value, inputSchema: next } as Record<string, unknown>)
}

function keyError(index: number, key: string | undefined): string | null {
  const trimmed = (key ?? '').trim()
  if (!trimmed) {
    return 'key 不能为空'
  }
  if (fields.value.some((field, i) => i !== index && field.key === trimmed)) {
    return `key "${trimmed}" 重复`
  }
  return null
}

function updateField(index: number, patch: Partial<InputFieldSchema>): void {
  applyFields(fields.value.map((field, i) => (i === index ? { ...field, ...patch } : field)))
}

function uniqueKey(): string {
  const used = new Set(fields.value.map((field) => field.key).filter(Boolean))
  let index = fields.value.length + 1
  let key = `field${index}`
  while (used.has(key)) {
    index++
    key = `field${index}`
  }
  return key
}

function addField(): void {
  applyFields([...fields.value, { key: uniqueKey(), label: '', type: 'string' }])
}

function duplicateField(index: number): void {
  const source = fields.value[index]
  if (!source) {
    return
  }
  const used = new Set(fields.value.map((field) => field.key).filter(Boolean))
  let copyKey = `${source.key}_copy`
  let suffix = 2
  while (used.has(copyKey)) {
    copyKey = `${source.key}_copy${suffix++}`
  }
  const next = [...fields.value]
  next.splice(index + 1, 0, { ...source, key: copyKey })
  applyFields(next)
}

function deleteField(index: number): void {
  applyFields(fields.value.filter((_, i) => i !== index))
}

function moveField(index: number, offset: number): void {
  const target = index + offset
  if (target < 0 || target >= fields.value.length) {
    return
  }
  const next = [...fields.value]
  const [moved] = next.splice(index, 1)
  if (!moved) {
    return
  }
  next.splice(target, 0, moved)
  applyFields(next)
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
    <q-card v-if="node" class="input-drawer-card">
      <q-card-section class="drawer-header">
        <div class="drawer-heading">
          <q-icon name="login" size="20px" style="color: #1976d2" />
          <div class="drawer-heading-text">
            <div class="drawer-title">{{ node.name }}</div>
            <div class="drawer-subtitle">输入节点 · 节点 id：{{ node.id }}</div>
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
          <q-btn dense unelevated color="primary" icon="add" label="添加字段" @click="addField" />
        </div>
        <div class="control-row is-wrap">
          <q-badge color="blue-grey" outline :label="`输入字段 ${fields.length}`" />
          <q-badge v-if="errorCount > 0" color="negative" :label="`校验错误 ${errorCount}`" />
          <q-badge
            v-if="trace"
            :color="trace.success ? 'positive' : 'negative'"
            :label="trace.success ? `仿真耗时 ${trace.elapsedMs.toFixed(2)} ms` : '仿真执行失败'"
          />
        </div>
        <div class="control-tip">
          inputSchema 仅用于前端补全与校验提示；实际执行接受任意 input JSON。
        </div>
      </q-card-section>

      <q-separator />

      <q-card-section class="drawer-body">
        <div v-if="simulationError" class="runtime-error-banner">
          <q-icon name="error_outline" size="16px" />
          <span>[{{ simulationError.code }}] {{ simulationError.message }}</span>
        </div>
        <div v-if="fields.length === 0" class="empty-hint">
          尚未声明输入字段，点击右上角“添加字段”；表达式补全将只提供 input 与祖先节点。
        </div>

        <div
          v-for="(field, index) in fields"
          :key="index"
          class="schema-row"
          :class="{ 'has-error': keyError(index, field.key) !== null }"
        >
          <span class="row-index">#{{ index + 1 }}</span>

          <div class="schema-fields">
            <q-input
              dense
              outlined
              :model-value="field.key"
              placeholder="key，如 isPromo"
              :error="keyError(index, field.key) !== null"
              :error-message="keyError(index, field.key) ?? undefined"
              @update:model-value="(value) => updateField(index, { key: String(value ?? '') })"
            />
            <q-input
              dense
              outlined
              :model-value="field.label ?? ''"
              placeholder="显示名称 label"
              @update:model-value="(value) => updateField(index, { label: String(value ?? '') })"
            />
            <q-select
              dense
              outlined
              use-input
              fill-input
              hide-selected
              input-debounce="0"
              :model-value="field.type ?? 'string'"
              :options="TYPE_OPTIONS"
              placeholder="类型"
              @update:model-value="(value) => updateField(index, { type: String(value ?? 'string') })"
              @new-value="(value: string, done: (val: string) => void) => done(value)"
            />
          </div>

          <div class="row-actions">
            <q-btn flat round dense size="sm" icon="keyboard_arrow_up" title="上移" :disable="index === 0" @click="moveField(index, -1)" />
            <q-btn flat round dense size="sm" icon="keyboard_arrow_down" title="下移" :disable="index === fields.length - 1" @click="moveField(index, 1)" />
            <q-btn flat round dense size="sm" icon="content_copy" title="复制字段" @click="duplicateField(index)" />
            <q-btn flat round dense size="sm" color="negative" icon="delete_outline" title="删除字段" @click="deleteField(index)" />
          </div>
        </div>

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
.input-drawer-card {
  width: 680px;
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
  width: 280px;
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
  gap: 8px;
}

.empty-hint {
  font-size: 12px;
  color: #94a3b8;
  line-height: 1.6;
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

.schema-row {
  display: flex;
  align-items: flex-start;
  gap: 8px;
  padding: 8px;
  border: 1px solid #e2e8f0;
  border-radius: 8px;
  background: #f8fafc;
}

.schema-row.has-error {
  border-color: rgba(198, 40, 40, 0.45);
  background: #fff7f7;
}

.row-index {
  flex: none;
  padding-top: 8px;
  font-size: 12px;
  font-weight: 700;
  color: #64748b;
  min-width: 24px;
}

.schema-fields {
  flex: 1;
  min-width: 0;
  display: grid;
  grid-template-columns: 1.2fr 1.2fr 0.8fr;
  gap: 6px;
}

.row-actions {
  flex: none;
  display: flex;
  align-items: center;
  padding-top: 2px;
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

.drawer-actions {
  padding: 8px 16px;
}
</style>
