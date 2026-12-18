<script setup lang="ts">
import { computed, reactive, watch } from 'vue'
import { Notify } from 'quasar'
import { useDesignerStore } from '../store/useDesignerStore'
import type { RuleParameter } from '../types/graph'

const props = defineProps<{ modelValue: boolean }>()

const emit = defineEmits<{
  (e: 'update:modelValue', value: boolean): void
}>()

const store = useDesignerStore()

const open = computed({
  get: () => props.modelValue,
  set: (value: boolean) => emit('update:modelValue', value),
})

const RESERVED_KEYS = new Set(['input', 'fn', 'Math', 'params'])
const KEY_PATTERN = /^[A-Za-z_][A-Za-z0-9_]*$/
const TYPE_OPTIONS = ['string', 'number', 'boolean', 'string[]', 'any']

interface ParameterDraft {
  key: string
  label: string
  type: string
  required: boolean
  description: string
  defaultText: string
  /** 原样保留的未知扩展字段，保存时透传。 */
  original: Record<string, unknown>
}

const rows = reactive<ParameterDraft[]>([])

function toDraft(parameter: RuleParameter): ParameterDraft {
  const type = typeof parameter.type === 'string' && parameter.type ? parameter.type : 'string'
  const hasDefault = Object.prototype.hasOwnProperty.call(parameter, 'defaultValue')
  let defaultText = ''
  if (hasDefault) {
    const value = parameter.defaultValue
    if (type === 'string') {
      defaultText = value === null || value === undefined ? '' : String(value)
    } else if (type === 'number') {
      defaultText = value === null || value === undefined ? '' : String(value)
    } else if (type === 'boolean') {
      defaultText = value === true ? 'true' : value === false ? 'false' : ''
    } else if (type === 'string[]' && Array.isArray(value)) {
      defaultText = value.map((item) => String(item)).join(', ')
    } else if (value !== null && value !== undefined) {
      try {
        defaultText = JSON.stringify(value)
      } catch {
        defaultText = String(value)
      }
    }
  }
  const { key: _k, label: _l, type: _t, required: _r, description: _d, defaultValue: _dv, ...rest } = parameter
  return {
    key: typeof parameter.key === 'string' ? parameter.key : '',
    label: typeof parameter.label === 'string' ? parameter.label : '',
    type,
    required: parameter.required === true,
    description: typeof parameter.description === 'string' ? parameter.description : '',
    defaultText,
    original: rest,
  }
}

function loadDraft(): void {
  rows.splice(0, rows.length, ...(store.parameters.value ?? []).map(toDraft))
}

watch(
  open,
  (isOpen) => {
    if (isOpen) {
      loadDraft()
    }
  },
  { immediate: true },
)

function keyError(index: number, key: string): string | null {
  const trimmed = key.trim()
  if (!trimmed) {
    return 'key 不能为空'
  }
  if (RESERVED_KEYS.has(trimmed)) {
    return `"${trimmed}" 是保留名`
  }
  if (!KEY_PATTERN.test(trimmed)) {
    return '只能包含字母、数字、下划线且不能以数字开头'
  }
  if (rows.some((row, i) => i !== index && row.key.trim() === trimmed)) {
    return `key "${trimmed}" 重复`
  }
  return null
}

function defaultError(row: ParameterDraft): string | null {
  const text = row.defaultText.trim()
  if (row.type === 'number' && text.length > 0) {
    const value = Number(text)
    if (!Number.isFinite(value)) {
      return '默认值必须是数值'
    }
  }
  if (row.type === 'boolean' && text.length > 0 && text !== 'true' && text !== 'false') {
    return '默认值必须是 true 或 false'
  }
  if (row.type === 'any' && text.length > 0) {
    try {
      JSON.parse(text)
    } catch {
      return '默认值必须是合法 JSON'
    }
  }
  return null
}

function hasAnyError(): boolean {
  return rows.some((row, index) => keyError(index, row.key) !== null || defaultError(row) !== null)
}

function parseDefault(row: ParameterDraft): { has: boolean; value: unknown } {
  const text = row.defaultText.trim()
  if (row.type === 'string') {
    if (text.length === 0) {
      return { has: false, value: undefined }
    }
    return { has: true, value: row.defaultText }
  }
  if (text.length === 0) {
    return { has: false, value: undefined }
  }
  switch (row.type) {
    case 'number':
      return { has: true, value: Number(text) }
    case 'boolean':
      return { has: true, value: text === 'true' }
    case 'string[]':
      return {
        has: true,
        value: row.defaultText
          .split(',')
          .map((part) => part.trim())
          .filter((part) => part.length > 0),
      }
    default:
      return { has: true, value: JSON.parse(text) }
  }
}

function addRow(): void {
  let index = rows.length + 1
  let key = `param${index}`
  while (rows.some((row) => row.key === key)) {
    key = `param${++index}`
  }
  rows.push({
    key,
    label: '',
    type: 'string',
    required: false,
    description: '',
    defaultText: '',
    original: {},
  })
}

function removeRow(index: number): void {
  rows.splice(index, 1)
}

function save(): void {
  if (hasAnyError()) {
    Notify.create({ type: 'warning', message: '规则参数存在错误，请先修正标红的字段。' })
    return
  }
  const next: RuleParameter[] = rows.map((row) => {
    const result: RuleParameter = {
      ...row.original,
      key: row.key.trim(),
      label: row.label.trim() || undefined,
      type: row.type,
      required: row.required,
      description: row.description.trim() || undefined,
    }
    if (!row.label.trim()) {
      delete result.label
    }
    if (!row.description.trim()) {
      delete result.description
    }
    if (!row.required) {
      delete result.required
    }
    const parsed = parseDefault(row)
    if (parsed.has) {
      result.defaultValue = parsed.value
    } else {
      delete result.defaultValue
    }
    return result
  })
  store.setParameters(next)
  Notify.create({ type: 'positive', message: next.length > 0 ? `已保存 ${next.length} 个规则参数` : '已清空规则参数' })
  open.value = false
}
</script>

<template>
  <q-dialog v-model="open">
    <q-card class="params-dialog-card">
      <q-card-section class="params-header">
        <div class="params-heading">
          <q-icon name="tune" size="20px" color="primary" />
          <div>
            <div class="params-title">规则参数（模板变量）</div>
            <div class="params-subtitle">声明后的参数可在表达式中用 params.&lt;key&gt; 引用，运行时由外部传入覆盖默认值</div>
          </div>
        </div>
        <q-btn flat round dense icon="close" @click="open = false" />
      </q-card-section>

      <q-separator />

      <q-card-section class="params-body">
        <div v-if="rows.length === 0" class="empty-hint">
          尚未声明规则参数。例如把阶梯定价的外置参数声明为 tierSpec（string），表达式写
          <code>fn.CalcProgressiveTier(input.weight, params.tierSpec)</code>。
        </div>

        <div v-for="(row, index) in rows" :key="index" class="param-row">
          <div class="param-row-head">
            <span class="row-index">#{{ index + 1 }}</span>
            <q-input
              v-model="row.key"
              dense
              outlined
              class="param-key"
              placeholder="key（表达式 params.<key>）"
              :error="keyError(index, row.key) !== null"
              :error-message="keyError(index, row.key) ?? undefined"
            />
            <q-input v-model="row.label" dense outlined class="param-label" placeholder="显示名称 label" />
            <q-select
              v-model="row.type"
              dense
              outlined
              class="param-type"
              :options="TYPE_OPTIONS"
              placeholder="类型"
            />
            <q-toggle v-model="row.required" dense color="primary" label="必填" />
            <q-btn flat round dense size="sm" color="negative" icon="delete_outline" title="删除参数" @click="removeRow(index)" />
          </div>
          <div class="param-row-body">
            <q-input
              v-if="row.type === 'boolean'"
              v-model="row.defaultText"
              dense
              outlined
              class="param-default"
              placeholder="默认值：true / false（留空表示无默认值）"
              :error="defaultError(row) !== null"
              :error-message="defaultError(row) ?? undefined"
            />
            <q-input
              v-else
              v-model="row.defaultText"
              dense
              outlined
              class="param-default"
              :placeholder="row.type === 'string' ? '默认值（留空表示无默认值）' : row.type === 'number' ? '默认值，如 6.0（留空表示无默认值）' : row.type === 'string[]' ? '默认值，多个值用逗号分隔' : '默认值 JSON（留空表示无默认值）'"
              :error="defaultError(row) !== null"
              :error-message="defaultError(row) ?? undefined"
            />
            <q-input v-model="row.description" dense outlined class="param-desc" placeholder="说明（可选）" />
          </div>
        </div>

        <q-btn dense outline color="primary" icon="add" label="添加参数" @click="addRow" />
      </q-card-section>

      <q-separator />

      <q-card-actions align="right" class="params-actions">
        <q-btn flat label="取消" @click="open = false" />
        <q-btn unelevated color="primary" label="保存" @click="save" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<style scoped>
.params-dialog-card {
  width: 860px;
  max-width: 96vw;
  max-height: 86vh;
  display: flex;
  flex-direction: column;
}

.params-header {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 8px;
}

.params-heading {
  display: flex;
  align-items: flex-start;
  gap: 10px;
}

.params-title {
  font-size: 14px;
  font-weight: 600;
  color: #1f2937;
}

.params-subtitle {
  margin-top: 2px;
  font-size: 11px;
  color: #94a3b8;
  line-height: 1.5;
}

.params-body {
  flex: 1;
  min-height: 0;
  overflow: auto;
  display: flex;
  flex-direction: column;
  gap: 8px;
  padding: 12px 16px;
}

.empty-hint {
  font-size: 12px;
  color: #94a3b8;
  line-height: 1.6;
}

.empty-hint code {
  font-family: 'JetBrains Mono', Consolas, monospace;
  color: #0369a1;
}

.param-row {
  display: flex;
  flex-direction: column;
  gap: 6px;
  padding: 8px;
  border: 1px solid #e2e8f0;
  border-radius: 8px;
  background: #f8fafc;
}

.param-row-head {
  display: flex;
  align-items: flex-start;
  gap: 6px;
}

.row-index {
  flex: none;
  padding-top: 8px;
  font-size: 12px;
  font-weight: 700;
  color: #64748b;
  min-width: 22px;
}

.param-key {
  flex: 1.1;
  min-width: 120px;
}

.param-label {
  flex: 1;
  min-width: 100px;
}

.param-type {
  flex: 0.7;
  min-width: 100px;
}

.param-row-body {
  display: flex;
  gap: 6px;
  padding-left: 28px;
}

.param-default {
  flex: 1.2;
  min-width: 120px;
}

.param-desc {
  flex: 1;
  min-width: 100px;
}

.params-actions {
  padding: 8px 16px;
}
</style>
