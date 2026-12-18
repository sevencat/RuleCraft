<script setup lang="ts">
import { Notify } from 'quasar'
import { useDesignerStore } from '../store/useDesignerStore'
import { nodeMetaList } from './nodes/nodeMeta'
import { NODE_DRAG_MIME } from './dnd'
import type { NodeType } from '../types/graph'

const store = useDesignerStore()

function isDisabled(type: NodeType): boolean {
  if (type === 'inputNode') {
    return store.hasInputNode.value
  }
  if (type === 'outputNode') {
    return store.hasOutputNode.value
  }
  return false
}

function onDragStart(event: DragEvent, type: NodeType): void {
  if (isDisabled(type)) {
    event.preventDefault()
    return
  }
  if (!event.dataTransfer) {
    return
  }
  event.dataTransfer.setData(NODE_DRAG_MIME, type)
  event.dataTransfer.effectAllowed = 'move'
}

function onAdd(type: NodeType): void {
  const result = store.addNode(type)
  if (!result.ok) {
    Notify.create({ type: 'warning', message: result.reason ?? '无法添加节点' })
  }
}
</script>

<template>
  <aside class="node-palette">
    <div class="palette-title">节点库</div>
    <div class="palette-hint">拖拽到画布，或点击添加</div>
    <div
      v-for="meta in nodeMetaList"
      :key="meta.type"
      class="palette-item"
      :class="{ 'is-disabled': isDisabled(meta.type) }"
      :draggable="!isDisabled(meta.type)"
      :style="{ '--palette-color': meta.color }"
      @dragstart="onDragStart($event, meta.type)"
      @click="onAdd(meta.type)"
    >
      <span class="palette-icon">
        <q-icon :name="meta.icon" size="20px" />
      </span>
      <div class="palette-text">
        <div class="palette-name">{{ meta.label }}</div>
        <div class="palette-desc">{{ meta.description }}</div>
      </div>
    </div>
    <div class="palette-note">
      输入 / 输出节点各 1 个；连线拖动节点右侧连接桩到目标节点左侧。
    </div>
  </aside>
</template>

<style scoped>
.node-palette {
  width: 216px;
  flex: none;
  padding: 12px 10px;
  border-right: 1px solid #e2e8f0;
  background: #ffffff;
  overflow-y: auto;
  box-sizing: border-box;
}

.palette-title {
  font-size: 13px;
  font-weight: 600;
  color: #1f2937;
}

.palette-hint {
  margin: 2px 0 10px;
  font-size: 11px;
  color: #94a3b8;
}

.palette-item {
  display: flex;
  align-items: flex-start;
  gap: 8px;
  padding: 8px;
  margin-bottom: 8px;
  border: 1px solid #e2e8f0;
  border-left: 3px solid var(--palette-color, #607d8b);
  border-radius: 8px;
  background: #ffffff;
  cursor: grab;
  transition: box-shadow 0.15s ease, border-color 0.15s ease;
  user-select: none;
}

.palette-item:hover {
  box-shadow: 0 2px 8px rgba(15, 23, 42, 0.12);
  border-color: var(--palette-color, #607d8b);
}

.palette-item:active {
  cursor: grabbing;
}

.palette-item.is-disabled {
  opacity: 0.45;
  cursor: not-allowed;
}

.palette-icon {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 28px;
  height: 28px;
  border-radius: 6px;
  flex: none;
  color: var(--palette-color, #607d8b);
  background: color-mix(in srgb, var(--palette-color, #607d8b) 14%, transparent);
}

.palette-text {
  min-width: 0;
}

.palette-name {
  font-size: 13px;
  font-weight: 600;
  color: #1f2937;
}

.palette-desc {
  margin-top: 2px;
  font-size: 11px;
  color: #64748b;
  line-height: 1.4;
}

.palette-note {
  margin-top: 12px;
  font-size: 11px;
  color: #94a3b8;
  line-height: 1.5;
}
</style>
