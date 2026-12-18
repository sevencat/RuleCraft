using System.Text.Json;

namespace RuleCraft.Core.Tests;

internal static class TestSupport
{
    private static readonly Lazy<string> SampleFilePath = new(() =>
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "samples", "basic-billing.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException("找不到基准样例 samples/basic-billing.json");
    });

    public static string LoadSampleJson() => File.ReadAllText(SampleFilePath.Value);

    public static RuleDocument LoadSampleDocument() => RuleDocument.Parse(LoadSampleJson());

    public static (RuleCompiler Compiler, RuleEngine Engine) Create() => (new RuleCompiler(), new RuleEngine());

    public static RuleCompiler Compiler => new();

    public static RuleEngine Engine => new();

    public static Dictionary<string, object?> Dict(object? value) =>
        Assert.IsType<Dictionary<string, object?>>(value);

    public static decimal DecimalField(ExecutionResult result, string nodeId, string field)
    {
        Assert.True(result.Success, result.Error?.Message);
        var root = Dict(result.Output);
        var node = Dict(root[nodeId]);
        return Assert.IsType<decimal>(node[field]);
    }

    public static string StringField(ExecutionResult result, string nodeId, string field)
    {
        Assert.True(result.Success, result.Error?.Message);
        var root = Dict(result.Output);
        var node = Dict(root[nodeId]);
        return Assert.IsType<string>(node[field]);
    }

    public static decimal DecimalTraceField(ExecutionResult result, string nodeId, string field)
    {
        var trace = Assert.Single(result.Trace, t => t.NodeId == nodeId);
        var node = Dict(trace.Output);
        return Assert.IsType<decimal>(node[field]);
    }
}
