using System.Diagnostics;

namespace RuleCraft.Core;

public interface IRuleExecutor
{
    ExecutionResult Execute(CompiledRuleGraph graph, RuleInput input, CancellationToken ct = default);
}

public sealed class RuleEngine : IRuleExecutor
{
    private readonly RuleEngineOptions _options;

    public RuleEngine(RuleEngineOptions? options = null)
    {
        _options = options ?? new RuleEngineOptions();
    }

    public ExecutionResult Execute(CompiledRuleGraph graph, RuleInput input, CancellationToken ct = default)
    {
        var totalWatch = Stopwatch.StartNew();
        var traces = new List<NodeTrace>();

        if (graph.TopologicalOrder.Count > _options.MaxNodes)
        {
            return Failure(traces, totalWatch, new RuleExecutionError
            {
                Code = "RULE_NODE_LIMIT",
                Message = $"规则节点数 {graph.TopologicalOrder.Count} 超过上限 {_options.MaxNodes}。",
            });
        }

        // 有效规则参数 = 声明默认值 被 外部输入覆盖；必填参数缺失时直接失败。
        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var definition in graph.Parameters.Values)
        {
            if (definition.HasDefault)
            {
                parameters[definition.Key] = definition.DefaultValue;
            }
        }

        foreach (var pair in input.Parameters)
        {
            parameters[pair.Key] = pair.Value;
        }

        foreach (var definition in graph.Parameters.Values)
        {
            if (definition.Required && (!parameters.TryGetValue(definition.Key, out var supplied) || supplied is null))
            {
                return Failure(traces, totalWatch, new RuleExecutionError
                {
                    Code = "PARAM_MISSING",
                    Message = $"缺少必填规则参数 'params.{definition.Key}'。",
                    ParamKey = definition.Key,
                });
            }
        }

        var results = new Dictionary<string, object?>(StringComparer.Ordinal);
        var executionOrder = 0;

        foreach (var node in graph.TopologicalOrder)
        {
            try
            {
                CheckLimits(ct, totalWatch, node.Id);
                var nodeWatch = Stopwatch.StartNew();
                var context = new EvaluationContext
                {
                    Input = input.Root,
                    Parameters = parameters,
                    Nodes = results,
                    NodeId = node.Id,
                };

                object? output;
                int? hitRowIndex = null;
                List<string>? hitRowIds = null;

                switch (node)
                {
                    case CompiledInputNode:
                        output = input.Root;
                        results[node.Id] = output;
                        break;

                    case CompiledDecisionTableNode table:
                        var tableResult = ExecuteDecisionTable(table, context, ct, totalWatch);
                        output = tableResult.Output;
                        hitRowIndex = tableResult.HitRowIndex;
                        hitRowIds = tableResult.HitRowIds;
                        results[node.Id] = output;
                        break;

                    case CompiledExpressionNode expression:
                        var locals = new Dictionary<string, object?>(StringComparer.Ordinal);
                        context.Locals = locals;
                        foreach (var assignment in expression.Assignments)
                        {
                            CheckLimits(ct, totalWatch, node.Id);
                            context.RowId = null;
                            context.ColumnId = null;
                            context.Assignment = assignment.TargetField;
                            locals[assignment.TargetField] = ExpressionEvaluator.Evaluate(assignment.Expr, context);
                        }

                        output = locals;
                        results[node.Id] = output;
                        break;

                    case CompiledOutputNode outputNode:
                        output = BuildOutput(outputNode, results);
                        results[node.Id] = output;
                        break;

                    default:
                        throw new RuleExecutionException("RULE_INTERNAL", $"未支持的节点类型：{node.GetType().Name}", node.Id);
                }

                nodeWatch.Stop();
                traces.Add(new NodeTrace
                {
                    NodeId = node.Id,
                    Name = node.Name,
                    Type = node.Type,
                    Order = executionOrder++,
                    Success = true,
                    ElapsedMs = nodeWatch.Elapsed.TotalMilliseconds,
                    Output = output,
                    HitRowIndex = hitRowIndex,
                    HitRowIds = hitRowIds,
                });
            }
            catch (RuleExecutionException ex)
            {
                var error = new RuleExecutionError
                {
                    Code = ex.Code,
                    Message = ex.Message,
                    NodeId = ex.NodeId ?? node.Id,
                    RowId = ex.RowId,
                    ColumnId = ex.ColumnId,
                    Assignment = ex.Assignment,
                    ParamKey = ex.ParamKey,
                };
                traces.Add(new NodeTrace
                {
                    NodeId = node.Id,
                    Name = node.Name,
                    Type = node.Type,
                    Order = executionOrder++,
                    Success = false,
                    ElapsedMs = 0,
                    Error = ex.Message,
                });
                return Failure(traces, totalWatch, error);
            }
            catch (Exception ex)
            {
                var error = new RuleExecutionError
                {
                    Code = "RULE_INTERNAL",
                    Message = ex.Message,
                    NodeId = node.Id,
                };
                traces.Add(new NodeTrace
                {
                    NodeId = node.Id,
                    Name = node.Name,
                    Type = node.Type,
                    Order = executionOrder++,
                    Success = false,
                    Error = ex.Message,
                });
                return Failure(traces, totalWatch, error);
            }
        }

        totalWatch.Stop();
        var finalOutput = results.TryGetValue(graph.OutputNode.Id, out var result) ? result : null;
        return new ExecutionResult
        {
            Success = true,
            Output = finalOutput,
            ElapsedMs = totalWatch.Elapsed.TotalMilliseconds,
            Trace = traces,
        };
    }

    private (object? Output, int? HitRowIndex, List<string>? HitRowIds) ExecuteDecisionTable(
        CompiledDecisionTableNode node,
        EvaluationContext context,
        CancellationToken ct,
        Stopwatch totalWatch)
    {
        if (node.HitPolicy == HitPolicy.First)
        {
            foreach (var row in node.Rows)
            {
                CheckLimits(ct, totalWatch, node.Id);
                if (EvaluateConditions(row, context))
                {
                    var output = EvaluateOutputs(row, context);
                    return (output, row.Index, new List<string> { row.Id });
                }
            }

            return (new Dictionary<string, object?>(StringComparer.Ordinal), null, new List<string>());
        }

        var collected = new List<object?>();
        var hitIds = new List<string>();
        foreach (var row in node.Rows)
        {
            CheckLimits(ct, totalWatch, node.Id);
            if (EvaluateConditions(row, context))
            {
                collected.Add(EvaluateOutputs(row, context));
                hitIds.Add(row.Id);
            }
        }

        return (collected, null, hitIds);
    }

    private static bool EvaluateConditions(CompiledTableRow row, EvaluationContext context)
    {
        context.RowId = row.Id;
        context.Assignment = null;
        foreach (var condition in row.Conditions)
        {
            context.ColumnId = condition.ColumnId;
            switch (condition.Kind)
            {
                case ConditionKind.Always:
                    continue;

                case ConditionKind.Compare:
                {
                    var left = ExpressionEvaluator.Evaluate(condition.LeftExpr!, context);
                    var right = ExpressionEvaluator.Evaluate(condition.RightExpr!, context);
                    if (!Compare(condition.Comparator!, left, right, context))
                    {
                        return false;
                    }

                    break;
                }

                case ConditionKind.Expression:
                {
                    var value = ExpressionEvaluator.Evaluate(condition.BoolExpr!, context);
                    if (!RuleValueLogic.ToBool(value, context, $"决策表列 '{condition.ColumnId}' 的条件"))
                    {
                        return false;
                    }

                    break;
                }
            }
        }

        return true;
    }

    private static bool Compare(string op, object? left, object? right, EvaluationContext context)
    {
        switch (op)
        {
            case "==":
                return RuleValueLogic.ValueEquals(left, right);
            case "!=":
                return !RuleValueLogic.ValueEquals(left, right);
            case ">":
                return RuleValueLogic.CompareOrdered(left, right, context, op) > 0;
            case ">=":
                return RuleValueLogic.CompareOrdered(left, right, context, op) >= 0;
            case "<":
                return RuleValueLogic.CompareOrdered(left, right, context, op) < 0;
            case "<=":
                return RuleValueLogic.CompareOrdered(left, right, context, op) <= 0;
            default:
                throw context.Error("EXPR_INTERNAL", $"未知比较符 '{op}'。");
        }
    }

    private static Dictionary<string, object?> EvaluateOutputs(CompiledTableRow row, EvaluationContext context)
    {
        var output = new Dictionary<string, object?>(StringComparer.Ordinal);
        context.RowId = row.Id;
        context.Assignment = null;
        foreach (var cell in row.Outputs)
        {
            context.ColumnId = cell.ColumnId;
            output[cell.Field] = ExpressionEvaluator.Evaluate(cell.Expr, context);
        }

        return output;
    }

    private static Dictionary<string, object?> BuildOutput(
        CompiledOutputNode outputNode,
        IReadOnlyDictionary<string, object?> results)
    {
        var output = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var path in outputNode.Paths)
        {
            if (!results.TryGetValue(path.NodeId, out var nodeResult))
            {
                throw new RuleExecutionException(
                    "OUTPUT_PATH_INVALID",
                    $"输出路径 '{path.NodeId}.{path.Field}' 的节点尚未执行或不存在。",
                    outputNode.Id);
            }

            var value = ExtractOutputField(nodeResult, path.Field, outputNode.Id);
            if (!output.TryGetValue(path.NodeId, out var bucket) || bucket is not Dictionary<string, object?> map)
            {
                map = new Dictionary<string, object?>(StringComparer.Ordinal);
                output[path.NodeId] = map;
            }

            map[path.Field] = value;
        }

        return output;
    }

    private static object? ExtractOutputField(object? nodeResult, string field, string outputNodeId)
    {
        if (nodeResult is Dictionary<string, object?> dict)
        {
            return dict.TryGetValue(field, out var value) ? value : null;
        }

        if (nodeResult is List<object?> list)
        {
            var values = new List<object?>(list.Count);
            foreach (var item in list)
            {
                if (item is Dictionary<string, object?> itemDict)
                {
                    values.Add(itemDict.TryGetValue(field, out var value) ? value : null);
                }
                else if (item is null)
                {
                    values.Add(null);
                }
                else
                {
                    throw new RuleExecutionException(
                        "OUTPUT_PATH_INVALID",
                        $"输出字段 '{field}' 所在的 COLLECT 结果包含非对象元素。",
                        outputNodeId);
                }
            }

            return values;
        }

        throw new RuleExecutionException(
            "OUTPUT_PATH_INVALID",
            $"输出字段 '{field}' 的节点结果不是对象或对象数组。",
            outputNodeId);
    }

    private void CheckLimits(CancellationToken ct, Stopwatch totalWatch, string nodeId)
    {
        if (ct.IsCancellationRequested)
        {
            throw new RuleExecutionException("RULE_CANCELLED", "规则执行已取消。", nodeId);
        }

        if (_options.TimeoutMilliseconds > 0 && totalWatch.ElapsedMilliseconds > _options.TimeoutMilliseconds)
        {
            throw new RuleExecutionException("RULE_TIMEOUT", $"规则执行超过超时上限 {_options.TimeoutMilliseconds} ms。", nodeId);
        }
    }

    private static ExecutionResult Failure(
        IReadOnlyList<NodeTrace> traces,
        Stopwatch totalWatch,
        RuleExecutionError error)
    {
        totalWatch.Stop();
        return new ExecutionResult
        {
            Success = false,
            Output = null,
            ElapsedMs = totalWatch.Elapsed.TotalMilliseconds,
            Trace = traces,
            Error = error,
        };
    }
}
