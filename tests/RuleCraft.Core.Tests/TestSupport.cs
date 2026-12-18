using System.Text.Json;

namespace RuleCraft.Core.Tests;

internal static class TestSupport
{
    public static string FindSampleFile(string fileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "samples", fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException($"找不到样例 samples/{fileName}");
    }

    public static string LoadSampleJson(string fileName = "basic-billing.json") =>
        File.ReadAllText(FindSampleFile(fileName));

    public static RuleDocument LoadSampleDocument(string fileName = "basic-billing.json") =>
        RuleDocument.Parse(LoadSampleJson(fileName));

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
