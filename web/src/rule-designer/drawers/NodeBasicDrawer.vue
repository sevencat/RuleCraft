<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useDesignerStore } from '../store/useDesignerStore'
import { getNodeMeta } from '../canvas/nodes/nodeMeta'

const store = useDesignerStore()

const DEDICATED_DRAWER_TYPES = new Set(['inputNode', 'decisionTable', 'expressionNode', 'outputNode'])

const node = computed(() => {
  const id = store.activeDrawerNodeId.value
  const current = id ? store.nodeById(id) : undefined
  // Known node types have dedicated drawers; this one is the fallback for future types.
  return current && !DEDICATED_DRAWER_TYPES.has(current.type) ? current : undefined
})

const meta = computed(() => (node.value ? getNodeMeta(node.value.type) : undefined))

const open = computed({
  get: () => node.value !== undefined,
  set: (value: boolean) => {
    if (!value) {
      store.closeDrawer()
    }
  },
})

const nameDraft = ref('')
watch(
  () => node.value?.id,
  () => {
    nameDraft.value = node.value?.name ?? ''
  },
  { immediate: true },
)

function onNameInput(value: string | number | null): void {
  const current = node.value
  if (!current) {
    return
  }
  const trimmed = String(value ?? '').trim()
  if (trimmed && trimmed !== current.name) {
    store.renameNode(current.id, trimmed)
  }
}

function commitName(): void {
  const current = node.value
  if (!current) {
    return
  }
  onNameInput(nameDraft.value)
  nameDraft.value = store.nodeById(current.id)?.name ?? nameDraft.value.trim()
}

const configPreview = computed(() => {
  if (!node.value) {
    return ''
  }
  return JSON.stringify(node.value.config ?? {}, null, 2)
})

function remove(): void {
  const current = node.value
  if (current) {
    store.removeNode(current.id)
  }
}
</script>

<template>
  <q-dialog v-model="open" position="right" full-height transition-show="slide-left" transition-hide="slide-right">
    <q-card v-if="node" class="node-drawer-card">
      <q-card-section class="drawer-header">
        <div class="drawer-heading">
          <q-icon :name="meta?.icon ?? 'widgets'" size="20px" :style="{ color: meta?.color }" />
          <div>
            <div class="drawer-title">{{ meta?.label ?? node.type }}</div>
            <div class="drawer-subtitle">节点 id：{{ node.id }}</div>
          </div>
        </div>
        <q-btn flat round dense icon="close" @click="store.closeDrawer()" />
      </q-card-section>

      <q-separator />

      <q-card-section class="drawer-body">
        <div class="field-label">节点名称</div>
        <q-input
          v-model="nameDraft"
          dense
          outlined
          placeholder="节点名称"
          @update:model-value="onNameInput"
          @keyup.enter="commitName"
          @blur="commitName"
        />

        <div class="field-label">配置摘要</div>
        <pre class="config-preview">{{ configPreview }}</pre>
        <div class="drawer-tip">名称修改立即生效；可视化配置编辑将在后续里程碑中按节点类型提供。</div>
      </q-card-section>

      <q-separator />

      <q-card-actions align="right" class="drawer-actions">
        <q-btn flat color="negative" icon="delete_outline" label="删除节点" @click="remove" />
        <q-btn flat color="primary" label="关闭" @click="store.closeDrawer()" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<style scoped>
.node-drawer-card {
  width: 380px;
  max-width: 92vw;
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

.drawer-title {
  font-size: 14px;
  font-weight: 600;
  color: #1f2937;
}

.drawer-subtitle {
  font-size: 11px;
  color: #94a3b8;
  margin-top: 2px;
}

.drawer-body {
  flex: 1;
  overflow-y: auto;
}

.field-label {
  font-size: 12px;
  font-weight: 600;
  color: #475569;
  margin: 4px 0 6px;
}

.config-preview {
  margin: 0 0 10px;
  padding: 10px;
  max-height: 260px;
  overflow: auto;
  border-radius: 6px;
  background: #0f172a;
  color: #e2e8f0;
  font-size: 11px;
  font-family: 'JetBrains Mono', Consolas, monospace;
  line-height: 1.5;
}

.drawer-tip {
  font-size: 11px;
  color: #94a3b8;
  line-height: 1.5;
}

.drawer-actions {
  padding: 8px 16px;
}
</style>
