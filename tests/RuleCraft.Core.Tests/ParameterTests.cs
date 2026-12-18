namespace RuleCraft.Core.Tests;

public class ParameterTests
{
    private static readonly RuleCompiler Compiler = new();
    private static readonly RuleEngine Engine = new();

    private static ExecutionResult RunTemplate(string inputJson, string? parametersJson = null)
    {
        var doc = TestSupport.LoadSampleDocument("template-tier.json");
        var validation = Compiler.Validate(doc);
        Assert.True(validation.Valid, string.Join("; ", validation.Issues));
        Assert.Empty(validation.Issues);
        var graph = Compiler.Compile(doc);
        return Engine.Execute(graph, RuleInput.FromJson(inputJson, parametersJson));
    }

    private static RuleDocument Parse(string json) => RuleDocument.Parse(json);

    private static string TierGraph(string expression, string parametersJson = "[]")
    {
        return $$"""
            {
              "schemaVersion": "1.0",
              "parameters": {{parametersJson}},
              "nodes": [
                { "id": "node_input", "type": "inputNode", "name": "输入" },
                { "id": "node_calc", "type": "expressionNode", "name": "计算", "config": { "assignments": [
                  { "targetField": "value", "expression": {{System.Text.Json.JsonSerializer.Serialize(expression)}} }
                ] } },
                { "id": "node_output", "type": "outputNode", "name": "输出", "config": { "outputFields": ["node_calc.value"] } }
              ],
              "edges": [
                { "source": "node_input", "target": "node_calc" },
                { "source": "node_calc", "target": "node_output" }
              ]
            }
            """;
    }

    [Fact]
    public void Template_Sample_Validates_Without_Issues()
    {
        var validation = Compiler.Validate(TestSupport.LoadSampleDocument("template-tier.json"));
        Assert.True(validation.Valid, string.Join("; ", validation.Issues));
        Assert.Empty(validation.Issues);
    }

    [Fact]
    public void Template_Uses_Declared_Defaults_When_Params_Not_Supplied()
    {
        var result = RunTemplate("""{ "weight": 1 }""");
        Assert.True(result.Success, result.Error?.Message);
        Assert.Equal(3.0m, TestSupport.DecimalField(result, "node_tier", "tierFee"));
        Assert.Equal(6.0m, TestSupport.DecimalField(result, "node_tier", "finalFee"));

        var heavier = RunTemplate("""{ "weight": 3.5 }""");
        Assert.True(heavier.Success, heavier.Error?.Message);
        Assert.Equal(6.75m, TestSupport.DecimalField(heavier, "node_tier", "tierFee"));
        Assert.Equal(6.75m, TestSupport.DecimalField(heavier, "node_tier", "finalFee"));
    }

    [Fact]
    public void Template_External_Params_Override_Defaults()
    {
        var overridden = RunTemplate(
            """{ "weight": 3.5 }""",
            """{ "tierSpec": "0-1:4.0, 1-9999:2.0", "minFee": 10 }""");

        Assert.True(overridden.Success, overridden.Error?.Message);
        Assert.Equal(9.0m, TestSupport.DecimalField(overridden, "node_tier", "tierFee"));
        Assert.Equal(10.0m, TestSupport.DecimalField(overridden, "node_tier", "finalFee"));

        var partial = RunTemplate("""{ "weight": 3.5 }""", """{ "tierSpec": "0-1:4.0, 1-9999:2.0" }""");
        Assert.True(partial.Success, partial.Error?.Message);
        Assert.Equal(9.0m, TestSupport.DecimalField(partial, "node_tier", "finalFee"));
    }

    [Fact]
    public void Required_Parameter_Missing_Returns_ParamMissing()
    {
        var json = TierGraph(
            "params.scale * input.weight",
            """[{ "key": "scale", "type": "number", "required": true }]""");
        var graph = Compiler.Compile(Parse(json));
        var result = Engine.Execute(graph, RuleInput.FromJson("""{ "weight": 2 }"""));

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
        Assert.Equal("PARAM_MISSING", result.Error!.Code);
        Assert.Equal("scale", result.Error.ParamKey);

        var provided = Engine.Execute(graph, RuleInput.FromJson("""{ "weight": 2 }""", """{ "scale": 2.5 }"""));
        Assert.True(provided.Success, provided.Error?.Message);
        Assert.Equal(5.0m, TestSupport.DecimalField(provided, "node_calc", "value"));
    }

    [Fact]
    public void Undeclared_Params_Reference_Reports_ParamUnknown()
    {
        var validation = Compiler.Validate(Parse(TierGraph("params.missingKey + 1m", "[]")));
        Assert.False(validation.Valid);
        var issue = Assert.Single(validation.Issues, i => i.Code == "PARAM_UNKNOWN");
        Assert.Equal("missingKey", issue.ParamKey);
        Assert.Equal("node_calc", issue.NodeId);
        Assert.Equal("value", issue.Assignment);
    }

    [Fact]
    public void Invalid_Parameter_Declarations_Are_Reported()
    {
        var json = TierGraph(
            "params.ratio",
            """
            [
              { "key": "ratio", "type": "number" },
              { "key": "ratio", "type": "number" },
              { "key": "input" },
              { "key": "1bad" },
              { "key": "" }
            ]
            """);
        var validation = Compiler.Validate(Parse(json));

        Assert.False(validation.Valid);
        Assert.Contains(validation.Issues, i => i.Code == "PARAM_KEY_DUPLICATE" && i.ParamKey == "ratio");
        Assert.Contains(validation.Issues, i => i.Code == "PARAM_KEY_RESERVED" && i.ParamKey == "input");
        Assert.Contains(validation.Issues, i => i.Code == "PARAM_KEY_INVALID" && i.ParamKey == "1bad");
        Assert.Contains(validation.Issues, i => i.Code == "PARAM_KEY_REQUIRED");
    }

    [Fact]
    public void Params_Is_Reserved_And_Cannot_Be_Assignment_Target()
    {
        var validation = Compiler.Validate(Parse(TierGraph("params.value", "[]").Replace("\"value\"", "\"params\"")));
        Assert.False(validation.Valid);
        Assert.Contains(validation.Issues, i => i.Code == "EXPR_TARGET_RESERVED");
    }

    [Fact]
    public void Params_Outside_Object_Is_Rejected()
    {
        var ex = Assert.Throws<RuleExecutionException>(() =>
            RuleInput.FromJson("""{ "weight": 1 }""", """[1, 2]"""));
        Assert.Equal("PARAM_INVALID", ex.Code);
    }
}
