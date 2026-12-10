using Steverzag.PropertySelectors.Metadata;
using Steverzag.PropertySelectors.Registration;
using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests.Registration;

public interface ITestSetKey;

public interface ITestOtherSetKey;

public interface ITestScannedSetKey;

public interface ITestLateSetKey;

public interface ITestMarkedSetKey;

public interface ITestHintedSetKey;

[SelectorToken(Token)]
public record TestScannedSelector<T> : FunctionPropertySelector<T>, IFunctionSignatures, ITestScannedSetKey
{
    public const string Token = "TestSetScanned";

    public TestScannedSelector() : base(Token) { }
    public TestScannedSelector(List<PropertySelector> parameters) : base(Token, parameters) { }
    public static IReadOnlyList<FunctionSignature> Signatures => FunctionSetTests.Seven;
}

[SelectorToken(TestScannedSelector<object>.Token)]
public record TestScannedSelector : FunctionPropertySelector, IFunctionSignatures, ITestScannedSetKey
{
    public TestScannedSelector() : base(TestScannedSelector<object>.Token) { }
    public TestScannedSelector(List<PropertySelector> parameters) : base(TestScannedSelector<object>.Token, parameters) { }
    public static IReadOnlyList<FunctionSignature> Signatures => FunctionSetTests.Seven;
}

public record TestLateSelector<T> : FunctionPropertySelector<T>, IFunctionSignatures, ITestLateSetKey
{
    public const string Token = "TestSetLate";

    public TestLateSelector() : base(Token) { }
    public TestLateSelector(List<PropertySelector> parameters) : base(Token, parameters) { }
    public static IReadOnlyList<FunctionSignature> Signatures => FunctionSetTests.Seven;
}

public record TestMarkedSelector<T> : FunctionPropertySelector<T>, IFunctionSignatures, ITestMarkedSetKey
{
    public TestMarkedSelector() : base("TestSetMarked") { }
    public TestMarkedSelector(List<PropertySelector> parameters) : base("TestSetMarked", parameters) { }
    public static IReadOnlyList<FunctionSignature> Signatures => FunctionSetTests.Seven;
}

/// <summary>
/// Decision 088.1–5: functions kept in a set parse only where a caller turns the set on, never show in the catalog or
/// in <c>Complete</c>, and can't share a name with the main registry.
/// </summary>
[Collection(Steverzag.PropertySelectors.Tests.MetaData.WholeRegistryCollection.Name)]
public class FunctionSetTests
{
    private const string Twice = "TestSetTwice";
    private const string Shared = "TestSetShared";
    private const string Keep = "TestSetKeep";

    public class TestItem
    {
        public int A { get; set; } = 21;
        public int? Missing { get; set; }
    }

    internal static readonly IReadOnlyList<FunctionSignature> Seven =
    [
        new([], (_, _) => typeof(int), _ => _ => Expression.Constant(7)),
    ];

    private static readonly IReadOnlyList<FunctionSignature> TwiceTable =
    [
        new([], (target, _) => target!, _ => target => Expression.Multiply(target!, Expression.Constant(2))) { Target = ArgumentConstraint.Integer },
    ];

    private static readonly IReadOnlyList<FunctionSignature> KeepTable =
    [
        new([], (target, _) => target!, _ => target => target!) { Target = ArgumentConstraint.Any },
    ];

    private static FunctionSet Set => SelectorRegistry.Set<ITestSetKey>();

    private static FunctionSet OtherSet => SelectorRegistry.Set<ITestOtherSetKey>();

    public FunctionSetTests()
    {
        Set.Register(Twice, TwiceTable);
        Set.Register(Shared, Seven);
        Set.Register(Keep, KeepTable, new FunctionOptions { HandlesNull = true });
        OtherSet.Register(Shared, Seven);
    }

    [Fact]
    public void Set_IsTheSameInstanceForAKey()
    {
        Assert.Same(SelectorRegistry.Set<ITestSetKey>(), SelectorRegistry.Set<ITestSetKey>());
        Assert.NotSame(Set, OtherSet);
    }

    [Fact]
    public void Set_NeedsAnInterfaceKey()
    {
        var exception = Assert.Throws<ArgumentException>(() => SelectorRegistry.Set<FunctionSetTests>());

        Assert.Contains("must be an interface", exception.Message);
    }

    [Fact]
    public void WithTheSetOn_TheFunctionParsesAndBuilds()
    {
        var selector = SelectorPolicy.All.Parse<TestItem>("A|TestSetTwice()|Round(0)", SelectorNames.Empty, Set);

        Assert.Equal(42m, Evaluate<decimal>(selector, new TestItem()));
    }

    [Fact]
    public void WithTheSetOn_TheFunctionWorksInsideArguments()
    {
        var selector = SelectorPolicy.All.Parse<TestItem>("Greatest(A|TestSetTwice(), 50)", SelectorNames.Empty, Set);

        Assert.Equal(50, Evaluate<int>(selector, new TestItem()));
    }

    [Theory]
    [InlineData("A|TestSetTwice()")]
    [InlineData("Greatest(A|TestSetTwice(), 1)")]
    public void WithoutTheSet_TheFunctionCantBeUsed_AndTheSetIsNotNamed(string text)
    {
        var errors = new[]
        {
            Assert.Throws<SelectorParseException>(() => (PropertySelector<TestItem>)text),
            Assert.Throws<SelectorParseException>(() => SelectorPolicy.All.Parse<TestItem>(text)),
            Assert.Throws<SelectorParseException>(() => SelectorPolicy.All.Parse<TestItem>(text, SelectorNames.Empty)),
            Assert.Throws<SelectorParseException>(() => SelectorPolicy.All.Parse<TestItem>(text, SelectorNames.Empty, OtherSet)),
        };

        foreach (var error in errors)
        {
            Assert.Contains("'TestSetTwice' can't be used here.", error.Message);
            Assert.DoesNotContain("Unknown function", error.Message);
            Assert.DoesNotContain(nameof(ITestSetKey), error.Message);
        }
    }

    [Theory]
    [InlineData("A|TestSetHinted()")]
    [InlineData("Greatest(A|TestSetHinted(), 1)")]
    public void WithoutTheSet_TheSetsHintSaysWhy(string text)
    {
        var hinted = SelectorRegistry.Set<ITestHintedSetKey>();
        hinted.Hint = "  It only works in reports.  ";
        hinted.Register("TestSetHinted", Seven);

        var errors = new[]
        {
            Assert.Throws<SelectorParseException>(() => (PropertySelector<TestItem>)text),
            Assert.Throws<SelectorParseException>(() => SelectorPolicy.All.Parse<TestItem>(text, SelectorNames.Empty, OtherSet)),
        };

        foreach (var error in errors)
            Assert.Contains("'TestSetHinted' can't be used here. It only works in reports.", error.Message);
    }

    [Fact]
    public void WithoutAHint_OnlyTheFirstSentenceIsGiven()
    {
        var error = Assert.Throws<SelectorParseException>(() => (PropertySelector<TestItem>)"A|TestSetTwice()");

        Assert.StartsWith("'TestSetTwice' can't be used here. Position", error.Message);
    }

    [Fact]
    public void TheSetIsOnOnlyForTheCall()
    {
        SelectorPolicy.All.Parse<TestItem>("A|TestSetTwice()", SelectorNames.Empty, Set);

        Assert.Throws<SelectorParseException>(() => (PropertySelector<TestItem>)"A|TestSetTwice()");
    }

    [Fact]
    public void TheCatalog_NeverListsASetsFunctions()
    {
        Assert.Null(FunctionCatalog.Find(Twice));
        Assert.DoesNotContain(FunctionCatalog.All, function => function.Name == Twice);
        Assert.DoesNotContain(FunctionCatalog.After(typeof(int)), match => match.Function.Name == Twice);
    }

    [Fact]
    public void Complete_NeverOffersASetsFunctions()
    {
        var next = SelectorPolicy.All.Complete<TestItem>("A|");

        Assert.DoesNotContain(next.Functions, match => match.Function.Name == Twice);
        Assert.All(next.Functions, match => Assert.Null(match.Set));
    }

    [Fact]
    public void CompleteWith_OffersThePlainFunctionsAndTheSets_EachWithItsSet()
    {
        var next = SelectorPolicy.All.CompleteWith<TestItem>("A|", Set);

        Assert.Same(Set, Assert.Single(next.Functions, match => match.Function.Name == Twice).Set);
        Assert.All(next.Functions.Where(match => match.Function.Name == "Round"), match => Assert.Null(match.Set));
        var fromSet = next.Functions.Where(match => match.Set == Set).Select(match => match.Function.Name).ToHashSet();
        Assert.Equal(
            SelectorPolicy.All.Complete<TestItem>("A|").Functions.Select(match => match.Function.Name).Where(name => !fromSet.Contains(name)).Distinct(),
            next.Functions.Where(match => match.Set is null).Select(match => match.Function.Name).Distinct());
    }

    [Fact]
    public void CompleteWith_ParsesAPrefixThatUsesTheSet()
    {
        var next = SelectorPolicy.All.CompleteWith<TestItem>("A|TestSetTwice()|", Set);

        Assert.Equal(typeof(int), next.ChainType);
        Assert.Contains(next.Functions, match => match.Function.Name == "Round");
        Assert.Contains(next.Functions, match => match.Function.Name == Twice);
    }

    [Fact]
    public void CompleteWith_DescribesTheArgumentsOfASetsFunction()
    {
        var next = SelectorPolicy.All.CompleteWith(typeof(TestItem), "TestSetShared(", Set);

        Assert.Equal(Shared, next.Argument?.Function.Name);
    }

    [Fact]
    public void Complete_RejectsAPrefixThatUsesTheSet()
    {
        Assert.Throws<SelectorParseException>(() => SelectorPolicy.All.Complete<TestItem>("A|TestSetTwice()|"));
    }

    [Fact]
    public void TwoSetsMayShareAName_ButNotBeOnTogether()
    {
        Assert.Equal(7, Evaluate<int>(SelectorPolicy.All.Parse<TestItem>("TestSetShared()", SelectorNames.Empty, Set), new TestItem()));
        Assert.Equal(7, Evaluate<int>(SelectorPolicy.All.Parse<TestItem>("TestSetShared()", SelectorNames.Empty, OtherSet), new TestItem()));

        var exception = Assert.Throws<ArgumentException>(() => SelectorPolicy.All.Parse<TestItem>("A", SelectorNames.Empty, Set, OtherSet));
        Assert.StartsWith("The function 'TestSetShared' is in two of the sets turned on.", exception.Message);

        Assert.Throws<ArgumentException>(() => SelectorPolicy.All.CompleteWith<TestItem>("A|", Set, OtherSet));
    }

    [Fact]
    public void TheSameSetTwice_IsTurnedOnOnce()
    {
        SelectorPolicy.All.Parse<TestItem>("A|TestSetTwice()", SelectorNames.Empty, Set, Set);
    }

    [Fact]
    public void ASetCannotTakeANameTheAppRegistered()
    {
        SelectorRegistry.Register("TestSetMainFirst", Seven);

        var exception = Assert.Throws<InvalidOperationException>(() => Set.Register("TestSetMainFirst", Seven));

        Assert.StartsWith("'TestSetMainFirst' is a function in the main registry", exception.Message);
    }

    [Fact]
    public void ASetsFunction_ShadowsABuiltIn_OnlyWhereTheSetIsOn()
    {
        SelectorRegistry.RegisterAsBuiltIn("TestSetShadowedBuiltIn", KeepTable);
        Set.Register("TestSetShadowedBuiltIn", TwiceTable);

        var plain = SelectorPolicy.All.Parse<TestItem>("A|TestSetShadowedBuiltIn()");
        var withSet = SelectorPolicy.All.Parse<TestItem>("A|TestSetShadowedBuiltIn()", SelectorNames.Empty, Set);

        Assert.Equal(21, Evaluate<int>(plain, new TestItem()));
        Assert.Equal(42, Evaluate<int>(withSet, new TestItem()));
    }

    [Fact]
    public void TheMainRegistryCannotTakeANameOfASet()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => SelectorRegistry.Register(Twice, TwiceTable));

        Assert.StartsWith($"'{Twice}' is a function in the set keyed by {typeof(ITestSetKey).FullName}", exception.Message);
    }

    [Fact]
    public void NamesThatDifferOnlyByCase_AreRejectedAmongTheAppsFunctions_InTheMainRegistryAndASet()
    {
        Assert.Throws<InvalidOperationException>(() => SelectorRegistry.Register("testSetTwice", Seven));
        Assert.Throws<InvalidOperationException>(() => Set.Register("testSetTwice", Seven));
    }

    [Fact]
    public void RegisteringTheSameAgainInASet_DoesNothing()
    {
        Set.Register(Twice, TwiceTable);
    }

    [Fact]
    public void ASetsRegisterAssembly_TakesOnlyTheTypesItsKeyMarks()
    {
        var scanned = SelectorRegistry.Set<ITestScannedSetKey>();
        scanned.RegisterAssembly(typeof(FunctionSetTests).Assembly);

        Assert.Equal(7, Evaluate<int>(SelectorPolicy.All.Parse<TestItem>("TestSetScanned()", SelectorNames.Empty, scanned), new TestItem()));
        Assert.All(SelectorPolicy.All.CompleteWith<TestItem>("A|", scanned).Functions.Where(match => match.Set is not null),
            match => Assert.Equal(TestScannedSelector<object>.Token, match.Function.Name));
        Assert.Null(FunctionCatalog.Find(TestScannedSelector<object>.Token));
    }

    [Fact]
    public void TheMainRegistry_RefusesATypeASetsKeyMarks()
    {
        _ = SelectorRegistry.Set<ITestMarkedSetKey>();

        var exception = Assert.Throws<ArgumentException>(() => SelectorRegistry.Register("TestSetMarked", typeof(TestMarkedSelector<>), null));

        Assert.Contains($"implements {typeof(ITestMarkedSetKey).FullName}, the key of a function set", exception.Message);
    }

    [Fact]
    public void ATypeRegisteredBeforeItsSetExists_MovesToTheSet()
    {
        SelectorRegistry.Register(TestLateSelector<object>.Token, typeof(TestLateSelector<>), null);
        Assert.NotNull(FunctionCatalog.Find(TestLateSelector<object>.Token));

        var late = SelectorRegistry.Set<ITestLateSetKey>();

        Assert.Null(FunctionCatalog.Find(TestLateSelector<object>.Token));
        Assert.Equal(7, Evaluate<int>(SelectorPolicy.All.Parse<TestItem>("TestSetLate()", SelectorNames.Empty, late), new TestItem()));
    }

    [Fact]
    public void ASetsFunctionThatDoesNotHandleNull_IsGuardedWhenBuiltOutsideTheCall()
    {
        var selector = SelectorPolicy.All.Parse<TestItem>("Missing|TestSetTwice()", SelectorNames.Empty, Set);

        Assert.Equal(typeof(int?), selector.Type);
        Assert.Null(Evaluate<int?>(selector, new TestItem()));
        Assert.Equal(8, Evaluate<int?>(selector, new TestItem { Missing = 4 }));
    }

    [Fact]
    public void ASetsFunctionThatHandlesNull_IsNotGuarded()
    {
        var selector = SelectorPolicy.All.Parse<TestItem>("Missing|TestSetKeep()", SelectorNames.Empty, Set);
        var parameter = Expression.Parameter(typeof(TestItem), "x");

        var body = SelectorExpressions.CreateMemberAccess(parameter, selector);

        Assert.IsAssignableFrom<MemberExpression>(body);
    }

    private static TResult Evaluate<TResult>(PropertySelector<TestItem> selector, TestItem item)
    {
        var parameter = Expression.Parameter(typeof(TestItem), "x");
        var body = SelectorExpressions.CreateMemberAccess(parameter, selector);
        return Expression.Lambda<Func<TestItem, TResult>>(Expression.Convert(body, typeof(TResult)), parameter).Compile()(item);
    }
}
