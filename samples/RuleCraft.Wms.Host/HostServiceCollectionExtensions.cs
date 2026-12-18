using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RuleCraft.Core;
using RuleCraft.Wms.Host.Services;

namespace RuleCraft.Wms.Host;

/// <summary>
/// 宿主 DI 注册建议（WMS 可直接照搬本扩展方法或把内容复制进自己的 Startup/Program）。
/// RuleCraft.Core 不依赖 DI 容器，这里所有注册都属于宿主层。
/// </summary>
public static class HostServiceCollectionExtensions
{
    public static IServiceCollection AddRuleCraftHost(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RuleCraftHostOptions>(configuration.GetSection("RuleCraft"));

        // 编译器/执行器均无状态、线程安全，注册为单例复用。
        services.AddSingleton<IRuleCompiler, RuleCompiler>();
        services.AddSingleton<IRuleExecutor>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<RuleCraftHostOptions>>().Value;
            return new RuleEngine(options is null
                ? null
                : new RuleEngineOptions
                {
                    MaxNodes = options.MaxNodes,
                    TimeoutMilliseconds = options.TimeoutMilliseconds,
                });
        });
        services.AddSingleton<RuleCompilationCache>();
        services.AddSingleton<IRuleEngineService, RuleEngineService>();

        return services;
    }
}
