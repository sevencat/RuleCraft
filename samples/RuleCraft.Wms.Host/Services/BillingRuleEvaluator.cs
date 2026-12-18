using RuleCraft.Core;

namespace RuleCraft.Wms.Host.Services;

/// <summary>
/// 嵌入 WMS 类库的计费调用示例（不走 HTTP）：
/// 1. 宿主把订单、合同、仓库参数等主数据预加载进字典；
/// 2. 调用 <see cref="IRuleEngineService.Execute"/> 复用编译缓存执行；
/// 3. 宿主按 output 路径（nodeId.field）映射到计费明细并落库。
/// 这里只演示调用方式，不包含 WMS 的订单/数据库逻辑。
/// </summary>
public sealed class BillingRuleEvaluator
{
    private readonly IRuleEngineService _engine;

    public BillingRuleEvaluator(IRuleEngineService engine)
    {
        _engine = engine;
    }

    public ExecutionResult Evaluate(
        string graphJson,
        IDictionary<string, object?> preloadedInput,
        IDictionary<string, object?>? parameters = null,
        CancellationToken ct = default)
    {
        // 金额/重量等数值请以 decimal 放入字典，例如：
        // { ["isPromo"] = true, ["weight"] = 3.5m, ["skus"] = new List<object?> { "SKU_VIP" } }
        // 规则参数（模板变量）可放在 parameters 中，例如 { ["tierSpec"] = "0-1:4.0, 1-9999:2.0" }；
        // 未提供时使用规则 parameters 中声明的 defaultValue。
        var input = RuleInput.FromDictionary(preloadedInput, parameters);
        return _engine.Execute(graphJson, input, ct);
    }

    public static decimal? ReadDecimal(ExecutionResult result, string nodeId, string field)
    {
        if (result.Output is not Dictionary<string, object?> root ||
            !root.TryGetValue(nodeId, out var node) ||
            node is not Dictionary<string, object?> nodeMap ||
            !nodeMap.TryGetValue(field, out var value) ||
            value is null)
        {
            return null;
        }

        return value is decimal d ? d : null;
    }
}
