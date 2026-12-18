using System.Text.Json;

namespace RuleCraft.Core;

public enum HitPolicy
{
    First,
    Collect,
}

public sealed class InputNodeConfig
{
    public List<InputFieldSchema>? InputSchema { get; set; }
}

public sealed class InputFieldSchema
{
    public string Key { get; set; } = string.Empty;

    public string? Label { get; set; }

    public string? Type { get; set; }

    public string? Description { get; set; }
}

public sealed class DecisionTableConfig
{
    public string? HitPolicy { get; set; }

    public List<DecisionTableInput>? Inputs { get; set; }

    public List<DecisionTableOutput>? Outputs { get; set; }

    public List<DecisionTableRow>? Rows { get; set; }
}

public sealed class DecisionTableInput
{
    public string Id { get; set; } = string.Empty;

    public string? Label { get; set; }

    public string? Expr { get; set; }
}

public sealed class DecisionTableOutput
{
    public string Id { get; set; } = string.Empty;

    public string? Label { get; set; }

    public string Field { get; set; } = string.Empty;
}

public sealed class DecisionTableRow
{
    public string Id { get; set; } = string.Empty;

    public Dictionary<string, string?>? Inputs { get; set; }

    public Dictionary<string, string?>? Outputs { get; set; }

    public string? Comment { get; set; }
}

public sealed class ExpressionNodeConfig
{
    public List<AssignmentConfig>? Assignments { get; set; }
}

public sealed class AssignmentConfig
{
    public string TargetField { get; set; } = string.Empty;

    public string Expression { get; set; } = string.Empty;
}

public sealed class OutputNodeConfig
{
    public List<string>? OutputFields { get; set; }
}

/// <summary>Helpers for reading typed node configs from the raw JSON element.</summary>
public static class NodeConfigParser
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static bool TryRead<T>(RuleNode node, out T? value, out string? error) where T : class
    {
        value = null;
        error = null;

        if (node.Config is null || node.Config.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            error = $"节点 {node.Id} 缺少 config。";
            return false;
        }

        try
        {
            value = JsonSerializer.Deserialize<T>(node.Config.Value, JsonOptions);
        }
        catch (JsonException ex)
        {
            error = $"节点 {node.Id} 的 config 格式无效：{ex.Message}";
            return false;
        }

        if (value is null)
        {
            error = $"节点 {node.Id} 的 config 解析结果为空。";
            return false;
        }

        return true;
    }

    public static bool TryReadOptional<T>(RuleNode node, out T? value, out string? error) where T : class
    {
        value = null;
        error = null;

        if (node.Config is null || node.Config.Value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return true;
        }

        return TryRead(node, out value, out error);
    }

    public static HitPolicy? ParseHitPolicy(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return HitPolicy.First;
        }

        return raw.Trim().ToUpperInvariant() switch
        {
            "FIRST" => HitPolicy.First,
            "COLLECT" => HitPolicy.Collect,
            _ => null,
        };
    }
}
