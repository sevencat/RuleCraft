using System.Text.Json.Serialization;

namespace RuleCraft.Core;

public static class ValidationSeverity
{
    public const string Error = "error";
    public const string Warning = "warning";
}

public sealed class ValidationIssue
{
    [JsonPropertyName("severity")]
    public string Severity { get; init; } = ValidationSeverity.Error;

    [JsonPropertyName("code")]
    public string Code { get; init; } = string.Empty;

    [JsonPropertyName("message")]
    public string Message { get; init; } = string.Empty;

    [JsonPropertyName("nodeId")]
    public string? NodeId { get; init; }

    [JsonPropertyName("rowId")]
    public string? RowId { get; init; }

    [JsonPropertyName("columnId")]
    public string? ColumnId { get; init; }

    [JsonPropertyName("assignment")]
    public string? Assignment { get; init; }

    /// <summary>与规则参数相关的错误（如 PARAM_UNKNOWN）携带的参数 key。</summary>
    [JsonPropertyName("paramKey")]
    public string? ParamKey { get; init; }

    public override string ToString() => $"[{Severity}] {Code}: {Message}";
}

public sealed class ValidationResult
{
    [JsonPropertyName("valid")]
    public bool Valid => Issues.All(i => i.Severity != ValidationSeverity.Error);

    [JsonPropertyName("issues")]
    public List<ValidationIssue> Issues { get; } = new();
}
