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
    private RuleInput(Dictionary<string, object?> root)
    {
        Root = root;
    }

    public Dictionary<string, object?> Root { get; }

    public static RuleInput FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new RuleExecutionException("INPUT_INVALID", "输入 JSON 不能为空。");
        }

        using var doc = JsonDocument.Parse(json);
        return FromJsonElement(doc.RootElement);
    }

    public static RuleInput FromJsonElement(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new RuleExecutionException("INPUT_INVALID", "输入必须是 JSON 对象。");
        }

        if (RuleValueConverter.FromJsonElement(element) is not Dictionary<string, object?> root)
        {
            throw new RuleExecutionException("INPUT_INVALID", "输入必须是 JSON 对象。");
        }

        return new RuleInput(root);
    }

    public static RuleInput FromDictionary(IDictionary<string, object?> values)
    {
        return new RuleInput(new Dictionary<string, object?>(values, StringComparer.Ordinal));
    }
}

internal sealed class EvaluationContext
{
    public required Dictionary<string, object?> Input { get; init; }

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
