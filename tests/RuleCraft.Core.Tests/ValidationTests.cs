using System.Text.Json;

namespace RuleCraft.Core.Tests;

public class ValidationTests
{
    private static ValidationResult Validate(string json)
    {
        return new RuleCompiler().Validate(RuleDocument.Parse(json));
    }

    private static string ExpressionRule(string assignmentsJson, string outputFieldsJson = """["calc.x"]""", string? edgesJson = null)
    {
        edgesJson ??= """
            [{"source":"input","target":"calc"},{"source":"calc","target":"output"}]
            """;
        return $$"""
            {
              "nodes": [
                { "id": "input", "type": "inputNode", "name": "输入" },
                { "id": "calc", "type": "expressionNode", "name": "计算", "config": { "assignments": {{assignmentsJson}} } },
                { "id": "output", "type": "outputNode", "name": "输出", "config": { "outputFields": {{outputFieldsJson}} } }
              ],
              "edges": {{edgesJson}}
            }
            """;
    }

    [Fact]
    public void Minimal_Expression_Graph_Is_Valid()
    {
        var result = Validate(ExpressionRule("""[{"targetField":"x","expression":"1m"}]"""));
        Assert.True(result.Valid, string.Join("; ", result.Issues));
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Duplicate_Node_Id_And_Unknown_Type_Are_Reported()
    {
        var result = Validate("""
            {
              "nodes": [
                { "id": "input", "type": "inputNode", "name": "输入" },
                { "id": "input", "type": "weirdNode", "name": "怪节点" },
                { "id": "output", "type": "outputNode", "name": "输出", "config": { "outputFields": ["input.a"] } }
              ],
              "edges": [{"source":"input","target":"output"}]
            }
            """);

        Assert.False(result.Valid);
        Assert.Contains(result.Issues, i => i.Code == "NODE_ID_DUPLICATE");
        Assert.Contains(result.Issues, i => i.Code == "NODE_TYPE_UNKNOWN");
    }

    [Fact]
    public void Missing_Output_Node_Is_Reported()
    {
        var result = Validate("""
            {
              "nodes": [
                { "id": "input", "type": "inputNode", "name": "输入" }
              ],
              "edges": []
            }
            """);

        Assert.False(result.Valid);
        Assert.Contains(result.Issues, i => i.Code == "OUTPUT_NODE_COUNT");
    }

    [Fact]
    public void Edge_To_Missing_Node_Is_Reported()
    {
        var result = Validate(ExpressionRule(
            """[{"targetField":"x","expression":"1m"}]""",
            edgesJson: """[{"source":"input","target":"calc"},{"source":"calc","target":"ghost"}]"""));

        Assert.False(result.Valid);
        Assert.Contains(result.Issues, i => i.Code == "EDGE_NODE_MISSING");
    }

    [Fact]
    public void Cycle_Is_Reported()
    {
        var result = Validate(ExpressionRule(
            """[{"targetField":"x","expression":"1m"}]""",
            edgesJson: """[{"source":"input","target":"calc"},{"source":"calc","target":"output"},{"source":"output","target":"calc"}]"""));

        Assert.False(result.Valid);
        Assert.Contains(result.Issues, i => i.Code == "GRAPH_CYCLE");
    }

    [Fact]
    public void Syntax_Error_Is_Reported_With_Assignment()
    {
        var result = Validate(ExpressionRule("""[{"targetField":"x","expression":"1m +"}]"""));

        Assert.False(result.Valid);
        var issue = Assert.Single(result.Issues, i => i.Code == "EXPR_SYNTAX");
        Assert.Equal("calc", issue.NodeId);
        Assert.Equal("x", issue.Assignment);
    }

    [Fact]
    public void Unknown_Identifier_Is_Reported()
    {
        var result = Validate(ExpressionRule("""[{"targetField":"x","expression":"unknownVar + 1"}]"""));

        Assert.False(result.Valid);
        var issue = Assert.Single(result.Issues, i => i.Code == "EXPR_UNKNOWN_NAME");
        Assert.Equal("calc", issue.NodeId);
        Assert.Equal("x", issue.Assignment);
    }

    [Fact]
    public void Reference_To_Non_Ancestor_Node_Is_Reported()
    {
        var result = Validate(ExpressionRule("""[{"targetField":"x","expression":"output.x"}]"""));

        Assert.False(result.Valid);
        Assert.Contains(result.Issues, i => i.Code == "EXPR_NON_ANCESTOR" && i.Assignment == "x");
    }

    [Fact]
    public void Previous_Assignment_Is_Visible_To_Later_Assignments_Only()
    {
        var ok = Validate(ExpressionRule("""[{"targetField":"a","expression":"1m"},{"targetField":"b","expression":"a + 1m"}]""", outputFieldsJson: """["calc.a"]"""));
        Assert.True(ok.Valid, string.Join("; ", ok.Issues));

        var selfRef = Validate(ExpressionRule("""[{"targetField":"a","expression":"a + 1m"}]""", outputFieldsJson: """["calc.a"]"""));
        Assert.False(selfRef.Valid);
        Assert.Contains(selfRef.Issues, i => i.Code == "EXPR_UNKNOWN_NAME");
    }

    [Fact]
    public void Duplicate_And_Reserved_Target_Fields_Are_Reported()
    {
        var duplicate = Validate(ExpressionRule("""[{"targetField":"x","expression":"1m"},{"targetField":"x","expression":"2m"}]"""));
        Assert.Contains(duplicate.Issues, i => i.Code == "EXPR_TARGET_DUPLICATE");

        var reserved = Validate(ExpressionRule("""[{"targetField":"input","expression":"1m"}]""",
            outputFieldsJson: """["calc.input"]"""));
        Assert.Contains(reserved.Issues, i => i.Code == "EXPR_TARGET_RESERVED");
    }

    [Fact]
    public void Unknown_Function_And_Bad_Arity_Are_Reported()
    {
        var unknown = Validate(ExpressionRule("""[{"targetField":"x","expression":"fn.Nope(1m)"}]"""));
        Assert.Contains(unknown.Issues, i => i.Code == "EXPR_UNKNOWN_NAME");

        var arity = Validate(ExpressionRule("""[{"targetField":"x","expression":"Math.Round(1m)"}]"""));
        Assert.Contains(arity.Issues, i => i.Code == "FN_ARG_INVALID");
    }

    [Fact]
    public void Output_Path_Field_Must_Exist()
    {
        var result = Validate(ExpressionRule(
            """[{"targetField":"x","expression":"1m"}]""",
            outputFieldsJson: """["calc.missing"]"""));

        Assert.False(result.Valid);
        Assert.Contains(result.Issues, i => i.Code == "OUTPUT_PATH_INVALID" && i.NodeId == "output");
    }

    [Fact]
    public void Output_Path_Requires_Dot_Format()
    {
        var result = Validate(ExpressionRule(
            """[{"targetField":"x","expression":"1m"}]""",
            outputFieldsJson: """["calc"]"""));

        Assert.False(result.Valid);
        Assert.Contains(result.Issues, i => i.Code == "OUTPUT_PATH_INVALID");
    }

    [Fact]
    public void Comparison_Cell_Without_Column_Expr_Is_Reported()
    {
        var result = Validate("""
            {
              "nodes": [
                { "id": "input", "type": "inputNode", "name": "输入" },
                { "id": "table", "type": "decisionTable", "name": "表", "config": {
                    "hitPolicy": "FIRST",
                    "inputs": [ { "id": "c1", "label": "条件", "expr": "" } ],
                    "outputs": [ { "id": "o1", "label": "值", "field": "fee" } ],
                    "rows": [ { "id": "r1", "inputs": { "c1": "== 1" }, "outputs": { "o1": "1m" } } ]
                } },
                { "id": "output", "type": "outputNode", "name": "输出", "config": { "outputFields": ["table.fee"] } }
              ],
              "edges": [{"source":"input","target":"table"},{"source":"table","target":"output"}]
            }
            """);

        Assert.False(result.Valid);
        var issue = Assert.Single(result.Issues, i => i.Code == "DT_WILDCARD_WITHOUT_EXPR");
        Assert.Equal("table", issue.NodeId);
        Assert.Equal("r1", issue.RowId);
        Assert.Equal("c1", issue.ColumnId);
    }

    [Fact]
    public void Empty_Output_Cell_And_Duplicate_Fields_Are_Reported()
    {
        var result = Validate("""
            {
              "nodes": [
                { "id": "input", "type": "inputNode", "name": "输入" },
                { "id": "table", "type": "decisionTable", "name": "表", "config": {
                    "hitPolicy": "COLLECT",
                    "inputs": [ { "id": "c1", "label": "条件", "expr": "input.x" } ],
                    "outputs": [
                      { "id": "o1", "label": "值1", "field": "fee" },
                      { "id": "o2", "label": "值2", "field": "fee" }
                    ],
                    "rows": [ { "id": "r1", "inputs": { "c1": "-" }, "outputs": { "o1": "-", "o2": "1m" } } ]
                } },
                { "id": "output", "type": "outputNode", "name": "输出", "config": { "outputFields": ["table.fee"] } }
              ],
              "edges": [{"source":"input","target":"table"},{"source":"table","target":"output"}]
            }
            """);

        Assert.False(result.Valid);
        Assert.Contains(result.Issues, i => i.Code == "DT_OUTPUT_FIELD_DUPLICATE");
        Assert.Contains(result.Issues, i => i.Code == "DT_OUTPUT_EMPTY" && i.ColumnId == "o1");
    }

    [Fact]
    public void Unsupported_Schema_Version_Is_Reported()
    {
        var json = JsonSerializer.Serialize(new
        {
            schemaVersion = "2.0",
            nodes = Array.Empty<object>(),
            edges = Array.Empty<object>(),
        });
        var result = Validate(json);
        Assert.Contains(result.Issues, i => i.Code == "SCHEMA_VERSION_UNSUPPORTED");
    }
}
