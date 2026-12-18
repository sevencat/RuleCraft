using System.Text.Json;
using System.Text.Json.Serialization;

namespace RuleCraft.Core;

public sealed class RuleDocument
{
    public const string CurrentSchemaVersion = "1.0";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    [JsonPropertyName("schemaVersion")]
    public string? SchemaVersion { get; init; }

    [JsonPropertyName("nodes")]
    public IReadOnlyList<RuleNode> Nodes { get; init; } = Array.Empty<RuleNode>();

    [JsonPropertyName("edges")]
    public IReadOnlyList<RuleEdge> Edges { get; init; } = Array.Empty<RuleEdge>();

    /// <summary>
    /// 规则参数（模板变量）声明：把规则中易变的部分（如阶梯定义、最低消费、费率）外置，
    /// 由宿主在调用执行时通过 <see cref="RuleInput.Parameters"/> 提供，表达式用 <c>params.&lt;key&gt;</c> 引用。
    /// </summary>
    [JsonPropertyName("parameters")]
    public IReadOnlyList<RuleParameter> Parameters { get; init; } = Array.Empty<RuleParameter>();

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }

    public string EffectiveSchemaVersion =>
        string.IsNullOrWhiteSpace(SchemaVersion) ? CurrentSchemaVersion : SchemaVersion!;

    public static RuleDocument Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new RuleDocumentParseException("规则 JSON 不能为空。");
        }

        try
        {
            var doc = JsonSerializer.Deserialize<RuleDocument>(json, JsonOptions);
            if (doc is null)
            {
                throw new RuleDocumentParseException("规则 JSON 解析结果为空。");
            }

            return doc;
        }
        catch (JsonException ex)
        {
            throw new RuleDocumentParseException($"规则 JSON 解析失败：{ex.Message}", ex);
        }
    }
}

/// <summary>规则参数声明：key 为表达式中的 <c>params.&lt;key&gt;</c> 名称。</summary>
public sealed class RuleParameter
{
    [JsonPropertyName("key")]
    public string Key { get; init; } = string.Empty;

    [JsonPropertyName("label")]
    public string? Label { get; init; }

    /// <summary>提示类型：string / number / boolean / string[] / any，仅用于界面与文档，不强制转换。</summary>
    [JsonPropertyName("type")]
    public string? Type { get; init; }

    /// <summary>默认值（任意 JSON 值）；未提供（缺省或 undefined）表示没有默认值。</summary>
    [JsonPropertyName("defaultValue")]
    public JsonElement? DefaultValue { get; init; }

    /// <summary>true 时调用方必须提供非 null 的值，否则执行返回 PARAM_MISSING。</summary>
    [JsonPropertyName("required")]
    public bool Required { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed class RuleDocumentParseException : Exception
{
    public RuleDocumentParseException(string message) : base(message)
    {
    }

    public RuleDocumentParseException(string message, Exception inner) : base(message, inner)
    {
    }
}

public sealed class RuleNode
{
    public string Id { get; init; } = string.Empty;

    public string Type { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public NodePosition? Position { get; init; }

    public JsonElement? Config { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public sealed class NodePosition
{
    public double X { get; init; }

    public double Y { get; init; }
}

public sealed class RuleEdge
{
    public string? Id { get; init; }

    public string Source { get; init; } = string.Empty;

    public string Target { get; init; } = string.Empty;

    public string? SourceHandle { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public static class NodeTypes
{
    public const string Input = "inputNode";
    public const string DecisionTable = "decisionTable";
    public const string Expression = "expressionNode";
    public const string Output = "outputNode";

    public static readonly IReadOnlySet<string> Known = new HashSet<string>(StringComparer.Ordinal)
    {
        Input,
        DecisionTable,
        Expression,
        Output,
    };
}
