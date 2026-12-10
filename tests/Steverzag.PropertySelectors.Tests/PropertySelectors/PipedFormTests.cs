using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests;

public class PipedFormTests
{
    public class Product
    {
        public decimal Price { get; set; }
        public double Ratio { get; set; }
        public int Quantity { get; set; }
        public int Digits { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Nickname { get; set; }
        public DateTime Created { get; set; }
        public DateOnly Day { get; set; }
        public DateTimeOffset Stamp { get; set; }
        public List<int> Numbers { get; set; } = [];
        public ProductDetails Details { get; set; } = new();
    }

    public class ProductDetails
    {
        public decimal Price { get; set; }
    }

    private static readonly Product Sample = new()
    {
        Price = 12.3456m,
        Ratio = 0.5,
        Quantity = 7,
        Digits = 1,
        Name = " Lamp ",
        Nickname = null,
        Created = new DateTime(2024, 3, 15, 10, 30, 0),
        Day = new DateOnly(2024, 3, 15),
        Stamp = new DateTimeOffset(2024, 3, 15, 10, 0, 0, TimeSpan.FromHours(2)),
        Numbers = [4, 5, 7],
        Details = new() { Price = 9.87m },
    };

    public static TheoryData<string, string> UnaryMath => new()
    {
        { "Ratio|Acos()", "Acos(Ratio)" },
        { "Ratio|Asin()", "Asin(Ratio)" },
        { "Ratio|Atan()", "Atan(Ratio)" },
        { "Ratio|Ceiling()", "Ceiling(Ratio)" },
        { "Ratio|Cos()", "Cos(Ratio)" },
        { "Ratio|Exp()", "Exp(Ratio)" },
        { "Ratio|Floor()", "Floor(Ratio)" },
        { "Ratio|Log10()", "Log10(Ratio)" },
        { "Ratio|Log()", "Log(Ratio)" },
        { "Ratio|Round()", "Round(Ratio)" },
        { "Ratio|Sign()", "Sign(Ratio)" },
        { "Ratio|Sin()", "Sin(Ratio)" },
        { "Ratio|Sqrt()", "Sqrt(Ratio)" },
        { "Ratio|Tan()", "Tan(Ratio)" },
        { "Ratio|Truncate()", "Truncate(Ratio)" },
    };

    public static TheoryData<string, string> WithArguments => new()
    {
        { "Price|Round(2)", "Round(Price, 2)" },
        { "Price|Round(Digits)", "Round(Price, Digits)" },
        { "Details.Price|Round(Digits)", "Round(Details.Price, Digits)" },
        { "Ratio|Pow(2)", "Pow(Ratio, 2)" },
        { "Ratio|Atan2(1)", "Atan2(Ratio, 1)" },
        { "Quantity|Greatest(10)", "Greatest(Quantity, 10)" },
        { "Quantity|Least(Digits)", "Least(Quantity, Digits)" },
        { "Price|ToDouble()|Greatest(Ratio)", "Greatest(Price|ToDouble(), Ratio)" },
        { "Price|Ceiling()", "Ceiling(Price)" },
        { "Price|Floor()", "Floor(Price)" },
        { "Price|Truncate()", "Truncate(Price)" },
        { "Price|Round()", "Round(Price)" },
        { "Quantity|Round()", "Round(Quantity)" },
        { "Name|Concat(\"!\")", "Concat(Name, \"!\")" },
        { "Name|Concat(\"-\", Nickname)", "Concat(Name, \"-\", Nickname)" },
        { "Name|Concat(\"a\", \"b\", \"c\")", "Concat(Name, \"a\", \"b\", \"c\")" },
        { "Name|Compare(\"b\")", "Compare(Name, \"b\")" },
        { "Nickname|IsNullOrEmpty()", "IsNullOrEmpty(Nickname)" },
        { "Name|IsNullOrWhiteSpace()", "IsNullOrWhiteSpace(Name)" },
        { "Created|AddYears(1)", "AddYears(Created, 1)" },
        { "Created|AddMonths(1)", "AddMonths(Created, 1)" },
        { "Created|AddDays(3)", "AddDays(Created, 3)" },
        { "Created|AddHours(Quantity)", "AddHours(Created, Quantity)" },
        { "Created|AddMinutes(1)", "AddMinutes(Created, 1)" },
        { "Created|AddSeconds(1)", "AddSeconds(Created, 1)" },
        { "Created|AddMilliseconds(1)", "AddMilliseconds(Created, 1)" },
        { "Day|AddDays(Quantity)", "AddDays(Day, Quantity)" },
        { "Stamp|AddHours(1)", "AddHours(Stamp, 1)" },
    };

    public static TheoryData<string, string> InContext => new()
    {
        { "Name|Trim()|Concat(\"!\")", "Concat(Name|Trim(), \"!\")" },
        { "Numbers|Sum()|Sqrt()", "Sqrt(Numbers|Sum())" },
        { "Nickname|Coalesce(Name)|Concat(\"!\")", "Concat(Nickname|Coalesce(Name), \"!\")" },
        { "Price|Round(2) * 3", "Round(Price, 2) * 3" },
        { "Quantity|Greatest(10) - Digits", "Greatest(Quantity, 10) - Digits" },
        { "Created|AddDays(1)|AddHours(2)", "AddHours(AddDays(Created, 1), 2)" },
        { "Ratio|Pow(2)|Sqrt()", "Sqrt(Pow(Ratio, 2))" },
        { "Nickname|Coalesce(Name|Concat(\"?\"))", "Nickname|Coalesce(Concat(Name, \"?\"))" },
    };

    [Theory]
    [MemberData(nameof(UnaryMath))]
    [MemberData(nameof(WithArguments))]
    [MemberData(nameof(InContext))]
    public void PipedForm_BuildsTheSameExpressionAsTheStaticForm(string piped, string @static)
    {
        foreach (var (pipedSelector, staticSelector) in BothForms(piped).Zip(BothForms(@static)))
        {
            var pipedBody = Body(pipedSelector);
            var staticBody = Body(staticSelector);

            Assert.Equal(staticBody.ToString(), pipedBody.ToString());
            Assert.Equal(Evaluate(staticBody), Evaluate(pipedBody));
        }
    }

    [Theory]
    [MemberData(nameof(UnaryMath))]
    [MemberData(nameof(WithArguments))]
    [MemberData(nameof(InContext))]
    public void BothForms_DeclareTheTypeTheyBuild(string piped, string @static)
    {
        foreach (var text in new[] { piped, @static })
        {
            var selector = (PropertySelector<Product>)text;

            Assert.NotNull(selector.Type);
            Assert.Equal(Body(selector).Type, selector.Type);
        }
    }

    [Theory]
    [InlineData("Price|Round(2)", 12.35)]
    [InlineData("Details.Price|Round(Digits)", 9.9)]
    [InlineData("Price|Round(2) * 3", 37.05)]
    [InlineData("Quantity|Least(Digits)", 1)]
    public void PipedForm_GivesTheExpectedValue(string text, double expected)
    {
        foreach (var selector in BothForms(text))
            Assert.Equal(expected, Convert.ToDouble(Evaluate(Body(selector))), 10);
    }

    public static TheoryData<string, object> ExactlyTyped => new()
    {
        { "Price|Round(2)", 12.35m },
        { "Price|Round()", 12m },
        { "Price|Ceiling()", 13m },
        { "Price|Floor()", 12m },
        { "Price|Truncate()", 12m },
        { "Price|Greatest(1)", 12.3456m },
        { "Quantity|Greatest(10)", 10 },
        { "Quantity|Least(Digits)", 1 },
        { "Ratio|Round()", 1d },
        { "Quantity|Round()", 7d },
    };

    [Theory]
    [MemberData(nameof(ExactlyTyped))]
    public void MathFunction_KeepsTheOperandType(string text, object expected)
    {
        foreach (var selector in BothForms(text))
        {
            var value = Evaluate(Body(selector));
            Assert.IsType(expected.GetType(), value);
            Assert.Equal(expected, value);
        }
    }

    [Fact]
    public void DecimalRounding_IsExact()
    {
        var item = new Product { Price = 0.5015m };

        foreach (var selector in BothForms("Price|Round(3)"))
        {
            var value = Expression.Lambda<Func<Product, decimal>>(Body(selector), Root).Compile()(item);

            Assert.Equal(0.502m, value);
        }

        Assert.Equal(typeof(decimal), ((PropertySelector<Product>)"Price|Round(3)").Type);
    }

    [Theory]
    [InlineData("Price|Greatest(1)")]
    [InlineData("Price|Least(1)")]
    public void DecimalMaxAndMin_AreDecimal(string text)
    {
        Assert.Equal(typeof(decimal), ((PropertySelector<Product>)text).Type);
    }

    [Fact]
    public void PipedDateFunction_KeepsTheSubjectType()
    {
        foreach (var selector in BothForms("Day|AddDays(3)"))
            Assert.Equal(new DateOnly(2024, 3, 18), Evaluate(Body(selector)));

        foreach (var selector in BothForms("Stamp|AddHours(1)"))
            Assert.Equal(new DateTimeOffset(2024, 3, 15, 11, 0, 0, TimeSpan.FromHours(2)), Evaluate(Body(selector)));
    }

    [Theory]
    [InlineData("Quantity|Greatest(Quantity, 10)")]
    [InlineData("Ratio|Sqrt(Ratio)")]
    [InlineData("Created|AddDays(Created, 3)")]
    [InlineData("Name|IsNullOrEmpty(Name)")]
    public void PipedForm_WithTheSubjectRepeatedAsAnArgument_IsRejected(string text)
    {
        Assert.Throws<SelectorParseException>(() => (PropertySelector)text);
        Assert.Throws<SelectorParseException>(() => (PropertySelector<Product>)text);
    }

    [Theory]
    [InlineData("Price|Round()")]
    [InlineData("Price|Round(2)")]
    [InlineData("Name|Concat(\"-\", Nickname)")]
    [InlineData("Created|AddDays(3)|AddHours(Quantity)")]
    public void ToString_KeepsThePipedForm(string text)
    {
        foreach (var selector in BothForms(text))
            Assert.Equal(text, selector.ToString());
    }

    private static PropertySelector[] BothForms(string text) =>
        [(PropertySelector)text, (PropertySelector<Product>)text];

    private static readonly ParameterExpression Root = Expression.Parameter(typeof(Product), "p");

    private static Expression Body(PropertySelector selector) => SelectorExpressions.CreateMemberAccess(Root, selector);

    private static object? Evaluate(Expression body) =>
        Expression.Lambda<Func<Product, object?>>(Expression.Convert(body, typeof(object)), Root).Compile()(Sample);
}
