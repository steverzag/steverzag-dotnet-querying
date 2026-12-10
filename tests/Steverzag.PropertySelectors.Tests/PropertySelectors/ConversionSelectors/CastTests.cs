using System.Linq.Expressions;
using Steverzag.PropertySelectors.Metadata;
using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.Tests.ConversionSelectors;

/// <summary>Decision 093.7: the casts, strict and provider-translated; no text to number, which is the Parse family's.</summary>
public class CastTests
{
    public class Line
    {
        public int Quantity { get; set; } = 7;
        public int? MaybeQuantity { get; set; }
        public long Big { get; set; } = 9_000_000_000;
        public short Small { get; set; } = -3;
        public byte Tiny { get; set; } = 200;
        public double Real { get; set; } = 2.7;
        public float Single { get; set; } = -2.7f;
        public decimal Price { get; set; } = 10.50m;
        public decimal? MaybePrice { get; set; }
        public bool Active { get; set; } = true;
        public string Text { get; set; } = "12";
        public DateTime When { get; set; } = new(2026, 1, 2);
    }

    private static object? Evaluate(string text, bool generic, Line? line = null)
    {
        PropertySelector selector = generic ? (PropertySelector<Line>)text : (PropertySelector)text;
        var parameter = Expression.Parameter(typeof(Line), "l");
        var body = SelectorExpressions.CreateMemberAccess(parameter, selector);
        if (generic) Assert.Equal(body.Type, selector.Type);
        return Expression.Lambda(body, parameter).Compile().DynamicInvoke(line ?? new Line());
    }

    private static Type TypeOf(string text) => ((PropertySelector)(PropertySelector<Line>)text).Type!;

    public static TheoryData<string, object?, Type> Values => new()
    {
        { "Real|ToInt()", 2, typeof(int) },
        { "Single|ToInt()", -2, typeof(int) },
        { "(Real * -1)|ToInt()", -2, typeof(int) },
        { "Price|ToInt()", 10, typeof(int) },
        { "(Price * -1)|ToInt()", -10, typeof(int) },
        { "Small|ToInt()", -3, typeof(int) },
        { "Quantity|ToInt()", 7, typeof(int) },
        { "Big|ToLong()", 9_000_000_000L, typeof(long) },
        { "Real|ToLong()", 2L, typeof(long) },
        { "Quantity|ToDouble()", 7d, typeof(double) },
        { "Price|ToDouble()", 10.5d, typeof(double) },
        { "Single|ToDouble()", (double)-2.7f, typeof(double) },
        { "Quantity|ToDecimal()", 7m, typeof(decimal) },
        { "Big|ToDecimal()", 9_000_000_000m, typeof(decimal) },
        { "Quantity|ToText()", "7", typeof(string) },
        { "Price|ToText()", "10.50", typeof(string) },
        { "Active|ToText()", "True", typeof(string) },
        { "Tiny|ToText()", "200", typeof(string) },
        { "(Quantity / 2)|ToDouble()", 3d, typeof(double) },
        { "Quantity / 2|ToDouble()", 3.5d, typeof(double?) },
        { "MaybeQuantity|ToLong()", null, typeof(long?) },
        { "MaybePrice|ToInt()", null, typeof(int?) },
        { "MaybeQuantity|ToText()", null, typeof(string) },
    };

    [Theory]
    [MemberData(nameof(Values))]
    public void ACast_ConvertsThePipedValue_InBothForms(string text, object? expected, Type type)
    {
        Assert.Equal(type, TypeOf(text));
        Assert.Equal(expected, Evaluate(text, generic: true));
        Assert.Equal(expected, Evaluate(text, generic: false));
    }

    [Fact]
    public void ANullableValue_ConvertsWhenSet()
    {
        Assert.Equal(4L, Evaluate("MaybeQuantity|ToLong()", generic: true, new Line { MaybeQuantity = 4 }));
        Assert.Equal(-3, Evaluate("MaybePrice|ToInt()", generic: true, new Line { MaybePrice = -3.99m }));
        Assert.Equal("4", Evaluate("MaybeQuantity|ToText()", generic: true, new Line { MaybeQuantity = 4 }));
    }

    [Theory]
    [InlineData("Big|ToInt()")]
    [InlineData("(Real * 1e10)|ToInt()")]
    [InlineData("(Real * 1e30)|ToLong()")]
    [InlineData("(Price * 1000000000)|ToInt()")]
    public void AValueOutOfRange_Throws_RatherThanWrapping(string text)
    {
        var exception = Assert.Throws<System.Reflection.TargetInvocationException>(() => Evaluate(text, generic: true));
        Assert.IsType<OverflowException>(exception.InnerException);
    }

    [Theory]
    [InlineData("Text|ToInt()")]
    [InlineData("Text|ToDouble()")]
    [InlineData("Text|ToDecimal()")]
    [InlineData("Real|ToDecimal()")]
    [InlineData("Price|ToDecimal()")]
    [InlineData("Real|ToText()")]
    [InlineData("Single|ToText()")]
    [InlineData("Text|ToText()")]
    [InlineData("When|ToText()")]
    [InlineData("When|ToInt()")]
    [InlineData("Active|ToInt()")]
    public void AnUnsupportedSource_IsAParseError(string text)
    {
        Assert.ThrowsAny<SelectorParseException>(() => (PropertySelector)(PropertySelector<Line>)text);
        Assert.ThrowsAny<Exception>(() => Evaluate(text, generic: false));
    }

    [Theory]
    [InlineData("MaybeQuantity|ToLong() == null", true)]
    [InlineData("MaybePrice|ToInt() != null", false)]
    [InlineData("Quantity|ToDouble() > 6.5", true)]
    public void ACastOfANullableValue_ComparesWithNull_InBothForms(string text, bool expected)
    {
        Assert.Equal(expected, Evaluate(text, generic: true));
        Assert.Equal(expected, Evaluate(text, generic: false));
    }

    [Fact]
    public void TheCasts_AreInTheCatalog_AsConversions()
    {
        foreach (var name in new[] { "ToInt", "ToLong", "ToDouble", "ToDecimal", "ToText" })
        {
            Assert.Equal(FunctionCategory.Conversion, FunctionCatalog.Find(name)!.Category);
        }
        Assert.Contains("ToText", FunctionCatalog.After(typeof(decimal)).Select(f => f.Function.Name));
        Assert.DoesNotContain("ToText", FunctionCatalog.After(typeof(double)).Select(f => f.Function.Name));
        Assert.DoesNotContain("ToInt", FunctionCatalog.After(typeof(string)).Select(f => f.Function.Name));
    }
}
