namespace RuleCraft.Core;

internal static class ExpressionEvaluator
{
    public static object? Evaluate(Expr expr, EvaluationContext ctx)
    {
        switch (expr)
        {
            case LiteralExpr literal:
                return literal.Value;

            case NameExpr name:
                if (name.Name == "input")
                {
                    return ctx.Input;
                }

                if (name.Name == "params")
                {
                    return ctx.Parameters;
                }

                if (ctx.Locals.TryGetValue(name.Name, out var localValue))
                {
                    return localValue;
                }

                if (ctx.Nodes.TryGetValue(name.Name, out var nodeValue))
                {
                    return nodeValue;
                }

                throw ctx.Error("EXPR_UNKNOWN_NAME", $"未知标识符 '{name.Name}'。");

            case MemberExpr member:
            {
                if (member.Target is NameExpr { Name: "fn" or "Math" })
                {
                    throw ctx.Error("EXPR_UNKNOWN_NAME", $"命名空间 '{member.Member}' 只能用于函数调用。");
                }

                var target = Evaluate(member.Target, ctx);
                if (target is null)
                {
                    return null;
                }

                if (target is Dictionary<string, object?> dict)
                {
                    return dict.TryGetValue(member.Member, out var value) ? value : null;
                }

                throw ctx.Error("EXPR_TYPE", $"不能对 {RuleValueLogic.Describe(target)} 访问属性 '{member.Member}'。");
            }

            case IndexExpr index:
            {
                var target = Evaluate(index.Target, ctx);
                var indexValue = Evaluate(index.Index, ctx);
                if (target is null)
                {
                    return null;
                }

                if (target is List<object?> list)
                {
                    if (indexValue is not decimal d || d != decimal.Truncate(d))
                    {
                        throw ctx.Error("EXPR_TYPE", $"数组下标必须是整数，实际为 {RuleValueLogic.Describe(indexValue)}。");
                    }

                    if (d < 0m || d >= list.Count)
                    {
                        return null;
                    }

                    return list[(int)d];
                }

                if (target is Dictionary<string, object?> dict)
                {
                    if (indexValue is not string key)
                    {
                        throw ctx.Error("EXPR_TYPE", $"对象下标必须是字符串，实际为 {RuleValueLogic.Describe(indexValue)}。");
                    }

                    return dict.TryGetValue(key, out var value) ? value : null;
                }

                throw ctx.Error("EXPR_TYPE", $"不能对 {RuleValueLogic.Describe(target)} 使用下标访问。");
            }

            case UnaryExpr unary:
            {
                if (unary.Op == "!")
                {
                    return !RuleValueLogic.ToBool(Evaluate(unary.Operand, ctx), ctx, "逻辑非 '!'");
                }

                return -RuleValueLogic.AsDecimal(Evaluate(unary.Operand, ctx), ctx, "一元负号 '-'");
            }

            case BinaryExpr binary:
                return EvaluateBinary(binary, ctx);

            case ConditionalExpr conditional:
            {
                var condition = RuleValueLogic.ToBool(Evaluate(conditional.Condition, ctx), ctx, "三目条件");
                return condition ? Evaluate(conditional.WhenTrue, ctx) : Evaluate(conditional.WhenFalse, ctx);
            }

            case CallExpr call:
            {
                var fnName = ExprSyntax.TryGetStaticFunctionName(call.Callee)
                    ?? throw ctx.Error("EXPR_UNKNOWN_NAME", "仅支持调用 fn.* 或 Math.* 函数。");
                var args = new object?[call.Args.Count];
                for (var i = 0; i < call.Args.Count; i++)
                {
                    args[i] = Evaluate(call.Args[i], ctx);
                }

                return BuiltinFunctions.Invoke(fnName, args, ctx);
            }

            default:
                throw ctx.Error("EXPR_INTERNAL", "未知的表达式节点类型。");
        }
    }

    private static object? EvaluateBinary(BinaryExpr binary, EvaluationContext ctx)
    {
        switch (binary.Op)
        {
            case "&&":
            {
                var left = RuleValueLogic.ToBool(Evaluate(binary.Left, ctx), ctx, "逻辑与 '&&'");
                return left && RuleValueLogic.ToBool(Evaluate(binary.Right, ctx), ctx, "逻辑与 '&&'");
            }

            case "||":
            {
                var left = RuleValueLogic.ToBool(Evaluate(binary.Left, ctx), ctx, "逻辑或 '||'");
                return left || RuleValueLogic.ToBool(Evaluate(binary.Right, ctx), ctx, "逻辑或 '||'");
            }
        }

        var l = Evaluate(binary.Left, ctx);
        var r = Evaluate(binary.Right, ctx);

        switch (binary.Op)
        {
            case "==":
                return RuleValueLogic.ValueEquals(l, r);
            case "!=":
                return !RuleValueLogic.ValueEquals(l, r);
            case ">":
                return RuleValueLogic.CompareOrdered(l, r, ctx, binary.Op) > 0;
            case ">=":
                return RuleValueLogic.CompareOrdered(l, r, ctx, binary.Op) >= 0;
            case "<":
                return RuleValueLogic.CompareOrdered(l, r, ctx, binary.Op) < 0;
            case "<=":
                return RuleValueLogic.CompareOrdered(l, r, ctx, binary.Op) <= 0;
            case "+":
                if (l is string ls && r is string rs)
                {
                    return ls + rs;
                }

                return RuleValueLogic.AsDecimal(l, ctx, "'+' 左侧") + RuleValueLogic.AsDecimal(r, ctx, "'+' 右侧");
            case "-":
                return RuleValueLogic.AsDecimal(l, ctx, "'-' 左侧") - RuleValueLogic.AsDecimal(r, ctx, "'-' 右侧");
            case "*":
                return RuleValueLogic.AsDecimal(l, ctx, "'*' 左侧") * RuleValueLogic.AsDecimal(r, ctx, "'*' 右侧");
            case "/":
            {
                var denominator = RuleValueLogic.AsDecimal(r, ctx, "'/' 右侧");
                if (denominator == 0m)
                {
                    throw ctx.Error("EXPR_DIVIDE_ZERO", "除数不能为 0。");
                }

                return RuleValueLogic.AsDecimal(l, ctx, "'/' 左侧") / denominator;
            }

            case "%":
            {
                var denominator = RuleValueLogic.AsDecimal(r, ctx, "'%' 右侧");
                if (denominator == 0m)
                {
                    throw ctx.Error("EXPR_DIVIDE_ZERO", "取模运算的除数不能为 0。");
                }

                return RuleValueLogic.AsDecimal(l, ctx, "'%' 左侧") % denominator;
            }

            default:
                throw ctx.Error("EXPR_INTERNAL", $"未知运算符 '{binary.Op}'。");
        }
    }

}
