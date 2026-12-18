using System.Text.Json;

namespace RuleCraft.Core.Tests;

public class ExpressionTests
{
    private static RuleDocument BuildRule(params (string Target, string Expression)[] assignments)
    {
        var json = JsonSerializer.Serialize(new
        {
            nodes = new object[]
            {
                new { id = "input", type = "inputNode", name = "输入" },
                new
                {
                    id = "calc",
                    type = "expressionNode",
                    name = "计算",
                    config = new
                    {
                        assignments = assignments.Select(a => new { targetField = a.Target, expression = a.Expression }).ToArray(),
                    },
                },
                new
                {
                    id = "output",
                    type = "outputNode",
                    name = "输出",
                    config = new
                    {
                        outputFields = assignments.Select(a => $"calc.{a.Target}").ToArray(),
                    },
                },
            },
            edges = new[]
            {
                new { source = "input", target = "calc" },
                new { source = "calc", target = "output" },
            },
        });

        return RuleDocument.Parse(json);
    }

    private static ExecutionResult Run(params (string Target, string Expression)[] assignments)
    {
        var compiler = new RuleCompiler();
        var doc = BuildRule(assignments);
        var validation = compiler.Validate(doc);
        Assert.True(validation.Valid, string.Join("; ", validation.Issues));
        var graph = compiler.Compile(doc);
        return new RuleEngine().Execute(graph, RuleInput.FromJson("{}"));
    }

    [Fact]
    public void Math_Round_Uses_Away_From_Zero()
    {
        var result = Run(
            ("a", "Math.Round(2.5m, 0)"),
            ("b", "Math.Round(1.25m, 1)"),
            ("c", "Math.Round(-2.5m, 0)"),
            ("d", "Math.Round(1.005m, 2)"));

        Assert.True(result.Success, result.Error?.Message);
        Assert.Equal(3m, TestSupport.DecimalField(result, "calc", "a"));
        Assert.Equal(1.3m, TestSupport.DecimalField(result, "calc", "b"));
        Assert.Equal(-3m, TestSupport.DecimalField(result, "calc", "c"));
        Assert.Equal(1.01m, TestSupport.DecimalField(result, "calc", "d"));
    }

    [Fact]
    public void Decimal_Arithmetic_Ternary_And_Locals()
    {
        var result = Run(
            ("base", "1.2m + 0.8m"),
            ("div", "10m / 4m"),
            ("mod", "7m % 4m"),
            ("discounted", "base > 1.5m ? Math.Round(base * 0.85m, 2) : base"),
            ("negative", "-base + 0.5m"));

        Assert.True(result.Success, result.Error?.Message);
        Assert.Equal(2.0m, TestSupport.DecimalField(result, "calc", "base"));
        Assert.Equal(2.5m, TestSupport.DecimalField(result, "calc", "div"));
        Assert.Equal(3m, TestSupport.DecimalField(result, "calc", "mod"));
        Assert.Equal(1.7m, TestSupport.DecimalField(result, "calc", "discounted"));
        Assert.Equal(-1.5m, TestSupport.DecimalField(result, "calc", "negative"));
    }

    [Fact]
    public void ContainsAny_Handles_Scalars_Arrays_And_Nulls()
    {
        var result = Run(
            ("a", "fn.ContainsAny(\"A\", \"A\")"),
            ("b", "fn.ContainsAny(\"A\", \"B\")"),
            ("c", "fn.ContainsAny(null, \"A\")"),
            ("d", "fn.ContainsAny(\"A\", null)"));

        Assert.True(result.Success, result.Error?.Message);
        var calc = TestSupport.Dict(TestSupport.Dict(result.Output)["calc"]);
        Assert.Equal(true, calc["a"]);
        Assert.Equal(false, calc["b"]);
        Assert.Equal(false, calc["c"]);
        Assert.Equal(false, calc["d"]);
    }

    [Fact]
    public void Progressive_Tier_Boundaries_Are_Left_Closed_Right_Open()
    {
        var spec = "\"0-1:3.0, 1-5:1.5, 5-9999:1.0\"";
        var result = Run(
            ("w0", $"fn.CalcProgressiveTier(0m, {spec})"),
            ("w1", $"fn.CalcProgressiveTier(1m, {spec})"),
            ("w3_5", $"fn.CalcProgressiveTier(3.5m, {spec})"),
            ("w5", $"fn.CalcProgressiveTier(5m, {spec})"),
            ("w10", $"fn.CalcProgressiveTier(10m, {spec})"),
            ("w10000", $"fn.CalcProgressiveTier(10000m, {spec})"));

        Assert.True(result.Success, result.Error?.Message);
        Assert.Equal(0m, TestSupport.DecimalField(result, "calc", "w0"));
        Assert.Equal(3m, TestSupport.DecimalField(result, "calc", "w1"));
        Assert.Equal(6.75m, TestSupport.DecimalField(result, "calc", "w3_5"));
        Assert.Equal(9m, TestSupport.DecimalField(result, "calc", "w5"));
        Assert.Equal(14m, TestSupport.DecimalField(result, "calc", "w10"));
        Assert.Equal(10004m, TestSupport.DecimalField(result, "calc", "w10000"));
    }

    [Fact]
    public void Divide_By_Zero_Reports_Node_And_Assignment()
    {
        var result = Run(("ok", "1m"), ("bad", "1m / 0m"));

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
        Assert.Equal("EXPR_DIVIDE_ZERO", result.Error!.Code);
        Assert.Equal("calc", result.Error.NodeId);
        Assert.Equal("bad", result.Error.Assignment);
        Assert.Contains(result.Trace, t => t.NodeId == "calc" && !t.Success);
    }

    [Fact]
    public void Invalid_Progressive_Spec_Fails_With_Function_Error()
    {
        var compiler = new RuleCompiler();
        var doc = BuildRule(("x", "fn.CalcProgressiveTier(2m, \"1-5:1.0\")"));
        var validation = compiler.Validate(doc);
        Assert.True(validation.Valid, string.Join("; ", validation.Issues));

        var result = new RuleEngine().Execute(compiler.Compile(doc), RuleInput.FromJson("{}"));
        Assert.False(result.Success);
        Assert.Equal("FN_ARG_INVALID", result.Error!.Code);
        Assert.Equal("calc", result.Error.NodeId);
        Assert.Equal("x", result.Error.Assignment);
    }

    [Fact]
    public void Missing_Output_Field_From_Unmatched_Table_Becomes_Null()
    {
        var doc = RuleDocument.Parse("""
            {
              "nodes": [
                { "id": "input", "type": "inputNode", "name": "输入" },
                { "id": "table", "type": "decisionTable", "name": "表", "config": {
                    "hitPolicy": "FIRST",
                    "inputs": [ { "id": "c1", "label": "x", "expr": "input.x" } ],
                    "outputs": [ { "id": "o1", "label": "费用", "field": "fee" } ],
                    "rows": [ { "id": "r1", "inputs": { "c1": "== 1m" }, "outputs": { "o1": "5m" } } ]
                } },
                { "id": "output", "type": "outputNode", "name": "输出", "config": { "outputFields": ["table.fee"] } }
              ],
              "edges": [{"source":"input","target":"table"},{"source":"table","target":"output"}]
            }
            """);

        var compiler = new RuleCompiler();
        var validation = compiler.Validate(doc);
        Assert.True(validation.Valid, string.Join("; ", validation.Issues));

        var result = new RuleEngine().Execute(compiler.Compile(doc), RuleInput.FromJson("""{"x": 2}"""));
        Assert.True(result.Success, result.Error?.Message);
        var table = TestSupport.Dict(TestSupport.Dict(result.Output)["table"]);
        Assert.Null(table["fee"]);
    }
}
