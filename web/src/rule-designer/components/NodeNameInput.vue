<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useDesignerStore } from '../store/useDesignerStore'

const props = defineProps<{ nodeId: string }>()

const store = useDesignerStore()
const node = computed(() => store.nodeById(props.nodeId))
const draft = ref('')

watch(
  () => props.nodeId,
  () => {
    draft.value = node.value?.name ?? ''
  },
  { immediate: true },
)

function onInput(value: string | number | null): void {
  const current = node.value
  if (!current) {
    return
  }
  const trimmed = String(value ?? '').trim()
  if (trimmed && trimmed !== current.name) {
    store.renameNode(current.id, trimmed)
  }
}

function commit(): void {
  const current = node.value
  if (current) {
    draft.value = current.name
  }
}
</script>

<template>
  <q-input
    v-model="draft"
    dense
    outlined
    placeholder="节点名称"
    @update:model-value="onInput"
    @keyup.enter="commit"
    @blur="commit"
  />
</template>
