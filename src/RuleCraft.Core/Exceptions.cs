namespace RuleCraft.Core;

public sealed class RuleExecutionException : Exception
{
    public RuleExecutionException(
        string code,
        string message,
        string? nodeId = null,
        string? rowId = null,
        string? columnId = null,
        string? assignment = null,
        string? paramKey = null)
        : base(message)
    {
        Code = code;
        NodeId = nodeId;
        RowId = rowId;
        ColumnId = columnId;
        Assignment = assignment;
        ParamKey = paramKey;
    }

    public string Code { get; }

    public string? NodeId { get; }

    public string? RowId { get; }

    public string? ColumnId { get; }

    public string? Assignment { get; }

    public string? ParamKey { get; }
}

public sealed class ExpressionSyntaxException : Exception
{
    public ExpressionSyntaxException(string message, int position)
        : base($"{message}（位置 {position}）")
    {
        Position = position;
    }

    public int Position { get; }
}

public sealed class RuleCompilationException : Exception
{
    public RuleCompilationException(ValidationResult validation)
        : base("规则校验未通过：" + string.Join("；", validation.Issues
            .Where(i => i.Severity == ValidationSeverity.Error)
            .Select(i => $"[{i.Code}] {i.Message}")))
    {
        Validation = validation;
    }

    public ValidationResult Validation { get; }
}
