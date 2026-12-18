<script setup lang="ts">
import RuleDesigner from './rule-designer/RuleDesigner.vue'
import sampleGraph from '../../samples/basic-billing.json'
import type { RuleGraph } from './rule-designer/types/graph'

const initialGraph = sampleGraph as unknown as RuleGraph
</script>

<template>
  <div class="app-shell">
    <RuleDesigner :initial-graph="initialGraph" />
  </div>
</template>
