namespace RuleCraft.Core.Tests;

public class ComplexBillingTests
{
    private static readonly RuleCompiler Compiler = new();
    private static readonly RuleEngine Engine = new();

    private static ExecutionResult Run(string inputJson)
    {
        var doc = TestSupport.LoadSampleDocument("complex-billing.json");
        var validation = Compiler.Validate(doc);
        Assert.True(validation.Valid, string.Join("; ", validation.Issues));
        Assert.Empty(validation.Issues);
        var graph = Compiler.Compile(doc);
        return Engine.Execute(graph, RuleInput.FromJson(inputJson));
    }

    [Fact]
    public void Complex_Sample_Validates_Without_Issues()
    {
        var result = Compiler.Validate(TestSupport.LoadSampleDocument("complex-billing.json"));
        Assert.True(result.Valid);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Promo_Yto_Weight40_Applies_Channel_And_Amount_Discount()
    {
        var result = Run("""{ "isPromo": true, "carrier": "YTO", "skus": ["SKU_VIP"], "weight": 40, "province": "浙江" }""");

        Assert.True(result.Success, result.Error?.Message);
        Assert.Equal("大促", TestSupport.StringField(result, "node_promo", "promoType"));
        Assert.Equal("大促-圆通9折", TestSupport.StringField(result, "node_channel", "channelRule"));
        Assert.Equal(0.9m, TestSupport.DecimalField(result, "node_channel", "discountRate"));
        Assert.Equal(120m, TestSupport.DecimalField(result, "node_calc_base", "baseFee"));
        Assert.Equal(108m, TestSupport.DecimalField(result, "node_calc_base", "channelDiscounted"));
        Assert.Equal(44m, TestSupport.DecimalField(result, "node_tier", "tierFee"));
        Assert.Equal(152m, TestSupport.DecimalField(result, "node_subtotal", "subtotal"));
        Assert.Equal("满100-95折", TestSupport.StringField(result, "node_amount_discount", "amountRule"));
        Assert.Equal(0.95m, TestSupport.DecimalField(result, "node_amount_discount", "amountRate"));
        Assert.Equal(7.6m, TestSupport.DecimalField(result, "node_final", "savedAmount"));
        Assert.Equal(144.4m, TestSupport.DecimalField(result, "node_final", "finalAmount"));
    }

    [Fact]
    public void NonPromo_Zto_Weight100_Applies_Channel85_And_Amount85()
    {
        var result = Run("""{ "isPromo": false, "carrier": "ZTO", "skus": ["SKU_COLD"], "weight": 100, "province": "浙江" }""");

        Assert.True(result.Success, result.Error?.Message);
        Assert.Equal("非大促", TestSupport.StringField(result, "node_promo", "promoType"));
        Assert.Equal("非大促-中通85折", TestSupport.StringField(result, "node_channel", "channelRule"));
        Assert.Equal(0.85m, TestSupport.DecimalField(result, "node_channel", "discountRate"));
        Assert.Equal(300m, TestSupport.DecimalField(result, "node_calc_base", "baseFee"));
        Assert.Equal(255m, TestSupport.DecimalField(result, "node_calc_base", "channelDiscounted"));
        Assert.Equal(104m, TestSupport.DecimalField(result, "node_tier", "tierFee"));
        Assert.Equal(359m, TestSupport.DecimalField(result, "node_subtotal", "subtotal"));
        Assert.Equal("满300-85折", TestSupport.StringField(result, "node_amount_discount", "amountRule"));
        Assert.Equal(0.85m, TestSupport.DecimalField(result, "node_amount_discount", "amountRate"));
        Assert.Equal(53.85m, TestSupport.DecimalField(result, "node_final", "savedAmount"));
        Assert.Equal(305.15m, TestSupport.DecimalField(result, "node_final", "finalAmount"));
    }

    [Fact]
    public void Promo_Other_Carrier_Keeps_Price_And_Gets_Amount_Discount()
    {
        var result = Run("""{ "isPromo": true, "carrier": "SF", "skus": [], "weight": 30, "province": "浙江" }""");

        Assert.True(result.Success, result.Error?.Message);
        Assert.Equal("大促-其他渠道不变", TestSupport.StringField(result, "node_channel", "channelRule"));
        Assert.Equal(1m, TestSupport.DecimalField(result, "node_channel", "discountRate"));
        Assert.Equal(90m, TestSupport.DecimalField(result, "node_calc_base", "channelDiscounted"));
        Assert.Equal(34m, TestSupport.DecimalField(result, "node_tier", "tierFee"));
        Assert.Equal(124m, TestSupport.DecimalField(result, "node_subtotal", "subtotal"));
        Assert.Equal("满100-95折", TestSupport.StringField(result, "node_amount_discount", "amountRule"));
        Assert.Equal(6.2m, TestSupport.DecimalField(result, "node_final", "savedAmount"));
        Assert.Equal(117.8m, TestSupport.DecimalField(result, "node_final", "finalAmount"));
    }

    [Fact]
    public void NonPromo_Other_Carrier_Weight10_No_Discount()
    {
        var result = Run("""{ "isPromo": false, "carrier": "SF", "skus": [], "weight": 10, "province": "浙江" }""");

        Assert.True(result.Success, result.Error?.Message);
        Assert.Equal("非大促-其他渠道不变", TestSupport.StringField(result, "node_channel", "channelRule"));
        Assert.Equal(30m, TestSupport.DecimalField(result, "node_calc_base", "channelDiscounted"));
        Assert.Equal(14m, TestSupport.DecimalField(result, "node_tier", "tierFee"));
        Assert.Equal(44m, TestSupport.DecimalField(result, "node_subtotal", "subtotal"));
        Assert.Equal("未满100-不打折", TestSupport.StringField(result, "node_amount_discount", "amountRule"));
        Assert.Equal(0m, TestSupport.DecimalField(result, "node_final", "savedAmount"));
        Assert.Equal(44m, TestSupport.DecimalField(result, "node_final", "finalAmount"));
    }

    [Fact]
    public void Zero_Weight_Produces_Zero_Without_Error()
    {
        var result = Run("""{ "isPromo": true, "carrier": "YTO", "skus": [], "weight": 0, "province": "浙江" }""");

        Assert.True(result.Success, result.Error?.Message);
        Assert.Equal(0m, TestSupport.DecimalField(result, "node_calc_base", "baseFee"));
        Assert.Equal(0m, TestSupport.DecimalField(result, "node_tier", "tierFee"));
        Assert.Equal(0m, TestSupport.DecimalField(result, "node_subtotal", "subtotal"));
        Assert.Equal(0m, TestSupport.DecimalField(result, "node_final", "finalAmount"));
    }
}
