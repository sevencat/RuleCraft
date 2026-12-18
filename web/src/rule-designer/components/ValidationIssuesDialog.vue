<script setup lang="ts">
import { computed } from 'vue'
import { useDesignerStore } from '../store/useDesignerStore'
import type { ValidationIssue } from '../types/graph'

const props = defineProps<{ modelValue: boolean }>()

const emit = defineEmits<{
  (e: 'update:modelValue', value: boolean): void
}>()

const store = useDesignerStore()

const open = computed({
  get: () => props.modelValue,
  set: (value: boolean) => emit('update:modelValue', value),
})

const issues = computed<ValidationIssue[]>(() => store.validationResult.value?.issues ?? [])
const errors = computed(() => issues.value.filter((issue) => issue.severity === 'error'))
const warnings = computed(() => issues.value.filter((issue) => issue.severity !== 'error'))
const valid = computed(() => store.validationResult.value?.valid === true)

function locationText(issue: ValidationIssue): string {
  const parts: string[] = []
  if (issue.nodeId) {
    parts.push(`节点 ${issue.nodeId}`)
  }
  if (issue.rowId) {
    parts.push(`行 ${issue.rowId}`)
  }
  if (issue.columnId) {
    parts.push(`列 ${issue.columnId}`)
  }
  if (issue.assignment) {
    parts.push(`赋值 ${issue.assignment}`)
  }
  if (issue.paramKey) {
    parts.push(`参数 ${issue.paramKey}`)
  }
  return parts.join(' / ')
}

function locate(issue: ValidationIssue): void {
  if (!issue.nodeId) {
    return
  }
  emit('update:modelValue', false)
  store.openDrawer(issue.nodeId)
}
</script>

<template>
  <q-dialog v-model="open">
    <q-card class="validation-dialog-card">
      <q-card-section class="validation-header">
        <div class="validation-heading">
          <q-icon name="fact_check" size="20px" :color="valid ? 'positive' : 'negative'" />
          <div>
            <div class="validation-title">校验结果</div>
            <div class="validation-subtitle">
              {{ store.validationResult.value ? `valid: ${valid}` : '尚未校验' }}
            </div>
          </div>
        </div>
        <q-btn flat round dense icon="close" @click="open = false" />
      </q-card-section>

      <q-separator />

      <q-card-section class="validation-body">
        <div class="validation-summary">
          <q-badge :color="errors.length > 0 ? 'negative' : 'positive'" :label="`错误 ${errors.length}`" />
          <q-badge :color="warnings.length > 0 ? 'orange' : 'grey'" :label="`警告 ${warnings.length}`" />
        </div>

        <div v-if="issues.length === 0" class="validation-empty">
          <q-icon name="check_circle" color="positive" size="20px" />
          <span>校验通过，没有发现问题。</span>
        </div>

        <q-list v-else separator class="issue-list">
          <q-item v-for="(issue, index) in issues" :key="`${issue.code}-${index}`" class="issue-item">
            <q-item-section side top>
              <q-icon
                :name="issue.severity === 'error' ? 'cancel' : 'warning_amber'"
                :color="issue.severity === 'error' ? 'negative' : 'orange'"
                size="18px"
              />
            </q-item-section>
            <q-item-section>
              <q-item-label class="issue-code-line">
                <span class="issue-code">{{ issue.code }}</span>
                <span v-if="locationText(issue)" class="issue-location">{{ locationText(issue) }}</span>
              </q-item-label>
              <q-item-label caption class="issue-message">{{ issue.message }}</q-item-label>
            </q-item-section>
            <q-item-section side>
              <q-btn
                v-if="issue.nodeId"
                flat
                dense
                no-caps
                size="sm"
                color="primary"
                icon="my_location"
                label="定位"
                @click="locate(issue)"
              />
            </q-item-section>
          </q-item>
        </q-list>
      </q-card-section>

      <q-separator />

      <q-card-actions align="right" class="validation-actions">
        <q-btn flat color="primary" label="关闭" @click="open = false" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<style scoped>
.validation-dialog-card {
  width: 680px;
  max-width: 94vw;
  max-height: 82vh;
  display: flex;
  flex-direction: column;
}

.validation-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
}

.validation-heading {
  display: flex;
  align-items: center;
  gap: 10px;
}

.validation-title {
  font-size: 14px;
  font-weight: 600;
  color: #1f2937;
}

.validation-subtitle {
  margin-top: 2px;
  font-size: 11px;
  color: #94a3b8;
}

.validation-body {
  flex: 1;
  min-height: 0;
  overflow: auto;
  display: flex;
  flex-direction: column;
  gap: 10px;
}

.validation-summary {
  display: flex;
  gap: 6px;
}

.validation-empty {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 14px 4px;
  font-size: 13px;
  color: #2e7d32;
}

.issue-list {
  border: 1px solid #e2e8f0;
  border-radius: 6px;
}

.issue-item {
  align-items: flex-start;
  padding: 8px 12px;
}

.issue-code-line {
  display: flex;
  flex-wrap: wrap;
  align-items: baseline;
  gap: 8px;
}

.issue-code {
  font-family: 'JetBrains Mono', Consolas, monospace;
  font-size: 12px;
  font-weight: 600;
  color: #b71c1c;
}

.issue-location {
  font-size: 11px;
  color: #64748b;
}

.issue-message {
  font-size: 12px !important;
  color: #334155 !important;
  line-height: 1.5;
  white-space: pre-wrap;
  word-break: break-word;
}

.validation-actions {
  padding: 8px 16px;
}
</style>
