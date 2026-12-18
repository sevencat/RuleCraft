using System.Text.Json;

namespace RuleCraft.Wms.Host.Api;

/// <summary>POST /api/rule-engine/validate 请求体。</summary>
public sealed class ValidateRequest
{
    public JsonElement Graph { get; set; }
}

/// <summary>POST /api/rule-engine/simulate 请求体。</summary>
public sealed class SimulateRequest
{
    public JsonElement Graph { get; set; }

    public JsonElement Input { get; set; }

    /// <summary>规则参数（params.*）的外部输入；可省略，省略时使用规则声明的默认值。</summary>
    public JsonElement? Params { get; set; }
}

/// <summary>400 等错误响应的统一结构。</summary>
public sealed class ApiErrorResponse
{
    public string Code { get; init; } = string.Empty;

    public string Message { get; init; } = string.Empty;
}
