namespace RuleCraft.Core.Tests;

public class SampleBillingTests
{
    private static readonly RuleCompiler Compiler = new();
    private static readonly RuleEngine Engine = new();

    private static ExecutionResult RunSample(string inputJson)
    {
        var doc = TestSupport.LoadSampleDocument();
        var validation = Compiler.Validate(doc);
        Assert.True(validation.Valid, string.Join("; ", validation.Issues));
        var graph = Compiler.Compile(doc);
        return Engine.Execute(graph, RuleInput.FromJson(inputJson));
    }

    [Fact]
    public void Sample_Validates_WithOnlyMissingFallbackWarning()
    {
        var result = Compiler.Validate(TestSupport.LoadSampleDocument());
        Assert.True(result.Valid, string.Join("; ", result.Issues));
        var warning = Assert.Single(result.Issues);
        Assert.Equal(ValidationSeverity.Warning, warning.Severity);
        Assert.Equal("DT_NO_FALLBACK", warning.Code);
        Assert.Equal("node_tier_fee", warning.NodeId);
    }

    [Fact]
    public void Promo_Yto_Hits_First_Row_And_Applies_Discount()
    {
        var result = RunSample("""
            { "isPromo": true, "carrier": "YTO", "skus": ["SKU_VIP"], "weight": 3.5, "province": "浙江" }
            """);

        Assert.True(result.Success, result.Error?.Message);
        Assert.Equal("大促-圆通专享价", TestSupport.StringField(result, "node_op_fee", "branchName"));
        Assert.Equal(1.2m, TestSupport.DecimalField(result, "node_op_fee", "fee"));
        Assert.Equal(6.75m, TestSupport.DecimalField(result, "node_tier_fee", "fee"));
        Assert.Equal(0m, TestSupport.DecimalField(result, "node_pipeline", "addonSum"));
        Assert.Equal(7.95m, TestSupport.DecimalTraceField(result, "node_pipeline", "discountableBase"));
        Assert.Equal(6.36m, TestSupport.DecimalField(result, "node_pipeline", "afterDiscount"));
        Assert.Equal(6.36m, TestSupport.DecimalField(result, "node_pipeline", "cappedBase"));
        Assert.Equal(6.36m, TestSupport.DecimalField(result, "node_pipeline", "finalAmount"));

        var opTrace = result.Trace.Single(t => t.NodeId == "node_op_fee");
        Assert.True(opTrace.Success);
        Assert.Equal(0, opTrace.HitRowIndex);
        Assert.Equal(new[] { "r1" }, opTrace.HitRowIds);
    }

    [Fact]
    public void Promo_Vip_Without_Yto_Hits_Second_Row()
    {
        var result = RunSample("""
            { "isPromo": true, "carrier": "SF", "skus": ["OTHER", "SKU_VIP"], "weight": 3.5, "province": "浙江" }
            """);

        Assert.True(result.Success, result.Error?.Message);
        Assert.Equal("大促-VIP商品价", TestSupport.StringField(result, "node_op_fee", "branchName"));
        Assert.Equal(1.5m, TestSupport.DecimalField(result, "node_op_fee", "fee"));
        Assert.Equal(6.75m, TestSupport.DecimalField(result, "node_tier_fee", "fee"));
        Assert.Equal(8.25m, TestSupport.DecimalTraceField(result, "node_pipeline", "discountableBase"));
        Assert.Equal(6.6m, TestSupport.DecimalField(result, "node_pipeline", "afterDiscount"));
        Assert.Equal(6.6m, TestSupport.DecimalField(result, "node_pipeline", "finalAmount"));

        var opTrace = result.Trace.Single(t => t.NodeId == "node_op_fee");
        Assert.Equal(1, opTrace.HitRowIndex);
        Assert.Equal(new[] { "r2" }, opTrace.HitRowIds);
    }

    [Fact]
    public void Promo_Generic_Falls_To_Third_Row()
    {
        var result = RunSample("""
            { "isPromo": true, "carrier": "SF", "skus": ["OTHER"], "weight": 1.5, "province": "浙江" }
            """);

        Assert.True(result.Success, result.Error?.Message);
        Assert.Equal("大促-通用价", TestSupport.StringField(result, "node_op_fee", "branchName"));
        Assert.Equal(1.8m, TestSupport.DecimalField(result, "node_op_fee", "fee"));
        Assert.Equal(3.75m, TestSupport.DecimalField(result, "node_tier_fee", "fee"));
        Assert.Equal(5.55m, TestSupport.DecimalTraceField(result, "node_pipeline", "discountableBase"));
        Assert.Equal(4.44m, TestSupport.DecimalField(result, "node_pipeline", "afterDiscount"));
        Assert.Equal(4.44m, TestSupport.DecimalField(result, "node_pipeline", "finalAmount"));

        var opTrace = result.Trace.Single(t => t.NodeId == "node_op_fee");
        Assert.Equal(2, opTrace.HitRowIndex);
    }

    [Fact]
    public void Non_Promo_Falls_To_Fallback_Row()
    {
        var result = RunSample("""
            { "isPromo": false, "carrier": "YTO", "skus": [], "weight": 2, "province": "浙江" }
            """);

        Assert.True(result.Success, result.Error?.Message);
        Assert.Equal("日常-标准兜底价", TestSupport.StringField(result, "node_op_fee", "branchName"));
        Assert.Equal(2.5m, TestSupport.DecimalField(result, "node_op_fee", "fee"));
        Assert.Equal(4.5m, TestSupport.DecimalField(result, "node_tier_fee", "fee"));
        Assert.Equal(7.0m, TestSupport.DecimalTraceField(result, "node_pipeline", "discountableBase"));
        Assert.Equal(7.0m, TestSupport.DecimalField(result, "node_pipeline", "afterDiscount"));
        Assert.Equal(7.0m, TestSupport.DecimalField(result, "node_pipeline", "cappedBase"));
        Assert.Equal(7.0m, TestSupport.DecimalField(result, "node_pipeline", "finalAmount"));

        var opTrace = result.Trace.Single(t => t.NodeId == "node_op_fee");
        Assert.Equal(3, opTrace.HitRowIndex);
        var addonTrace = result.Trace.Single(t => t.NodeId == "node_addon_fee");
        Assert.Null(addonTrace.HitRowIndex);
        Assert.NotNull(addonTrace.HitRowIds);
        Assert.Empty(addonTrace.HitRowIds!);
    }

    [Fact]
    public void Collect_Addons_Both_Hit_And_Cap_Applies()
    {
        var result = RunSample("""
            { "isPromo": false, "carrier": "YTO", "skus": ["SKU_COLD"], "weight": 10, "province": "西藏" }
            """);

        Assert.True(result.Success, result.Error?.Message);
        Assert.Equal(2.5m, TestSupport.DecimalField(result, "node_op_fee", "fee"));
        Assert.Equal(14m, TestSupport.DecimalField(result, "node_tier_fee", "fee"));
        Assert.Equal(13m, TestSupport.DecimalField(result, "node_pipeline", "addonSum"));
        Assert.Equal(16.5m, TestSupport.DecimalTraceField(result, "node_pipeline", "discountableBase"));
        Assert.Equal(16.5m, TestSupport.DecimalField(result, "node_pipeline", "afterDiscount"));
        Assert.Equal(12m, TestSupport.DecimalField(result, "node_pipeline", "cappedBase"));
        Assert.Equal(25m, TestSupport.DecimalField(result, "node_pipeline", "finalAmount"));

        var addonTrace = result.Trace.Single(t => t.NodeId == "node_addon_fee");
        Assert.Null(addonTrace.HitRowIndex);
        Assert.Equal(new[] { "ra1", "ra2" }, addonTrace.HitRowIds);
        var addonOutput = Assert.IsType<List<object?>>(addonTrace.Output);
        Assert.Equal(2, addonOutput.Count);
        Assert.Equal(5m, Assert.IsType<Dictionary<string, object?>>(addonOutput[0])["fee"]);
        Assert.Equal(8m, Assert.IsType<Dictionary<string, object?>>(addonOutput[1])["fee"]);
    }

    [Fact]
    public void Collect_Addons_With_Promo_Discount()
    {
        var result = RunSample("""
            { "isPromo": true, "carrier": "YTO", "skus": ["SKU_COLD"], "weight": 6, "province": "西藏" }
            """);

        Assert.True(result.Success, result.Error?.Message);
        Assert.Equal(1.2m, TestSupport.DecimalField(result, "node_op_fee", "fee"));
        Assert.Equal(10m, TestSupport.DecimalField(result, "node_tier_fee", "fee"));
        Assert.Equal(13m, TestSupport.DecimalField(result, "node_pipeline", "addonSum"));
        Assert.Equal(11.2m, TestSupport.DecimalTraceField(result, "node_pipeline", "discountableBase"));
        Assert.Equal(8.96m, TestSupport.DecimalField(result, "node_pipeline", "afterDiscount"));
        Assert.Equal(8.96m, TestSupport.DecimalField(result, "node_pipeline", "cappedBase"));
        Assert.Equal(21.96m, TestSupport.DecimalField(result, "node_pipeline", "finalAmount"));
    }

    [Fact]
    public void Zero_Weight_Leaves_Tier_Node_Empty_And_Reports_Pipeline_Error_Location()
    {
        var result = RunSample("""
            { "isPromo": false, "carrier": "SF", "skus": [], "weight": 0, "province": "浙江" }
            """);

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
        Assert.Equal("EXPR_TYPE", result.Error!.Code);
        Assert.Equal("node_pipeline", result.Error.NodeId);
        Assert.Equal("discountableBase", result.Error.Assignment);

        var tierTrace = result.Trace.Single(t => t.NodeId == "node_tier_fee");
        Assert.True(tierTrace.Success);
        Assert.Null(tierTrace.HitRowIndex);
        Assert.Empty(TestSupport.Dict(tierTrace.Output));
    }

    [Fact]
    public void Output_Contains_Only_Configured_Paths()
    {
        var result = RunSample("""
            { "isPromo": true, "carrier": "SF", "skus": [], "weight": 2, "province": "浙江" }
            """);

        Assert.True(result.Success, result.Error?.Message);
        var root = TestSupport.Dict(result.Output);
        Assert.Equal(new[] { "node_op_fee", "node_pipeline", "node_tier_fee" }, root.Keys.OrderBy(x => x).ToArray());
        var opNode = TestSupport.Dict(root["node_op_fee"]);
        Assert.Equal(2, opNode.Count);
        Assert.False(opNode.ContainsKey("out_rule"));
        var pipeline = TestSupport.Dict(root["node_pipeline"]);
        Assert.Equal(4, pipeline.Count);
        Assert.False(pipeline.ContainsKey("discountableBase"));
    }
}
