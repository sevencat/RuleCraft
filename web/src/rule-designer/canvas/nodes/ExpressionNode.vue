<script setup lang="ts">
import { computed } from 'vue'
import BaseNodeWrapper from './BaseNodeWrapper.vue'
import { useDesignerStore } from '../../store/useDesignerStore'
import { getExpressionConfig } from '../../types/graph'

const props = defineProps<{
  id: string
  selected?: boolean
}>()

const store = useDesignerStore()
const node = computed(() => store.nodeById(props.id))
const assignments = computed(() => (node.value ? getExpressionConfig(node.value).assignments ?? [] : []))
const fieldNames = computed(() =>
  assignments.value.map((item) => item.targetField).filter((name) => name.length > 0),
)
</script>

<template>
  <BaseNodeWrapper :id="id" :selected="selected">
    <div class="node-summary">
      <div class="summary-line">赋值：{{ assignments.length }} 条</div>
      <div class="summary-chips">
        <span v-for="name in fieldNames.slice(0, 4)" :key="name" class="summary-chip summary-code">
          {{ name }}
        </span>
        <span v-if="fieldNames.length > 4" class="summary-chip">+{{ fieldNames.length - 4 }}</span>
        <span v-if="assignments.length === 0" class="summary-muted">暂无赋值</span>
      </div>
    </div>
  </BaseNodeWrapper>
</template>
