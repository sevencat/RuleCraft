using System.Text.Json;

namespace RuleCraft.Core;

public static class RuleValueConverter
{
    /// <summary>Numbers are always read as <see cref="decimal"/>; no double intermediate is used.</summary>
    public static object? FromJsonElement(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var obj = new Dictionary<string, object?>(StringComparer.Ordinal);
                foreach (var property in element.EnumerateObject())
                {
                    obj[property.Name] = FromJsonElement(property.Value);
                }

                return obj;
            case JsonValueKind.Array:
                var list = new List<object?>();
                foreach (var item in element.EnumerateArray())
                {
                    list.Add(FromJsonElement(item));
                }

                return list;
            case JsonValueKind.Number:
                if (element.TryGetDecimal(out var dec))
                {
                    return dec;
                }

                throw new RuleExecutionException("INPUT_NUMBER", $"输入数值超出 decimal 范围：{element.GetRawText()}");
            case JsonValueKind.String:
                return element.GetString();
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                return null;
            default:
                throw new RuleExecutionException("INPUT_UNSUPPORTED", $"不支持的 JSON 值类型：{element.ValueKind}");
        }
    }
}

public sealed class RuleInput
{
    private RuleInput(Dictionary<string, object?> root, Dictionary<string, object?> parameters)
    {
        Root = root;
        Parameters = parameters;
    }

    public Dictionary<string, object?> Root { get; }

    /// <summary>外部输入的规则参数（模板变量），表达式通过 <c>params.&lt;key&gt;</c> 引用。</summary>
    public Dictionary<string, object?> Parameters { get; }

    public static RuleInput FromJson(string json, string? parametersJson = null)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new RuleExecutionException("INPUT_INVALID", "输入 JSON 不能为空。");
        }

        using var doc = JsonDocument.Parse(json);
        var root = ReadRoot(doc.RootElement);
        return new RuleInput(root, ParseParametersJson(parametersJson));
    }

    public static RuleInput FromJsonElement(JsonElement element, JsonElement? parameters = null)
    {
        var root = ReadRoot(element);
        return new RuleInput(root, ParseParametersElement(parameters));
    }

    public static RuleInput FromDictionary(IDictionary<string, object?> values, IDictionary<string, object?>? parameters = null)
    {
        return new RuleInput(
            new Dictionary<string, object?>(values, StringComparer.Ordinal),
            parameters is null
                ? new Dictionary<string, object?>(StringComparer.Ordinal)
                : new Dictionary<string, object?>(parameters, StringComparer.Ordinal));
    }

    private static Dictionary<string, object?> ReadRoot(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new RuleExecutionException("INPUT_INVALID", "输入必须是 JSON 对象。");
        }

        if (RuleValueConverter.FromJsonElement(element) is not Dictionary<string, object?> root)
        {
            throw new RuleExecutionException("INPUT_INVALID", "输入必须是 JSON 对象。");
        }

        return root;
    }

    internal static Dictionary<string, object?> ParseParametersJson(string? parametersJson)
    {
        if (string.IsNullOrWhiteSpace(parametersJson))
        {
            return new Dictionary<string, object?>(StringComparer.Ordinal);
        }

        try
        {
            using var doc = JsonDocument.Parse(parametersJson);
            return ParseParametersElement(doc.RootElement);
        }
        catch (JsonException ex)
        {
            throw new RuleExecutionException("PARAM_INVALID", $"规则参数 JSON 解析失败：{ex.Message}");
        }
    }

    internal static Dictionary<string, object?> ParseParametersElement(JsonElement? parameters)
    {
        if (parameters is null || parameters.Value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return new Dictionary<string, object?>(StringComparer.Ordinal);
        }

        if (parameters.Value.ValueKind != JsonValueKind.Object)
        {
            throw new RuleExecutionException("PARAM_INVALID", "规则参数必须是 JSON 对象。");
        }

        try
        {
            if (RuleValueConverter.FromJsonElement(parameters.Value) is Dictionary<string, object?> map)
            {
                return map;
            }
        }
        catch (RuleExecutionException ex)
        {
            throw new RuleExecutionException("PARAM_INVALID", $"规则参数无效：{ex.Message}");
        }

        throw new RuleExecutionException("PARAM_INVALID", "规则参数必须是 JSON 对象。");
    }
}

internal sealed class EvaluationContext
{
    public required Dictionary<string, object?> Input { get; init; }

    /// <summary>合并默认值后的有效规则参数，表达式通过 params.* 访问。</summary>
    public Dictionary<string, object?> Parameters { get; init; } = new(StringComparer.Ordinal);

    public required IReadOnlyDictionary<string, object?> Nodes { get; init; }

    public Dictionary<string, object?> Locals { get; set; } = new(StringComparer.Ordinal);

    public string? NodeId { get; set; }

    public string? RowId { get; set; }

    public string? ColumnId { get; set; }

    public string? Assignment { get; set; }

    public RuleExecutionException Error(string code, string message)
    {
        return new RuleExecutionException(code, message, NodeId, RowId, ColumnId, Assignment);
    }
}

internal static class RuleValueLogic
{
    public static bool ValueEquals(object? left, object? right)
    {
        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        if (left is decimal ld && right is decimal rd)
        {
            return ld == rd;
        }

        if (left is string ls && right is string rs)
        {
            return string.Equals(ls, rs, StringComparison.Ordinal);
        }

        if (left is bool lb && right is bool rb)
        {
            return lb == rb;
        }

        return false;
    }

    public static int CompareOrdered(object? left, object? right, EvaluationContext ctx, string op)
    {
        if (left is decimal ld && right is decimal rd)
        {
            return ld.CompareTo(rd);
        }

        if (left is string ls && right is string rs)
        {
            return string.CompareOrdinal(ls, rs);
        }

        throw ctx.Error("EXPR_TYPE", $"比较运算 '{op}' 要求两侧同为数值或同为字符串，实际为 {Describe(left)} 与 {Describe(right)}。");
    }

    public static bool ToBool(object? value, EvaluationContext ctx, string usage)
    {
        if (value is bool b)
        {
            return b;
        }

        if (value is null)
        {
            return false;
        }

        throw ctx.Error("EXPR_TYPE", $"{usage} 需要布尔值，实际为 {Describe(value)}。");
    }

    public static decimal AsDecimal(object? value, EvaluationContext ctx, string usage)
    {
        if (value is decimal d)
        {
            return d;
        }

        throw ctx.Error("EXPR_TYPE", $"{usage} 需要数值，实际为 {Describe(value)}。");
    }

    public static string Describe(object? value)
    {
        return value switch
        {
            null => "null",
            decimal d => $"decimal({d.ToString(System.Globalization.CultureInfo.InvariantCulture)})",
            string s => $"string(\"{s}\")",
            bool b => b ? "bool(true)" : "bool(false)",
            Dictionary<string, object?> => "对象",
            List<object?> => "数组",
            _ => value.GetType().Name,
        };
    }
}
