<script setup lang="ts">
import { computed } from 'vue'
import BaseNodeWrapper from './BaseNodeWrapper.vue'
import { useDesignerStore } from '../../store/useDesignerStore'
import { getInputConfig } from '../../types/graph'

const props = defineProps<{
  id: string
  selected?: boolean
}>()

const store = useDesignerStore()
const node = computed(() => store.nodeById(props.id))
const schema = computed(() => (node.value ? getInputConfig(node.value).inputSchema ?? [] : []))
const visibleKeys = computed(() => schema.value.slice(0, 4).map((field) => field.key).filter((key) => key.length > 0))
</script>

<template>
  <BaseNodeWrapper :id="id" :selected="selected">
    <div class="node-summary">
      <template v-if="schema.length > 0">
        <div class="summary-line">输入字段：{{ schema.length }} 个</div>
        <div class="summary-chips">
          <span v-for="key in visibleKeys" :key="key" class="summary-chip">{{ key }}</span>
          <span v-if="schema.length > visibleKeys.length" class="summary-chip">
            +{{ schema.length - visibleKeys.length }}
          </span>
        </div>
      </template>
      <div v-else class="summary-muted">接收任意 input JSON</div>
    </div>
  </BaseNodeWrapper>
</template>
