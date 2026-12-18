export interface FunctionMetadata {
  name: string
  signature: string
  description: string
  minArgs: number
  maxArgs: number
}

/** Must stay aligned with RuleCraft.Core BuiltinFunctions.Metadata. */
export const builtinFunctions: readonly FunctionMetadata[] = [
  {
    name: 'fn.ContainsAny',
    signature: 'fn.ContainsAny(collection, target) -> boolean',
    description: 'collection 与 target 可为单值或数组；存在相等值返回 true。字符串按 ordinal、数值按 decimal 比较；null 或空数组返回 false。',
    minArgs: 2,
    maxArgs: 2,
  },
  {
    name: 'fn.SumField',
    signature: 'fn.SumField(nodeValue, field) -> number',
    description: '对节点结果对象或对象数组中的指定字段求和；缺失或 null 视为 0，非数值报错。',
    minArgs: 2,
    maxArgs: 2,
  },
  {
    name: 'fn.CalcProgressiveTier',
    signature: 'fn.CalcProgressiveTier(value, spec) -> number',
    description: '超额累进阶梯费；spec 形如 "0-1:3.0, 1-5:1.5"，区间左闭右开且从 0 连续递增，最后一段向右开放；value <= 0 返回 0。',
    minArgs: 2,
    maxArgs: 2,
  },
  {
    name: 'Math.Round',
    signature: 'Math.Round(value, digits) -> number',
    description: '按四舍五入（MidpointRounding.AwayFromZero）保留 digits 位小数。',
    minArgs: 2,
    maxArgs: 2,
  },
  {
    name: 'Math.Min',
    signature: 'Math.Min(a, b) -> number',
    description: '返回两个数值中的较小值。',
    minArgs: 2,
    maxArgs: 2,
  },
  {
    name: 'Math.Max',
    signature: 'Math.Max(a, b) -> number',
    description: '返回两个数值中的较大值。',
    minArgs: 2,
    maxArgs: 2,
  },
  {
    name: 'Math.Abs',
    signature: 'Math.Abs(x) -> number',
    description: '返回数值的绝对值。',
    minArgs: 1,
    maxArgs: 1,
  },
  {
    name: 'Math.Floor',
    signature: 'Math.Floor(x) -> number',
    description: '向下取整。',
    minArgs: 1,
    maxArgs: 1,
  },
  {
    name: 'Math.Ceiling',
    signature: 'Math.Ceiling(x) -> number',
    description: '向上取整。',
    minArgs: 1,
    maxArgs: 1,
  },
  {
    name: 'Math.Truncate',
    signature: 'Math.Truncate(x) -> number',
    description: '向零取整。',
    minArgs: 1,
    maxArgs: 1,
  },
]

export const functionMetadataByName: Record<string, FunctionMetadata> = Object.fromEntries(
  builtinFunctions.map((fn) => [fn.name, fn]),
)
