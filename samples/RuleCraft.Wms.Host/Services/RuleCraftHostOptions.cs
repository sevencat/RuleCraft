namespace RuleCraft.Wms.Host.Services;

/// <summary>
/// 宿主侧配置项（appsettings.json 的 RuleCraft 节点）。
/// 只放宿主关心的预算与缓存参数，规则执行语义仍由 RuleCraft.Core 决定。
/// </summary>
public sealed class RuleCraftHostOptions
{
    public int MaxNodes { get; set; } = 500;

    public int TimeoutMilliseconds { get; set; } = 5000;

    /// <summary>已编译规则图缓存条目上限；超出时淘汰最旧的键。</summary>
    public int CompilationCacheCapacity { get; set; } = 128;
}
