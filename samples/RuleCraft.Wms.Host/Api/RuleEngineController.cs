using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using RuleCraft.Core;
using RuleCraft.Wms.Host.Services;

namespace RuleCraft.Wms.Host.Api;

/// <summary>
/// 规则引擎对外 API（契约见 docs/后端设计文档.md 10.3）。
/// 与 web/src/rule-designer/api/ruleEngine.ts 对齐：
/// - POST /api/rule-engine/validate  { graph } -> ValidationResult
/// - POST /api/rule-engine/simulate  { graph, input } -> ExecutionResult
/// 规则图 JSON 解析失败、请求体缺失、输入非法返回 400 + ApiErrorResponse；
/// 规则校验错误在 simulate 中返回 200 + success=false + error.code=VALIDATION_FAILED。
/// </summary>
[ApiController]
[Route("api/rule-engine")]
public sealed class RuleEngineController : ControllerBase
{
    private readonly IRuleEngineService _service;
    private readonly ILogger<RuleEngineController> _logger;

    public RuleEngineController(IRuleEngineService service, ILogger<RuleEngineController> logger)
    {
        _service = service;
        _logger = logger;
    }

    [HttpPost("validate")]
    public ActionResult<ValidationResult> Validate([FromBody] ValidateRequest? request)
    {
        if (!TryReadGraph(request?.Graph, out var graphJson, out var error))
        {
            return BadRequest(error);
        }

        try
        {
            return Ok(_service.Validate(graphJson));
        }
        catch (RuleDocumentParseException ex)
        {
            return BadRequest(new ApiErrorResponse { Code = "GRAPH_PARSE", Message = ex.Message });
        }
    }

    [HttpPost("simulate")]
    public ActionResult<ExecutionResult> Simulate([FromBody] SimulateRequest? request, CancellationToken ct)
    {
        if (!TryReadGraph(request?.Graph, out var graphJson, out var error))
        {
            return BadRequest(error);
        }

        string inputJson;
        string? parametersJson;
        try
        {
            inputJson = NormalizeInput(request?.Input);
            parametersJson = NormalizeParameters(request?.Params);
        }
        catch (RuleExecutionException ex)
        {
            return BadRequest(new ApiErrorResponse { Code = ex.Code, Message = ex.Message });
        }

        try
        {
            var result = _service.Simulate(graphJson, inputJson, parametersJson, ct);
            return Ok(result);
        }
        catch (RuleDocumentParseException ex)
        {
            return BadRequest(new ApiErrorResponse { Code = "GRAPH_PARSE", Message = ex.Message });
        }
        catch (RuleExecutionException ex)
        {
            return BadRequest(new ApiErrorResponse { Code = ex.Code, Message = ex.Message });
        }
        catch (RuleCompilationException ex)
        {
            // 理论上 simulate 先校验后编译，不会走到这里；保留以防缓存实现变化。
            _logger.LogWarning(ex, "Rule compilation failed after validation passed");
            return Ok(new ExecutionResult
            {
                Success = false,
                Trace = Array.Empty<NodeTrace>(),
                Error = new RuleExecutionError { Code = "COMPILE_FAILED", Message = ex.Message },
            });
        }
    }

    private static bool TryReadGraph(JsonElement? graph, out string graphJson, out ApiErrorResponse error)
    {
        graphJson = string.Empty;
        error = new ApiErrorResponse();
        if (graph is null || graph.Value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            error = new ApiErrorResponse { Code = "GRAPH_MISSING", Message = "请求体缺少 graph。" };
            return false;
        }

        if (graph.Value.ValueKind != JsonValueKind.Object)
        {
            error = new ApiErrorResponse { Code = "GRAPH_PARSE", Message = "graph 必须是 JSON 对象。" };
            return false;
        }

        graphJson = graph.Value.GetRawText();
        return true;
    }

    private static string NormalizeInput(JsonElement? input)
    {
        if (input is null || input.Value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return "{}";
        }

        if (input.Value.ValueKind != JsonValueKind.Object)
        {
            throw new RuleExecutionException("INPUT_INVALID", "输入必须是 JSON 对象。");
        }

        // 提前校验数值可解析为 decimal，避免执行阶段才抛出；
        // RuleInput.FromJson 内部会按 decimal 解析并抛出 INPUT_NUMBER / INPUT_UNSUPPORTED。
        RuleInput.FromJsonElement(input.Value);
        return input.Value.GetRawText();
    }

    private static string? NormalizeParameters(JsonElement? parameters)
    {
        if (parameters is null || parameters.Value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return null;
        }

        if (parameters.Value.ValueKind != JsonValueKind.Object)
        {
            throw new RuleExecutionException("PARAM_INVALID", "规则参数必须是 JSON 对象。");
        }

        try
        {
            RuleValueConverter.FromJsonElement(parameters.Value);
        }
        catch (RuleExecutionException ex)
        {
            throw new RuleExecutionException("PARAM_INVALID", $"规则参数无效：{ex.Message}");
        }

        return parameters.Value.GetRawText();
    }
}
