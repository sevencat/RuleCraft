using System.Text.Json.Serialization;

namespace RuleCraft.Core;

public sealed class RuleEngineOptions
{
    public int MaxNodes { get; set; } = 500;

    public int TimeoutMilliseconds { get; set; } = 5000;
}

public sealed class RuleExecutionError
{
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

    [JsonPropertyName("paramKey")]
    public string? ParamKey { get; init; }
}

public sealed class NodeTrace
{
    [JsonPropertyName("nodeId")]
    public string NodeId { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;

    [JsonPropertyName("order")]
    public int Order { get; init; }

    [JsonPropertyName("success")]
    public bool Success { get; init; }

    [JsonPropertyName("elapsedMs")]
    public double ElapsedMs { get; init; }

    [JsonPropertyName("output")]
    public object? Output { get; init; }

    [JsonPropertyName("hitRowIndex")]
    public int? HitRowIndex { get; init; }

    [JsonPropertyName("hitRowIds")]
    public IReadOnlyList<string>? HitRowIds { get; init; }

    [JsonPropertyName("error")]
    public string? Error { get; init; }
}

public sealed class ExecutionResult
{
    [JsonPropertyName("success")]
    public bool Success { get; init; }

    [JsonPropertyName("output")]
    public object? Output { get; init; }

    [JsonPropertyName("elapsedMs")]
    public double ElapsedMs { get; init; }

    [JsonPropertyName("trace")]
    public IReadOnlyList<NodeTrace> Trace { get; init; } = Array.Empty<NodeTrace>();

    [JsonPropertyName("error")]
    public RuleExecutionError? Error { get; init; }
}
