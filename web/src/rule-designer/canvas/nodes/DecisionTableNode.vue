<script setup lang="ts">
import { computed } from 'vue'
import BaseNodeWrapper from './BaseNodeWrapper.vue'
import { useDesignerStore } from '../../store/useDesignerStore'
import { getDecisionTableConfig } from '../../types/graph'

const props = defineProps<{
  id: string
  selected?: boolean
}>()

const store = useDesignerStore()
const node = computed(() => store.nodeById(props.id))
const config = computed(() => (node.value ? getDecisionTableConfig(node.value) : {}))
const hitPolicy = computed(() => (config.value.hitPolicy ?? 'FIRST').toUpperCase())
const inputCount = computed(() => config.value.inputs?.length ?? 0)
const outputCount = computed(() => config.value.outputs?.length ?? 0)
const rowCount = computed(() => config.value.rows?.length ?? 0)
const outputFields = computed(() =>
  (config.value.outputs ?? []).map((output) => output.field).filter((field) => field.length > 0),
)
</script>

<template>
  <BaseNodeWrapper :id="id" :selected="selected">
    <div class="node-summary">
      <div class="summary-line">
        {{ hitPolicy }} · {{ inputCount }} 条件 / {{ rowCount }} 行
      </div>
      <div class="summary-chips">
        <span v-for="field in outputFields.slice(0, 4)" :key="field" class="summary-chip">
          → {{ field }}
        </span>
        <span v-if="outputFields.length > 4" class="summary-chip">+{{ outputFields.length - 4 }}</span>
        <span v-if="outputCount === 0" class="summary-muted">无输出列</span>
      </div>
    </div>
  </BaseNodeWrapper>
</template>
