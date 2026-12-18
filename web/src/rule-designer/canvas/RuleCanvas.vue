<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted } from 'vue'
import { Notify } from 'quasar'
import { VueFlow, useVueFlow, type Connection, type EdgeMouseEvent, type NodeDragEvent, type NodeMouseEvent } from '@vue-flow/core'
import { Background } from '@vue-flow/background'
import { Controls } from '@vue-flow/controls'
import { MiniMap } from '@vue-flow/minimap'
import { useDesignerStore } from '../store/useDesignerStore'
import { nodeTypes } from './nodeTypes'
import { NODE_DRAG_MIME } from './dnd'
import { shortId } from '../protocol/ids'

const store = useDesignerStore()
const flowId = `rule-canvas-${shortId(6)}`
const { screenToFlowCoordinate, fitView } = useVueFlow(flowId)

const nodes = computed(() => store.flowNodes.value)
const edges = computed(() => store.flowEdges.value)

let pendingFit = false
let pendingFitOptions: { padding?: number; duration?: number } = {}

function fitNow(): void {
  void fitView({ padding: 0.2, duration: 0, ...pendingFitOptions })
}

function requestFit(options?: { padding?: number; duration?: number }): void {
  pendingFitOptions = options ?? {}
  pendingFit = true
  // Wait for VueFlow to measure the freshly rendered nodes before fitting.
  requestAnimationFrame(() => {
    requestAnimationFrame(() => {
      if (pendingFit) {
        pendingFit = false
        fitNow()
      }
    })
  })
}

function onNodesInitialized(): void {
  if (pendingFit) {
    pendingFit = false
    fitNow()
  }
}

function onDragOver(event: DragEvent): void {
  event.preventDefault()
  if (event.dataTransfer) {
    event.dataTransfer.dropEffect = 'move'
  }
}

function onDrop(event: DragEvent): void {
  const type = event.dataTransfer?.getData(NODE_DRAG_MIME)
  if (!type) {
    return
  }
  event.preventDefault()
  const position = screenToFlowCoordinate({ x: event.clientX, y: event.clientY })
  // Drop position is the cursor point; offset so the card appears under the pointer.
  const result = store.addNode(type, { x: position.x - 120, y: position.y - 32 })
  if (!result.ok) {
    Notify.create({ type: 'warning', message: result.reason ?? '无法添加节点' })
  }
}

function onConnect(connection: Connection): void {
  const result = store.connect(connection)
  if (!result.ok) {
    Notify.create({ type: 'warning', message: result.reason ?? '无法创建连线' })
  }
}

function onNodeClick(event: NodeMouseEvent): void {
  store.selectNode(event.node.id)
}

function onNodeDoubleClick(event: NodeMouseEvent): void {
  store.openDrawer(event.node.id)
}

function onNodeDragStop(event: NodeDragEvent): void {
  const position = event.node.computedPosition ?? event.node.position
  if (position) {
    store.updateNodePosition(event.node.id, { x: position.x, y: position.y })
  }
}

function onEdgeClick(event: EdgeMouseEvent): void {
  store.selectEdge(event.edge.id)
}

function onPaneClick(): void {
  store.selectNode(null)
  store.selectEdge(null)
}

function onKeyDown(event: KeyboardEvent): void {
  if (event.key !== 'Delete' && event.key !== 'Backspace') {
    return
  }
  const target = event.target as HTMLElement | null
  if (target) {
    const tag = target.tagName.toLowerCase()
    if (tag === 'input' || tag === 'textarea' || tag === 'select' || target.isContentEditable) {
      return
    }
  }
  if (store.selectedNodeId.value) {
    event.preventDefault()
    store.removeNode(store.selectedNodeId.value)
  } else if (store.selectedEdgeId.value) {
    event.preventDefault()
    store.removeEdge(store.selectedEdgeId.value)
  }
}

onMounted(() => {
  window.addEventListener('keydown', onKeyDown)
})

onBeforeUnmount(() => {
  window.removeEventListener('keydown', onKeyDown)
})

defineExpose({
  fitView: (options?: { padding?: number }) => requestFit(options),
})
</script>

<template>
  <div class="rule-canvas" @dragover="onDragOver" @drop="onDrop">
    <VueFlow
      :id="flowId"
      :nodes="nodes"
      :edges="edges"
      :node-types="nodeTypes"
      :delete-key-code="null"
      :min-zoom="0.2"
      :max-zoom="2.5"
      :zoom-on-double-click="false"
      :connect-on-click="false"
      fit-view-on-init
      @connect="onConnect"
      @node-click="onNodeClick"
      @node-double-click="onNodeDoubleClick"
      @node-drag-stop="onNodeDragStop"
      @edge-click="onEdgeClick"
      @pane-click="onPaneClick"
      @nodes-initialized="onNodesInitialized"
    >
      <Background pattern-color="#cbd5e1" :gap="20" :size="1" />
      <Controls :show-interactive="false" />
      <MiniMap pannable zoomable :width="180" :height="120" :offset-scale="8" />
    </VueFlow>
  </div>
</template>

<style scoped>
.rule-canvas {
  position: relative;
  width: 100%;
  height: 100%;
  min-height: 0;
  background: #f8fafc;
}

:deep(.vue-flow__minimap) {
  width: 180px;
  height: 120px;
  background: #ffffff;
  border: 1px solid #e2e8f0;
  border-radius: 6px;
  overflow: hidden;
}

:deep(.vue-flow__controls) {
  box-shadow: 0 1px 4px rgba(15, 23, 42, 0.16);
}

:deep(.vue-flow__edge.selected .vue-flow__edge-path) {
  stroke: #1976d2;
  stroke-width: 2.5;
}
</style>
