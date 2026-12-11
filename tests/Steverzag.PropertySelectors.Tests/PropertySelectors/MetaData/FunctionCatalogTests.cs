using Steverzag.PropertySelectors.Metadata;
using Steverzag.PropertySelectors.Registration;
using Steverzag.PropertySelectors.Tests.Registration;
using System.Reflection;

namespace Steverzag.PropertySelectors.Tests.MetaData;

public class FunctionCatalogTests
{
    public class Item
    {
        public decimal Price { get; set; }
        public decimal? Discount { get; set; }
        public int Count { get; set; }
        public string Name { get; set; } = "Ann";
        public DateTime Created { get; set; }
        public DateTimeOffset Stamp { get; set; }
        public DateOnly? Day { get; set; }
        public TimeOnly OpensAt { get; set; }
        public bool Flag { get; set; }
        public List<int> Numbers { get; set; } = [];
        public List<string> Tags { get; set; } = [];
    }

    public FunctionCatalogTests() => TestPipeSum.Register();

    private static readonly HashSet<string> BuiltInTokens = BuiltInFunctions.All.Select(f => f.Name).ToHashSet();

    private static List<string> TokensAfter(Type type) =>
        FunctionCatalog.After(type).Select(m => m.Function.Name).Distinct().ToList();

    [Fact]
    public void After_ListsAFunctionRegistered_AfterTheCatalogWasRead()
    {
        Assert.DoesNotContain("TestCatalogLate", TokensAfter(typeof(TimeOnly)));

        SelectorRegistry.Register("TestCatalogLate",
            [new([], (_, _) => typeof(int), _ => _ => System.Linq.Expressions.Expression.Constant(1)) { Target = ArgumentConstraint.Of(typeof(TimeOnly)) }]);

        Assert.Contains("TestCatalogLate", TokensAfter(typeof(TimeOnly)));
    }

    // ── All and Find ────────────────────────────────────────────────────────

    [Fact]
    public void All_ListsEveryBuiltInFunction_OrderedByToken()
    {
        var tokens = FunctionCatalog.All.Select(f => f.Name).ToList();

        Assert.Subset(tokens.ToHashSet(), BuiltInTokens);
        Assert.Equal(tokens.Order(StringComparer.Ordinal), tokens);
    }

    [Fact]
    public void EveryBuiltInFunction_HasACategory_BothForms_AndSignatures()
    {
        foreach (var function in FunctionCatalog.All.Where(f => BuiltInTokens.Contains(f.Name)))
        {
            Assert.NotEqual(FunctionCategory.Other, function.Category);
            Assert.True(function.HasGenericForm, function.Name);
            Assert.True(function.HasNonGenericForm, function.Name);
            Assert.NotEmpty(function.Signatures);
        }
    }

    [Theory]
    [InlineData("Sum", FunctionCategory.Aggregation)]
    [InlineData("First", FunctionCategory.Element)]
    [InlineData("OrderBy", FunctionCategory.Ordering)]
    [InlineData("Round", FunctionCategory.Math)]
    [InlineData("Trim", FunctionCategory.String)]
    [InlineData("AddDays", FunctionCategory.Date)]
    [InlineData("DateOnly", FunctionCategory.Date)]
    [InlineData("Coalesce", FunctionCategory.Null)]
    public void Find_ReportsTheCategory(string token, FunctionCategory category)
    {
        Assert.Equal(category, FunctionCatalog.Find(token)!.Category);
    }

    [Fact]
    public void Find_ReportsTheRegistrationDetails()
    {
        var round = FunctionCatalog.Find("Round")!;
        Assert.Equal(PipedForm.FirstArgument, round.Piped);
        Assert.Equal(ArgumentScope.Root, round.Arguments);
        Assert.Equal(2, round.Signatures.Count);

        var join = FunctionCatalog.Find("Join")!;
        Assert.Equal(PipedForm.Rejected, join.Piped);
        Assert.NotNull(join.PipedHint);

        var order = FunctionCatalog.Find("OrderBy")!;
        Assert.Equal(PipedForm.Target, order.Piped);
        Assert.Equal(ArgumentScope.TargetElement, order.Arguments);
    }

    [Theory]
    [InlineData("Nope")]
    [InlineData("$fn_math_round")]
    [InlineData("Round(2)")]
    public void Find_ReturnsNull_ForAnUnknownToken(string token)
    {
        Assert.Null(FunctionCatalog.Find(token));
    }

    [Fact]
    public void AnExternalFunction_IsListed_WithTheDefaultCategory()
    {
        var function = FunctionCatalog.Find(TestPipeSumSelector<object>.Token)!;

        Assert.Equal(FunctionCategory.Other, function.Category);
        Assert.Equal(PipedForm.FirstArgument, function.Piped);
        Assert.Same(TestPipeSum.Table, function.Signatures);

        var match = Assert.Single(FunctionCatalog.After(typeof(int)), m => m.Function.Name == TestPipeSumSelector<object>.Token);
        Assert.Equal(typeof(int), match.ResultType);
    }

    // ── After ───────────────────────────────────────────────────────────────

    [Fact]
    public void After_ANumber_ListsEachOverload_WithoutThePipedArgument()
    {
        var rounds = FunctionCatalog.After(typeof(decimal)).Where(m => m.Function.Name == "Round").ToList();

        Assert.Equal(2, rounds.Count);
        Assert.Empty(rounds[0].Parameters);
        Assert.Same(ArgumentConstraint.Integer, Assert.Single(rounds[1].Parameters));
        Assert.All(rounds, m => Assert.Equal(typeof(decimal), m.ResultType));
    }

    [Fact]
    public void After_AResultThatDependsOnAnArgument_IsUnknown()
    {
        var max = Assert.Single(FunctionCatalog.After(typeof(decimal)), m => m.Function.Name == "Greatest");

        Assert.Same(ArgumentConstraint.Numeric, Assert.Single(max.Parameters));
        Assert.Null(max.ResultType);
    }

    [Fact]
    public void After_ANumber_ListsOnlyMathAndConversionFunctions()
    {
        Assert.All(FunctionCatalog.After(typeof(decimal)).Where(m => BuiltInTokens.Contains(m.Function.Name) && m.Function.Category is not (FunctionCategory.Conditional or FunctionCategory.Conversion)),
            m => Assert.Equal(FunctionCategory.Math, m.Function.Category));
    }

    [Fact]
    public void After_ANullableValue_OffersCoalesce_AndANonNullableOneDoesNot()
    {
        Assert.Contains("Coalesce", TokensAfter(typeof(decimal?)));
        Assert.Contains("Coalesce", TokensAfter(typeof(string)));
        Assert.DoesNotContain("Coalesce", TokensAfter(typeof(decimal)));
    }

    [Fact]
    public void After_AString_IsNotTreatedAsACollection()
    {
        var tokens = TokensAfter(typeof(string));

        Assert.Contains("Trim", tokens);
        Assert.DoesNotContain(tokens, t => t.StartsWith("$FN_AGGR_") || t.StartsWith("$FN_ELM_") || t.StartsWith("$FN_ORDER_"));
    }

    [Fact]
    public void After_ACollection_ListsAggregatesElementsAndOrdering_ButNotThenOrder()
    {
        var matches = FunctionCatalog.After(typeof(List<int>));
        var tokens = matches.Select(m => m.Function.Name).ToList();

        Assert.Contains("Average", tokens);
        Assert.Contains("First", tokens);
        Assert.Contains("OrderBy", tokens);
        Assert.DoesNotContain("ThenBy", tokens);
        Assert.Equal(typeof(double?), matches.First(m => m.Function.Name == "Average").ResultType);
        Assert.Equal(typeof(IOrderedEnumerable<int>), matches.First(m => m.Function.Name == "OrderBy").ResultType);
    }

    [Fact]
    public void After_ACollectionOfStrings_OffersTheNumericAggregatesOnlyWithAnArgument()
    {
        var matches = FunctionCatalog.After(typeof(List<string>));

        Assert.Contains(matches, m => m.Function.Name == "Max" && m.Parameters.Count == 0);
        foreach (var token in new[] { "Sum", "Average" })
        {
            var match = Assert.Single(matches, m => m.Function.Name == token);
            Assert.Equal("an int, long, float, double or decimal", Assert.Single(match.Parameters).Description);
            Assert.Null(match.ResultType);
        }
    }

    [Fact]
    public void After_AnOrderedCollection_ListsThenOrder()
    {
        Assert.Contains("ThenBy", TokensAfter(typeof(IOrderedEnumerable<int>)));
        Assert.Contains("ThenByDescending", TokensAfter(typeof(IOrderedQueryable<int>)));
    }

    [Theory]
    [InlineData(typeof(DateTime), new[] { "AddYears", "AddDays", "AddHours", "AddSeconds", "AddMilliseconds" }, new string[0])]
    [InlineData(typeof(DateOnly), new[] { "AddYears", "AddMonths", "AddDays" }, new[] { "AddHours", "AddMinutes", "AddSeconds" })]
    [InlineData(typeof(TimeOnly), new[] { "AddHours", "AddMinutes" }, new[] { "AddDays", "AddSeconds", "AddMilliseconds" })]
    public void After_ADateType_ListsOnlyTheAddsItHas(Type type, string[] offered, string[] missing)
    {
        var tokens = TokensAfter(type);

        Assert.Subset(tokens.ToHashSet(), offered.ToHashSet());
        Assert.All(missing, t => Assert.DoesNotContain(t, tokens));
    }

    [Theory]
    [InlineData(typeof(bool))]
    [InlineData(typeof(TimeSpan))]
    [InlineData(typeof(Guid))]
    public void After_ATypeNoFunctionTakes_IsEmpty(Type type)
    {
        Assert.DoesNotContain(FunctionCatalog.After(type), m => BuiltInTokens.Contains(m.Function.Name) && m.Function.Category is not (FunctionCategory.Conditional or FunctionCategory.Conversion));
    }

    [Fact]
    public void After_NeverListsAFunctionThatRejectsThePipe()
    {
        foreach (var type in new[] { typeof(string), typeof(DateTime), typeof(int), typeof(object) })
            Assert.DoesNotContain(FunctionCatalog.After(type), m => m.Function.Piped == PipedForm.Rejected);
    }

    [Fact]
    public void After_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => FunctionCatalog.After(null!));
    }

    // ── Every match parses ──────────────────────────────────────────────────

    public static TheoryData<string> Subjects() =>
    [
        nameof(Item.Price), nameof(Item.Discount), nameof(Item.Count), nameof(Item.Name), nameof(Item.Created),
        nameof(Item.Stamp), nameof(Item.Day), nameof(Item.OpensAt), nameof(Item.Flag), nameof(Item.Numbers),
        nameof(Item.Tags), "Numbers|OrderBy()",
    ];

    private static string? SampleArgument(ArgumentConstraint constraint)
    {
        if (constraint == ArgumentConstraint.Numeric || constraint == ArgumentConstraint.Integer || constraint == ArgumentConstraint.IntegerLiteral)
            return "1";
        if (constraint == ArgumentConstraint.String || constraint == ArgumentConstraint.StringLiteral)
            return "\"x\"";
        return null;
    }

    [Theory]
    [MemberData(nameof(Subjects))]
    public void EveryMatch_Parses_AndDeclaresThePredictedType(string subject)
    {
        var subjectType = ((PropertySelector<Item>)subject).Type!;
        var matches = FunctionCatalog.After(subjectType).Where(m => BuiltInTokens.Contains(m.Function.Name)).ToList();
        if (subjectType != typeof(bool))
            Assert.NotEmpty(matches);

        foreach (var match in matches)
        {
            var arguments = match.Parameters.Select(SampleArgument).ToList();
            if (arguments.Contains(null))
                continue;

            var call = arguments.Count == 0 ? $"{match.Function.Name}()" : $"{match.Function.Name}({string.Join(", ", arguments)})";
            var text = $"{subject}|{call}";

            var selector = (PropertySelector<Item>)text;
            if (match.ResultType is { } expected)
                Assert.True(expected == selector.Type, $"{text}: the catalog says {expected}, parsing declares {selector.Type}.");
        }
    }
}
