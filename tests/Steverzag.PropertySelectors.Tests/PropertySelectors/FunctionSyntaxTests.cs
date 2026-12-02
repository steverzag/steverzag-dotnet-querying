using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests;

/// <summary>
/// Grammar 0.4 (decision 077): a function is a name directly followed by '(', the parentheses are required, and a
/// function follows '|', never '.'.
/// </summary>
public class FunctionSyntaxTests
{
    public class Phone
    {
        public int Id { get; set; }
        public string Number { get; set; } = "";
    }

    public class Item
    {
        public int Age { get; set; } = 30;
        public decimal Price { get; set; } = 2.4m;
        public string Name { get; set; } = " Ann ";
        public List<Phone> Phones { get; set; } = [new() { Id = 7, Number = "555" }, new() { Id = 3, Number = "111" }];
    }

    private static PropertySelector Parse(string text, bool generic)
        => generic ? (PropertySelector<Item>)text : (PropertySelector)text;

    private static object? Evaluate(PropertySelector selector)
    {
        var parameter = Expression.Parameter(typeof(Item), "x");
        var body = SelectorExpressions.CreateMemberAccess(parameter, selector);
        return Expression.Lambda(body, parameter).Compile().DynamicInvoke(new Item());
    }

    public static TheoryData<string, object, bool> Values
    {
        get
        {
            var data = new TheoryData<string, object, bool>();
            foreach (var generic in new[] { true, false })
            {
                data.Add("Phones|First()|Number", "555", generic);
                data.Add("Phones|OrderBy(Id)|First()|Number", "111", generic);
                data.Add("Phones|Count()", 2, generic);
                data.Add("Phones|Count", 2, generic);
                data.Add("Name|Trim()|Length", 3, generic);
                data.Add("Round(Price) * 2", 4m, generic);
                data.Add("Age + Phones|Count()", 32, generic);
                data.Add("Greatest(Age, Phones|Count())", 30, generic);
                data.Add("5|Sqrt() * 2", Math.Sqrt(5) * 2, generic);
                data.Add("(Price + 1)|Round()", 3m, generic);
            }
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void AFunctionIsANameFollowedByParentheses(string text, object expected, bool generic)
    {
        Assert.Equal(expected, Evaluate(Parse(text, generic)));
    }

    [Theory]
    [InlineData("Phones|First()|Number", "Phones|First()|Number")]
    [InlineData("Phones|OrderBy( Id )|First( )", "Phones|OrderBy(Id)|First()")]
    [InlineData("Price|Greatest(1)", "Price|Greatest(1)")]
    [InlineData("Greatest(Price, 1)", "Greatest(Price, 1)")]
    public void ToString_AlwaysWritesTheParentheses(string text, string expected)
    {
        Assert.Equal(expected, Parse(text, generic: true).ToString());
        Assert.Equal(expected, Parse(text, generic: false).ToString());
    }

    [Fact]
    public void AMissingParenthesis_IsAPropertyLookup_WithAHint()
    {
        var generic = Assert.Throws<SelectorParseException>(() => Parse("Phones|First|Number", generic: true));
        Assert.Equal("Property 'First' was not found on type 'Phone'. To call the function, write 'First()'.", generic.Detail);
        Assert.Equal(7, generic.Position);

        var nonGeneric = Parse("Phones|First|Number", generic: false);
        var whenBuilt = Assert.Throws<SelectorParseException>(() => Evaluate(nonGeneric));
        Assert.EndsWith("To call the function, write 'First()'.", whenBuilt.Detail);
    }

    [Fact]
    public void APropertyWrittenAsACall_IsAnUnknownFunction_WithAHint()
    {
        var exception = Assert.Throws<SelectorParseException>(() => Parse("Age()", generic: true));

        Assert.Equal("Unknown function 'Age'. 'Age' is a property: write it without '()'.", exception.Detail);
        Assert.Equal("Age", exception.Token);
    }

    [Theory]
    [InlineData("Phones.First()", "Phones|First()", 7, true)]
    [InlineData("Phones.First()", "Phones|First()", 7, false)]
    [InlineData("Age + Phones.Count()", "Phones|Count()", 13, true)]
    [InlineData("Greatest(Age, Phones.Count())", "Phones|Count()", 21, false)]
    public void AFunctionAfterADot_IsRejectedWithThePipedForm(string text, string piped, int position, bool generic)
    {
        var exception = Assert.Throws<SelectorParseException>(() => Parse(text, generic));

        Assert.Equal($"A function can't follow '.'. Write it after a pipe: '{piped}'.", exception.Detail);
        Assert.Equal(position, exception.Position);
    }

    [Theory]
    [InlineData("Age + Round (Price)", 11)]
    [InlineData("Greatest(Age, Round (Price))", 19)]
    public void ASpaceBeforeTheArguments_IsRejected_InsideArithmeticAndArguments(string text, int position)
    {
        foreach (var generic in new[] { true, false })
        {
            var exception = Assert.Throws<SelectorParseException>(() => Parse(text, generic));

            Assert.Equal("No space is allowed between a function and its '(': write 'Round('.", exception.Detail);
            Assert.Equal(position, exception.Position);
        }
    }
}
