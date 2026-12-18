<script setup lang="ts">
import { computed } from 'vue'
import NodeNameInput from '../components/NodeNameInput.vue'
import { useDesignerStore } from '../store/useDesignerStore'
import { getAncestorIds, getNodeOutputFields, getOutputPathOptions } from '../protocol/fields'
import { getOutputConfig } from '../types/graph'
import type { OutputNodeConfig } from '../types/graph'

const store = useDesignerStore()

const node = computed(() => {
  const id = store.activeDrawerNodeId.value
  const current = id ? store.nodeById(id) : undefined
  return current && current.type === 'outputNode' ? current : undefined
})

const open = computed({
  get: () => node.value !== undefined,
  set: (value: boolean) => {
    if (!value) {
      store.closeDrawer()
    }
  },
})

const config = computed<OutputNodeConfig>(() => (node.value ? getOutputConfig(node.value) : {}))
const fields = computed<string[]>(() => config.value.outputFields ?? [])
const trace = computed(() => (node.value ? store.traceByNodeId.value[node.value.id] : undefined))
const nodeIssues = computed(() => (node.value ? store.issuesByNodeId.value[node.value.id] ?? [] : []))
const simulationError = computed(() => {
  const current = node.value
  const error = store.simulationResult.value?.error
  return current && error && error.nodeId === current.id ? error : null
})
const errorCount = computed(() => nodeIssues.value.filter((issue) => issue.severity === 'error').length)

const ancestorIds = computed(() => {
  const current = node.value
  return current ? getAncestorIds(current.id, store.document.value.edges) : new Set<string>()
})

const pathOptions = computed(() => {
  const current = node.value
  if (!current) {
    return []
  }
  return getOutputPathOptions(current.id, store.document.value.nodes, store.document.value.edges)
})

const pathOptionMap = computed(() => new Map(pathOptions.value.map((option) => [option.path, option])))

function applyFields(next: string[]): void {
  const current = node.value
  if (!current) {
    return
  }
  store.updateNodeConfig(current.id, { ...config.value, outputFields: next } as Record<string, unknown>)
}

function pathStatus(rawPath: string): { ok: boolean; message?: string } {
  const path = rawPath.trim()
  if (!path) {
    return { ok: false, message: '路径不能为空' }
  }
  const dot = path.indexOf('.')
  if (dot <= 0 || dot === path.length - 1 || path.indexOf('.', dot + 1) >= 0) {
    return { ok: false, message: '格式应为 nodeId.field' }
  }
  const sourceNodeId = path.slice(0, dot)
  const field = path.slice(dot + 1)
  const sourceNode = store.document.value.nodes.find((item) => item.id === sourceNodeId)
  if (!sourceNode) {
    return { ok: false, message: `节点 "${sourceNodeId}" 不存在` }
  }
  if (!ancestorIds.value.has(sourceNodeId)) {
    return { ok: false, message: `节点 "${sourceNodeId}" 不是输出节点的祖先` }
  }
  const declared = getNodeOutputFields(sourceNode)
  if (sourceNode.type !== 'inputNode' && declared.length > 0 && !declared.includes(field)) {
    return { ok: false, message: `节点 "${sourceNodeId}" 未声明字段 "${field}"` }
  }
  return { ok: true }
}

function updatePath(index: number, value: string | number | null): void {
  applyFields(fields.value.map((path, i) => (i === index ? String(value ?? '') : path)))
}

function addPath(): void {
  const used = new Set(fields.value)
  const firstUnused = pathOptions.value.find((option) => !used.has(option.path))
  applyFields([...fields.value, firstUnused?.path ?? ''])
}

function deletePath(index: number): void {
  applyFields(fields.value.filter((_, i) => i !== index))
}

function movePath(index: number, offset: number): void {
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
    <q-card v-if="node" class="output-drawer-card">
      <q-card-section class="drawer-header">
        <div class="drawer-heading">
          <q-icon name="logout" size="20px" style="color: #7b1fa2" />
          <div class="drawer-heading-text">
            <div class="drawer-title">{{ node.name }}</div>
            <div class="drawer-subtitle">输出节点 · 节点 id：{{ node.id }}</div>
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
          <q-btn dense unelevated color="primary" icon="add" label="添加输出字段" @click="addPath" />
        </div>
        <div class="control-row is-wrap">
          <q-badge color="blue-grey" outline :label="`输出字段 ${fields.length}`" />
          <q-badge color="purple" outline :label="`可选祖先字段 ${pathOptions.length}`" />
          <q-badge v-if="errorCount > 0" color="negative" :label="`校验错误 ${errorCount}`" />
          <q-badge
            v-if="trace"
            :color="trace.success ? 'positive' : 'negative'"
            :label="trace.success ? `仿真耗时 ${trace.elapsedMs.toFixed(2)} ms` : '仿真执行失败'"
          />
        </div>
        <div class="control-tip">每个输出路径为 nodeId.field，只能引用当前输出节点的祖先节点字段。</div>
      </q-card-section>

      <q-separator />

      <q-card-section class="drawer-body">
        <div v-if="simulationError" class="runtime-error-banner">
          <q-icon name="error_outline" size="16px" />
          <span>[{{ simulationError.code }}] {{ simulationError.message }}</span>
        </div>
        <div v-if="fields.length === 0" class="empty-hint">尚未配置输出字段，点击右上角“添加输出字段”。</div>

        <div
          v-for="(path, index) in fields"
          :key="index"
          class="path-row"
          :class="{ 'has-error': !pathStatus(path).ok }"
        >
          <span class="row-index">#{{ index + 1 }}</span>
          <div class="path-main">
            <q-input
              dense
              outlined
              :model-value="path"
              placeholder="nodeId.field，如 node_pipeline.finalAmount"
              :error="!pathStatus(path).ok"
              :error-message="pathStatus(path).ok ? undefined : pathStatus(path).message"
              @update:model-value="(value) => updatePath(index, value)"
            >
              <template #append>
                <q-btn flat dense no-caps color="primary" icon="list" label="选择字段" size="sm">
                  <q-menu anchor="bottom right" self="top right" max-height="320px">
                    <q-list dense style="min-width: 280px; max-height: 320px; overflow-y: auto">
                      <q-item v-if="pathOptions.length === 0" dense>
                        <q-item-section class="text-grey-6">暂无祖先节点声明字段</q-item-section>
                      </q-item>
                      <q-item
                        v-for="option in pathOptions"
                        :key="option.path"
                        clickable
                        v-close-popup
                        :active="pathOptionMap.get(path)?.path === option.path"
                        @click="updatePath(index, option.path)"
                      >
                        <q-item-section>
                          <q-item-label class="option-path">{{ option.path }}</q-item-label>
                          <q-item-label caption class="option-caption">{{ option.nodeName }}（{{ option.nodeType }}）</q-item-label>
                        </q-item-section>
                      </q-item>
                    </q-list>
                  </q-menu>
                </q-btn>
              </template>
            </q-input>
          </div>
          <div class="row-actions">
            <q-btn flat round dense size="sm" icon="keyboard_arrow_up" title="上移" :disable="index === 0" @click="movePath(index, -1)" />
            <q-btn flat round dense size="sm" icon="keyboard_arrow_down" title="下移" :disable="index === fields.length - 1" @click="movePath(index, 1)" />
            <q-btn flat round dense size="sm" color="negative" icon="delete_outline" title="删除输出字段" @click="deletePath(index)" />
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
.output-drawer-card {
  width: 700px;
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

.path-row {
  display: flex;
  align-items: flex-start;
  gap: 8px;
  padding: 8px;
  border: 1px solid #e2e8f0;
  border-radius: 8px;
  background: #f8fafc;
}

.path-row.has-error {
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

.path-main {
  flex: 1;
  min-width: 0;
}

.row-actions {
  flex: none;
  display: flex;
  align-items: center;
  padding-top: 2px;
}

.option-path {
  font-family: 'JetBrains Mono', Consolas, monospace;
  font-size: 12px;
  color: #0f172a;
}

.option-caption {
  font-size: 11px;
  color: #94a3b8;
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
