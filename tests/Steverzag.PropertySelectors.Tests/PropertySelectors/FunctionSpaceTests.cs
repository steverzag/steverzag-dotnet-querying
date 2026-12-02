namespace Steverzag.PropertySelectors.Tests;

public class FunctionSpaceTests
{
    public class Item
    {
        public int Age { get; set; } = 30;
        public double Price { get; set; } = 1.25;
    }

    private static PropertySelector Parse(string text, bool generic)
        => generic ? (PropertySelector<Item>)text : (PropertySelector)text;

    public static TheoryData<string, string, int, string, bool> Rejected
    {
        get
        {
            var data = new TheoryData<string, string, int, string, bool>();
            foreach (var generic in new[] { true, false })
            {
                data.Add("Greatest (Age, 1)", "Greatest", 8, " ", generic);
                data.Add("Greatest   (Age, 1)", "Greatest", 8, "   ", generic);
                data.Add("Price|Round (2)", "Round", 11, " ", generic);
                data.Add("Greatest(Age, Least (Age, 1))", "Least", 19, " ", generic);
                data.Add("Greatest (Age, 1) + 1", "Greatest", 8, " ", generic);
                data.Add("Nope (1)", "Nope", 4, " ", generic);
            }
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Rejected))]
    public void ASpaceBeforeTheArguments_IsRejected_AtTheSpace(string text, string function, int position, string token, bool generic)
    {
        var exception = Assert.Throws<SelectorParseException>(() => Parse(text, generic));

        Assert.Equal($"No space is allowed between a function and its '(': write '{function}('.", exception.Detail);
        Assert.Equal(position, exception.Position);
        Assert.Equal(token, exception.Token);
        Assert.Equal(text, exception.Selector);
    }

    [Theory]
    [InlineData("Greatest(Age, 1)", true)]
    [InlineData("Greatest(Age, 1)", false)]
    [InlineData("Price|Round() ", true)]
    [InlineData("Price|Round() ", false)]
    [InlineData("Price | Round(1) | Sqrt()", true)]
    [InlineData("Price | Round(1) | Sqrt()", false)]
    [InlineData("Greatest(Age, 1) + 1", true)]
    [InlineData("Greatest(Age, 1) + 1", false)]
    public void WithoutASpaceBeforeTheArguments_ItParses(string text, bool generic)
    {
        Parse(text, generic);
    }
}
