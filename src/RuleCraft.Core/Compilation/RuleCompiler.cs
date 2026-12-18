using System.Text.Json;

namespace RuleCraft.Core;

public interface IRuleCompiler
{
    ValidationResult Validate(RuleDocument doc);

    CompiledRuleGraph Compile(RuleDocument doc);
}

public sealed class RuleCompiler : IRuleCompiler
{
    private readonly RuleValidator _validator = new();

    public ValidationResult Validate(RuleDocument doc) => _validator.Validate(doc);

    public CompiledRuleGraph Compile(RuleDocument doc)
    {
        var validation = Validate(doc);
        if (!validation.Valid)
        {
            throw new RuleCompilationException(validation);
        }

        var nodeOrder = doc.Nodes.Select(n => n.Id).ToList();
        var adjacency = nodeOrder.ToDictionary(id => id, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        var predecessors = nodeOrder.ToDictionary(id => id, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        foreach (var edge in doc.Edges)
        {
            adjacency[edge.Source].Add(edge.Target);
            predecessors[edge.Target].Add(edge.Source);
        }

        var topoIds = RuleValidator.ComputeTopologicalOrder(nodeOrder, adjacency, predecessors);
        var compiledById = new Dictionary<string, CompiledNode>(StringComparer.Ordinal);
        foreach (var node in doc.Nodes)
        {
            compiledById[node.Id] = CompileNode(node);
        }

        var order = topoIds.Select(id => compiledById[id]).ToList();
        var outputNode = order.OfType<CompiledOutputNode>().Single();
        var parameters = new Dictionary<string, CompiledRuleParameter>(StringComparer.Ordinal);
        foreach (var parameter in doc.Parameters ?? Array.Empty<RuleParameter>())
        {
            var key = parameter.Key?.Trim() ?? string.Empty;
            if (key.Length == 0)
            {
                continue;
            }

            var hasDefault = parameter.DefaultValue is { } value && value.ValueKind != JsonValueKind.Undefined;
            var defaultValue = hasDefault ? RuleValueConverter.FromJsonElement(parameter.DefaultValue!.Value) : null;
            parameters[key] = new CompiledRuleParameter(key, hasDefault, defaultValue, parameter.Required);
        }

        return new CompiledRuleGraph(doc, order, compiledById, outputNode, parameters);
    }

    private static CompiledNode CompileNode(RuleNode node)
    {
        return node.Type switch
        {
            NodeTypes.Input => new CompiledInputNode(node.Id, node.Name),
            NodeTypes.DecisionTable => CompileDecisionTable(node),
            NodeTypes.Expression => CompileExpressionNode(node),
            NodeTypes.Output => CompileOutputNode(node),
            _ => throw new RuleCompilationException(new ValidationResult()),
        };
    }

    private static CompiledDecisionTableNode CompileDecisionTable(RuleNode node)
    {
        if (!NodeConfigParser.TryRead<DecisionTableConfig>(node, out var config, out _))
        {
            throw new InvalidOperationException("Validated decision table config could not be read.");
        }

        var hitPolicy = NodeConfigParser.ParseHitPolicy(config!.HitPolicy) ?? HitPolicy.First;
        var inputs = config.Inputs ?? new List<DecisionTableInput>();
        var outputs = config.Outputs ?? new List<DecisionTableOutput>();
        var rows = config.Rows ?? new List<DecisionTableRow>();

        var compiledOutputs = outputs.Select(o => new CompiledTableOutput(o.Id, o.Field)).ToList();
        var compiledRows = new List<CompiledTableRow>(rows.Count);
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var row = rows[rowIndex];
            var conditions = new List<CompiledCondition>(inputs.Count);
            foreach (var column in inputs)
            {
                var cell = row.Inputs is not null && row.Inputs.TryGetValue(column.Id, out var cellValue) ? cellValue : null;
                if (TableCell.IsWildcard(cell))
                {
                    conditions.Add(CompiledCondition.Always(column.Id));
                }
                else if (TableCell.TryParseComparator(cell, out var op, out var rhs))
                {
                    var left = ExpressionParser.Parse(column.Expr!);
                    var right = ExpressionParser.Parse(rhs);
                    conditions.Add(CompiledCondition.Compare(column.Id, op, left, right));
                }
                else
                {
                    conditions.Add(CompiledCondition.Expression(column.Id, ExpressionParser.Parse(cell!)));
                }
            }

            var outputCells = new List<CompiledOutputCell>(outputs.Count);
            foreach (var column in outputs)
            {
                var cell = row.Outputs is not null && row.Outputs.TryGetValue(column.Id, out var cellValue) ? cellValue : string.Empty;
                outputCells.Add(new CompiledOutputCell(column.Id, column.Field, cell!, ExpressionParser.Parse(cell!)));
            }

            compiledRows.Add(new CompiledTableRow(rowIndex, row.Id, conditions, outputCells));
        }

        return new CompiledDecisionTableNode(node.Id, node.Name, hitPolicy, compiledOutputs, compiledRows);
    }

    private static CompiledExpressionNode CompileExpressionNode(RuleNode node)
    {
        if (!NodeConfigParser.TryRead<ExpressionNodeConfig>(node, out var config, out _))
        {
            throw new InvalidOperationException("Validated expression node config could not be read.");
        }

        var assignments = (config!.Assignments ?? new List<AssignmentConfig>())
            .Select(a => new CompiledAssignment(a.TargetField, a.Expression, ExpressionParser.Parse(a.Expression)))
            .ToList();
        return new CompiledExpressionNode(node.Id, node.Name, assignments);
    }

    private static CompiledOutputNode CompileOutputNode(RuleNode node)
    {
        if (!NodeConfigParser.TryRead<OutputNodeConfig>(node, out var config, out _))
        {
            throw new InvalidOperationException("Validated output node config could not be read.");
        }

        var paths = new List<CompiledOutputPath>();
        foreach (var rawPath in config!.OutputFields ?? new List<string>())
        {
            var path = rawPath.Trim();
            var dot = path.IndexOf('.');
            paths.Add(new CompiledOutputPath(path[..dot], path[(dot + 1)..]));
        }

        return new CompiledOutputNode(node.Id, node.Name, paths);
    }
}
