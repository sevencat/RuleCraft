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
