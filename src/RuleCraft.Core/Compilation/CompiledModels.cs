namespace RuleCraft.Core;

public sealed class CompiledRuleGraph
{
    internal CompiledRuleGraph(
        RuleDocument document,
        IReadOnlyList<CompiledNode> topologicalOrder,
        IReadOnlyDictionary<string, CompiledNode> nodes,
        CompiledOutputNode outputNode,
        IReadOnlyDictionary<string, CompiledRuleParameter>? parameters = null)
    {
        Document = document;
        TopologicalOrder = topologicalOrder;
        Nodes = nodes;
        OutputNode = outputNode;
        Parameters = parameters ?? new Dictionary<string, CompiledRuleParameter>(StringComparer.Ordinal);
    }

    public RuleDocument Document { get; }

    public IReadOnlyList<CompiledNode> TopologicalOrder { get; }

    public IReadOnlyDictionary<string, CompiledNode> Nodes { get; }

    public CompiledOutputNode OutputNode { get; }

    /// <summary>规则参数声明（含已转换的默认值与必填标记），按 key 索引。</summary>
    public IReadOnlyDictionary<string, CompiledRuleParameter> Parameters { get; }

    public IEnumerable<CompiledDecisionTableNode> DecisionTables =>
        TopologicalOrder.OfType<CompiledDecisionTableNode>();
}

public sealed class CompiledRuleParameter
{
    internal CompiledRuleParameter(string key, bool hasDefault, object? defaultValue, bool required)
    {
        Key = key;
        HasDefault = hasDefault;
        DefaultValue = defaultValue;
        Required = required;
    }

    public string Key { get; }

    public bool HasDefault { get; }

    public object? DefaultValue { get; }

    public bool Required { get; }
}

public abstract class CompiledNode
{
    protected CompiledNode(string id, string name, string type)
    {
        Id = id;
        Name = name;
        Type = type;
    }

    public string Id { get; }

    public string Name { get; }

    public string Type { get; }
}

public sealed class CompiledInputNode : CompiledNode
{
    internal CompiledInputNode(string id, string name) : base(id, name, NodeTypes.Input)
    {
    }
}

public sealed class CompiledDecisionTableNode : CompiledNode
{
    internal CompiledDecisionTableNode(
        string id,
        string name,
        HitPolicy hitPolicy,
        IReadOnlyList<CompiledTableOutput> outputs,
        IReadOnlyList<CompiledTableRow> rows)
        : base(id, name, NodeTypes.DecisionTable)
    {
        HitPolicy = hitPolicy;
        Outputs = outputs;
        Rows = rows;
    }

    public HitPolicy HitPolicy { get; }

    public IReadOnlyList<CompiledTableOutput> Outputs { get; }

    public IReadOnlyList<CompiledTableRow> Rows { get; }
}

public sealed class CompiledTableOutput
{
    internal CompiledTableOutput(string id, string field)
    {
        Id = id;
        Field = field;
    }

    public string Id { get; }

    public string Field { get; }
}

internal enum ConditionKind
{
    Always,
    Compare,
    Expression,
}

internal sealed class CompiledCondition
{
    private CompiledCondition(
        ConditionKind kind,
        string columnId,
        string? comparator,
        Expr? leftExpr,
        Expr? rightExpr,
        Expr? boolExpr)
    {
        Kind = kind;
        ColumnId = columnId;
        Comparator = comparator;
        LeftExpr = leftExpr;
        RightExpr = rightExpr;
        BoolExpr = boolExpr;
    }

    public ConditionKind Kind { get; }

    public string ColumnId { get; }

    public string? Comparator { get; }

    public Expr? LeftExpr { get; }

    public Expr? RightExpr { get; }

    public Expr? BoolExpr { get; }

    public static CompiledCondition Always(string columnId) =>
        new(ConditionKind.Always, columnId, null, null, null, null);

    public static CompiledCondition Compare(string columnId, string comparator, Expr left, Expr right) =>
        new(ConditionKind.Compare, columnId, comparator, left, right, null);

    public static CompiledCondition Expression(string columnId, Expr boolExpr) =>
        new(ConditionKind.Expression, columnId, null, null, null, boolExpr);
}

internal sealed class CompiledOutputCell
{
    public CompiledOutputCell(string columnId, string field, string exprText, Expr expr)
    {
        ColumnId = columnId;
        Field = field;
        ExprText = exprText;
        Expr = expr;
    }

    public string ColumnId { get; }

    public string Field { get; }

    public string ExprText { get; }

    public Expr Expr { get; }
}

public sealed class CompiledTableRow
{
    internal CompiledTableRow(int index, string id, IReadOnlyList<CompiledCondition> conditions, IReadOnlyList<CompiledOutputCell> outputs)
    {
        Index = index;
        Id = id;
        Conditions = conditions;
        Outputs = outputs;
    }

    public int Index { get; }

    public string Id { get; }

    internal IReadOnlyList<CompiledCondition> Conditions { get; }

    internal IReadOnlyList<CompiledOutputCell> Outputs { get; }
}

public sealed class CompiledExpressionNode : CompiledNode
{
    internal CompiledExpressionNode(string id, string name, IReadOnlyList<CompiledAssignment> assignments)
        : base(id, name, NodeTypes.Expression)
    {
        Assignments = assignments;
    }

    public IReadOnlyList<CompiledAssignment> Assignments { get; }
}

public sealed class CompiledAssignment
{
    internal CompiledAssignment(string targetField, string exprText, Expr expr)
    {
        TargetField = targetField;
        ExprText = exprText;
        Expr = expr;
    }

    public string TargetField { get; }

    public string ExprText { get; }

    internal Expr Expr { get; }
}

public sealed class CompiledOutputNode : CompiledNode
{
    internal CompiledOutputNode(string id, string name, IReadOnlyList<CompiledOutputPath> paths)
        : base(id, name, NodeTypes.Output)
    {
        Paths = paths;
    }

    public IReadOnlyList<CompiledOutputPath> Paths { get; }
}

public sealed class CompiledOutputPath
{
    internal CompiledOutputPath(string nodeId, string field)
    {
        NodeId = nodeId;
        Field = field;
    }

    public string NodeId { get; }

    public string Field { get; }
}
