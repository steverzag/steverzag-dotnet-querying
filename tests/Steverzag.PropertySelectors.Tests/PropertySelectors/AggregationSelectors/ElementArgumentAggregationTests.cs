using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests.AggregationSelectors;

/// <summary>
/// <c>AGGR_SUM</c>, <c>AGGR_AVG</c>, <c>AGGR_MIN</c> and <c>AGGR_MAX</c> with an argument computed per element
/// (Shapely Shop finding 11): <c>Lines|$FN_AGGR_SUM(Amount * Weight)</c>.
/// </summary>
public class ElementArgumentAggregationTests
{
    private class Line
    {
        public int Amount { get; set; }
        public double Weight { get; set; }
        public decimal? Discount { get; set; }
        public string Name { get; set; } = "";
        public short Stock { get; set; } = 5;
    }

    private class Order
    {
        public List<Line> Lines { get; set; } = [];
        public string Code { get; set; } = "";
    }

    // 30 × 1.5 + 10 × 2.5 + 20 × 3 = 130
    private static Order Sample() => new()
    {
        Lines =
        [
            new() { Amount = 30, Weight = 1.5, Discount = 0.1m, Name = "b" },
            new() { Amount = 10, Weight = 2.5, Discount = null, Name = "c" },
            new() { Amount = 20, Weight = 3.0, Discount = 0.3m, Name = "a" },
        ],
    };

    private static object? Evaluate(PropertySelector<Order> selector, Order order)
    {
        var parameter = Expression.Parameter(typeof(Order), "x");
        var body = SelectorExpressions.CreateMemberAccess(parameter, selector);
        return Expression.Lambda<Func<Order, object?>>(Expression.Convert(body, typeof(object)), parameter).Compile()(order);
    }

    private static object? Evaluate(PropertySelector selector, Order order)
    {
        var parameter = Expression.Parameter(typeof(Order), "x");
        var body = SelectorExpressions.CreateMemberAccess(parameter, selector);
        return Expression.Lambda<Func<Order, object?>>(Expression.Convert(body, typeof(object)), parameter).Compile()(order);
    }

    [Theory]
    [InlineData("Lines|$FN_AGGR_SUM(Amount * Weight)", typeof(double), 130.0)]
    [InlineData("Lines|$FN_AGGR_SUM(Amount * 2)", typeof(int), 120)]
    [InlineData("Lines|$FN_AGGR_AVG(Amount * 2)", typeof(double?), 40.0)]
    [InlineData("Lines|$FN_AGGR_AVG(Weight)", typeof(double?), 7.0 / 3)]
    [InlineData("Lines|$FN_AGGR_MIN(Amount * 2)", typeof(int?), 20)]
    [InlineData("Lines|$FN_AGGR_MAX(Amount * Weight)", typeof(double?), 60.0)]
    [InlineData("Lines|$FN_AGGR_MAX(Name)", typeof(string), "c")]
    public void TheArgumentIsComputedPerElement_ThenAggregated(string text, Type type, object expected)
    {
        PropertySelector<Order> generic = text;
        PropertySelector nonGeneric = text;

        Assert.Equal(type, generic.Type);
        Assert.Equal(expected, Evaluate(generic, Sample()));
        Assert.Equal(expected, Evaluate(nonGeneric, Sample()));
    }

    [Fact]
    public void ANullableArgument_SumsWithoutTheNulls()
    {
        PropertySelector<Order> selector = "Lines|$FN_AGGR_SUM(Discount)";

        Assert.Equal(typeof(decimal?), selector.Type);
        Assert.Equal(0.4m, Evaluate(selector, Sample()));
    }

    [Fact]
    public void AFunctionInTheArgument_IsAppliedPerElement()
    {
        PropertySelector<Order> selector = "Lines|$FN_AGGR_SUM(Weight|$FN_MATH_CEILING)";

        Assert.Equal(8.0, Evaluate(selector, Sample()));
    }

    [Theory]
    [InlineData("Lines|$FN_AGGR_SUM(Amount * Weight)", 0.0)]
    [InlineData("Lines|$FN_AGGR_AVG(Amount * Weight)", null)]
    [InlineData("Lines|$FN_AGGR_MIN(Amount)", null)]
    [InlineData("Lines|$FN_AGGR_MAX(Amount)", null)]
    public void OnAnEmptyCollection_SumIsZero_AndTheOthersAreNull(string text, object? expected)
    {
        PropertySelector<Order> selector = text;

        Assert.Equal(expected is null ? null : Convert.ChangeType(expected, Nullable.GetUnderlyingType(selector.Type!) ?? selector.Type!),
            Evaluate(selector, new Order()));
    }

    [Fact]
    public void TheResultCanBePipedFurther()
    {
        PropertySelector<Order> selector = "Lines|$FN_AGGR_SUM(Amount * Weight)|$FN_MATH_ROUND";

        Assert.Equal(130.0, Evaluate(selector, Sample()));
    }

    [Fact]
    public void WithoutAnArgument_NothingChanges()
    {
        PropertySelector<Order> selector = "Lines.Amount|$FN_AGGR_SUM";

        Assert.Equal(typeof(int), selector.Type);
        Assert.Equal(60, Evaluate(selector, Sample()));
    }

    [Theory]
    [InlineData("Lines|$FN_AGGR_SUM(Name)")]
    [InlineData("Lines|$FN_AGGR_AVG(Name)")]
    public void SumAndAvg_RejectANonNumericArgument(string text)
    {
        var error = Assert.Throws<SelectorParseException>(() => { PropertySelector<Order> _ = text; });

        Assert.Contains("must be an int, long, float, double or decimal, not a string", error.Message);
    }

    [Fact]
    public void AShortHasNoSum_ButArithmeticWidensIt()
    {
        Assert.Throws<SelectorParseException>(() => { PropertySelector<Order> _ = "Lines|$FN_AGGR_SUM(Stock)"; });

        PropertySelector<Order> widened = "Lines|$FN_AGGR_SUM(Stock * 1)";
        Assert.Equal(typeof(int), widened.Type);
        Assert.Equal(15, Evaluate(widened, Sample()));
    }

    [Fact]
    public void TheArgumentIsReadOnTheElement_NotOnTheRoot()
    {
        Assert.Throws<SelectorParseException>(() => { PropertySelector<Order> _ = "Lines|$FN_AGGR_SUM(Code)"; });
    }

    [Theory]
    [InlineData("Code|$FN_AGGR_SUM(Length)")]
    [InlineData("Lines|$FN_AGGR_SUM(Amount, Weight)")]
    public void ATargetThatIsNotACollection_OrTwoArguments_AreRejected(string text)
    {
        Assert.Throws<SelectorParseException>(() => { PropertySelector<Order> _ = text; });
    }

    [Fact]
    public void ToString_ParsesBackToTheSameSelector()
    {
        PropertySelector<Order> selector = "Lines|$FN_AGGR_SUM(Amount * Weight)";
        PropertySelector<Order> again = selector.ToString();

        Assert.Equal(selector.Type, again.Type);
        Assert.Equal(130.0, Evaluate(again, Sample()));
    }
}
