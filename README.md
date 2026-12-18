# RuleCraft

[![NuGet](https://img.shields.io/nuget/v/Sevencat.RuleCraft.svg?label=NuGet&color=004880)](https://www.nuget.org/packages/Sevencat.RuleCraft)
[![NuGet Downloads](https://img.shields.io/nuget/dt/Sevencat.RuleCraft.svg)](https://www.nuget.org/packages/Sevencat.RuleCraft)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](https://github.com/sevencat/RuleCraft/blob/main/LICENSE)

**RuleCraft** 是一个可嵌入 .NET 应用的轻量级规则引擎（.NET 8，仅依赖 BCL），面向 WMS / 计费场景：用 JSON 描述规则图，支持决策表、表达式、输入/输出节点与规则参数（模板变量），编译后纯内存执行，金额全程使用 `decimal`。

- **NuGet 包名**：`Sevencat.RuleCraft`
- **程序集 / 命名空间**：`RuleCraft.Core`（`net8.0`）
- **当前版本**：`1.0.0`

## 安装

```powershell
dotnet add package Sevencat.RuleCraft
```

或 ```PackageReference```：

```xml
<PackageReference Include="Sevencat.RuleCraft" Version="1.0.0" />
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

函数元数据见 `BuiltinFunctions.Metadata`。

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

示例规则：`samples/basic-billing.json`（综合计费基准样例）、`samples/complex-billing.json`（大促/非大促渠道折扣 + 阶梯定价 + 按金额打折）、`samples/template-tier.json`（阶梯参数外置模板）。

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
