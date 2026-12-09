namespace Steverzag.PropertySelectors.Tests;

/// <summary>
/// Grammar 0.4 (decision 077): '$' is reserved outside quoted strings, text in the old '$FN_' form gets a migration
/// hint, and a function is a name followed by '('.
/// </summary>
public class ReservedDollarTests
{
    public class Line
    {
        public int Id { get; set; }
    }

    public class Item
    {
        public int Age { get; set; } = 30;
        public string Name { get; set; } = "Ann";
        public decimal Price { get; set; } = 2.5m;
        public List<Line> Lines { get; set; } = [new() { Id = 4 }];
    }

    private static PropertySelector Parse(string text, bool generic)
        => generic ? (PropertySelector<Item>)text : (PropertySelector)text;

    private const string Reserved = "'$' is reserved; write it inside a quoted string to use it as text.";

    public static TheoryData<string, int, bool> ADollar
    {
        get
        {
            var data = new TheoryData<string, int, bool>();
            foreach (var generic in new[] { true, false })
            {
                data.Add("$", 0, generic);
                data.Add("$FOO", 0, generic);
                data.Add("$ARITH_OPERATION", 0, generic);
                data.Add("Age|$FOO", 4, generic);
                data.Add("Lines|First()|$FOO", 14, generic);
                data.Add("$FOO|Age", 0, generic);
                data.Add("Age + $FOO", 6, generic);
                data.Add("(Age + 1)|$FOO", 10, generic);
                data.Add("Greatest(Age, $FOO)", 14, generic);
                data.Add("$FN_ELM_FIRST", 0, generic);
                data.Add("Price|$FN_MATH_ROUND(2)", 6, generic);
                data.Add("Greatest(Age, $FN_MATH_MIN(Age, 1))", 14, generic);
                data.Add("Name|$FN_STR_CONCAT(\")\", Name)", 5, generic);
                data.Add("Age + Name|$FN_STR_LENGTH", 11, generic);
            }
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ADollar))]
    public void ADollarOutsideQuotes_IsReserved(string text, int position, bool generic)
    {
        var exception = Assert.Throws<SelectorParseException>(() => Parse(text, generic));

        Assert.Equal(Reserved, exception.Detail);
        Assert.Equal("$", exception.Token);
        Assert.Equal(position, exception.Position);
        Assert.Equal(text, exception.Selector);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADollarInsideQuotes_IsText(bool generic)
    {
        var selector = Parse("\"$5\"|Concat(Name)", generic);

        Assert.Equal("\"$5\"|Concat(Name)", selector.ToString());
    }

    public static TheoryData<string, string, int, bool> Unknown
    {
        get
        {
            var data = new TheoryData<string, string, int, bool>();
            foreach (var generic in new[] { true, false })
            {
                data.Add("Nope()", "Nope", 0, generic);
                data.Add("Nope(Age)", "Nope", 0, generic);
                data.Add("Age|Nope()", "Nope", 4, generic);
                data.Add("Lines|First()|Nope()", "Nope", 14, generic);
                data.Add("Age + Nope()", "Nope", 6, generic);
                data.Add("(Age + 1)|Nope()", "Nope", 10, generic);
                data.Add("Greatest(Age, Nope())", "Nope", 14, generic);
            }
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Unknown))]
    public void AnUnregisteredName_IsAnUnknownFunction(string text, string name, int position, bool generic)
    {
        var exception = Assert.Throws<SelectorParseException>(() => Parse(text, generic));

        Assert.Equal($"Unknown function '{name}'.", exception.Detail);
        Assert.Equal(name, exception.Token);
        Assert.Equal(position, exception.Position);
        Assert.Equal(text, exception.Selector);
    }

    public static TheoryData<string, string, string, int, bool> WronglyCased
    {
        get
        {
            var data = new TheoryData<string, string, string, int, bool>();
            foreach (var generic in new[] { true, false })
            {
                data.Add("Name|trim()", "trim", "Trim", 5, generic);
                data.Add("greatest(Age, 1)", "greatest", "Greatest", 0, generic);
                data.Add("Lines|COUNT()", "COUNT", "Count", 6, generic);
                data.Add("Age + Name|toUpper()", "toUpper", "ToUpper", 11, generic);
            }
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(WronglyCased))]
    public void AWronglyCasedName_IsUnknown_AndNamesTheRegisteredOne(string text, string name, string registered, int position, bool generic)
    {
        var exception = Assert.Throws<SelectorParseException>(() => Parse(text, generic));

        Assert.Equal($"Unknown function '{name}'. Function names are case-sensitive: '{registered}'.", exception.Detail);
        Assert.Equal(name, exception.Token);
        Assert.Equal(position, exception.Position);
    }
}
