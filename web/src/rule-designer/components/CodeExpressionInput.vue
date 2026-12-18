<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import {
  EditorState,
  Prec,
  RangeSetBuilder,
  type Extension,
  type Range,
} from '@codemirror/state'
import {
  Decoration,
  EditorView,
  ViewPlugin,
  keymap,
  placeholder as cmPlaceholder,
  type DecorationSet,
  type ViewUpdate,
} from '@codemirror/view'
import { defaultKeymap } from '@codemirror/commands'
import {
  autocompletion,
  closeBrackets,
  closeBracketsKeymap,
  completionKeymap,
  type CompletionContext,
  type CompletionResult,
} from '@codemirror/autocomplete'
import {
  EXPRESSION_KEYWORDS,
  nextNonSpaceChar,
  previousNonSpaceChar,
  tokenizeExpression,
  type ExpressionToken,
} from '../expressions/tokenizer'
import type { ExpressionCompletionOption } from '../expressions/completions'

const props = withDefaults(
  defineProps<{
    modelValue: string
    singleLine?: boolean
    autofocus?: boolean
    placeholder?: string
    disabled?: boolean
    ariaLabel?: string
    completions?: ExpressionCompletionOption[]
  }>(),
  {
    singleLine: false,
    autofocus: false,
    placeholder: '',
    disabled: false,
    ariaLabel: '',
    completions: () => [],
  },
)

const emit = defineEmits<{
  (e: 'update:modelValue', value: string): void
  (e: 'commit'): void
  (e: 'cancel'): void
  (e: 'blur'): void
}>()

const host = ref<HTMLDivElement | null>(null)
let view: EditorView | null = null

function emitChange(value: string): void {
  if (value !== props.modelValue) {
    emit('update:modelValue', value)
  }
}

function classifyToken(line: string, token: ExpressionToken): string {
  switch (token.kind) {
    case 'number':
      return 'cm-rc-number'
    case 'string':
      return 'cm-rc-string'
    case 'operator':
      return 'cm-rc-operator'
    case 'punct':
      return 'cm-rc-punct'
    case 'unknown':
      return 'cm-rc-unknown'
    case 'identifier': {
      if (EXPRESSION_KEYWORDS.has(token.text)) {
        return 'cm-rc-keyword'
      }
      const next = nextNonSpaceChar(line, token.to)
      if (next === '.' && (token.text === 'fn' || token.text === 'Math' || token.text === 'input' || token.text === 'params')) {
        return 'cm-rc-namespace'
      }
      if (next === '(') {
        return 'cm-rc-function'
      }
      if (previousNonSpaceChar(line, token.from) === '.') {
        return 'cm-rc-property'
      }
      if (token.text === 'fn' || token.text === 'Math' || token.text === 'input' || token.text === 'params') {
        return 'cm-rc-namespace'
      }
      return 'cm-rc-ident'
    }
    default:
      return ''
  }
}

function buildHighlightDecorations(editorView: EditorView): DecorationSet {
  const builder = new RangeSetBuilder<Decoration>()
  const doc = editorView.state.doc
  const ranges: Range<Decoration>[] = []
  for (const { from, to } of editorView.visibleRanges) {
    let pos = from
    while (pos <= to) {
      const line = doc.lineAt(pos)
      for (const token of tokenizeExpression(line.text)) {
        const className = classifyToken(line.text, token)
        if (!className) {
          continue
        }
        ranges.push(Decoration.mark({ class: className }).range(line.from + token.from, line.from + token.to))
      }
      pos = line.to + 1
    }
  }
  // visibleRanges and tokens are already ordered, so ranges are sorted by from.
  for (const range of ranges) {
    builder.add(range.from, range.to, range.value)
  }
  return builder.finish()
}

const expressionHighlighter = ViewPlugin.fromClass(
  class {
    decorations: DecorationSet

    constructor(editorView: EditorView) {
      this.decorations = buildHighlightDecorations(editorView)
    }

    update(update: ViewUpdate): void {
      if (update.docChanged || update.viewportChanged) {
        this.decorations = buildHighlightDecorations(update.view)
      }
    }
  },
  {
    decorations: (plugin) => plugin.decorations,
  },
)

function completionSource(context: CompletionContext): CompletionResult | null {
  const options = props.completions ?? []
  if (options.length === 0) {
    return null
  }
  const word = context.matchBefore(/[A-Za-z0-9_.]*/)
  if (!word || (word.from === word.to && !context.explicit)) {
    return null
  }
  return {
    from: word.from,
    options: options.map((option) => ({
      label: option.label,
      detail: option.detail,
      info: option.info,
      type: option.type,
      apply: option.apply,
      boost: option.boost,
    })),
  }
}

const expressionTheme = EditorView.theme({
  '.cm-tooltip-autocomplete': {
    border: '1px solid #cbd5e1',
    borderRadius: '6px',
    boxShadow: '0 6px 18px rgba(15, 23, 42, 0.16)',
    backgroundColor: '#ffffff',
    fontFamily: 'inherit',
    fontSize: '12px',
    zIndex: '9000',
  },
  '.cm-tooltip-autocomplete > ul': {
    maxHeight: '220px',
    fontFamily: 'inherit',
  },
  '.cm-tooltip-autocomplete > ul > li': {
    padding: '3px 8px',
    lineHeight: '1.5',
  },
  '.cm-tooltip-autocomplete > ul > li[aria-selected]': {
    backgroundColor: '#e3f2fd',
    color: '#0f172a',
  },
  '.cm-completionDetail': {
    marginLeft: '8px',
    color: '#64748b',
    fontStyle: 'normal',
    fontSize: '11px',
  },
  '.cm-completionInfo': {
    padding: '6px 10px',
    maxWidth: '320px',
    fontSize: '11px',
    lineHeight: '1.5',
    color: '#334155',
  },
  '.cm-tooltip': {
    backgroundColor: '#ffffff',
  },
})

function buildExtensions(): Extension[] {
  const extensions: Extension[] = [
    EditorState.tabSize.of(2),
    EditorView.updateListener.of((update) => {
      if (update.docChanged) {
        emitChange(update.state.doc.toString())
      }
    }),
    EditorView.domEventHandlers({
      blur: () => {
        emit('blur')
        return false
      },
    }),
    keymap.of(defaultKeymap),
    closeBrackets(),
    autocompletion({
      override: [completionSource],
      activateOnTyping: true,
      icons: false,
    }),
    expressionHighlighter,
    expressionTheme,
  ]

  if (props.placeholder) {
    extensions.push(cmPlaceholder(props.placeholder))
  }

  if (props.singleLine) {
    extensions.push(EditorView.lineWrapping)
    extensions.push(
      Prec.highest(
        keymap.of([
          ...completionKeymap,
          ...closeBracketsKeymap,
          {
            key: 'Enter',
            run: () => {
              emit('commit')
              view?.contentDOM.blur()
              return true
            },
          },
          {
            key: 'Escape',
            run: () => {
              emit('cancel')
              view?.contentDOM.blur()
              return true
            },
          },
        ]),
      ),
    )
    extensions.push(EditorState.transactionFilter.of((tr) => (tr.newDoc.lines > 1 ? [] : tr)))
  } else {
    extensions.push(
      Prec.highest(
        keymap.of([
          ...completionKeymap,
          ...closeBracketsKeymap,
          {
            key: 'Escape',
            run: () => {
              emit('cancel')
              view?.contentDOM.blur()
              return true
            },
          },
        ]),
      ),
    )
  }

  return extensions
}

function createView(): void {
  if (!host.value) {
    return
  }

  view = new EditorView({
    parent: host.value,
    state: EditorState.create({
      doc: props.modelValue ?? '',
      extensions: buildExtensions(),
    }),
  })

  if (props.disabled) {
    view.contentDOM.setAttribute('aria-disabled', 'true')
    view.contentDOM.style.pointerEvents = 'none'
  }

  if (props.autofocus) {
    view.focus()
  }
}

onMounted(() => {
  createView()
})

onBeforeUnmount(() => {
  view?.destroy()
  view = null
})

watch(
  () => props.modelValue,
  (value) => {
    if (!view) {
      return
    }
    const current = view.state.doc.toString()
    if (current !== (value ?? '')) {
      view.dispatch({
        changes: { from: 0, to: current.length, insert: value ?? '' },
      })
    }
  },
)

function focus(): void {
  view?.focus()
}

defineExpose({ focus })
</script>

<template>
  <div
    ref="host"
    class="code-expression-input"
    :class="{ 'is-single-line': singleLine, 'is-disabled': disabled }"
    :aria-label="ariaLabel || undefined"
  ></div>
</template>

<style scoped>
.code-expression-input {
  min-width: 120px;
  font-family: 'JetBrains Mono', Consolas, 'Courier New', monospace;
  font-size: 12px;
  line-height: 1.5;
  color: #0f172a;
  background: #ffffff;
  border: 1px solid #cbd5e1;
  border-radius: 4px;
  overflow: visible;
  transition: border-color 0.15s ease, box-shadow 0.15s ease;
}

.code-expression-input:focus-within {
  border-color: #1976d2;
  box-shadow: 0 0 0 2px rgba(25, 118, 210, 0.18);
}

.code-expression-input.is-single-line {
  border-color: transparent;
  border-radius: 0;
  box-shadow: none;
}

.code-expression-input.is-single-line:focus-within {
  border-color: transparent;
  box-shadow: none;
}

.code-expression-input.is-disabled {
  opacity: 0.6;
}

:deep(.cm-editor) {
  background: transparent;
  outline: none;
  border-radius: 4px;
}

:deep(.cm-editor.cm-focused) {
  outline: none;
}

:deep(.cm-scroller) {
  font-family: inherit;
  line-height: inherit;
  padding: 0;
}

.code-expression-input.is-single-line :deep(.cm-scroller) {
  overflow-x: hidden;
  overflow-y: hidden;
  white-space: pre;
}

:deep(.cm-content) {
  padding: 0;
  min-height: 0;
  caret-color: #1976d2;
}

:deep(.cm-line) {
  padding: 0;
}

:deep(.cm-placeholder) {
  color: #94a3b8;
}

:deep(.cm-rc-number) {
  color: #b45309;
}

:deep(.cm-rc-string) {
  color: #15803d;
}

:deep(.cm-rc-keyword) {
  color: #7c3aed;
  font-weight: 600;
}

:deep(.cm-rc-namespace) {
  color: #0369a1;
  font-weight: 600;
}

:deep(.cm-rc-function) {
  color: #0f766e;
}

:deep(.cm-rc-property) {
  color: #1d4ed8;
}

:deep(.cm-rc-ident) {
  color: #334155;
}

:deep(.cm-rc-operator) {
  color: #be123c;
}

:deep(.cm-rc-punct) {
  color: #64748b;
}

:deep(.cm-rc-unknown) {
  color: #dc2626;
  text-decoration: wavy underline;
}
</style>
