using System.Text.Json;

namespace RuleCraft.Core;

public sealed class RuleValidator
{
    private static readonly HashSet<string> ReservedNames = new(StringComparer.Ordinal) { "input", "fn", "Math", "params" };

    private delegate void IssueReporter(
        string code,
        string message,
        string? nodeId = null,
        string? rowId = null,
        string? columnId = null,
        string? assignment = null,
        string? paramKey = null);

    public ValidationResult Validate(RuleDocument doc)
    {
        var errors = new List<ValidationIssue>();

        void Add(string severity, string code, string message, string? nodeId = null, string? rowId = null, string? columnId = null, string? assignment = null, string? paramKey = null)
        {
            errors.Add(new ValidationIssue
            {
                Severity = severity,
                Code = code,
                Message = message,
                NodeId = nodeId,
                RowId = rowId,
                ColumnId = columnId,
                Assignment = assignment,
                ParamKey = paramKey,
            });
        }

        void Err(string code, string message, string? nodeId = null, string? rowId = null, string? columnId = null, string? assignment = null, string? paramKey = null) =>
            Add(ValidationSeverity.Error, code, message, nodeId, rowId, columnId, assignment, paramKey);

        void Warn(string code, string message, string? nodeId = null, string? rowId = null, string? columnId = null, string? assignment = null, string? paramKey = null) =>
            Add(ValidationSeverity.Warning, code, message, nodeId, rowId, columnId, assignment, paramKey);

        if (!string.Equals(doc.EffectiveSchemaVersion, RuleDocument.CurrentSchemaVersion, StringComparison.Ordinal))
        {
            Err("SCHEMA_VERSION_UNSUPPORTED", $"不支持的 schemaVersion '{doc.EffectiveSchemaVersion}'，当前支持 {RuleDocument.CurrentSchemaVersion}。");
        }

        // 规则参数（模板变量）声明：key 唯一、为合法标识符、不与保留名冲突，默认值必须可转换为执行值。
        var parameterKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var parameter in doc.Parameters ?? Array.Empty<RuleParameter>())
        {
            var key = parameter.Key?.Trim() ?? string.Empty;
            if (key.Length == 0)
            {
                Err("PARAM_KEY_REQUIRED", "规则参数缺少 key。", paramKey: null);
                continue;
            }

            if (ReservedNames.Contains(key))
            {
                Err("PARAM_KEY_RESERVED", $"规则参数 key '{key}' 与保留名冲突。", paramKey: key);
            }
            else if (!IsValidIdentifier(key))
            {
                Err("PARAM_KEY_INVALID", $"规则参数 key '{key}' 只能包含字母、数字、下划线且不能以数字开头。", paramKey: key);
            }
            else if (!parameterKeys.Add(key))
            {
                Err("PARAM_KEY_DUPLICATE", $"规则参数 key '{key}' 重复。", paramKey: key);
            }

            if (parameter.DefaultValue is { } defaultValue && defaultValue.ValueKind != JsonValueKind.Undefined)
            {
                try
                {
                    RuleValueConverter.FromJsonElement(defaultValue);
                }
                catch (RuleExecutionException ex)
                {
                    Err("PARAM_DEFAULT_INVALID", $"规则参数 '{key}' 的默认值无效：{ex.Message}", paramKey: key.Length > 0 ? key : null);
                }
            }
        }

        var nodeById = new Dictionary<string, RuleNode>(StringComparer.Ordinal);
        var nodeOrder = new List<string>();
        foreach (var node in doc.Nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Id))
            {
                Err("NODE_ID_REQUIRED", "节点缺少 id。");
            }
            else if (nodeById.ContainsKey(node.Id))
            {
                Err("NODE_ID_DUPLICATE", $"节点 id '{node.Id}' 重复。", node.Id);
            }
            else
            {
                nodeById[node.Id] = node;
                nodeOrder.Add(node.Id);
            }

            if (!NodeTypes.Known.Contains(node.Type))
            {
                Err("NODE_TYPE_UNKNOWN", $"不支持的节点类型 '{node.Type}'。", node.Id);
            }

            if (string.IsNullOrWhiteSpace(node.Name))
            {
                Err("NODE_NAME_REQUIRED", "节点 name 不能为空。", node.Id);
            }
        }

        var inputNodes = doc.Nodes.Where(n => n.Type == NodeTypes.Input).ToList();
        var outputNodes = doc.Nodes.Where(n => n.Type == NodeTypes.Output).ToList();
        if (inputNodes.Count != 1)
        {
            Err("INPUT_NODE_COUNT", $"规则图必须恰好有 1 个 inputNode，实际为 {inputNodes.Count} 个。");
        }

        if (outputNodes.Count != 1)
        {
            Err("OUTPUT_NODE_COUNT", $"规则图必须恰好有 1 个 outputNode，实际为 {outputNodes.Count} 个。");
        }

        var adjacency = nodeOrder.ToDictionary(id => id, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        var predecessors = nodeOrder.ToDictionary(id => id, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);

        foreach (var edge in doc.Edges)
        {
            if (string.IsNullOrWhiteSpace(edge.Source) || string.IsNullOrWhiteSpace(edge.Target))
            {
                Err("EDGE_NODE_MISSING", "边缺少 source 或 target。");
                continue;
            }

            if (!nodeById.ContainsKey(edge.Source) || !nodeById.ContainsKey(edge.Target))
            {
                Err("EDGE_NODE_MISSING", $"边 {edge.Source} -> {edge.Target} 引用了不存在的节点。");
                continue;
            }

            if (edge.Source == edge.Target)
            {
                Err("EDGE_SELF_LOOP", $"节点 '{edge.Source}' 不能连接到自身。", edge.Source);
                continue;
            }

            adjacency[edge.Source].Add(edge.Target);
            predecessors[edge.Target].Add(edge.Source);
        }

        var topo = ComputeTopologicalOrder(nodeOrder, adjacency, predecessors);
        var acyclic = topo.Count == nodeOrder.Count;
        if (!acyclic)
        {
            var cyclicNodes = nodeOrder.Where(id => !topo.Contains(id)).ToList();
            Err("GRAPH_CYCLE", $"规则图中存在环路，涉及节点：{string.Join(", ", cyclicNodes)}。", cyclicNodes.FirstOrDefault());
        }

        var ancestors = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        if (acyclic)
        {
            foreach (var nodeId in topo)
            {
                var set = new HashSet<string>(StringComparer.Ordinal);
                foreach (var pred in predecessors[nodeId])
                {
                    set.Add(pred);
                    foreach (var a in ancestors[pred])
                    {
                        set.Add(a);
                    }
                }

                ancestors[nodeId] = set;
            }
        }

        if (acyclic)
        {
            var inputId = inputNodes.Count > 0 ? inputNodes[0].Id : null;
            var reachableFromInput = Bfs(inputId, adjacency);
            var canReachOutput = Bfs(outputNodes.Count > 0 ? outputNodes[0].Id : null, predecessors);

            foreach (var id in nodeOrder)
            {
                if (inputId is not null && !reachableFromInput.Contains(id))
                {
                    Warn("NODE_UNREACHABLE", $"节点 '{id}' 从 inputNode 不可达。", id);
                }

                if (outputNodes.Count > 0 && !canReachOutput.Contains(id))
                {
                    Warn("NODE_CANNOT_REACH_OUTPUT", $"节点 '{id}' 无法到达 outputNode。", id);
                }
            }
        }

        foreach (var node in doc.Nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Id) || !nodeById.ContainsKey(node.Id))
            {
                continue;
            }

            var ancestorSet = acyclic && ancestors.TryGetValue(node.Id, out var set) ? set : null;
            switch (node.Type)
            {
                case NodeTypes.Input:
                    ValidateInputNode(node, Err);
                    break;
                case NodeTypes.DecisionTable:
                    ValidateDecisionTable(node, nodeById, ancestorSet, parameterKeys, Err, Warn);
                    break;
                case NodeTypes.Expression:
                    ValidateExpressionNode(node, nodeById, ancestorSet, parameterKeys, Err);
                    break;
                case NodeTypes.Output:
                    ValidateOutputNode(node, nodeById, ancestorSet, Err);
                    break;
            }
        }

        var result = new ValidationResult();
        result.Issues.AddRange(errors);
        return result;
    }

    internal static List<string> ComputeTopologicalOrder(
        IReadOnlyList<string> nodeOrder,
        IReadOnlyDictionary<string, HashSet<string>> adjacency,
        IReadOnlyDictionary<string, HashSet<string>> predecessors)
    {
        var indexByNode = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < nodeOrder.Count; i++)
        {
            indexByNode[nodeOrder[i]] = i;
        }

        var indegree = nodeOrder.ToDictionary(id => id, id => predecessors[id].Count, StringComparer.Ordinal);
        var ready = new SortedSet<int>();
        for (var i = 0; i < nodeOrder.Count; i++)
        {
            if (indegree[nodeOrder[i]] == 0)
            {
                ready.Add(i);
            }
        }

        var order = new List<string>(nodeOrder.Count);
        while (ready.Count > 0)
        {
            var index = ready.Min;
            ready.Remove(index);
            var id = nodeOrder[index];
            order.Add(id);
            foreach (var next in adjacency[id])
            {
                indegree[next]--;
                if (indegree[next] == 0)
                {
                    ready.Add(indexByNode[next]);
                }
            }
        }

        return order;
    }

    private static HashSet<string> Bfs(string? start, IReadOnlyDictionary<string, HashSet<string>> adjacency)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        if (start is null || !adjacency.ContainsKey(start))
        {
            return visited;
        }

        var queue = new Queue<string>();
        queue.Enqueue(start);
        visited.Add(start);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var next in adjacency[current])
            {
                if (visited.Add(next))
                {
                    queue.Enqueue(next);
                }
            }
        }

        return visited;
    }

    private static void ValidateInputNode(RuleNode node, IssueReporter err)
    {
        if (!NodeConfigParser.TryReadOptional<InputNodeConfig>(node, out var config, out var configError))
        {
            err("CONFIG_INVALID", configError!, node.Id, null, null, null);
            return;
        }

        if (config?.InputSchema is null)
        {
            return;
        }

        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in config.InputSchema)
        {
            if (string.IsNullOrWhiteSpace(field.Key))
            {
                err("SCHEMA_KEY_REQUIRED", "inputSchema 字段缺少 key。", node.Id, null, null, null);
            }
            else if (!keys.Add(field.Key))
            {
                err("SCHEMA_KEY_DUPLICATE", $"inputSchema 字段 key '{field.Key}' 重复。", node.Id, null, null, null);
            }
        }
    }

    private static void ValidateDecisionTable(
        RuleNode node,
        IReadOnlyDictionary<string, RuleNode> nodeById,
        HashSet<string>? ancestors,
        IReadOnlySet<string> parameterKeys,
        IssueReporter err,
        IssueReporter warn)
    {
        if (!NodeConfigParser.TryRead<DecisionTableConfig>(node, out var config, out var configError))
        {
            err("CONFIG_INVALID", configError!, node.Id, null, null, null);
            return;
        }

        var hitPolicy = NodeConfigParser.ParseHitPolicy(config!.HitPolicy);
        if (hitPolicy is null)
        {
            err("DT_HIT_POLICY_INVALID", $"不支持的 hitPolicy '{config.HitPolicy}'，仅支持 FIRST/COLLECT。", node.Id, null, null, null);
        }

        var inputs = config.Inputs ?? new List<DecisionTableInput>();
        var outputs = config.Outputs ?? new List<DecisionTableOutput>();
        var rows = config.Rows ?? new List<DecisionTableRow>();

        if (outputs.Count == 0)
        {
            err("DT_OUTPUT_REQUIRED", "决策表至少需要一个输出列。", node.Id, null, null, null);
        }

        var inputIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var input in inputs)
        {
            if (string.IsNullOrWhiteSpace(input.Id))
            {
                err("DT_COLUMN_ID_REQUIRED", "输入列缺少 id。", node.Id);
            }
            else if (!inputIds.Add(input.Id))
            {
                err("DT_COLUMN_ID_DUPLICATE", $"输入列 id '{input.Id}' 重复。", node.Id, null, input.Id);
            }
            else if (!string.IsNullOrWhiteSpace(input.Expr))
            {
                ValidateExpression(input.Expr, node, null, input.Id, null, nodeById, ancestors, new HashSet<string>(StringComparer.Ordinal), parameterKeys, err);
            }
        }

        var outputIds = new HashSet<string>(StringComparer.Ordinal);
        var outputFields = new HashSet<string>(StringComparer.Ordinal);
        foreach (var output in outputs)
        {
            if (string.IsNullOrWhiteSpace(output.Id))
            {
                err("DT_COLUMN_ID_REQUIRED", "输出列缺少 id。", node.Id);
            }
            else if (!outputIds.Add(output.Id))
            {
                err("DT_COLUMN_ID_DUPLICATE", $"输出列 id '{output.Id}' 重复。", node.Id, null, output.Id);
            }

            if (string.IsNullOrWhiteSpace(output.Field))
            {
                err("DT_OUTPUT_FIELD_REQUIRED", $"输出列 '{output.Id}' 缺少 field。", node.Id, null, output.Id);
            }
            else if (!outputFields.Add(output.Field))
            {
                err("DT_OUTPUT_FIELD_DUPLICATE", $"输出字段 '{output.Field}' 重复。", node.Id, null, output.Id);
            }
        }

        var rowIds = new HashSet<string>(StringComparer.Ordinal);
        var hasFallbackRow = false;
        foreach (var row in rows)
        {
            if (string.IsNullOrWhiteSpace(row.Id))
            {
                err("DT_ROW_ID_REQUIRED", "决策表行缺少 id。", node.Id);
            }
            else if (!rowIds.Add(row.Id))
            {
                err("DT_ROW_ID_DUPLICATE", $"决策表行 id '{row.Id}' 重复。", node.Id, row.Id);
            }

            var rowIsUnconditional = true;
            foreach (var column in inputs)
            {
                var cell = row.Inputs is not null && row.Inputs.TryGetValue(column.Id, out var cellValue) ? cellValue : null;
                if (TableCell.IsWildcard(cell))
                {
                    continue;
                }

                rowIsUnconditional = false;
                if (TableCell.TryParseComparator(cell, out var op, out var rhs))
                {
                    if (string.IsNullOrWhiteSpace(column.Expr))
                    {
                        err("DT_WILDCARD_WITHOUT_EXPR", $"比较符单元格 '{cell!.Trim()}' 所在列 '{column.Id}' 未配置 expr。", node.Id, row.Id, column.Id);
                    }

                    if (string.IsNullOrWhiteSpace(rhs))
                    {
                        err("EXPR_SYNTAX", $"比较符 '{op}' 后缺少右操作数。", node.Id, row.Id, column.Id);
                    }
                    else
                    {
                        ValidateExpression(rhs, node, row.Id, column.Id, null, nodeById, ancestors, new HashSet<string>(StringComparer.Ordinal), parameterKeys, err);
                    }
                }
                else
                {
                    ValidateExpression(cell!, node, row.Id, column.Id, null, nodeById, ancestors, new HashSet<string>(StringComparer.Ordinal), parameterKeys, err);
                }
            }

            if (rowIsUnconditional)
            {
                hasFallbackRow = true;
            }

            foreach (var column in outputs)
            {
                var cell = row.Outputs is not null && row.Outputs.TryGetValue(column.Id, out var cellValue) ? cellValue : null;
                if (string.IsNullOrWhiteSpace(cell) || cell.Trim() == "-")
                {
                    err("DT_OUTPUT_EMPTY", $"输出单元格不能为空或通配符（行 '{row.Id}'，列 '{column.Id}'）。", node.Id, row.Id, column.Id);
                    continue;
                }

                ValidateExpression(cell, node, row.Id, column.Id, null, nodeById, ancestors, new HashSet<string>(StringComparer.Ordinal), parameterKeys, err);
            }
        }

        if (hitPolicy == HitPolicy.First && !hasFallbackRow)
        {
            warn("DT_NO_FALLBACK", "FIRST 决策表没有无条件兜底行（所有输入列均为 - 或空）。", node.Id);
        }
    }

    private static void ValidateExpressionNode(
        RuleNode node,
        IReadOnlyDictionary<string, RuleNode> nodeById,
        HashSet<string>? ancestors,
        IReadOnlySet<string> parameterKeys,
        IssueReporter err)
    {
        if (!NodeConfigParser.TryRead<ExpressionNodeConfig>(node, out var config, out var configError))
        {
            err("CONFIG_INVALID", configError!, node.Id, null, null, null);
            return;
        }

        var assignments = config!.Assignments ?? new List<AssignmentConfig>();
        if (assignments.Count == 0)
        {
            err("EXPR_ASSIGNMENTS_REQUIRED", "表达式节点至少需要一条赋值。", node.Id);
            return;
        }

        var locals = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < assignments.Count; i++)
        {
            var assignment = assignments[i];
            var label = string.IsNullOrWhiteSpace(assignment.TargetField) ? $"#{i + 1}" : assignment.TargetField;
            if (string.IsNullOrWhiteSpace(assignment.TargetField))
            {
                err("EXPR_TARGET_REQUIRED", $"第 {i + 1} 条赋值缺少 targetField。", node.Id, null, null, label);
            }
            else if (ReservedNames.Contains(assignment.TargetField) || nodeById.ContainsKey(assignment.TargetField))
            {
                err("EXPR_TARGET_RESERVED", $"targetField '{assignment.TargetField}' 与保留名或节点 id 冲突。", node.Id, null, null, label);
            }
            else if (!locals.Add(assignment.TargetField))
            {
                err("EXPR_TARGET_DUPLICATE", $"targetField '{assignment.TargetField}' 重复。", node.Id, null, null, label);
            }

            // Only previously assigned locals are visible to the current assignment.
            var visibleLocals = new HashSet<string>(locals, StringComparer.Ordinal);
            visibleLocals.Remove(assignment.TargetField);
            if (string.IsNullOrWhiteSpace(assignment.Expression))
            {
                err("EXPR_SYNTAX", $"赋值 '{label}' 的表达式不能为空。", node.Id, null, null, label);
            }
            else
            {
                ValidateExpression(assignment.Expression, node, null, null, label, nodeById, ancestors, visibleLocals, parameterKeys, err);
            }
        }
    }

    private static void ValidateOutputNode(
        RuleNode node,
        IReadOnlyDictionary<string, RuleNode> nodeById,
        HashSet<string>? ancestors,
        IssueReporter err)
    {
        if (!NodeConfigParser.TryRead<OutputNodeConfig>(node, out var config, out var configError))
        {
            err("CONFIG_INVALID", configError!, node.Id, null, null, null);
            return;
        }

        var fields = config!.OutputFields;
        if (fields is null || fields.Count == 0)
        {
            err("OUTPUT_FIELDS_REQUIRED", "outputNode 至少需要一个 outputFields 路径。", node.Id);
            return;
        }

        foreach (var rawPath in fields)
        {
            var path = rawPath?.Trim() ?? string.Empty;
            var dot = path.IndexOf('.');
            if (dot <= 0 || dot == path.Length - 1 || path.IndexOf('.', dot + 1) >= 0)
            {
                err("OUTPUT_PATH_INVALID", $"输出路径 '{rawPath}' 必须为 nodeId.field 格式。", node.Id);
                continue;
            }

            var sourceNodeId = path[..dot];
            var field = path[(dot + 1)..];
            if (!nodeById.TryGetValue(sourceNodeId, out var sourceNode))
            {
                err("OUTPUT_PATH_INVALID", $"输出路径 '{rawPath}' 引用了不存在的节点 '{sourceNodeId}'。", node.Id);
                continue;
            }

            if (ancestors is not null && !ancestors.Contains(sourceNodeId))
            {
                err("OUTPUT_PATH_INVALID", $"输出路径 '{rawPath}' 引用的节点 '{sourceNodeId}' 不是当前输出节点的祖先。", node.Id);
                continue;
            }

            if (TryGetDeclaredFields(sourceNode, out var declaredFields) && !declaredFields.Contains(field))
            {
                err("OUTPUT_PATH_INVALID", $"节点 '{sourceNodeId}' 不存在输出字段 '{field}'。", node.Id);
            }
        }
    }

    private static bool TryGetDeclaredFields(RuleNode node, out HashSet<string> fields)
    {
        fields = new HashSet<string>(StringComparer.Ordinal);
        switch (node.Type)
        {
            case NodeTypes.DecisionTable:
                if (NodeConfigParser.TryReadOptional<DecisionTableConfig>(node, out var tableConfig, out _) && tableConfig?.Outputs is not null)
                {
                    foreach (var output in tableConfig.Outputs)
                    {
                        if (!string.IsNullOrWhiteSpace(output.Field))
                        {
                            fields.Add(output.Field);
                        }
                    }

                    return true;
                }

                return false;
            case NodeTypes.Expression:
                if (NodeConfigParser.TryReadOptional<ExpressionNodeConfig>(node, out var exprConfig, out _) && exprConfig?.Assignments is not null)
                {
                    foreach (var assignment in exprConfig.Assignments)
                    {
                        if (!string.IsNullOrWhiteSpace(assignment.TargetField))
                        {
                            fields.Add(assignment.TargetField);
                        }
                    }

                    return true;
                }

                return false;
            case NodeTypes.Input:
                if (NodeConfigParser.TryReadOptional<InputNodeConfig>(node, out var inputConfig, out _) && inputConfig?.InputSchema is not null)
                {
                    foreach (var f in inputConfig.InputSchema)
                    {
                        if (!string.IsNullOrWhiteSpace(f.Key))
                        {
                            fields.Add(f.Key);
                        }
                    }

                    return true;
                }

                return false;
            default:
                return false;
        }
    }

    private static Expr? ValidateExpression(
        string text,
        RuleNode node,
        string? rowId,
        string? columnId,
        string? assignment,
        IReadOnlyDictionary<string, RuleNode> nodeById,
        HashSet<string>? ancestors,
        HashSet<string> locals,
        IReadOnlySet<string> parameterKeys,
        IssueReporter err)
    {
        Expr expr;
        try
        {
            expr = ExpressionParser.Parse(text);
        }
        catch (ExpressionSyntaxException ex)
        {
            err("EXPR_SYNTAX", $"表达式语法错误：{ex.Message}", node.Id, rowId, columnId, assignment);
            return null;
        }

        ExprSyntax.CollectCalls(expr, call =>
        {
            var fnName = ExprSyntax.TryGetStaticFunctionName(call.Callee);
            if (fnName is null)
            {
                err("EXPR_UNKNOWN_NAME", "仅支持调用 fn.* 或 Math.* 函数。", node.Id, rowId, columnId, assignment);
                return;
            }

            if (!BuiltinFunctions.TryGetMetadata(fnName, out var metadata) || metadata is null)
            {
                err("EXPR_UNKNOWN_NAME", $"未知函数 '{fnName}'。", node.Id, rowId, columnId, assignment);
                return;
            }

            if (call.Args.Count < metadata.MinArgs || call.Args.Count > metadata.MaxArgs)
            {
                err("FN_ARG_INVALID", $"函数 {fnName} 需要 {metadata.MinArgs} 个参数，实际传入 {call.Args.Count} 个。", node.Id, rowId, columnId, assignment);
            }
        });

        ExprSyntax.CollectParamRefs(expr, param =>
        {
            if (!parameterKeys.Contains(param))
            {
                err("PARAM_UNKNOWN", $"未声明的规则参数 'params.{param}'。", node.Id, rowId, columnId, assignment, param);
            }
        });

        ExprSyntax.CollectNames(expr, name =>
        {
            if (name == "input" || name == "params" || locals.Contains(name))
            {
                return;
            }

            if (nodeById.ContainsKey(name))
            {
                if (ancestors is not null && !ancestors.Contains(name))
                {
                    err("EXPR_NON_ANCESTOR", $"表达式引用了非祖先节点 '{name}'。", node.Id, rowId, columnId, assignment);
                }

                return;
            }

            err("EXPR_UNKNOWN_NAME", $"未知标识符 '{name}'。", node.Id, rowId, columnId, assignment);
        });

        return expr;
    }

    private static bool IsValidIdentifier(string name)
    {
        if (name.Length == 0 || !(char.IsLetter(name[0]) || name[0] == '_'))
        {
            return false;
        }

        for (var i = 1; i < name.Length; i++)
        {
            var c = name[i];
            if (!(char.IsLetterOrDigit(c) || c == '_'))
            {
                return false;
            }
        }

        return true;
    }
}
