<script setup lang="ts">
import { computed } from 'vue'
import BaseNodeWrapper from './BaseNodeWrapper.vue'
import { useDesignerStore } from '../../store/useDesignerStore'
import { getOutputConfig } from '../../types/graph'

const props = defineProps<{
  id: string
  selected?: boolean
}>()

const store = useDesignerStore()
const node = computed(() => store.nodeById(props.id))
const fields = computed(() => (node.value ? getOutputConfig(node.value).outputFields ?? [] : []))
</script>

<template>
  <BaseNodeWrapper :id="id" :selected="selected">
    <div class="node-summary">
      <div class="summary-line">输出字段：{{ fields.length }} 个</div>
      <div class="summary-chips">
        <span v-for="field in fields.slice(0, 3)" :key="field" class="summary-chip">{{ field }}</span>
        <span v-if="fields.length > 3" class="summary-chip">+{{ fields.length - 3 }}</span>
        <span v-if="fields.length === 0" class="summary-muted">尚未配置输出路径</span>
      </div>
    </div>
  </BaseNodeWrapper>
</template>
