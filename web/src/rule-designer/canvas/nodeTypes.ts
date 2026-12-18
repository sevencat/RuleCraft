import { markRaw, type Component } from 'vue'
import InputNode from './nodes/InputNode.vue'
import DecisionTableNode from './nodes/DecisionTableNode.vue'
import ExpressionNode from './nodes/ExpressionNode.vue'
import OutputNode from './nodes/OutputNode.vue'

/** VueFlow nodeTypes map; components are marked raw to avoid reactive component warnings. */
export const nodeTypes: Record<string, Component> = {
  inputNode: markRaw(InputNode),
  decisionTable: markRaw(DecisionTableNode),
  expressionNode: markRaw(ExpressionNode),
  outputNode: markRaw(OutputNode),
}
