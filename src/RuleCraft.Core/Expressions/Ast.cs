namespace RuleCraft.Core;

internal abstract record Expr;

internal sealed record LiteralExpr(object? Value) : Expr;

internal sealed record NameExpr(string Name) : Expr;

internal sealed record MemberExpr(Expr Target, string Member) : Expr;

internal sealed record IndexExpr(Expr Target, Expr Index) : Expr;

internal sealed record UnaryExpr(string Op, Expr Operand) : Expr;

internal sealed record BinaryExpr(string Op, Expr Left, Expr Right) : Expr;

internal sealed record ConditionalExpr(Expr Condition, Expr WhenTrue, Expr WhenFalse) : Expr;

internal sealed record CallExpr(Expr Callee, IReadOnlyList<Expr> Args) : Expr;

internal static class ExprSyntax
{
    public static string? TryGetStaticFunctionName(Expr callee)
    {
        if (callee is MemberExpr { Target: NameExpr { Name: "fn" or "Math" } ns, Member: var member })
        {
            return ns.Name + "." + member;
        }

        return null;
    }

    public static void CollectNames(Expr expr, Action<string> onName)
    {
        switch (expr)
        {
            case LiteralExpr:
                break;
            case NameExpr name:
                onName(name.Name);
                break;
            case MemberExpr member:
                // fn.X / Math.X are namespaces, the method name is not a variable reference.
                if (member.Target is NameExpr { Name: "fn" or "Math" })
                {
                    break;
                }

                CollectNames(member.Target, onName);
                break;
            case IndexExpr index:
                CollectNames(index.Target, onName);
                CollectNames(index.Index, onName);
                break;
            case UnaryExpr unary:
                CollectNames(unary.Operand, onName);
                break;
            case BinaryExpr binary:
                CollectNames(binary.Left, onName);
                CollectNames(binary.Right, onName);
                break;
            case ConditionalExpr conditional:
                CollectNames(conditional.Condition, onName);
                CollectNames(conditional.WhenTrue, onName);
                CollectNames(conditional.WhenFalse, onName);
                break;
            case CallExpr call:
                foreach (var arg in call.Args)
                {
                    CollectNames(arg, onName);
                }

                break;
        }
    }

    /// <summary>收集 <c>params.&lt;key&gt;</c> 引用的参数 key。</summary>
    public static void CollectParamRefs(Expr expr, Action<string> onParam)
    {
        switch (expr)
        {
            case LiteralExpr:
            case NameExpr:
                break;
            case MemberExpr member:
                if (member.Target is NameExpr { Name: "params" })
                {
                    onParam(member.Member);
                    break;
                }

                if (member.Target is NameExpr { Name: "fn" or "Math" })
                {
                    break;
                }

                CollectParamRefs(member.Target, onParam);
                break;
            case IndexExpr index:
                CollectParamRefs(index.Target, onParam);
                CollectParamRefs(index.Index, onParam);
                break;
            case UnaryExpr unary:
                CollectParamRefs(unary.Operand, onParam);
                break;
            case BinaryExpr binary:
                CollectParamRefs(binary.Left, onParam);
                CollectParamRefs(binary.Right, onParam);
                break;
            case ConditionalExpr conditional:
                CollectParamRefs(conditional.Condition, onParam);
                CollectParamRefs(conditional.WhenTrue, onParam);
                CollectParamRefs(conditional.WhenFalse, onParam);
                break;
            case CallExpr call:
                foreach (var arg in call.Args)
                {
                    CollectParamRefs(arg, onParam);
                }

                break;
        }
    }

    public static void CollectCalls(Expr expr, Action<CallExpr> onCall)
    {
        switch (expr)
        {
            case CallExpr call:
                onCall(call);
                foreach (var arg in call.Args)
                {
                    CollectCalls(arg, onCall);
                }

                break;
            case MemberExpr member:
                if (member.Target is not NameExpr { Name: "fn" or "Math" })
                {
                    CollectCalls(member.Target, onCall);
                }

                break;
            case IndexExpr index:
                CollectCalls(index.Target, onCall);
                CollectCalls(index.Index, onCall);
                break;
            case UnaryExpr unary:
                CollectCalls(unary.Operand, onCall);
                break;
            case BinaryExpr binary:
                CollectCalls(binary.Left, onCall);
                CollectCalls(binary.Right, onCall);
                break;
            case ConditionalExpr conditional:
                CollectCalls(conditional.Condition, onCall);
                CollectCalls(conditional.WhenTrue, onCall);
                CollectCalls(conditional.WhenFalse, onCall);
                break;
        }
    }
}
