using Steverzag.PropertySelectors.Metadata;

namespace Steverzag.PropertySelectors.Tests.MetaData;

// Decision 057: filter.Complete<T>(prefix), from Shapely Shop finding 18 (named Next until decision 086).
[Collection(WholeRegistryCollection.Name)]
public class SelectorCompletionTests
{
    public class Customer
    {
        public string Name { get; set; } = "";
        public string PasswordHash { get; set; } = "";
    }

    public class Review
    {
        public int Stars { get; set; }
        public DateTime CreatedAt { get; set; }
        public Customer Customer { get; set; } = new();
        public bool True { get; set; }
    }

    public class Product
    {
        public string Name { get; set; } = "";
        public decimal Price { get; set; }
        public DateTime Created { get; set; }
        public DateTime? Deleted { get; set; }
        public List<Review> Reviews { get; set; } = [];
        public Product? Replacement { get; set; }
        public int this[int index] => index;
    }

    private static List<string> Names(SelectorContinuations next) => [.. next.Members.Select(m => m.Name)];

    private static MemberContinuation Member(SelectorContinuations next, string name) => next.Members.Single(m => m.Name == name);

    [Fact]
    public void AfterAFunctionThatReturnsAnEntity_ItsMembersFollow()
    {
        var next = SelectorPolicy.All.Complete<Product>("Reviews|First()|");

        Assert.Equal("Reviews|First()", next.Prefix);
        Assert.Equal(SelectorSeparator.Pipe, next.Separator);
        Assert.Equal("", next.Partial);
        Assert.Equal(typeof(Review), next.ChainType);
        Assert.False(next.IsCollection);
        Assert.Equal(["Stars", "CreatedAt", "Customer", "True"], Names(next));

        var stars = Member(next, "Stars");
        Assert.Equal(typeof(int), stars.MemberType);
        Assert.Equal(typeof(int?), stars.ChainType);
        Assert.Contains(next.Functions, f => f.Function.Name == SelectorDefaults.Coalesce);
    }

    [Fact]
    public void AfterADotOnACollection_TheElementsMembersFollow_AsProjections_AndNoFunctions()
    {
        var next = SelectorPolicy.All.Complete<Product>("Reviews.");

        Assert.Equal(SelectorSeparator.Dot, next.Separator);
        Assert.True(next.IsCollection);
        Assert.Equal(typeof(Review), next.ElementType);
        Assert.Empty(next.Functions);

        var stars = Member(next, "Stars");
        Assert.Equal(typeof(int), stars.MemberType);
        Assert.Equal(typeof(IEnumerable<int>), stars.ChainType);
        Assert.True(stars.IsCollection);
        Assert.Equal(typeof(int), stars.ElementType);
    }

    [Fact]
    public void AfterAPipeOnACollection_AggregatesFollow()
    {
        var next = SelectorPolicy.All.Complete<Product>("Reviews.Stars|");

        Assert.Equal(typeof(IEnumerable<int>), next.ChainType);
        Assert.Contains(next.Functions, f => f.Function.Name == SelectorDefaults.AvgAggregateFunction);
        Assert.Contains(next.Functions, f => f.Function.Name == SelectorDefaults.ElementFirst);
    }

    [Theory]
    [InlineData("Price > ")]
    [InlineData("Price>=")]
    [InlineData("Name == \"x\" && ")]
    [InlineData("Price > 1 ||")]
    [InlineData("!")]
    [InlineData("Price != ")]
    public void AfterAConditionOperator_TheRootsMembersFollow(string text)
    {
        var next = SelectorPolicy.All.Complete<Product>(text);

        Assert.Equal(SelectorSeparator.None, next.Separator);
        Assert.Contains("Price", Names(next));
    }

    [Fact]
    public void InACondition_TheOperandAfterTheOperatorIsCompleted()
    {
        var next = SelectorPolicy.All.Complete<Product>("Price > 1 && Reviews|");

        Assert.Equal(typeof(List<Review>), next.ChainType);
        Assert.Contains(next.Functions, f => f.Function.Name == SelectorDefaults.CountAggregateFunction);
    }

    [Fact]
    public void AtTheStart_TheRootsMembersFollow_WithoutIndexers()
    {
        var next = SelectorPolicy.All.Complete<Product>("");

        Assert.Equal(SelectorSeparator.None, next.Separator);
        Assert.Null(next.ChainType);
        Assert.Empty(next.Functions);
        Assert.Equal(["Name", "Price", "Created", "Deleted", "Reviews", "Replacement"], Names(next));
    }

    private static readonly HashSet<string> BuiltInNames = typeof(SelectorDefaults)
        .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetValue(null)!).ToHashSet();

    private static List<string> BuiltIn(SelectorContinuations next) =>
        [.. next.Functions.Select(f => f.Function.Name).Where(BuiltInNames.Contains).Order()];

    [Theory]
    [InlineData("Rev", "", SelectorSeparator.None, "Rev")]
    [InlineData("Reviews|First()|St", "Reviews|First()", SelectorSeparator.Pipe, "St")]
    [InlineData("Reviews.Cust", "Reviews", SelectorSeparator.Dot, "Cust")]
    [InlineData("Reviews|OrderByDescending(CreatedAt)|First()|", "Reviews|OrderByDescending(CreatedAt)|First()", SelectorSeparator.Pipe, "")]
    [InlineData("Name|Replace(\"a|b.c\", \"x\")|Le", "Name|Replace(\"a|b.c\", \"x\")", SelectorSeparator.Pipe, "Le")]
    public void TheTextIsSplitAtItsLastTopLevelSeparator_AndThePartialDoesNotNarrow(string prefix, string head, SelectorSeparator separator, string partial)
    {
        var next = SelectorPolicy.All.Complete<Product>(prefix);
        var unnarrowed = SelectorPolicy.All.Complete<Product>(prefix[..^partial.Length]);

        Assert.Equal(head, next.Prefix);
        Assert.Equal(separator, next.Separator);
        Assert.Equal(partial, next.Partial);
        Assert.Equal(Names(unnarrowed), Names(next));
        // Other test classes register test functions in parallel; compare the built-ins, which can't change mid-test.
        Assert.Equal(BuiltIn(unnarrowed), BuiltIn(next));
    }

    [Fact]
    public void TheChainType_ComesFromTheParse_EvenWhenTheCatalogCantSayIt()
    {
        var match = FunctionCatalog.After(typeof(DateTime?)).First(f => f.Function.Name == SelectorDefaults.Coalesce);
        Assert.Null(match.ResultType);

        var next = SelectorPolicy.All.Complete<Product>("Deleted|Coalesce(Created)|");

        Assert.Equal(typeof(DateTime), next.ChainType);
        Assert.Equal(typeof(int), Member(next, "Year").ChainType);
    }

    [Fact]
    public void UnderANullableValue_TheUnderlyingTypesMembersFollow()
    {
        var next = SelectorPolicy.All.Complete<Product>("Deleted.");

        Assert.Equal(typeof(int?), Member(next, "Year").ChainType);
        Assert.DoesNotContain("HasValue", Names(next));
    }

    [Fact]
    public void ANameThatReadsAsALiteral_IsEscaped()
    {
        var member = Member(SelectorPolicy.All.Complete<Product>("Reviews|First()|"), "True");

        Assert.Equal("@True", member.Text);
        Assert.Equal(typeof(bool?), member.ChainType);
    }

    [Fact]
    public void AHiddenMember_IsNotListed()
    {
        var filter = SelectorPolicy.All.Hide<Customer>(c => c.PasswordHash);

        Assert.Equal(["Name"], Names(filter.Complete<Product>("Reviews|First()|Customer.")));
        Assert.Contains("PasswordHash", Names(SelectorPolicy.All.Complete<Product>("Reviews|First()|Customer.")));
    }

    [Fact]
    public void AMemberHiddenOnlyAfterASource_IsListedExactlyWhereItParses()
    {
        var filter = SelectorPolicy.All.Except(c => c.Source?.Name == nameof(Product.Replacement) && c.Property.Name == nameof(Product.Price));

        Assert.Contains("Price", Names(filter.Complete<Product>("")));
        Assert.DoesNotContain("Price", Names(filter.Complete<Product>("Replacement.")));
        Assert.DoesNotContain("Price", Names(filter.Complete<Product>("Replacement|")));
    }

    [Fact]
    public void AHiddenMemberInThePrefix_IsReportedLikeAMissingOne()
    {
        var filter = SelectorPolicy.All.Hide<Product>(p => p.Reviews);

        var hidden = Assert.Throws<SelectorParseException>(() => filter.Complete<Product>("Reviews|"));
        var missing = Assert.Throws<SelectorParseException>(() => SelectorPolicy.All.Complete<Product>("Nope|"));

        Assert.Contains("not found", hidden.Message);
        Assert.Contains("not found", missing.Message);
    }

    [Fact]
    public void AfterADotOnAFunction_NothingFollows()
    {
        var next = SelectorPolicy.All.Complete<Product>("Reviews|First().");

        Assert.Empty(next.Members);
        Assert.Empty(next.Functions);
    }

    [Fact]
    public void TheNonGenericForm_GivesTheSameAnswer()
    {
        var filter = SelectorPolicy.All.Hide<Customer>(c => c.PasswordHash);
        var generic = filter.Complete<Product>("Reviews|First()|Customer.");
        var nonGeneric = filter.Complete(typeof(Product), "Reviews|First()|Customer.");

        Assert.Equal(generic.Members, nonGeneric.Members);
        Assert.Equal(generic.ChainType, nonGeneric.ChainType);
        Assert.Throws<SelectorParseException>(() => filter.Complete(typeof(Product), "Nope|"));
    }

    [Fact]
    public void EveryContinuation_Parses_AndHiddenMembersNeverAppear()
    {
        var filter = SelectorPolicy.All.Hide<Customer>(c => c.PasswordHash);
        var checkedTexts = 0;

        void Walk(string text, int depth)
        {
            if (depth == 0)
                return;

            foreach (var separator in new[] { "|", "." })
            {
                SelectorContinuations next;
                try
                {
                    next = filter.Complete<Product>(text.Length == 0 ? "" : text + separator);
                }
                catch (SelectorParseException)
                {
                    continue;
                }

                Assert.DoesNotContain(nameof(Customer.PasswordHash), Names(next));

                foreach (var member in next.Members)
                {
                    var candidate = next.Prefix.Length == 0 ? member.Text : text + separator + member.Text;
                    Assert.Equal(member.ChainType, filter.Parse<Product>(candidate).Type);
                    checkedTexts++;
                    Walk(candidate, depth - 1);
                }

                foreach (var function in next.Functions.Where(f => f.Parameters.Count == 0 && f.Rest is null))
                {
                    var candidate = text + separator + function.Text;
                    filter.Parse<Product>(candidate);
                    checkedTexts++;
                    Walk(candidate, depth - 1);
                }

                if (text.Length == 0)
                    break;
            }
        }

        Walk("", 3);

        Assert.True(checkedTexts > 200, $"Only {checkedTexts} continuations were checked.");
    }

    [Fact]
    public void AFunctionsText_IsWhatToWrite_WithParenthesesClosedWhenNothingIsLeft()
    {
        var next = SelectorPolicy.All.Complete<Product>("Price|");
        var texts = next.Functions.Select(f => (f.Function.Name, f.Parameters.Count, f.Text)).ToList();

        Assert.Contains(("Round", 0, "Round()"), texts);
        Assert.Contains(("Round", 1, "Round("), texts);
        Assert.Contains(("Greatest", 1, "Greatest("), texts);
        Assert.Contains(SelectorPolicy.All.Complete<Product>("Deleted|").Functions, f => f.Function.Name == "Coalesce" && f.Text == "Coalesce(");

        foreach (var function in next.Functions.Where(f => f.Text.EndsWith("()")))
            Assert.NotNull(SelectorPolicy.All.Parse<Product>("Price|" + function.Text));
    }
}
