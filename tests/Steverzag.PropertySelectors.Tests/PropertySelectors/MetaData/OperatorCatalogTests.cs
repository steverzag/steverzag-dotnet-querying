using Steverzag.PropertySelectors.Metadata;

namespace Steverzag.PropertySelectors.Tests.MetaData;

// Decision 079: the operators a selector accepts after a value, and the ones completions offer as text is typed.
public class OperatorCatalogTests
{
    public enum Level { Low, High }

    public class Customer
    {
        public string Name { get; set; } = "";
    }

    public class Product
    {
        public string Name { get; set; } = "";
        public decimal Price { get; set; }
        public int? Stock { get; set; }
        public bool IsActive { get; set; }
        public bool? IsGift { get; set; }
        public Level Level { get; set; }
        public DateTime Created { get; set; }
        public Customer? Customer { get; set; }
        public List<int> Numbers { get; set; } = [];
    }

    private static readonly string[] Arithmetic = ["+", "-", "*", "/"];
    private static readonly string[] Equality = ["==", "!="];
    private static readonly string[] Comparisons = ["==", "!=", "<", ">", "<=", ">="];
    private static readonly string[] Logical = ["&&", "||"];

    private static string[] Texts(IReadOnlyList<OperatorMatch> operators) => [.. operators.Select(o => o.Text)];

    public static TheoryData<Type, string[]> OperatorsByType => new()
    {
        { typeof(int), [.. Arithmetic, .. Comparisons] },
        { typeof(decimal?), [.. Arithmetic, .. Comparisons] },
        { typeof(DateTime), Comparisons },
        { typeof(TimeSpan?), Comparisons },
        { typeof(Level), Comparisons },
        { typeof(string), Equality },
        { typeof(Guid), Equality },
        { typeof(bool), [.. Equality, .. Logical] },
        { typeof(bool?), Equality },
        { typeof(Customer), Equality },
        { typeof(List<int>), [] },
        { typeof(char), [] },
    };

    [Theory]
    [MemberData(nameof(OperatorsByType))]
    public void After_ListsTheOperatorsATypeAccepts(Type type, string[] expected)
        => Assert.Equal(expected, Texts(OperatorCatalog.After(type)));

    [Fact]
    public void After_GivesEachOperatorItsKind()
    {
        var kinds = OperatorCatalog.After(typeof(bool)).ToDictionary(o => o.Text, o => o.Kind);

        Assert.Equal(OperatorKind.Comparison, kinds["=="]);
        Assert.Equal(OperatorKind.Logical, kinds["&&"]);
        Assert.Equal(OperatorKind.Arithmetic, OperatorCatalog.After(typeof(int))[0].Kind);
    }

    [Theory]
    [InlineData("Price", new[] { "+", "-", "*", "/", "==", "!=", "<", ">", "<=", ">=" })]
    [InlineData("Price ", new[] { "+", "-", "*", "/", "==", "!=", "<", ">", "<=", ">=" })]
    [InlineData("Name", new[] { "==", "!=" })]
    [InlineData("IsActive", new[] { "==", "!=", "&&", "||" })]
    [InlineData("IsGift", new[] { "==", "!=" })]
    [InlineData("Customer", new[] { "==", "!=" })]
    [InlineData("Customer.Name", new[] { "==", "!=" })]
    [InlineData("Numbers|Count()", new[] { "+", "-", "*", "/", "==", "!=", "<", ">", "<=", ">=" })]
    [InlineData("Round(Price, 2)", new[] { "+", "-", "*", "/", "==", "!=", "<", ">", "<=", ">=" })]
    [InlineData("(Price > 1)", new[] { "==", "!=", "&&", "||" })]
    [InlineData("!IsActive", new[] { "==", "!=", "&&", "||" })]
    public void Completions_OfferTheOperatorsAfterAWholeOperand(string text, string[] expected)
        => Assert.Equal(expected, Texts(SelectorPolicy.All.Complete<Product>(text).Operators));

    [Theory]
    [InlineData("Price > 1", new[] { "+", "-", "*", "/", "&&", "||" })]
    [InlineData("Price > Price + 1", new[] { "+", "-", "*", "/", "&&", "||" })]
    [InlineData("Name == \"a\"", new[] { "&&", "||" })]
    [InlineData("Price > 1 && Price", new[] { "+", "-", "*", "/", "==", "!=", "<", ">", "<=", ">=" })]
    [InlineData("Price > 1 && Name", new[] { "==", "!=" })]
    [InlineData("Price > 1 && IsActive", new[] { "==", "!=", "&&", "||" })]
    [InlineData("Stock == null", new[] { "&&", "||" })]
    public void InACondition_ComparisonsDontChain_AndLogicFollowsABool(string text, string[] expected)
        => Assert.Equal(expected, Texts(SelectorPolicy.All.Complete<Product>(text).Operators));

    [Theory]
    [InlineData("")]
    [InlineData("Pri")]
    [InlineData("Price > ")]
    [InlineData("Price >")]
    [InlineData("Numbers")]
    [InlineData("Name == \"a")]
    [InlineData("Missing")]
    public void NothingIsOffered_WithoutAWholeOperand(string text)
        => Assert.Empty(SelectorPolicy.All.Complete<Product>(text).Operators);

    [Fact]
    public void InsideAnArgument_TheArgumentIsTheExpression()
    {
        var next = SelectorPolicy.All.Complete<Product>("IsGift|Coalesce(Price > 1");

        Assert.Equal(["+", "-", "*", "/", "&&", "||"], Texts(next.Operators));
    }

    [Fact]
    public void EveryOperatorOffered_ParsesWithASuitableOperand()
    {
        foreach (var (text, operand) in new[] { ("Price", "1"), ("IsActive", "true"), ("Name", "\"x\""), ("Level", "\"High\""), ("Created", "Created") })
        {
            foreach (var op in SelectorPolicy.All.Complete<Product>(text).Operators)
            {
                var right = op.Kind == OperatorKind.Logical ? "true" : operand;
                Assert.NotNull(SelectorPolicy.All.Parse<Product>($"{text} {op.Text} {right}"));
            }
        }
    }

    [Fact]
    public void TheMemberFilter_AppliesToTheOperand()
    {
        var filter = SelectorPolicy.All.Hide<Product>(p => p.Price);

        Assert.Empty(filter.Complete<Product>("Price").Operators);
        Assert.NotEmpty(filter.Complete<Product>("Name").Operators);
    }
}
