using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests.ArithmeticSelectors;

public class LiteralPipeTests
{
    public class Order
    {
        public int Age { get; set; } = 30;
        public string Name { get; set; } = "Ann";
        public decimal Price { get; set; } = 2.5m;
    }

    private static Expression Body(PropertySelector selector, out ParameterExpression parameter)
    {
        parameter = Expression.Parameter(typeof(Order), "o");
        return SelectorExpressions.CreateMemberAccess(parameter, selector);
    }

    private static object? Evaluate(PropertySelector selector)
    {
        var body = Body(selector, out var parameter);
        return Expression.Lambda(body, parameter).Compile().DynamicInvoke(new Order());
    }

    private static PropertySelector Parse(string text, bool generic)
        => generic ? (PropertySelector<Order>)text : (PropertySelector)text;

    public static TheoryData<string, object?, bool> Values
    {
        get
        {
            var data = new TheoryData<string, object?, bool>();
            foreach (var generic in new[] { true, false })
            {
                data.Add("Age + 4|Sqrt()", 32.0, generic);
                data.Add("Age + 2.25|Sqrt()", 31.5, generic);
                data.Add("4|Sqrt() + Age", 32.0, generic);
                data.Add("Age * 9|Sqrt()|Round()", 90.0, generic);
                data.Add("Age + 2|Pow(3)", 38.0, generic);
                data.Add("Age + 5L|Greatest(7L)", 37L, generic);
                data.Add("Price * 3m|Round(0)", 7.5m, generic);
                data.Add("Age + \"ab\"|Length", 32, generic);
                data.Add("\"ab\"|Length * Age", 60, generic);
                data.Add("Age + \"a|b\"|Length", 33, generic);
                data.Add("Age + \"say \"\"hi\"\"\"|Length", 38, generic);
                data.Add("Age + \"  ab \"|Trim()|Length", 32, generic);
                data.Add("Age - -4|Sqrt()", 32.0, generic);
                data.Add("-4|Sqrt()", -2.0, generic);
                data.Add("-4|Sqrt() + Age", 28.0, generic);
                data.Add("Age + 4 |Sqrt()", 32.0, generic);
                data.Add("Age + 4| Sqrt()", 32.0, generic);
                data.Add("Age + 4 | Sqrt() | Round()", 32.0, generic);
                data.Add("Age + Age |Sqrt()", 30 + Math.Sqrt(30), generic);
                data.Add("Age + Name| Substring(0, 2)|Length", 32, generic);
                data.Add("Greatest(1 + 4|Sqrt(), 2)", 3.0, generic);
                data.Add("(Age + 9|Sqrt())|Round()", 33.0, generic);
            }
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void ALiteralInsideArithmetic_CanBePiped(string text, object? expected, bool generic)
    {
        var selector = Parse(text, generic);

        Assert.Equal(expected, Evaluate(selector));
        if (generic || selector.Type is not null)
            Assert.Equal(Body(selector, out _).Type, selector.Type);
    }

    [Theory]
    [InlineData("Age + 4|Sqrt()", "Age + 4|Sqrt()")]
    [InlineData("Age + 4 | Sqrt()", "Age + 4|Sqrt()")]
    [InlineData("Age + \"ab\"|Length", "Age + \"ab\"|Length")]
    [InlineData("-4|Sqrt()", "-4|Sqrt()")]
    public void ToString_KeepsThePipeOnTheLiteral_AndReparses(string text, string expected)
    {
        foreach (var generic in new[] { true, false })
        {
            var selector = Parse(text, generic);

            Assert.Equal(expected, selector.ToString());
            Assert.Equal(Evaluate(selector), Evaluate(Parse(selector.ToString(), generic)));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UnaryMinus_AppliesAfterThePipe(bool generic)
    {
        var piped = Body(Parse("-4|Sqrt()", generic), out _);

        Assert.Equal(ExpressionType.Negate, piped.NodeType);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PlainNegativeLiterals_AreStillLiterals(bool generic)
    {
        var body = Body(Parse("Age * -2", generic), out _);

        Assert.Equal("(o.Age * -2)", body.ToString());
        Assert.Equal("Age * -2", Parse("Age * -2", generic).ToString());
    }

    [Theory]
    [InlineData("Age + 4|", 8)]
    [InlineData("Age + 4 | ", 9)]
    [InlineData("Age + \"ab\"|", 11)]
    public void APipeWithNothingAfterIt_IsAnEmptyPart(string text, int position)
    {
        foreach (var generic in new[] { true, false })
        {
            var exception = Assert.Throws<SelectorParseException>(() => Parse(text, generic));

            Assert.Equal("Empty part: '|' must sit between two parts.", exception.Detail);
            Assert.Equal(position, exception.Position);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnUnknownMemberAfterAPipedLiteral_GivesItsPosition(bool generic)
    {
        var exception = Assert.Throws<SelectorParseException>(() => Body(Parse("Age + 4|Missing", generic), out _));

        Assert.Equal("Property 'Missing' was not found on type 'int'.", exception.Detail);
        Assert.Equal(8, exception.Position);
        Assert.Equal("Age + 4|Missing", exception.Selector);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AMissingOperator_IsStillReported(bool generic)
    {
        var exception = Assert.Throws<SelectorParseException>(() => Parse("Age + 4 3|Sqrt()", generic));

        Assert.StartsWith("Unexpected '3|Sqrt()': an operator is missing before it.", exception.Message);
    }
}
