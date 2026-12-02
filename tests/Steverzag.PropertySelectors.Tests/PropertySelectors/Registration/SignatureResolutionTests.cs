using Steverzag.PropertySelectors.Registration;
using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests.Registration;

// Test-only functions with same-count overloads: no built-in function has any yet.
[SelectorToken(Token)]
public record TestPickSelector<T> : FunctionPropertySelector<T>, IFunctionSignatures
{
    public const string Token = "TestSigPick";
    public TestPickSelector() : base(Token) { }
    public TestPickSelector(List<PropertySelector> parameters) : base(Token, parameters) { }
    public static IReadOnlyList<FunctionSignature> Signatures => TestPickSelector.Table;
}

[SelectorToken(TestPickSelector<object>.Token)]
public record TestPickSelector : FunctionPropertySelector, IFunctionSignatures
{
    internal static readonly IReadOnlyList<FunctionSignature> Table =
    [
        TestSignatures.Labelled(ArgumentConstraint.Of(typeof(int)), "int"),
        TestSignatures.Labelled(ArgumentConstraint.Numeric, "number"),
        TestSignatures.Labelled(ArgumentConstraint.String, "string"),
        TestSignatures.Labelled(ArgumentConstraint.Any, "any"),
    ];

    public TestPickSelector() : base(TestPickSelector<object>.Token) { }
    public TestPickSelector(List<PropertySelector> parameters) : base(TestPickSelector<object>.Token, parameters) { }
    public static IReadOnlyList<FunctionSignature> Signatures => Table;
}

[SelectorToken(Token)]
public record TestAmbiguousSelector<T> : FunctionPropertySelector<T>, IFunctionSignatures
{
    public const string Token = "TestSigAmbig";
    public TestAmbiguousSelector() : base(Token) { }
    public TestAmbiguousSelector(List<PropertySelector> parameters) : base(Token, parameters) { }
    public static IReadOnlyList<FunctionSignature> Signatures => TestAmbiguousSelector.Table;
}

[SelectorToken(TestAmbiguousSelector<object>.Token)]
public record TestAmbiguousSelector : FunctionPropertySelector, IFunctionSignatures
{
    internal static readonly IReadOnlyList<FunctionSignature> Table =
    [
        TestSignatures.Labelled(ArgumentConstraint.Of(typeof(long)), "long"),
        TestSignatures.Labelled(ArgumentConstraint.Of(typeof(double)), "double"),
    ];

    public TestAmbiguousSelector() : base(TestAmbiguousSelector<object>.Token) { }
    public TestAmbiguousSelector(List<PropertySelector> parameters) : base(TestAmbiguousSelector<object>.Token, parameters) { }
    public static IReadOnlyList<FunctionSignature> Signatures => Table;
}

internal static class TestSignatures
{
    public static void Register()
    {
        SelectorRegistry.Register(TestPickSelector<object>.Token, typeof(TestPickSelector<>), typeof(TestPickSelector));
        SelectorRegistry.Register(TestAmbiguousSelector<object>.Token, typeof(TestAmbiguousSelector<>), typeof(TestAmbiguousSelector));
    }

    // The label says which overload was picked; the argument is resolved so a bad one still fails when built.
    public static FunctionSignature Labelled(ArgumentConstraint constraint, string label) =>
        new([constraint], (_, _) => typeof(string), p => target =>
        {
            _ = SelectorExpressions.ResolveArgument(target, p[0]);
            return Expression.Constant(label);
        });
}

public class SignatureResolutionTests
{
    public class Item
    {
        public int Count { get; set; }
        public int? MaybeCount { get; set; }
        public long Total { get; set; }
        public decimal Price { get; set; }
        public string Name { get; set; } = "Ann";
        public DateTime Created { get; set; }
        public DateTime? Deleted { get; set; }
        public bool Flag { get; set; }
        public List<Line> Lines { get; set; } = [new() { Weight = 2, Bonus = 1 }, new() { Weight = 1, Bonus = 3 }];
    }

    public class Line
    {
        public int Weight { get; set; }
        public int Bonus { get; set; }
    }

    public SignatureResolutionTests() => TestSignatures.Register();

    private static Expression Body(PropertySelector selector) =>
        SelectorExpressions.CreateMemberAccess(Expression.Parameter(typeof(Item), "x"), selector);

    private static object? Evaluate(PropertySelector selector)
    {
        var parameter = Expression.Parameter(typeof(Item), "x");
        var body = SelectorExpressions.CreateMemberAccess(parameter, selector);
        return Expression.Lambda(body, parameter).Compile().DynamicInvoke(new Item());
    }

    // ── Tie-breaking: exact beats implicit beats any ────────────────────────

    [Theory]
    [InlineData("TestSigPick(Count)", "int")]
    [InlineData("TestSigPick(MaybeCount)", "int")]
    [InlineData("TestSigPick(5)", "int")]
    [InlineData("TestSigPick(Total)", "number")]
    [InlineData("TestSigPick(Price)", "number")]
    [InlineData("TestSigPick(1.5)", "number")]
    [InlineData("TestSigPick(Name)", "string")]
    [InlineData("TestSigPick(\"x\")", "string")]
    [InlineData("TestSigPick(Created)", "any")]
    [InlineData("TestSigPick(Name|Length)", "int")]
    [InlineData("TestSigPick(Count * 2L)", "number")]
    [InlineData("TestSigAmbig(Total)", "long")]
    [InlineData("TestSigAmbig(1.5)", "double")]
    public void TheBestOverloadIsPicked_InBothForms(string text, string expected)
    {
        Assert.Equal(expected, Evaluate((PropertySelector<Item>)text));
        Assert.Equal(expected, Evaluate((PropertySelector)text));
    }

    [Fact]
    public void GenericForm_ResolvesWhenParsed()
    {
        var selector = (FunctionPropertySelector<Item>)(PropertySelector<Item>)"TestSigPick(Total)";

        Assert.Same(TestPickSelector.Table[1], selector.Signature);
        Assert.Equal(typeof(string), selector.Type);
    }

    [Fact]
    public void NonGenericForm_WithUntypedArguments_ResolvesWhenBuilt()
    {
        var selector = (FunctionPropertySelector)(PropertySelector)"TestSigPick(Total)";

        Assert.Null(selector.Signature);
        Assert.Null(selector.Type);
        Assert.Equal("number", Evaluate(selector));
    }

    [Fact]
    public void NonGenericForm_WithTypedArguments_ResolvesWhenParsed()
    {
        var selector = (FunctionPropertySelector)(PropertySelector)"TestSigPick(5)";

        Assert.Same(TestPickSelector.Table[0], selector.Signature);
    }

    [Fact]
    public void NonGenericForm_WithASingleCandidate_ResolvesWhenParsed()
    {
        var selector = (FunctionPropertySelector)(PropertySelector)"Round(Price, 2)";

        Assert.NotNull(selector.Signature);
    }

    // ── Ambiguity and mismatches ────────────────────────────────────────────

    [Fact]
    public void AnAmbiguousCall_IsRejected_NamingTheCandidates()
    {
        const string text = "TestSigAmbig(Count)";
        const string message = "TestSigAmbig(Count) is ambiguous between (a long) and (a double).";

        var generic = Assert.Throws<SelectorParseException>(() => (PropertySelector<Item>)text);
        Assert.Equal(message, generic.Detail);

        PropertySelector nonGeneric = text;
        var whenBuilt = Assert.Throws<SelectorParseException>(() => Body(nonGeneric));
        Assert.Equal(message, whenBuilt.Detail);
    }

    [Fact]
    public void NoMatchingOverload_ListsWhatTheFunctionTakes()
    {
        var exception = Assert.Throws<SelectorParseException>(() => (PropertySelector<Item>)"TestSigAmbig(Flag)");

        Assert.Equal("TestSigAmbig has no overload for (bool): 'TestSigAmbig(Flag)'. It takes (a long) or (a double).", exception.Detail);
    }

    [Fact]
    public void ATargetOfTheWrongKind_IsRejected()
    {
        var exception = Assert.Throws<SelectorParseException>(() => (PropertySelector<Item>)"Name|Sum()");

        Assert.Equal("Sum must be applied to a collection of numbers, not a string: 'Sum()'.", exception.Detail);
    }

    [Fact]
    public void APipedValueOfTheWrongKind_IsNamed()
    {
        var exception = Assert.Throws<SelectorParseException>(() => (PropertySelector<Item>)"Name|Round(2)");

        Assert.Equal("Round: the piped value 'Name' must be a number, not a string: 'Name|Round(2)'.", exception.Detail);
    }

    [Theory]
    [InlineData("Join(\",\")", "Join can't be called with 1 argument: 'Join(\",\")'. It takes 2 or more arguments.")]
    [InlineData("Name|Coalesce()", "Coalesce can't be called with no arguments: 'Coalesce()'. It takes 1 or more arguments.")]
    [InlineData("Concat(Name)", "Concat can't be called with 1 argument: 'Concat(Name)'. It takes 2, 3 or 4 arguments.")]
    [InlineData("Name|Concat()", "Concat can't be called with no arguments besides the piped value: 'Name|Concat()'. It takes 1, 2 or 3 arguments besides the piped value. The piped value is its first argument, so 'Name|Concat(…)' means 'Concat(Name, …)'.")]
    public void WrongArgumentCount_SaysWhichCountsAreAccepted(string text, string expected)
    {
        var exception = Assert.Throws<SelectorParseException>(() => (PropertySelector<Item>)text);

        Assert.Equal(expected, exception.Detail);
    }

    // ── Declared type = built type for the collection and date functions ────

    [Theory]
    [InlineData("Lines.Weight|Count()")]
    [InlineData("Lines.Weight|LongCount()")]
    [InlineData("Lines.Weight|CountDistinct()")]
    [InlineData("Lines.Weight|Sum()")]
    [InlineData("Lines.Weight|Average()")]
    [InlineData("Lines.Weight|Min()")]
    [InlineData("Lines.Weight|Max()")]
    [InlineData("Lines|First()")]
    [InlineData("Lines|Last()")]
    [InlineData("Lines|ElementAt(1)")]
    [InlineData("Lines|OrderBy(Weight)")]
    [InlineData("Lines|OrderByDescending()")]
    [InlineData("Lines|OrderBy(Weight)|ThenByDescending(Bonus)")]
    [InlineData("Lines|OrderBy(Weight)|First()")]
    [InlineData("Deleted|AddDays(1)")]
    [InlineData("AddDays(Deleted, 1)")]
    [InlineData("MaybeCount|Coalesce(Count)")]
    public void DeclaredType_IsTheBuiltType(string text)
    {
        PropertySelector<Item> selector = text;

        Assert.NotNull(selector.Type);
        Assert.Equal(Body(selector).Type, selector.Type);
    }

    [Fact]
    public void BothForms_ShareOneSignatureTable()
    {
        var generic = (FunctionPropertySelector<string>)((PropertySelector<Item>)"Name|Substring(1, 2)").ChildSelector!;
        var nonGeneric = (FunctionPropertySelector)((PropertySelector)"Name|Substring(1, 2)").ChildSelector!;

        Assert.NotNull(generic.Signature);
        Assert.Same(generic.Signature, nonGeneric.Signature);
    }
}
