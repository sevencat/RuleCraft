using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using RuleCraft.Core;

namespace RuleCraft.Wms.Host.Services;

/// <summary>
/// 按规则图 JSON 内容哈希缓存 <see cref="CompiledRuleGraph"/>，避免每次仿真/计费重复 Parse + Compile。
/// 仅缓存"校验通过且编译成功"的结果；编译失败抛 <see cref="RuleCompilationException"/>，由调用方处理。
/// </summary>
public sealed class RuleCompilationCache
{
    private readonly IRuleCompiler _compiler;
    private readonly int _capacity;
    private readonly ConcurrentDictionary<string, Lazy<CompiledRuleGraph>> _entries = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> _insertionOrder = new();
    private readonly object _evictLock = new();

    public RuleCompilationCache(IRuleCompiler compiler, IOptions<RuleCraftHostOptions> options)
    {
        _compiler = compiler;
        _capacity = Math.Max(1, options.Value.CompilationCacheCapacity);
    }

    public static string ComputeKey(string graphJson)
    {
        var bytes = Encoding.UTF8.GetBytes(graphJson);
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    public CompiledRuleGraph GetOrCompile(RuleDocument document, string graphJson)
    {
        var key = ComputeKey(graphJson);
        var lazy = _entries.GetOrAdd(key, _ =>
        {
            _insertionOrder.Enqueue(key);
            return new Lazy<CompiledRuleGraph>(() => _compiler.Compile(document), LazyThreadSafetyMode.ExecutionAndPublication);
        });

        try
        {
            var compiled = lazy.Value;
            Trim();
            return compiled;
        }
        catch
        {
            // 失败的 Lazy 会一直缓存异常，移除后允许修正规则重试。
            _entries.TryRemove(key, out _);
            throw;
        }
    }

    private void Trim()
    {
        if (_entries.Count <= _capacity)
        {
            return;
        }

        lock (_evictLock)
        {
            while (_entries.Count > _capacity && _insertionOrder.TryDequeue(out var oldest))
            {
                _entries.TryRemove(oldest, out _);
            }
        }
    }
}
