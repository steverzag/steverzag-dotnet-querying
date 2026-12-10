using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests;

// Decision 083: `:name` resolves to an expression the caller supplies when it parses.
public class SelectorNamesTests
{
    public class Review
    {
        public int Stars { get; set; }
    }

    public class Line
    {
        public int Quantity { get; set; } = 40;
        public decimal Price { get; set; } = 12.5m;
        public string Product { get; set; } = "Pen";
        public List<Review> Reviews { get; set; } = [new() { Stars = 4 }, new() { Stars = 2 }];
    }

    private static readonly SelectorNames Names = SelectorNames.Empty
        .AddValue("total", 200m)
        .AddValue("budget", 10m)
        .AddValue("digits", 1)
        .AddValue("label", "abc")
        .Add("ten", Expression.Constant(10))
        .Add<Line, int>("twice", l => l.Quantity * 2);

    private static object? Evaluate(PropertySelector selector, Line? row = null)
    {
        var parameter = Expression.Parameter(typeof(Line), "x");
        var body = SelectorExpressions.CreateMemberAccess(parameter, selector);
        return Expression.Lambda(body, parameter).Compile().DynamicInvoke(row ?? new Line());
    }

    public static TheoryData<string, object?, Type> Values => new()
    {
        { ":total", 200m, typeof(decimal) },
        { ":ten", 10, typeof(int) },
        { ":twice", 80, typeof(int) },
        { "Quantity / :total * 100", 20m, typeof(decimal?) },
        { "-:ten", -10, typeof(int) },
        { "(:ten + 2) * 3", 36, typeof(int) },
        { "Price > :budget", true, typeof(bool) },
        { "Price > :budget && :ten < 5", false, typeof(bool) },
        { "!(:ten == 10)", false, typeof(bool) },
        { "Price|Round(:digits)", 12.5m, typeof(decimal) },
        { "Round(:total / 3, :digits)", 66.7m, typeof(decimal) },
        { "Greatest(Quantity, Least(:twice, 50))", 50, typeof(int) },
        { "If(Price > :budget, :label, \"no\")", "abc", typeof(string) },
        { ":total|Round(1)", 200m, typeof(decimal) },
        { ":label|Length", 3, typeof(int?) },
        { ":label|ToUpper()|Length + :ten", 13, typeof(int?) },
        { ":twice + Quantity", 120, typeof(int) },
        { "Reviews|Sum(Stars * :ten)", 60, typeof(int) },
    };

    [Theory]
    [MemberData(nameof(Values))]
    public void AName_ResolvesToWhatTheCallerSupplied(string text, object? expected, Type type)
    {
        var selector = Names.Parse<Line>(text);

        Assert.Equal(expected, Evaluate(selector));
        Assert.Equal(type, selector.Type);
        Assert.Equal(type, SelectorExpressions.CreateMemberAccess(Expression.Parameter(typeof(Line), "x"), selector).Type);
    }

    [Theory]
    [InlineData(":total")]
    [InlineData("Quantity / :total * 100")]
    [InlineData(":label|Length")]
    [InlineData("Round(:total, :digits)")]
    public void ToString_KeepsTheName_InBothForms(string text)
    {
        Assert.Equal(text, Names.Parse<Line>(text).ToString());
        Assert.Equal(text, ((PropertySelector)text).ToString());
    }

    [Fact]
    public void AValue_IsSentAsAParameter_NotAConstant()
    {
        var body = SelectorExpressions.CreateMemberAccess(Expression.Parameter(typeof(Line), "x"), Names.Parse<Line>(":total"));

        var member = Assert.IsAssignableFrom<MemberExpression>(body);
        Assert.IsAssignableFrom<ConstantExpression>(member.Expression);
    }

    [Fact]
    public void APerRowName_ReadsTheRowItIsBuiltOn()
    {
        var selector = Names.Parse<Line>(":twice + 1");

        Assert.Equal(7, Evaluate(selector, new Line { Quantity = 3 }));
    }

    [Fact]
    public void APerRowName_IsRejected_WhereTheRowIsAnotherType()
    {
        var exception = Assert.Throws<SelectorParseException>(() => Names.Parse<Line>("Reviews|OrderBy(:twice)|First()|Stars"));

        Assert.Equal("':twice' is computed from a Line row; here the row is a Review.", exception.Detail);
        Assert.Equal(":twice", exception.Token);
        Assert.Equal(16, exception.Position);
    }

    [Theory]
    [InlineData(":missing", 0)]
    [InlineData("Quantity / :missing", 11)]
    [InlineData("Round(Price, :missing)", 13)]
    [InlineData("Price > 1 && :missing", 13)]
    [InlineData(":missing|Round(2)", 0)]
    public void AnUnknownName_IsRejected_AtItsPosition(string text, int position)
    {
        var exception = Assert.Throws<SelectorParseException>(() => Names.Parse<Line>(text));

        Assert.Equal("Unknown name ':missing'.", exception.Detail);
        Assert.Equal(":missing", exception.Token);
        Assert.Equal(position, exception.Position);
    }

    [Fact]
    public void AnUnknownName_NamesTheDifferentlyCasedOne()
    {
        var exception = Assert.Throws<SelectorParseException>(() => Names.Parse<Line>(":Total"));

        Assert.Equal("Unknown name ':Total'. Names are case-sensitive: ':total'.", exception.Detail);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithoutNames_TheGenericFormRejectsAName(bool plain)
    {
        var exception = Assert.Throws<SelectorParseException>(() => plain ? (PropertySelector<Line>)":total" : SelectorPolicy.All.Parse<Line>(":total"));

        Assert.Equal("Unknown name ':total'.", exception.Detail);
    }

    [Fact]
    public void Names_DontLeakIntoALaterParse()
    {
        Names.Parse<Line>(":total");

        Assert.Throws<SelectorParseException>(() => (PropertySelector<Line>)":total");
    }

    [Theory]
    [InlineData("Quantity|:total", ":total", 9, true)]
    [InlineData("Quantity|:total", ":total", 9, false)]
    [InlineData("Price + Reviews|:ten", ":ten", 16, true)]
    public void ANameAfterAPipe_IsRejected(string text, string token, int position, bool generic)
    {
        var exception = Assert.Throws<SelectorParseException>(() => generic ? Names.Parse<Line>(text) : (PropertySelector)text);

        Assert.Equal("A name can't follow '|': it would discard the value before it.", exception.Detail);
        Assert.Equal(token, exception.Token);
        Assert.Equal(position, exception.Position);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AMemberAfterAName_NeedsAPipe(bool generic)
    {
        var exception = Assert.Throws<SelectorParseException>(() => generic ? Names.Parse<Line>(":label.Length") : (PropertySelector)":label.Length");

        Assert.Equal("A member can't follow a name with '.'. Write it after a pipe: ':label|Length'.", exception.Detail);
        Assert.Equal(6, exception.Position);
    }

    [Fact]
    public void TheNonGenericForm_KeepsTheNameAsText_AndRejectsItWhenBuilt()
    {
        PropertySelector selector = "Quantity / :total * 100";

        var exception = Assert.Throws<SelectorParseException>(() => Evaluate(selector));
        Assert.Equal(":total", exception.Token);
        Assert.Equal(20m, Evaluate(selector.ToGeneric<Line>(Names)));
    }

    [Fact]
    public void AMemberFilter_AppliesToTheSelector_NotToWhatANameStandsFor()
    {
        var filter = SelectorPolicy.All.Hide<Line>(l => l.Quantity);

        Assert.Equal(80, Evaluate(filter.Parse<Line>(":twice", Names)));
        Assert.Throws<SelectorParseException>(() => filter.Parse<Line>("Quantity + :ten", Names));
    }

    [Theory]
    [InlineData("total")]
    [InlineData("_x1")]
    [InlineData("Año")]
    public void AValidName_IsAdded(string name)
    {
        var names = SelectorNames.Empty.AddValue(name, 1);

        Assert.True(names.Contains(name));
        Assert.False(SelectorNames.Empty.Contains(name));
        Assert.Equal(1, Evaluate(names.Parse<Line>(":" + name)));
    }

    [Theory]
    [InlineData(":total", "Give the name without the leading ':': 'total'.")]
    [InlineData("1x", "'1x' isn't a valid name: use a letter or '_', then letters, digits or '_'.")]
    [InlineData("a.b", "'a.b' isn't a valid name: use a letter or '_', then letters, digits or '_'.")]
    [InlineData("", "'' isn't a valid name: use a letter or '_', then letters, digits or '_'.")]
    public void AnInvalidName_IsRejected(string name, string message)
    {
        var exception = Assert.Throws<ArgumentException>(() => SelectorNames.Empty.AddValue(name, 1));

        Assert.StartsWith(message, exception.Message);
    }

    [Fact]
    public void ANameAddedTwice_IsRejected()
    {
        Assert.Throws<ArgumentException>(() => Names.AddValue("total", 1));
    }
}
