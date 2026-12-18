using System.Globalization;

namespace RuleCraft.Core;

public sealed record FunctionMetadata(string Name, string Signature, string Description, int MinArgs, int MaxArgs);

public static class BuiltinFunctions
{
    public static readonly IReadOnlyList<FunctionMetadata> Metadata = new[]
    {
        new FunctionMetadata("fn.ContainsAny", "fn.ContainsAny(collection, target) -> boolean",
            "collection 与 target 可为单值或数组；存在相等值返回 true。字符串按 ordinal、数值按 decimal 比较；null 或空数组返回 false。", 2, 2),
        new FunctionMetadata("fn.SumField", "fn.SumField(nodeValue, field) -> number",
            "对节点结果对象或对象数组中的指定字段求和；缺失或 null 视为 0，非数值报错。", 2, 2),
        new FunctionMetadata("fn.CalcProgressiveTier", "fn.CalcProgressiveTier(value, spec) -> number",
            "超额累进阶梯费；spec 形如 \"0-1:3.0, 1-5:1.5\"，区间左闭右开且从 0 连续递增，最后一段向右开放；value <= 0 返回 0。", 2, 2),
        new FunctionMetadata("Math.Round", "Math.Round(value, digits) -> number",
            "按四舍五入（MidpointRounding.AwayFromZero）保留 digits 位小数。", 2, 2),
        new FunctionMetadata("Math.Min", "Math.Min(a, b) -> number", "返回两个数值中的较小值。", 2, 2),
        new FunctionMetadata("Math.Max", "Math.Max(a, b) -> number", "返回两个数值中的较大值。", 2, 2),
        new FunctionMetadata("Math.Abs", "Math.Abs(x) -> number", "返回数值的绝对值。", 1, 1),
        new FunctionMetadata("Math.Floor", "Math.Floor(x) -> number", "向下取整。", 1, 1),
        new FunctionMetadata("Math.Ceiling", "Math.Ceiling(x) -> number", "向上取整。", 1, 1),
        new FunctionMetadata("Math.Truncate", "Math.Truncate(x) -> number", "向零取整。", 1, 1),
    };

    private static readonly Dictionary<string, FunctionMetadata> MetadataByName =
        Metadata.ToDictionary(m => m.Name, StringComparer.Ordinal);

    public static bool TryGetMetadata(string name, out FunctionMetadata? metadata)
    {
        return MetadataByName.TryGetValue(name, out metadata);
    }

    internal static object? Invoke(string name, object?[] args, EvaluationContext ctx)
    {
        if (!MetadataByName.TryGetValue(name, out var meta))
        {
            throw ctx.Error("EXPR_UNKNOWN_NAME", $"未知函数 '{name}'。");
        }

        if (args.Length < meta.MinArgs || args.Length > meta.MaxArgs)
        {
            throw ctx.Error("FN_ARG_INVALID", $"函数 {name} 需要 {meta.MinArgs} 个参数，实际传入 {args.Length} 个。");
        }

        return name switch
        {
            "fn.ContainsAny" => ContainsAny(args),
            "fn.SumField" => SumField(args, ctx),
            "fn.CalcProgressiveTier" => CalcProgressiveTier(args, ctx),
            "Math.Round" => Round(args, ctx),
            "Math.Min" => Math.Min(AsDecimal(args[0], ctx, name), AsDecimal(args[1], ctx, name)),
            "Math.Max" => Math.Max(AsDecimal(args[0], ctx, name), AsDecimal(args[1], ctx, name)),
            "Math.Abs" => Math.Abs(AsDecimal(args[0], ctx, name)),
            "Math.Floor" => Math.Floor(AsDecimal(args[0], ctx, name)),
            "Math.Ceiling" => Math.Ceiling(AsDecimal(args[0], ctx, name)),
            "Math.Truncate" => Math.Truncate(AsDecimal(args[0], ctx, name)),
            _ => throw ctx.Error("EXPR_UNKNOWN_NAME", $"未知函数 '{name}'。"),
        };
    }

    private static bool ContainsAny(object?[] args)
    {
        var left = Expand(args[0]);
        var right = Expand(args[1]);
        foreach (var l in left)
        {
            foreach (var r in right)
            {
                if (RuleValueLogic.ValueEquals(l, r))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static List<object?> Expand(object? value)
    {
        return value switch
        {
            null => new List<object?>(),
            List<object?> list => list,
            IEnumerable<object?> enumerable => enumerable.ToList(),
            _ => new List<object?> { value },
        };
    }

    private static object? SumField(object?[] args, EvaluationContext ctx)
    {
        if (args[0] is null)
        {
            return 0m;
        }

        if (args[1] is not string field || string.IsNullOrWhiteSpace(field))
        {
            throw ctx.Error("FN_ARG_INVALID", "fn.SumField 的第二个参数必须是非空字段名字符串。");
        }

        var total = 0m;
        if (args[0] is Dictionary<string, object?> single)
        {
            total += ReadFieldAsDecimal(single, field, ctx);
            return total;
        }

        if (args[0] is IEnumerable<object?> items)
        {
            foreach (var item in items)
            {
                if (item is Dictionary<string, object?> obj)
                {
                    total += ReadFieldAsDecimal(obj, field, ctx);
                }
                else if (item is not null)
                {
                    throw ctx.Error("FN_ARG_INVALID", $"fn.SumField 期望对象或对象数组，元素实际为 {RuleValueLogic.Describe(item)}。");
                }
            }

            return total;
        }

        throw ctx.Error("FN_ARG_INVALID", $"fn.SumField 的第一个参数必须是节点结果对象或对象数组，实际为 {RuleValueLogic.Describe(args[0])}。");
    }

    private static decimal ReadFieldAsDecimal(Dictionary<string, object?> obj, string field, EvaluationContext ctx)
    {
        if (!obj.TryGetValue(field, out var value) || value is null)
        {
            return 0m;
        }

        if (value is decimal d)
        {
            return d;
        }

        throw ctx.Error("FN_ARG_INVALID", $"fn.SumField 字段 '{field}' 的值不是数值：{RuleValueLogic.Describe(value)}。");
    }

    private static object? CalcProgressiveTier(object?[] args, EvaluationContext ctx)
    {
        var value = AsDecimal(args[0], ctx, "fn.CalcProgressiveTier 的 value");
        if (args[1] is not string spec || string.IsNullOrWhiteSpace(spec))
        {
            throw ctx.Error("FN_ARG_INVALID", "fn.CalcProgressiveTier 的阶梯定义必须是非空字符串。");
        }

        var segments = ParseTierSegments(spec, ctx);
        if (value <= 0m)
        {
            return 0m;
        }

        var total = 0m;
        for (var i = 0; i < segments.Count; i++)
        {
            var (from, to, rate) = segments[i];
            var isLast = i == segments.Count - 1;
            var width = isLast
                ? Math.Max(0m, value - from)
                : Math.Max(0m, Math.Min(value, to) - from);
            total += width * rate;
        }

        return total;
    }

    private static List<(decimal From, decimal To, decimal Rate)> ParseTierSegments(string spec, EvaluationContext ctx)
    {
        var segments = new List<(decimal From, decimal To, decimal Rate)>();
        foreach (var rawPart in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colonParts = rawPart.Split(':');
            if (colonParts.Length != 2)
            {
                throw ctx.Error("FN_ARG_INVALID", $"阶梯定义片段 '{rawPart}' 格式应为 起-止:费率。");
            }

            var rangeParts = colonParts[0].Trim().Split('-');
            if (rangeParts.Length != 2)
            {
                throw ctx.Error("FN_ARG_INVALID", $"阶梯区间 '{colonParts[0].Trim()}' 格式应为 起-止。");
            }

            if (!decimal.TryParse(rangeParts[0].Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var from) ||
                !decimal.TryParse(rangeParts[1].Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var to) ||
                !decimal.TryParse(colonParts[1].Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var rate))
            {
                throw ctx.Error("FN_ARG_INVALID", $"阶梯定义片段 '{rawPart}' 包含无效数值。");
            }

            if (from >= to)
            {
                throw ctx.Error("FN_ARG_INVALID", $"阶梯区间 '{colonParts[0].Trim()}' 的起点必须小于终点。");
            }

            if (rate < 0m)
            {
                throw ctx.Error("FN_ARG_INVALID", $"阶梯费率不能为负：'{rawPart}'。");
            }

            segments.Add((from, to, rate));
        }

        if (segments.Count == 0)
        {
            throw ctx.Error("FN_ARG_INVALID", "阶梯定义不能为空。");
        }

        if (segments[0].From != 0m)
        {
            throw ctx.Error("FN_ARG_INVALID", "阶梯定义必须从 0 开始。");
        }

        for (var i = 1; i < segments.Count; i++)
        {
            if (segments[i].From != segments[i - 1].To)
            {
                throw ctx.Error("FN_ARG_INVALID", $"阶梯定义必须连续：第 {i} 段起点应等于上一段终点 {segments[i - 1].To}。");
            }
        }

        return segments;
    }

    private static object? Round(object?[] args, EvaluationContext ctx)
    {
        var value = AsDecimal(args[0], ctx, "Math.Round 的第一个参数");
        var digitsValue = AsDecimal(args[1], ctx, "Math.Round 的第二个参数");
        if (digitsValue != decimal.Truncate(digitsValue) || digitsValue < 0m || digitsValue > 28m)
        {
            throw ctx.Error("FN_ARG_INVALID", $"Math.Round 的小数位数必须是 0~28 的整数，实际为 {digitsValue}。");
        }

        return Math.Round(value, (int)digitsValue, MidpointRounding.AwayFromZero);
    }

    private static decimal AsDecimal(object? value, EvaluationContext ctx, string usage)
    {
        return RuleValueLogic.AsDecimal(value, ctx, usage);
    }
}
