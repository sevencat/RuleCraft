<script setup lang="ts">
import { computed } from 'vue'
import { Handle, Position } from '@vue-flow/core'
import { useDesignerStore } from '../../store/useDesignerStore'
import { getNodeMeta } from './nodeMeta'
import type { NodeTrace } from '../../types/graph'

const props = defineProps<{
  id: string
  selected?: boolean
}>()

const store = useDesignerStore()

const node = computed(() => store.nodeById(props.id))
const meta = computed(() => (node.value ? getNodeMeta(node.value.type) : undefined))
const trace = computed<NodeTrace | undefined>(() => store.traceByNodeId.value[props.id])
const issues = computed(() => store.issuesByNodeId.value[props.id] ?? [])
const errorCount = computed(() => issues.value.filter((issue) => issue.severity === 'error').length)
const warningCount = computed(() => issues.value.filter((issue) => issue.severity !== 'error').length)
const isSelected = computed(() => props.selected === true || store.selectedNodeId.value === props.id)
const cardColor = computed(() => meta.value?.color ?? '#607d8b')

const traceText = computed(() => {
  const current = trace.value
  if (!current) {
    return ''
  }
  if (!current.success) {
    return '执行失败'
  }
  return `${current.elapsedMs.toFixed(2)} ms`
})

const issueTooltip = computed(() =>
  issues.value.map((issue) => `${issue.code}: ${issue.message}`).join('\n'),
)
</script>

<template>
  <div
    v-if="node"
    class="rule-node-card"
    :class="{
      'is-selected': isSelected,
      'is-hit': trace?.success === true,
      'is-error': trace?.success === false,
      'is-invalid': errorCount > 0,
    }"
    :style="{ '--node-color': cardColor }"
    :title="issueTooltip || undefined"
  >
    <Handle v-if="node.type !== 'inputNode'" type="target" :position="Position.Left" />
    <div class="node-header">
      <span class="node-icon">
        <q-icon :name="meta?.icon ?? 'widgets'" size="16px" />
      </span>
      <span class="node-title">{{ node.name }}</span>
      <span v-if="trace" class="node-trace" :class="trace.success ? 'is-ok' : 'is-fail'">
        {{ traceText }}
      </span>
    </div>
    <div class="node-body">
      <slot />
    </div>
    <div v-if="errorCount > 0 || warningCount > 0" class="node-issue-bar">
      <span class="issue-dot" :class="errorCount > 0 ? 'is-error' : 'is-warning'" />
      <span v-if="errorCount > 0">{{ errorCount }} 个错误</span>
      <span v-if="warningCount > 0">{{ warningCount }} 个警告</span>
    </div>
    <Handle v-if="node.type !== 'outputNode'" type="source" :position="Position.Right" />
  </div>
</template>

<style scoped>
.rule-node-card {
  position: relative;
  width: 240px;
  min-height: 64px;
  background: var(--q-color-white, #fff);
  border: 1px solid #cfd8dc;
  border-left: 4px solid var(--node-color, #607d8b);
  border-radius: 8px;
  box-shadow: 0 1px 4px rgba(15, 23, 42, 0.12);
  font-size: 12px;
  color: #1f2937;
  transition: box-shadow 0.15s ease, border-color 0.15s ease;
}

.rule-node-card.is-selected {
  border-color: var(--node-color, #1976d2);
  box-shadow: 0 0 0 2px rgba(25, 118, 210, 0.25), 0 2px 8px rgba(15, 23, 42, 0.16);
}

.rule-node-card.is-hit {
  box-shadow: 0 0 0 2px rgba(46, 125, 50, 0.45), 0 2px 8px rgba(46, 125, 50, 0.25);
}

.rule-node-card.is-error {
  box-shadow: 0 0 0 2px rgba(198, 40, 40, 0.55), 0 2px 8px rgba(198, 40, 40, 0.25);
  background: #fff5f5;
}

.rule-node-card.is-invalid {
  border-color: #c62828;
  box-shadow: 0 0 0 2px rgba(198, 40, 40, 0.45), 0 2px 8px rgba(198, 40, 40, 0.2);
}

.node-header {
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 7px 10px 6px;
  border-bottom: 1px solid #eceff1;
}

.node-icon {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 22px;
  height: 22px;
  border-radius: 6px;
  color: var(--node-color, #607d8b);
  background: color-mix(in srgb, var(--node-color, #607d8b) 14%, transparent);
  flex: none;
}

.node-title {
  flex: 1;
  min-width: 0;
  font-weight: 600;
  font-size: 13px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.node-trace {
  flex: none;
  font-size: 11px;
  padding: 1px 6px;
  border-radius: 8px;
}

.node-trace.is-ok {
  background: #e8f5e9;
  color: #2e7d32;
}

.node-trace.is-fail {
  background: #ffebee;
  color: #c62828;
}

.node-body {
  padding: 7px 10px 8px;
}

.node-issue-bar {
  display: flex;
  align-items: center;
  gap: 5px;
  padding: 0 10px 6px;
  font-size: 11px;
  color: #b45309;
}

.issue-dot {
  width: 7px;
  height: 7px;
  border-radius: 50%;
}

.issue-dot.is-error {
  background: #c62828;
}

.issue-dot.is-warning {
  background: #ed6c02;
}

:deep(.node-summary) {
  display: flex;
  flex-direction: column;
  gap: 4px;
}

:deep(.summary-line) {
  color: #374151;
  font-size: 12px;
}

:deep(.summary-muted) {
  color: #9ca3af;
  font-size: 12px;
}

:deep(.summary-chips) {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
}

:deep(.summary-chip) {
  display: inline-block;
  max-width: 100%;
  padding: 0 5px;
  border-radius: 4px;
  background: #f1f5f9;
  color: #475569;
  font-size: 11px;
  line-height: 18px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

:deep(.summary-code) {
  color: #0f766e;
  font-family: 'JetBrains Mono', Consolas, monospace;
  font-size: 11px;
}
</style>
