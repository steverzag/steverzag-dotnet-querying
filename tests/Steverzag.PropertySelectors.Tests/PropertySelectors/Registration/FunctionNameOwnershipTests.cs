using Steverzag.PropertySelectors.ArithmeticSelectors;
using Steverzag.PropertySelectors.Metadata;
using Steverzag.PropertySelectors.Registration;
using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests.Registration;

/// <summary>
/// Decisions 077.7 and 125: a name belongs to one of the app's registrations, whatever its signatures, and names that
/// differ only by case are rejected among the app's own. Under a built-in's name, the app's function shadows the
/// built-in for the piped types it accepts, and the built-in keeps the rest. Built-ins here are stand-ins registered
/// under test-only names, so the real built-ins stay intact for the tests running in parallel.
/// </summary>
public class FunctionNameOwnershipTests
{
    public class TestItem
    {
        public int A { get; set; } = 5;
        public decimal Price { get; set; } = 9.5m;
        public string Name { get; set; } = "n";
    }

    private static IReadOnlyList<FunctionSignature> Constant(int value) =>
    [
        new([], (_, _) => typeof(int), _ => _ => Expression.Constant(value)),
    ];

    private static readonly IReadOnlyList<FunctionSignature> One = Constant(1);
    private static readonly IReadOnlyList<FunctionSignature> Two = Constant(2);

    private static FunctionSignature Subject(ArgumentConstraint constraint, int value) =>
        new([constraint], (_, _) => typeof(int), _ => _ => Expression.Constant(value));

    private static readonly FunctionOptions FirstArgument = new() { Piped = PipedForm.FirstArgument };

    private const string PerType = "TestShadowPerType";

    static FunctionNameOwnershipTests()
    {
        SelectorRegistry.RegisterAsBuiltIn(PerType, [Subject(ArgumentConstraint.Numeric, 1), Subject(ArgumentConstraint.String, 10)], FirstArgument);
        SelectorRegistry.Register(PerType, [Subject(ArgumentConstraint.Integer, 2)], FirstArgument);
    }

    private static int Evaluate(string text) => Evaluate((PropertySelector<TestItem>)text);

    private static int Evaluate(PropertySelector<TestItem> selector)
    {
        var parameter = Expression.Parameter(typeof(TestItem), "x");
        var body = SelectorExpressions.CreateMemberAccess(parameter, selector);
        return Expression.Lambda<Func<TestItem, int>>(body, parameter).Compile()(new TestItem());
    }

    [Theory]
    [InlineData("A|TestShadowPerType()", 2)]
    [InlineData("TestShadowPerType(A)", 2)]
    [InlineData("Price|TestShadowPerType()", 1)]
    [InlineData("TestShadowPerType(Price)", 1)]
    [InlineData("Name|TestShadowPerType()", 10)]
    public void AnAppFunction_ShadowsABuiltIn_ForThePipedTypesItAccepts(string text, int expected)
    {
        Assert.Equal(expected, Evaluate(text));
    }

    [Fact]
    public void ABuiltInAddedLater_DoesntBreakTheApp()
    {
        SelectorRegistry.Register("TestShadowLater", Two);
        SelectorRegistry.RegisterAsBuiltIn("TestShadowLater", One);

        Assert.Equal(2, Evaluate("TestShadowLater()"));
    }

    [Fact]
    public void AFunctionWithNoSubject_ShadowsTheBuiltInWhole()
    {
        var options = new FunctionOptions { Piped = PipedForm.Rejected };
        SelectorRegistry.RegisterAsBuiltIn("TestShadowNoSubject", One, options);
        SelectorRegistry.Register("TestShadowNoSubject", Two, options);

        Assert.Equal(2, Evaluate("TestShadowNoSubject()"));
    }

    [Fact]
    public void AnAppName_ThatDiffersFromABuiltInOnlyByCase_IsAllowed()
    {
        SelectorRegistry.RegisterAsBuiltIn("TestShadowCased", One);
        SelectorRegistry.Register("testShadowCased", Two);

        Assert.Equal(1, Evaluate("TestShadowCased()"));
        Assert.Equal(2, Evaluate("testShadowCased()"));
    }

    [Fact]
    public void TheCatalog_ListsBoth_AndAfterAType_TheOneThatWins()
    {
        var both = FunctionCatalog.All.Where(f => f.Name == PerType).ToList();
        Assert.Equal([false, true], both.Select(f => f.IsBuiltIn));
        Assert.False(FunctionCatalog.Find(PerType)!.IsBuiltIn);

        var onInt = Assert.Single(FunctionCatalog.After(typeof(int)), m => m.Function.Name == PerType);
        Assert.False(onInt.Function.IsBuiltIn);
        Assert.True(onInt.ShadowsBuiltIn);

        var onDecimal = Assert.Single(FunctionCatalog.After(typeof(decimal)), m => m.Function.Name == PerType);
        Assert.True(onDecimal.Function.IsBuiltIn);
        Assert.False(onDecimal.ShadowsBuiltIn);
    }

    [Fact]
    public void Completion_OffersTheOneThatWins()
    {
        var onInt = SelectorPolicy.All.Complete<TestItem>("A|").Functions.Single(m => m.Function.Name == PerType);
        var onText = SelectorPolicy.All.Complete<TestItem>("Name|").Functions.Single(m => m.Function.Name == PerType);

        Assert.True(onInt.ShadowsBuiltIn);
        Assert.True(onText.Function.IsBuiltIn);
    }

    [Fact]
    public void RegisteringTheBuiltInsAgain_DoesNothing()
    {
        var greatest = MathMax.Function;
        SelectorRegistry.Register(greatest.Name, greatest.Signatures, greatest.Options);
        SelectorRegistry.RegisterAssembly(typeof(SelectorRegistry).Assembly);

        Assert.True(FunctionCatalog.Find(greatest.Name)!.IsBuiltIn);
        Assert.Equal(5, Evaluate("Greatest(A, 1)"));
    }

    [Fact]
    public void AnAppName_BelongsToOneRegistration()
    {
        SelectorRegistry.Register("TestOwnAppFunction", One);
        SelectorRegistry.Register("TestOwnAppFunction", One);

        var exception = Assert.Throws<InvalidOperationException>(() => SelectorRegistry.Register("TestOwnAppFunction", Two));

        Assert.Equal("The function 'TestOwnAppFunction' is already registered with different signatures or options.", exception.Message);
        Assert.Equal(1, Evaluate("TestOwnAppFunction()"));
    }

    [Fact]
    public void AnAppNameThatDiffersOnlyByCase_FromAnotherAppName_IsRejected()
    {
        SelectorRegistry.Register("TestOwnCased", One);

        var exception = Assert.Throws<InvalidOperationException>(() => SelectorRegistry.Register("testOwnCased", Two));

        Assert.Equal("'testOwnCased' differs from the registered function 'TestOwnCased' only by case. Function names are case-sensitive, so two can't differ only by case.", exception.Message);
    }
}
