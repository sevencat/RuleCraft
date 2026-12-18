using System.Text.Json;
using RuleCraft.Core;

namespace RuleCraft.Wms.Host.Services;

public interface IRuleEngineService
{
    /// <summary>静态校验规则图 JSON；解析失败抛 <see cref="RuleDocumentParseException"/>。</summary>
    ValidationResult Validate(string graphJson);

    /// <summary>仿真执行：校验 → 编译（命中缓存）→ 执行；<paramref name="parametersJson"/> 为外部规则参数（可选，JSON 对象）。</summary>
    ExecutionResult Simulate(string graphJson, string inputJson, string? parametersJson = null, CancellationToken ct = default);

    /// <summary>计费入口：输入由 WMS 预加载后以强类型/字典传入，不经过 HTTP 反序列化。</summary>
    ExecutionResult Execute(string graphJson, RuleInput input, CancellationToken ct = default);
}

/// <summary>
/// 宿主适配层：把 HTTP/计费流程所需的 Parse、校验、缓存编译、执行串起来。
/// RuleCraft.Core 本身不依赖 DI / ASP.NET，此类可作为 WMS 中的参考实现直接复用。
/// </summary>
public sealed class RuleEngineService : IRuleEngineService
{
    private readonly IRuleCompiler _compiler;
    private readonly IRuleExecutor _executor;
    private readonly RuleCompilationCache _cache;
    private readonly ILogger<RuleEngineService> _logger;

    public RuleEngineService(
        IRuleCompiler compiler,
        IRuleExecutor executor,
        RuleCompilationCache cache,
        ILogger<RuleEngineService> logger)
    {
        _compiler = compiler;
        _executor = executor;
        _cache = cache;
        _logger = logger;
    }

    public ValidationResult Validate(string graphJson)
    {
        var document = RuleDocument.Parse(graphJson);
        return _compiler.Validate(document);
    }

    public ExecutionResult Simulate(string graphJson, string inputJson, string? parametersJson = null, CancellationToken ct = default)
    {
        var document = RuleDocument.Parse(graphJson);
        var validation = _compiler.Validate(document);
        if (!validation.Valid)
        {
            return ValidationFailedResult(validation);
        }

        var input = RuleInput.FromJson(string.IsNullOrWhiteSpace(inputJson) ? "{}" : inputJson, parametersJson);
        var compiled = _cache.GetOrCompile(document, graphJson);
        var result = _executor.Execute(compiled, input, ct);
        LogOutcome("simulate", graphJson, result);
        return result;
    }

    public ExecutionResult Execute(string graphJson, RuleInput input, CancellationToken ct = default)
    {
        var document = RuleDocument.Parse(graphJson);
        var compiled = _cache.GetOrCompile(document, graphJson);
        var result = _executor.Execute(compiled, input, ct);
        LogOutcome("execute", graphJson, result);
        return result;
    }

    private static ExecutionResult ValidationFailedResult(ValidationResult validation)
    {
        var errors = validation.Issues.Where(i => i.Severity == ValidationSeverity.Error).ToList();
        var first = errors.FirstOrDefault();
        return new ExecutionResult
        {
            Success = false,
            Output = null,
            ElapsedMs = 0,
            Trace = Array.Empty<NodeTrace>(),
            Error = new RuleExecutionError
            {
                Code = "VALIDATION_FAILED",
                Message = string.Join("；", errors.Select(i => $"[{i.Code}] {i.Message}")),
                NodeId = first?.NodeId,
                RowId = first?.RowId,
                ColumnId = first?.ColumnId,
                Assignment = first?.Assignment,
            },
        };
    }

    private void LogOutcome(string operation, string graphJson, ExecutionResult result)
    {
        var hash = RuleCompilationCache.ComputeKey(graphJson);
        if (result.Success)
        {
            _logger.LogDebug(
                "RuleCraft {Operation} succeeded: graph={Hash}, elapsedMs={ElapsedMs:F2}, nodes={NodeCount}",
                operation, hash, result.ElapsedMs, result.Trace.Count);
        }
        else
        {
            _logger.LogInformation(
                "RuleCraft {Operation} failed: graph={Hash}, code={Code}, nodeId={NodeId}, message={Message}",
                operation, hash, result.Error?.Code, result.Error?.NodeId, result.Error?.Message);
        }
    }
}
