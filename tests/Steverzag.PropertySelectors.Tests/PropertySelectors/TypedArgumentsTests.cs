using System.Linq.Expressions;
using Steverzag.PropertySelectors.Extensions;

namespace Steverzag.PropertySelectors.Tests;

public class TypedArgumentsTests
{
    public class Order
    {
        public DateTime Created { get; set; } = new(2024, 1, 10);
        public DateOnly Day { get; set; } = new(2024, 1, 10);
        public DateTimeOffset Stamp { get; set; } = new(2024, 1, 10, 8, 0, 0, TimeSpan.FromHours(2));
        public int Quantity { get; set; } = 4;
        public long Views { get; set; } = 9;
        public decimal Price { get; set; } = 2.5m;
        public DateTime? Deleted { get; set; }
        public int? Maybe { get; set; }
        public int? Other { get; set; } = 7;
        public double Ratio { get; set; } = 1.26;
        public List<Line> Lines { get; set; } =
        [
            new() { Weight = 3, Bonus = 0 },
            new() { Weight = 1, Bonus = 5 },
            new() { Weight = 2, Bonus = 0 },
        ];
    }

    public class Line
    {
        public int Weight { get; set; }
        public int Bonus { get; set; }
    }

    private static Expression Body(PropertySelector selector, out ParameterExpression parameter)
    {
        parameter = Expression.Parameter(typeof(Order), "o");
        return SelectorExpressions.CreateMemberAccess(parameter, selector);
    }

    private static object? Evaluate(PropertySelector selector, Order order)
    {
        var body = Body(selector, out var parameter);
        return Expression.Lambda(body, parameter).Compile().DynamicInvoke(order);
    }

    // The function's generic argument is the piped type, so read Parameters without naming it.
    private static IReadOnlyList<PropertySelector> Arguments(PropertySelector function) =>
        (IReadOnlyList<PropertySelector>)function.GetType().GetProperty("Parameters")!.GetValue(function)!;

    // ── Declared type = built type, static form ─────────────────────────────

    public static TheoryData<string> StaticForms => new()
    {
        "AddDays(Created, 3)",
        "AddDays(Day, 3)",
        "AddDays(Stamp, 3)",
        "AddMonths(Day, Quantity)",
        "Greatest(Quantity, Views)",
        "Least(Quantity, Price)",
        "Round(Price, 1)",
        "Round(Quantity)",
        "Ceiling(Ratio)",
        "Greatest(Round(Ratio), Quantity)",
        "Greatest(Quantity * 2, Views)",
        "Greatest(Maybe|Coalesce(0), 1)",
        "Maybe|Coalesce(Other)",
        "Maybe|Coalesce(Other, Quantity)",
        "Maybe|Coalesce(Other|Coalesce(Quantity))",
        "Deleted|Coalesce(Created)|AddDays(1)",
    };

    [Theory]
    [MemberData(nameof(StaticForms))]
    public void GenericForm_DeclaresTheTypeItBuilds(string text)
    {
        PropertySelector<Order> selector = text;

        Assert.NotNull(selector.Type);
        Assert.Equal(Body(selector, out _).Type, selector.Type);
    }

    [Theory]
    [InlineData("AddDays(Day, 3)", typeof(DateOnly))]
    [InlineData("AddDays(Stamp, 3)", typeof(DateTimeOffset))]
    [InlineData("Greatest(Quantity, Views)", typeof(long))]
    [InlineData("Maybe|Coalesce(Other)", typeof(int?))]
    [InlineData("Maybe|Coalesce(Other, Quantity)", typeof(int))]
    public void GenericForm_DeclaresTheArgumentDrivenType(string text, Type expected)
    {
        PropertySelector<Order> selector = text;

        Assert.Equal(expected, selector.Type);
    }

    [Fact]
    public void PropertyArguments_CarryTheirType()
    {
        PropertySelector<Order> selector = "Greatest(Quantity, Views)";

        Assert.Equal([typeof(int), typeof(long)], Arguments(selector).Select(a => a.Type));
    }

    [Fact]
    public void NonGenericForm_StaysUntypedUntilBuilt()
    {
        PropertySelector selector = "AddDays(Day, 3)";

        Assert.Null(selector.Type);
        Assert.Equal(typeof(DateOnly), Body(selector, out _).Type);
    }

    [Fact]
    public void ToGeneric_TypesTheArguments()
    {
        PropertySelector selector = "AddDays(Day, 3)";

        Assert.Equal(typeof(DateOnly), selector.ToGeneric<Order>().Type);
    }

    // ── A function chained after an argument-typed one ──────────────────────

    [Fact]
    public void FunctionAfterCoalesceWithAPropertyFallback_Works()
    {
        PropertySelector<Order> selector = "Maybe|Coalesce(Other)|Greatest(5)";

        Assert.Equal(typeof(int?), Arguments(selector.ChildSelector!.ChildSelector!)[0].Type);
        Assert.Equal(7, Evaluate(selector, new Order()));
        Assert.Equal(5, Evaluate(selector, new Order { Other = 1 }));
    }

    // ── Argument scope ──────────────────────────────────────────────────────

    [Fact]
    public void OrderingArguments_AreTypedAgainstTheElement()
    {
        PropertySelector<Order> selector = "Lines|OrderBy(Weight)";

        Assert.Equal(typeof(int), Arguments(selector.ChildSelector!)[0].Type);
    }

    [Fact]
    public void FunctionsInsideAnOrderingArgument_ResolveAgainstTheElement()
    {
        PropertySelector<Order> selector = "Lines|OrderBy(Weight|Greatest(Bonus))|First()";

        var first = (Line)Evaluate(selector, new Order())!;

        Assert.Equal(2, first.Weight);
    }

    [Fact]
    public void OrderingArguments_ThatOnlyExistOnTheRoot_AreRejectedWhenParsed()
    {
        Assert.Throws<SelectorParseException>(() => (PropertySelector<Order>)"Lines|OrderBy(Quantity)");
    }

    // ── Errors move to parse time in the generic form ───────────────────────

    [Theory]
    [InlineData("Greatest(Quantity, Missing)")]
    [InlineData("Quantity|Greatest(Missing)")]
    [InlineData("Maybe|Coalesce(Missing)")]
    [InlineData("Greatest(Quantity, Round(Missing))")]
    public void UnknownPropertyInAnArgument_FailsWhenParsed(string text)
    {
        var exception = Assert.Throws<SelectorParseException>(() => (PropertySelector<Order>)text);
        Assert.Contains("'Missing'", exception.Message);

        PropertySelector nonGeneric = text;
        Assert.ThrowsAny<Exception>(() => Body(nonGeneric, out _));
    }

    [Fact]
    public void StructuralErrors_AreReportedBeforeArgumentErrors()
    {
        var count = Assert.Throws<SelectorParseException>(() => (PropertySelector<Order>)"Round(Missing, 1, 2)");
        Assert.StartsWith("Round can't be called with 3 arguments", count.Message);

        var piped = Assert.Throws<SelectorParseException>(() => (PropertySelector<Order>)"Quantity|Join(\",\", Missing)");
        Assert.StartsWith("Join takes no piped value", piped.Message);
    }

    [Fact]
    public void ElementAt_StillReadsItsIntegerLiteral()
    {
        PropertySelector<Order> selector = "Lines|ElementAt(1)";

        Assert.Equal(1, ((Line)Evaluate(selector, new Order())!).Weight);
    }
}
