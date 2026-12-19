# RuleCraft

[![NuGet](https://img.shields.io/nuget/v/Sevencat.RuleCraft.svg?label=NuGet&color=004880)](https://www.nuget.org/packages/Sevencat.RuleCraft)
[![NuGet Downloads](https://img.shields.io/nuget/dt/Sevencat.RuleCraft.svg)](https://www.nuget.org/packages/Sevencat.RuleCraft)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](https://github.com/sevencat/RuleCraft/blob/main/LICENSE)

**RuleCraft** 是一个可嵌入 .NET 应用的轻量级规则引擎（.NET 8，仅依赖 BCL），面向 WMS / 计费场景：用 JSON 描述规则图，支持决策表、表达式、输入/输出节点与规则参数（模板变量），编译后纯内存执行，金额全程使用 `decimal`。

- **NuGet 包名**：`Sevencat.RuleCraft`
- **程序集 / 命名空间**：`RuleCraft.Core`（`net8.0`）
- **当前版本**：`1.0.1`

## 安装

```powershell
dotnet add package Sevencat.RuleCraft
```

或 ```PackageReference```：

```xml
<PackageReference Include="Sevencat.RuleCraft" Version="1.0.1" />
```

> 本库只依赖 .NET 8 BCL（`System.Text.Json`），不依赖 ASP.NET Core、EF Core 或 DI 容器。

## 快速开始

```csharp
using RuleCraft.Core;

var json = await File.ReadAllTextAsync("samples/basic-billing.json");

// 1. 解析 + 校验 + 编译
var document = RuleDocument.Parse(json);
var compiler = new RuleCompiler();
var validation = compiler.Validate(document);
if (!validation.Valid)
{
    foreach (var issue in validation.Issues.Where(i => i.Severity == ValidationSeverity.Error))
    {
        Console.WriteLine($"[{issue.Code}] {issue.Message} ({issue.NodeId}/{issue.RowId}/{issue.ColumnId})");
    }
    return;
}

var compiled = compiler.Compile(document);   // 可长期缓存复用

// 2. 准备输入并执行（数值统一按 decimal 解析）
var input = RuleInput.FromJson("""
    { "isPromo": true, "carrier": "YTO", "skus": ["SKU_VIP"], "weight": 3.5, "province": "浙江" }
    """);

var engine = new RuleEngine(new RuleEngineOptions { MaxNodes = 500, TimeoutMilliseconds = 5000 });
var result = engine.Execute(compiled, input);

if (result.Success)
{
    // result.Output 为嵌套 Dictionary<string, object?>，decimal 原样返回
    Console.WriteLine(result.Output);
}
else
{
    Console.WriteLine($"{result.Error?.Code}: {result.Error?.Message} @ {result.Error?.NodeId}");
}

// 3. 也可以直接传字典（金额用 decimal）
var input2 = RuleInput.FromDictionary(new Dictionary<string, object?>
{
    ["isPromo"] = false,
    ["carrier"] = "SF",
    ["skus"] = new List<object?>(),
    ["weight"] = 2m,
    ["province"] = "浙江",
});
```

## 规则参数 / 模板变量

把规则中易变的部分（如阶梯定价的阶梯表、最低消费、费率）声明为顶层 `parameters`，表达式用 `params.<key>` 引用；调用方可在运行时传入 `params` 覆盖默认值，使同一份规则图作为模板服务多种配置。

```json
{
  "schemaVersion": "1.0",
  "parameters": [
    { "key": "tierSpec", "label": "阶梯定义", "type": "string", "defaultValue": "0-1:3.0, 1-5:1.5, 5-9999:1.0" },
    { "key": "minFee", "label": "最低消费", "type": "number", "defaultValue": 6.0 }
  ],
  "nodes": [
    { "id": "node_input", "type": "inputNode", "name": "输入参数",
      "config": { "inputSchema": [{ "key": "weight", "label": "计费重量(kg)", "type": "number" }] } },
    { "id": "node_tier", "type": "expressionNode", "name": "1. 模板阶梯计费",
      "config": { "assignments": [
        { "targetField": "tierFee", "expression": "fn.CalcProgressiveTier(input.weight, params.tierSpec)" },
        { "targetField": "finalFee", "expression": "Math.Round(Math.Max(tierFee, params.minFee), 2)" }
      ] } },
    { "id": "node_output", "type": "outputNode", "name": "最终输出",
      "config": { "outputFields": ["node_tier.tierFee", "node_tier.finalFee"] } }
  ],
  "edges": [
    { "source": "node_input", "target": "node_tier" },
    { "source": "node_tier", "target": "node_output" }
  ]
}
```

```csharp
// 不传参数：使用规则声明的默认值
var defaultRun = RuleInput.FromJson("""{ "weight": 3.5 }""");

// 传入参数：覆盖默认值（未传入的键仍使用默认值）
var customRun = RuleInput.FromJson("""{ "weight": 3.5 }""",
    """{ "tierSpec": "0-1:4.0, 1-9999:2.0", "minFee": 10 }""");

var result2 = engine.Execute(compiled, customRun);
```

- 参数 `key` 必填、唯一，须为合法标识符，不能使用保留名 `input`、`fn`、`Math`、`params`；
- `required: true` 的参数未提供非 `null` 值时执行返回 `PARAM_MISSING`（`error.ParamKey` 定位）；
- 表达式引用未声明的 `params.<key>` 时校验报 `PARAM_UNKNOWN`（`paramKey` 定位）；
- `params` 不是 JSON 对象时抛 `RuleExecutionException("PARAM_INVALID", ...)`。

## 规则图结构

| 节点类型 | 说明 |
|---|---|
| `inputNode` | 输入参数入口，`config.inputSchema` 仅用于前端补全与测试表单 |
| `decisionTable` | 决策表，`hitPolicy` 支持 `FIRST` / `COLLECT`；输入单元格支持通配 `-`、比较模式 `> 5m`、整表达式；输出单元格为表达式 |
| `expressionNode` | 表达式节点，按 `assignments` 顺序计算 `targetField`，后续赋值可引用前面的局部字段 |
| `outputNode` | 输出节点，`outputFields` 为 `nodeId.field`，按 `{ nodeId: { field: value } }` 组装 |

表达式支持：`input.*`、`params.*`、祖先节点结果 `<nodeId>.*`、本节点局部字段、`Math.*`/`fn.*` 函数、三目 `?:`、`&&`/`||`/`!`、比较与 `decimal` 算术（`m` 后缀如 `1.2m`）。除零报 `EXPR_DIVIDE_ZERO`，类型不匹配报 `EXPR_TYPE`。

### 内置函数

| 函数 | 说明 |
|---|---|
| `fn.ContainsAny(collection, target)` | 两侧为单值或数组，存在相等值返回 `true`（字符串 ordinal、数值 decimal） |
| `fn.SumField(nodeValue, field)` | 对节点结果对象或对象数组的指定字段求和，缺失/null 计 0 |
| `fn.CalcProgressiveTier(value, spec)` | 超额累进阶梯费；`spec` 如 `"0-1:3.0, 1-5:1.5, 5-9999:1.0"`，区间左闭右开、从 0 连续递增，末段向右开放 |
| `Math.Round(value, digits)` | 四舍五入（`MidpointRounding.AwayFromZero`） |
| `Math.Min/Max/Abs/Floor/Ceiling/Truncate` | `decimal` 数值运算 |

函数元数据见 `BuiltinFunctions.Metadata`。自定义新增函数步骤见下文“自定义函数：如何新增一个内置函数”。

## 表达式解析与函数调用机制

规则中的表达式（决策表列、比较/整表达式单元格、输出单元格、表达式节点赋值）采用 **手写 Lexer → 递归下降 Parser → AST → 编译期缓存 → 静态校验 → 运行期同步求值**，不使用动态编译或反射，金额全程 `decimal`。

1. **词法分析**（`src/RuleCraft.Core/Expressions/Lexer.cs`）：
   - 数字：十进制 `digits[.digits]`，支持 `m`/`M` 后缀（如 `1.2m`、`0m`），统一按 `decimal` 解析；不支持科学计数法、十六进制、`_`；
   - 字符串：仅双引号，支持 `\"` `\\` `\n` `\r` `\t` `\uXXXX`；不支持单引号字符；
   - 标识符：`[字母/下划线][字母/数字/下划线]*`，`true`/`false`/`null` 为字面量；
   - 运算符：`==` `!=` `>=` `<=` `&&` `||` `+ - * / % ? : . , ( ) [ ]`；单独 `=`、`&`、`|` 直接报语法错误。
2. **语法分析**（`src/RuleCraft.Core/Expressions/Parser.cs`）：手写递归下降，优先级从低到高为
   `?:`（右结合）→ `||` → `&&` → `==` / `!=` → `>` `>=` `<` `<=` → `+` `-` → `*` `/` `%` → 一元 `!` `-` → 后缀 `.成员` / `[下标]` / `(参数)` → 字面量 / 标识符 / 括号。
   不支持赋值、`if`、函数定义、lambda、注释与任意方法调用；语法错误抛 `ExpressionSyntaxException`（带字符位置），校验阶段映射为 `EXPR_SYNTAX`。
3. **编译期预解析与静态校验**：`RuleCompiler.Compile` 会把图中所有表达式一次性解析成 AST 缓存进 `CompiledRuleGraph`，运行期不再解析字符串，可缓存并并发复用。`RuleValidator.ValidateExpression` 对 AST 做检查：
   - 函数调用必须写成静态形式 `fn.<name>(...)` 或 `Math.<name>(...)`（见 `ExprSyntax.TryGetStaticFunctionName`），并到 `BuiltinFunctions.Metadata` 白名单查名称与实参个数；否则报 `EXPR_UNKNOWN_NAME` / `FN_ARG_INVALID`；
   - `params.<key>` 必须在顶层 `parameters` 中声明，否则报 `PARAM_UNKNOWN`（带 `paramKey`）；
   - 变量名只能是 `input`、`params`、本节点已赋值的局部字段、祖先节点 id，否则报 `EXPR_UNKNOWN_NAME`；是节点但不是祖先报 `EXPR_NON_ANCESTOR`。
4. **运行期求值**（`src/RuleCraft.Core/Expressions/Evaluator.cs`）：
   - 标识符解析顺序：`input` → `params` → 当前表达式节点局部赋值 `Locals` → 祖先节点结果 `Nodes`；成员访问对象取字段（缺失或 `null` 上访问返回 `null`），下标支持数组（整数 `decimal`）与对象（字符串 key）；`&&`、`||`、`?:` 短路；算术用 `decimal`（`+` 两侧同为字符串时拼接），除零报 `EXPR_DIVIDE_ZERO`；
   - 函数调用 `CallExpr` 先校验静态名称，参数从左到右求值，再调用 `BuiltinFunctions.Invoke(name, args, ctx)` 按名称 `switch` 分发；错误统一通过 `ctx.Error(code, message)` 抛出并自动携带 `nodeId/rowId/columnId/assignment` 定位。
5. **前端对应实现**：`web/src/rule-designer/mock/expression.ts` 有一套同构的轻量解析/求值器，仅用于离线 Mock 校验/仿真；真实校验与执行始终由 C# `RuleCraft.Core` 负责。前端补全来自 `inputSchema`、祖先节点字段、局部赋值、`parameters` 与 `web/src/rule-designer/constants/functions.ts` 的函数元数据（与 `BuiltinFunctions.Metadata` 保持同步）。

## 自定义函数：如何新增一个内置函数

目前函数是**编译进 `RuleCraft.Core` 的白名单**（`fn.*` / `Math.*`），v1 不提供运行期注册/插件 API；表达式只接受 `fn.X(...)` 与 `Math.X(...)` 两种静态调用形式，不能访问 CLR、文件、网络，也不能是异步的。新增一个自定义函数需要同时改 Core 与前端静态/Mock 数据，步骤如下。

示例：新增 `fn.WeightFee(weight, unitPrice)` —— 计费重量不足 1kg 按 1kg 计（向上取整）后乘以单价。

1. **在 Core 注册元数据**：`src/RuleCraft.Core/Runtime/BuiltinFunctions.cs` 的 `Metadata` 数组新增一项（名称、签名、说明、最小/最大实参个数；校验器会自动用它对名称与参数个数做静态检查）：

   ```csharp
   new FunctionMetadata("fn.WeightFee", "fn.WeightFee(weight, unitPrice) -> number",
       "计费重量不足 1kg 按 1kg 计（向上取整），返回 计费重量 × 单价。", 2, 2),
   ```

2. **在 `Invoke` 的 `switch` 中分发**（同一文件）：

   ```csharp
   "fn.WeightFee" => WeightFee(args, ctx),
   ```

3. **实现函数体**（静态私有方法）。可用的值读取与错误辅助：`RuleValueLogic.AsDecimal` / `ToBool` / `ValueEquals` / `CompareOrdered` / `Describe`；返回类型只允许 `decimal`、`string`、`bool`、`null`、`Dictionary<string, object?>`、`List<object?>`：

   ```csharp
   private static object? WeightFee(object?[] args, EvaluationContext ctx)
   {
       var weight = RuleValueLogic.AsDecimal(args[0], ctx, "fn.WeightFee 的第一个参数");
       var unitPrice = RuleValueLogic.AsDecimal(args[1], ctx, "fn.WeightFee 的第二个参数");
       if (weight < 0m || unitPrice < 0m)
       {
           // 参数类型/内容非法用 FN_ARG_INVALID；抛错时自动带节点/行/列/赋值定位
           throw ctx.Error("FN_ARG_INVALID", "fn.WeightFee 的重量与单价不能为负。");
       }
       var billedWeight = Math.Ceiling(weight < 1m ? 1m : weight);
       return billedWeight * unitPrice;
   }
   ```

   约定：函数应保持纯函数（无 IO、无状态、可复现）、金额用 `decimal`、参数数量与类型不合法抛 `FN_ARG_INVALID`，运行期类型错误用 `EXPR_TYPE`；不要在函数里访问数据库或做异步等待。
4. **前端补全与 Mock 同步**：
   - 在 `web/src/rule-designer/constants/functions.ts` 的 `builtinFunctions` 中增加与 `BuiltinFunctions.Metadata` 完全一致的条目（`name` / `signature` / `description` / `minArgs` / `maxArgs`），供表达式补全与 Mock 校验使用；
   - 在 `web/src/rule-designer/mock/engine.ts` 的 `invokeFunction` 的 `switch` 中增加 `case 'fn.WeightFee':`，按与 C# 相同的规则校验并计算（非法时 `fail(ctx, 'FN_ARG_INVALID', ...)`）；否则 Mock 模式下会报“未知函数”或行为与后端不一致；
   - 运行 `pnpm build`（`web/`）重新生成内嵌的 `samples/RuleCraft.Wms.Host/WebUI/index.html.gz`，再 `dotnet build`。
5. **补测试与文档**：
   - 在 `tests/RuleCraft.Core.Tests/ExpressionTests.cs`（或新建测试类）增加正常值、边界值、参数个数校验（`FN_ARG_INVALID`）与运行期定位断言；
   - 更新 `docs/后端设计文档.md` §5 内置函数表与 `README.md` 的内置函数表；如果新增了 `fn.*` / `Math.*` 之外的新命名空间，还需同步修改 `ExprSyntax.TryGetStaticFunctionName`（`Expressions/Ast.cs`）、`RuleValidator.ReservedNames`、`ExpressionEvaluator` 的名称解析、前端补全与高亮（一般不建议另起命名空间，沿用 `fn.` 即可）；
   - 版本升级后按 `dotnet pack` + `dotnet nuget push` 重新发布 `Sevencat.RuleCraft`。
6. **验证**：`dotnet test` 通过后，可在示例宿主测试台把规则表达式改成 `fn.WeightFee(input.weight, 2.5m)` 做一次真实校验与仿真确认。

> 如果需求是“在规则里取外部数据”而不是纯计算，不要用函数直接查库；见下文“扩展节点与后续路线”中的 `lookup` 节点与“同步函数 + 宿主预取”两种方案。

## 执行结果与错误定位

```csharp
public sealed class ExecutionResult
{
    public bool Success { get; init; }
    public object? Output { get; init; }            // 嵌套 Dictionary<string, object?>，decimal 原样
    public double ElapsedMs { get; init; }
    public IReadOnlyList<NodeTrace> Trace { get; init; }  // 已执行节点（含失败节点）
    public RuleExecutionError? Error { get; init; }       // code / message / nodeId / rowId / columnId / assignment / paramKey
}
```

- 校验：`IRuleCompiler.Validate(RuleDocument)` 返回 `ValidationResult { valid, issues[] }`，每个问题带 `severity/code/message/nodeId/rowId/columnId/assignment/paramKey`；
- 执行：`RuleEngine.Execute(compiled, input, ct)` 纯内存执行，不查库、无文件/网络副作用；`MaxNodes`、`TimeoutMilliseconds`、`CancellationToken` 控制预算；
- `RuleCompiler.Validate` 与 `RuleEngine.Execute` 无状态、线程安全，`CompiledRuleGraph` 可按规则内容哈希缓存后并行复用；
- 运行时错误码：`EXPR_SYNTAX`、`EXPR_UNKNOWN_NAME`、`EXPR_TYPE`、`EXPR_DIVIDE_ZERO`、`FN_ARG_INVALID`、`PARAM_MISSING`、`PARAM_INVALID`、`RULE_TIMEOUT`、`RULE_CANCELLED`、`RULE_NODE_LIMIT` 等。

## 示例宿主与规则设计器

仓库内置可运行的示例宿主 `samples/RuleCraft.Wms.Host`（ASP.NET Core，仅引用 `RuleCraft.Core`）：

```powershell
dotnet run --project samples/RuleCraft.Wms.Host --urls http://127.0.0.1:5180
```

- 测试台：`http://127.0.0.1:5180/` —— 生成多类计费规则模板（综合计费、复杂计费、模板计费、阶梯、渠道折扣、附加费叠加、会员促销、非法规则）与测试单据，编辑规则/单据/参数 JSON 后调用本机校验与仿真；
- 内嵌规则设计器：`http://127.0.0.1:5180/rulecraft/designer` —— 前端以 gzip 嵌入资源形式打包进宿主（`DesignerPageEndpoints`），支持画布、决策表/表达式编辑器、规则参数、校验与仿真；
- 对外 API：
  - `POST /api/rule-engine/validate`，请求 `{ "graph": { ... } }`
  - `POST /api/rule-engine/simulate`，请求 `{ "graph": { ... }, "input": { ... }, "params": { ... } }`（`params` 可省略）
  - 请求体非法返回 `400` + `{ "code", "message" }`（`GRAPH_MISSING`/`GRAPH_PARSE`/`INPUT_INVALID`/`INPUT_NUMBER`/`INPUT_UNSUPPORTED`/`PARAM_INVALID`）；规则校验失败在 `simulate` 返回 `200` + `success=false` + `error.code=VALIDATION_FAILED`。

### 嵌入宿主：设计器回调、令牌注入与后端接入

设计器既可作为独立页面打开，也可被业务系统用 `<iframe>` 嵌入并接管「保存」动作（例如嵌到计费模板编辑页，把规则 JSON 写回模板）。

**1. 组件级回调（`RuleDesigner`）**

```vue
<script setup lang="ts">
import RuleDesigner from '@/rule-designer/RuleDesigner.vue'
import type { RuleGraph } from '@/rule-designer/types/graph'

function onSave(payload: { graph: RuleGraph; json: string }) {
  // 校验已通过：payload.graph 为对象，payload.json 为格式化后的规则 JSON 字符串
  // 独立页面由 App.vue 下载文件；嵌入宿主时由宿主回写业务数据
}
</script>

<template>
  <RuleDesigner :initial-graph="graph" :api-base-url="''" @save="onSave" />
</template>
```

- `save` 事件：工具栏「保存」按钮先在浏览器内调用校验接口，**校验通过才触发** `save`（参数 `{ graph, json }`）；校验失败只弹问题列表，不触发事件。
- 不再由组件内部直接下载文件：下载/写库由宿主在 `@save` 里决定（`App.vue` 的独立模式仍是下载 `rulecraft-graph.json`）。
- 也可通过 props 注入自定义 `api`（实现 `RuleEngineApi`）或 `apiBaseUrl`（默认同源 `/api/rule-engine/*`）。

**2. iframe 嵌入协议（`App.vue` 内置桥接）**

嵌入到宿主页面（`window.parent !== window`）时，`App.vue` 自动接管与父窗口的 `postMessage` 通信：

| 方向 | 消息类型 | 载荷 | 说明 |
|---|---|---|---|
| 设计器 → 宿主 | `rulecraft:ready` | 无 | iframe 挂载完成，宿主可发送初始规则与令牌 |
| 宿主 → 设计器 | `rulecraft:init` | `{ graph, token }` | `graph` 可为对象或 JSON 字符串（空则新画布）；`token` 为登录令牌，后续校验/仿真请求自动带 `Authorization: Bearer <token>` |
| 设计器 → 宿主 | `rulecraft:loaded` | 无 | 初始规则已载入并重建画布（宿主可据此关闭 loading） |
| 设计器 → 宿主 | `rulecraft:save` | `{ graph, json }` | 用户保存且校验通过；宿主负责回写业务数据或关闭弹窗 |

宿主侧最小示例：

```ts
// 打开 iframe 弹窗后监听 message
window.addEventListener('message', (event: MessageEvent) => {
  if (event.source !== iframeEl.contentWindow) return
  const data = event.data as { type?: string; graph?: unknown; json?: string; token?: string }
  if (data.type === 'rulecraft:ready') {
    // 回发模板现有规则与登录令牌；token 会注入到规则引擎请求头
    iframeEl.contentWindow?.postMessage(
      { type: 'rulecraft:init', graph: currentRuleGraph, token: getToken() },
      '*',
    )
  } else if (data.type === 'rulecraft:save') {
    // 校验已通过：回写 ruleDocJson 到模板/表单
    saveTemplateRule(data.json!)
  }
})
```

- 未注入 `token` 时请求不带 `Authorization` 头，适合无鉴权的公开宿主或本地开发；
- 初始规则为空时设计器展示空画布，可用左侧节点库拖拽或工具栏「导入」加载 JSON；
- `rulecraft:init` 每次都会重建设计器实例（`RuleDesigner` 的 `key` 递增），重复打开不会沿用上一次的编辑状态。

**3. 后端接入（C# 宿主，任选 ASP.NET Core / 其他框架）**

设计器只依赖两个 HTTP 接口，返回体不加外层 `{ code, data }` 信封（直接返回 `RuleCraft.Core` 的结果对象），与 `samples/RuleCraft.Wms.Host` 的 `RuleEngineController` 一致：

- `POST /api/rule-engine/validate`：请求 `{ graph }`，返回 `ValidationResult`（`valid` + `issues[]`）；
- `POST /api/rule-engine/simulate`：请求 `{ graph, input, params }`，返回 `ExecutionResult`（`success`/`output`/`elapsedMs`/`trace`/`error`）；
- 失败时返回 `400` + `{ "code", "message" }`（`GRAPH_MISSING`/`GRAPH_PARSE`/`INPUT_INVALID`/`PARAM_INVALID` 等）；规则校验失败在 `simulate` 里返回 `200` + `success=false` + `error.code=VALIDATION_FAILED`；
- 若宿主开启登录鉴权（如 `Authorization: Bearer <token>`），在接口上做登录/权限校验即可，设计器会通过 `rulecraft:init.token` 自动带上令牌。

核心实现只需把 `RuleCraft.Core` 接起来：

```csharp
// DI 单例：编译器/引擎无状态，可复用
services.AddSingleton<IRuleCompiler, RuleCompiler>();
services.AddSingleton<IRuleExecutor>(_ => new RuleEngine(new RuleEngineOptions
{
    MaxNodes = 500,
    TimeoutMilliseconds = 5000,
}));

// 校验：收到 graph 后直接 RuleDocument.Parse + Validate
var document = RuleDocument.Parse(graphJson);
var validation = compiler.Validate(document);   // 返回给前端 ValidationResult

// 仿真：先校验，再按内容哈希缓存编译结果并执行
var input = RuleInput.FromJson(inputJson, parametersJson); // parametersJson 可空
var compiled = compiler.Compile(document);       // 生产环境按规则内容哈希缓存编译结果
var result = engine.Execute(compiled, input);    // 返回给前端 ExecutionResult
```

保存回写由宿主自己决定（设计器不直接写库）：通常在 `@save` / `rulecraft:save` 里调用自己的业务接口，服务端保存前再跑一次 `RuleEngine.Validate`（或 `IRuleCompiler.Validate`）做服务端兜底校验，例如：

```csharp
// PUT /api/biz/billing-template/{id}/rule  { ruleDocJson, paramSchemaJson }
var doc = RuleDocument.Parse(bo.RuleDocJson);
var validation = compiler.Validate(doc);
if (!validation.Valid)
{
    var first = validation.Issues.First(i => i.Severity == ValidationSeverity.Error);
    throw new ServiceException($"规则文档校验不通过：{first.Code} {first.Message}");
}
// 校验通过后写回模板的 ruleDocJson；可从 doc.Parameters 推导参数定义同步保存
```

示例规则：`samples/basic-billing.json`（综合计费基准样例）、`samples/complex-billing.json`（大促/非大促渠道折扣 + 阶梯定价 + 按金额打折）、`samples/template-tier.json`（阶梯参数外置模板）。

## 扩展节点与后续路线

v1 的节点集合固定为 `inputNode` / `decisionTable` / `expressionNode` / `outputNode`，执行模型是“纯内存、按拓扑序无条件执行全部节点、恰好一个 `outputNode`”。以下节点/机制列在 `docs/后端设计文档.md` §14–§15 的路线图中，尚未实现，这里说明它们的定位与取舍。

### `switchNode`（条件分支）

JDM / Gorules 的 `switchNode` 是控制流分支节点，相当于 `if / else-if / else`：

- 配置为一组 `statements: [{ id, condition, isDefault }]`，每个 statement 对应一个输出 handle，出边 `sourceHandle = statement.id`；
- `hitPolicy: FIRST` 时命中第一条为真的分支，只走该分支下游；`COLLECT` 时激活所有为真分支；`isDefault` 兜底；
- 它会**决定执行路径**：未命中分支的下游节点不被求值；trace 记录命中的 statement id，供前端高亮分支；参考 `ref/jdm-editor-master/.../switch.specification.tsx` 与 `ref/zen-master/test-data/switch-node.json`。

**何时值得做**：当确实需要“多路分支连线 + 跳过未命中分支”（例如命中某分支时下游使用不同的计算节点，且未命中分支会因缺字段报错）。**当前替代方案**：用 `decisionTable`（FIRST 输出分支标记）加三元表达式/表达式节点实现，计费场景已足够。**若实现需改**：校验（statement id 唯一、非默认条件非空、`first` 恰有一个 default、`sourceHandle` 合法、分支可达性语义）、执行器（按激活边传播、跳过未激活分支、trace 记录 `hitStatementId`、多 output 节点组装规则）、前端节点与 Mock 引擎。

### `lookup` 节点与 `IDataProvider`（按需主数据）

`lookup` 节点解决 **v1 无法在规则运行时按需获取外部主数据** 的问题。v1 要求宿主把数据全部预加载进 `input`：订单、合同、仓库参数这类固定、必用、小体量的数据适合这么做；但费率卡、促销配置、合同附加条款这类**可能用不上、体量大、按 key 动态决定**的数据全部预加载会浪费资源或扩大权限面。

设计定位（`docs/后端设计文档.md` §14.2）：

- 节点配置声明 `provider`（数据源 id）、`keyExprs`（从 `input`/祖先节点提取 key 的表达式）、`fields`（返回字段列表，用于静态校验与补全）；执行结果按节点 id 写入命名空间（如 `node_rate_card.fee`），下游表达式引用；
- 执行器先收集 key 集合，**一次性**调用宿主提供的 `IDataProvider.GetBatchAsync(keys, ct)`，禁止逐行发 SQL（避免 N+1）；引擎本身仍不直接查库；
- 仿真使用宿主注册的 `MockDataProvider`/固定快照，保证“同一输入 + 同一快照”结果可复现；trace/审计记录 provider 版本、快照哈希、命中 key 数；
- 校验检查 provider 已注册、key 表达式可用、字段与 provider 元数据一致；前端新增节点类型、抽屉、字段补全与 Mock 实现。

**何时不需要**：固定主数据继续走 `input` 预加载；纯配置/常量（如阶梯表、折扣率）直接用 `parameters`（规则参数模板）或决策表；强一致计费批次若已把快照预加载进 `input`，无需再引入外部快照。

### `lookup` 能否用异步函数替代？

可以做到，但不推荐直接做“真异步函数”；更现实的是“同步函数 + 宿主预取”。三种方案对比：

| 维度 | `lookup` 节点 | 真异步函数（`await fn.Lookup(...)`） | 同步函数 + 宿主预取 |
|---|---|---|---|
| 引擎改动 | 新增节点类型与异步执行接口 | 表达式求值/执行器全链路改 async，代价大 | 基本不动执行器 |
| 表达式求值 | 保持同步 | 全部 async | 保持同步 |
| 运行时按需取数（key 动态决定） | 支持 | 支持 | 不支持（需执行前预取） |
| 批量、防 N+1 | 节点内一次 `GetBatchAsync` | 需额外预取/执行内缓存 | 宿主 prefetch 时天然批量 |
| 字段静态校验、补全 | 有（`fields` 元数据） | 弱 | 弱 |
| trace / 审计 | 节点级自然（provider、快照哈希） | 需手工塞进定位/日志 | 需手工补 |
| 规则图可视化 | 有节点，直观 | 只出现在表达式里 | 只出现在表达式里 |

真异步函数的代价：`ExpressionEvaluator` 所有 AST 节点、短路逻辑、`RuleEngine` 决策表逐行求值、异常包装与超时/取消检查都要改成 `ExecuteAsync`，并保留同步重载以防行为分叉；不能在同步 API 上 `GetAwaiter().GetResult()`（ASP.NET Core 有线程池饥饿/死锁风险）；函数“求值到哪算到哪”导致 key 集合动态且分散，批量查询难以合并；返回对象没有字段元数据，拼写错误要到运行时才暴露。

**建议**：key 集合固定、宿主能提前知道要查什么时（按承运商/省份查费率卡、仓库参数、按合同号查条款），用 **同步函数 + 宿主预取**：宿主先批量 `PrefetchAsync`，通过 `RuleInput` 扩展字典/执行上下文注入只读会话，表达式用只读同步函数读取，不查库、不 await，引擎保持纯内存可复现；key 需要运行时动态决定、跨多订单批量查、要求快照哈希审计与字段静态校验时，保留 `lookup` 节点设计。两者也可混用，但不要把表达式系统整体异步化。

### 其他值得做的后续事项

- **CI 与自动发布**：仓库目前无 `.github` 工作流；可加 `ci.yml`（`dotnet build` / `dotnet test` / `pnpm build` 校验内嵌页面一致）与 `release.yml`（push tag 时 `dotnet pack` + `dotnet nuget push`，用 secret `NUGET_API_KEY`）。
- **示例宿主的 API 契约测试**：新增 `tests/RuleCraft.Wms.Host.Tests`（`WebApplicationFactory`）覆盖 `validate`/`simulate` 的状态码与错误码、`params` 覆盖与 `PARAM_MISSING`、内嵌设计器页面 gzip/明文回退与 `ETag 304`；目前这些只靠手工验证。
- **执行审计元数据**：在结果或宿主侧补 `graphHash`、`engineVersion`（见 §14.4），便于计费批次记录“规则版本 + 图哈希 + 输入哈希 + trace”。
- **表达式步数预算**：当前超时/取消只在节点、行、赋值边界检查，单个超大表达式无法中途打断；可在求值循环中增加步数计数并在 `ExpressionEvaluator`/`BuiltinFunctions` 中检查 `RULE_TIMEOUT`/`RULE_CANCELLED`。
- **函数元数据单一来源**：`BuiltinFunctions.Metadata` 与前端 `constants/functions.ts` 目前双份维护；可由宿主提供接口下发，或加一致性校验脚本/单测。
- **批量计费示例与前端测试**：补充 `BillingRuleEvaluator.EvaluateBatch`（复用编译缓存并行）示例；为前端 `expressions/` 与 `mock/engine.ts` 增加 vitest 单测。
- **`functionNode`（Jint 沙箱）**：按 §14.1 仅做辅助逻辑，金额运算禁止放在 JS 节点，完成安全评审后再开启。

## 仓库结构

```
src/RuleCraft.Core/        规则引擎核心库（NuGet 包 Sevencat.RuleCraft 的源工程）
tests/RuleCraft.Core.Tests xUnit 测试（46 个）
samples/                   示例规则 JSON 与示例宿主 RuleCraft.Wms.Host
web/                       Vue 3 规则设计器前端（pnpm build 生成内嵌页面）
docs/                      前后端设计文档
```

测试：

```powershell
dotnet test tests/RuleCraft.Core.Tests/RuleCraft.Core.Tests.csproj
```

## 文档

- [后端设计文档](https://github.com/sevencat/RuleCraft/blob/main/docs/后端设计文档.md)：规则格式、表达式语义、决策表、函数、校验器、编译缓存、宿主集成与 API 契约
- [前端设计文档](https://github.com/sevencat/RuleCraft/blob/main/docs/前端设计文档.md)：规则协议、前端设计器、Mock 引擎与单文件打包

## 许可

[MIT](https://github.com/sevencat/RuleCraft/blob/main/LICENSE)
