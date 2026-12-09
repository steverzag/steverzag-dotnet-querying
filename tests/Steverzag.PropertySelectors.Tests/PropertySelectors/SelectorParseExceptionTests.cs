using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests;

public class SelectorParseExceptionTests
{
    public class Order
    {
        public int Amount { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Nickname { get; set; }
        public List<Line> Lines { get; set; } = [];
    }

    public class Line
    {
        public double Weight { get; set; }
    }

    private static SelectorParseException Generic(string text)
        => Assert.Throws<SelectorParseException>(() => (PropertySelector<Order>)text);

    private static SelectorParseException NonGeneric(string text)
        => Assert.Throws<SelectorParseException>(() => (PropertySelector)text);

    private static Expression Body(PropertySelector selector)
        => SelectorExpressions.CreateMemberAccess(Expression.Parameter(typeof(Order), "x"), selector);

    [Fact]
    public void IsAnArgumentException()
    {
        Assert.IsAssignableFrom<ArgumentException>(Generic("Missing"));
    }

    [Fact]
    public void UnknownPropertyInAChain_GivesItsPositionAndToken()
    {
        var exception = Generic("Lines|Missing");

        Assert.Equal("Property 'Missing' was not found on type 'Line'.", exception.Detail);
        Assert.Equal("Lines|Missing", exception.Selector);
        Assert.Equal(6, exception.Position);
        Assert.Equal("Missing", exception.Token);
        Assert.Equal("Property 'Missing' was not found on type 'Line'. Position 6 in 'Lines|Missing'.", exception.Message);
    }

    [Fact]
    public void UnknownPropertyInANestedPath_PointsAtTheMissingSegment()
    {
        var exception = Generic("Lines.Missing");

        Assert.Equal("Property 'Missing' was not found on type 'Line'.", exception.Detail);
        Assert.Equal(6, exception.Position);
        Assert.Equal("Missing", exception.Token);
    }

    [Fact]
    public void UnknownProperty_IsReportedTheSameWayInBothForms()
    {
        var generic = Generic("Lines.Missing");
        var nonGeneric = Assert.Throws<SelectorParseException>(() => Body((PropertySelector)"Lines.Missing"));

        Assert.Equal(generic.Detail, nonGeneric.Detail);
        Assert.Equal(generic.Token, nonGeneric.Token);
        Assert.Equal(generic.Position, nonGeneric.Position);
        Assert.Equal(generic.Message, nonGeneric.Message);
    }

    [Theory]
    [InlineData("Missing")]
    [InlineData("Lines.Missing")]
    [InlineData("Name|Missing")]
    [InlineData("Name|Trim()|Missing")]
    [InlineData("Lines|First()|Missing")]
    [InlineData("Greatest(Amount, Missing)")]
    [InlineData("Greatest(Amount, Sqrt(Missing))")]
    [InlineData("Lines|Sum(Missing)")]
    [InlineData("Amount + Missing")]
    [InlineData("Amount * Greatest(Amount, Missing)")]
    [InlineData("(Amount + 1)|Missing")]
    [InlineData("Amount > 1 && Missing == 2")]
    [InlineData("If(Missing > 1, 1, 2)")]
    public void TheNonGenericForm_PointsAtTheSameSpotInTheWholeSelector(string text)
    {
        var generic = Generic(text);
        var nonGeneric = Assert.Throws<SelectorParseException>(() => Body((PropertySelector)text));

        Assert.Equal(text.IndexOf("Missing"), nonGeneric.Position);
        Assert.Equal(text, nonGeneric.Selector);
        Assert.Equal("Missing", nonGeneric.Token);
        Assert.Equal(generic.Detail, nonGeneric.Detail);
        Assert.Equal(generic.Message, nonGeneric.Message);
    }

    [Fact]
    public void AReusedSelector_KeepsItsPositions()
    {
        PropertySelector selector = "Greatest(Amount, Missing)";

        var first = Assert.Throws<SelectorParseException>(() => Body(selector));
        var second = Assert.Throws<SelectorParseException>(() => Body(selector));

        Assert.Equal(17, first.Position);
        Assert.Equal(17, second.Position);
    }

    [Fact]
    public void UnknownPropertyInAnArgument_PointsInsideTheArgument()
    {
        const string text = "Greatest(Amount, Sqrt(Missing))";

        var exception = Generic(text);

        Assert.Equal(text.IndexOf("Missing"), exception.Position);
        Assert.Equal("Missing", exception.Token);
        Assert.Equal(text, exception.Selector);
    }

    [Fact]
    public void UnknownFunction_IsNamed()
    {
        foreach (var exception in new[] { Generic("Name|Nope(1)"), NonGeneric("Name|Nope(1)") })
        {
            Assert.Equal("Unknown function 'Nope'. Position 5 in 'Name|Nope(1)'.", exception.Message);
            Assert.Equal("Nope", exception.Token);
        }
    }

    [Fact]
    public void ArgumentTypeErrors_GiveTheFunctionPosition()
    {
        var exception = Generic("Name|Sqrt()");

        Assert.Equal(5, exception.Position);
        Assert.StartsWith("Sqrt: the piped value 'Name' must be a number", exception.Detail);
    }

    [Theory]
    [InlineData("Amount * Missing", 9, "Missing")]
    [InlineData("Amount * 2 3", 11, "3")]
    [InlineData("Amount * #2", 9, "#")]
    [InlineData("(Amount + 2", 0, "(")]
    [InlineData("Amount +", 8, null)]
    public void ArithmeticErrors_GiveTheirPosition(string text, int position, string? token)
    {
        var exception = Generic(text);

        Assert.Equal(text, exception.Selector);
        Assert.Equal(position, exception.Position);
        Assert.Equal(token, exception.Token);
    }

    [Fact]
    public void LeftoverOperand_IsRejected()
    {
        // The parser used to stop after "Amount * 2" and silently drop the rest.
        var exception = NonGeneric("Amount * 2 3");

        Assert.Equal("Unexpected '3': an operator is missing before it. Position 11 in 'Amount * 2 3'.", exception.Message);
    }

    [Theory]
    [InlineData("Name)", "Unbalanced parentheses: unexpected ')'.", 4)]
    [InlineData("Coalesce(Nickname, \"x)", "Unterminated string literal: a '\"' is never closed.", 19)]
    [InlineData("Name| |Amount", "Empty part: '|' must sit between two parts.", 5)]
    [InlineData("Name|", "Empty part: '|' must sit between two parts.", 5)]
    [InlineData("Greatest(Amount,,1)", "Empty argument 2.", 16)]
    [InlineData("Sqrt(Amount)x", "Unexpected 'x' after the closing ')'.", 12)]
    public void SyntaxErrors_AreRejectedInBothForms(string text, string detail, int position)
    {
        foreach (var exception in new[] { Generic(text), NonGeneric(text) })
        {
            Assert.Equal(detail, exception.Detail);
            Assert.Equal(position, exception.Position);
        }
    }

    [Fact]
    public void WithoutAPosition_TheMessageIsTheDetail()
    {
        var exception = new SelectorParseException("Something is wrong.", "Name");

        Assert.Equal("Something is wrong.", exception.Message);
    }

    [Fact]
    public void TheTokenIsAddedWhenTheDetailDoesNotNameIt()
    {
        var exception = new SelectorParseException("Something is wrong.", "Name|Other", 5, "Other");

        Assert.Equal("Something is wrong. Position 5 ('Other') in 'Name|Other'.", exception.Message);
    }
}
