using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests.ArithmeticSelectors;

/// <summary>Decision 146: <c>Round</c>'s digits are C#'s range, 0 to 28 for a decimal and 0 to 15 for a double, everywhere.</summary>
public class RoundDigitsTests
{
    public class Item
    {
        public decimal Price { get; set; } = 1.23456m;
        public decimal? Maybe { get; set; } = 1.23456m;
        public double Real { get; set; } = 1.23456;
        public int Whole { get; set; } = 7;
        public int Digits { get; set; } = 2;
    }

    private static Expression Build(PropertySelector selector)
        => SelectorExpressions.CreateMemberAccess(Expression.Parameter(typeof(Item), "x"), selector);

    public static TheoryData<string, string> OutOfRange => new()
    {
        { "Price|Round(-1)", "Round: the digits ('-1') must be from 0 to 28 for a decimal: 'Price|Round(-1)'." },
        { "Price|Round(29)", "Round: the digits ('29') must be from 0 to 28 for a decimal: 'Price|Round(29)'." },
        { "Round(Price, 29)", "Round: the digits ('29') must be from 0 to 28 for a decimal: 'Round(Price, 29)'." },
        { "Maybe|Round(29)", "Round: the digits ('29') must be from 0 to 28 for a decimal: 'Maybe|Round(29)'." },
        { "Real|Round(16)", "Round: the digits ('16') must be from 0 to 15 for a double: 'Real|Round(16)'." },
        { "Whole|Round(-1)", "Round: the digits ('-1') must be from 0 to 15 for a double: 'Whole|Round(-1)'." },
        { "Round(2.5, 99)", "Round: the digits ('99') must be from 0 to 15 for a double: 'Round(2.5, 99)'." },
        { "Price|Round(9999999999)", "Round: the digits ('9999999999L') must be from 0 to 28 for a decimal: 'Price|Round(9999999999L)'." },
    };

    [Theory]
    [MemberData(nameof(OutOfRange))]
    public void DigitsOutOfRange_AreASelectorParseException_InBothForms(string text, string detail)
    {
        var generic = Assert.Throws<SelectorParseException>(() => (PropertySelector<Item>)text);
        var built = Assert.Throws<SelectorParseException>(() => Build(text));

        Assert.Contains(detail, generic.Message);
        Assert.Contains(detail, built.Message);
        Assert.Equal(generic.Position, built.Position);
    }

    [Theory]
    [InlineData("Price|Round(0)")]
    [InlineData("Price|Round(28)")]
    [InlineData("(Price / 10)|Round() * 10")]
    [InlineData("Maybe|Round(28)")]
    [InlineData("Real|Round(0)")]
    [InlineData("Real|Round(15)")]
    [InlineData("Whole|Round(15)")]
    [InlineData("Price|Round(Digits)")]
    public void DigitsInRange_OrFromAMember_Build(string text)
    {
        PropertySelector<Item> generic = text;

        Build(text);
        var item = Expression.Parameter(typeof(Item), "x");
        var body = Expression.Convert(SelectorExpressions.CreateMemberAccess(item, generic), typeof(object));
        Assert.NotNull(Expression.Lambda<Func<Item, object?>>(body, item).Compile()(new Item()));
    }
}
