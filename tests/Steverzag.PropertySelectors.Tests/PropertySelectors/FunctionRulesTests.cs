using System.Linq.Expressions;
using Steverzag.PropertySelectors.Metadata;
using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.Tests;

/// <summary>
/// Decisions 096, 109.2 and 113: a policy's function rules hide functions and operators per piped type, on every path
/// the policy takes: parsing, completion and the catalogs.
/// </summary>
public class FunctionRulesTests
{
    public class Line
    {
        public DateTimeOffset At { get; set; }
    }

    public class Item
    {
        public int Count { get; set; } = 7;
        public decimal Price { get; set; } = 2.5m;
        public bool Active { get; set; }
        public DateTime Created { get; set; }
        public DateTimeOffset Stamp { get; set; }
        public DateTimeOffset? Shipped { get; set; }
        public string Name { get; set; } = "n";
        public List<Line> Lines { get; set; } = [];
    }

    private static readonly SelectorPolicy NoOffsetMath = SelectorPolicy.All
        .ExceptFunctions(f => f.Name == "AddDays" && f.PipedType == typeof(DateTimeOffset))
        .ExceptFunctions(f => f.Name is "==" or "<" && f.PipedType == typeof(DateTimeOffset));

    private static SelectorParseException Rejected(SelectorPolicy policy, string text)
        => Assert.Throws<SelectorParseException>(() => policy.Parse<Item>(text));

    [Theory]
    [InlineData("Stamp|AddDays(1)")]
    [InlineData("Shipped|AddDays(1)")]
    [InlineData("Lines|First()|At|AddDays(1)")]
    [InlineData("Coalesce(Stamp|AddDays(1), Stamp)")]
    [InlineData("Lines|Max(At|AddDays(1))")]
    public void AHiddenFunction_IsRejected_ForThatPipedType(string text)
    {
        var exception = Rejected(NoOffsetMath, text);

        Assert.Equal("'AddDays' isn't available for a DateTimeOffset value.", exception.Detail);
        Assert.Equal("AddDays", exception.Token);
    }

    [Fact]
    public void AHiddenFunction_IsAllowed_ForOtherPipedTypes()
    {
        NoOffsetMath.Parse<Item>("Created|AddDays(1)");
    }

    [Fact]
    public void TheStaticForm_IsCheckedOnItsFirstArgument()
    {
        var policy = SelectorPolicy.All.ExceptFunctions(f => f.Name == "Round" && f.PipedType == typeof(decimal));

        Assert.Equal("'Round' isn't available for a decimal value.", Rejected(policy, "Round(Price, 1)").Detail);
        Assert.Equal("'Round' isn't available for a decimal value.", Rejected(policy, "Price|Round(1)").Detail);
        policy.Parse<Item>("Round(Count * 1.5, 1)");
    }

    [Fact]
    public void AFunctionWithNoPipedValue_SeesNull()
    {
        FunctionContext? seen = null;
        SelectorPolicy.All.ExceptFunctions(f => { if (f.Name == "Now") seen = f; return false; }).Parse<Item>("Now()");

        Assert.Equal(new FunctionContext("Now", null, true), seen);
        Assert.Equal("'Now' isn't available here.", Rejected(SelectorPolicy.All.ExceptFunctions(f => f.Name == "Now"), "Now()").Detail);
    }

    [Theory]
    [InlineData("Stamp == Stamp", "==")]
    [InlineData("Shipped < Stamp", "<")]
    [InlineData("Active && Stamp == Stamp", "==")]
    public void AHiddenOperator_IsRejected_ByItsLeftOperandsType(string text, string symbol)
    {
        var exception = Rejected(NoOffsetMath, text);

        Assert.Equal($"'{symbol}' isn't available for a DateTimeOffset value.", exception.Detail);
        Assert.Equal(text.IndexOf(symbol, StringComparison.Ordinal), exception.Position);
    }

    [Theory]
    [InlineData("Count / 2", "/", "int")]
    [InlineData("-Count", "-", "int")]
    [InlineData("!Active", "!", "bool")]
    [InlineData("Count > 1 || Active", "||", "bool")]
    public void EveryOperator_GoesThroughTheRules(string text, string symbol, string type)
    {
        var policy = SelectorPolicy.All.ExceptFunctions(f => f.Name == symbol);

        Assert.Equal($"'{symbol}' isn't available for a{(type == "int" ? "n" : "")} {type} value.", Rejected(policy, text).Detail);
    }

    [Fact]
    public void OnlyFunctions_AllowsTheNamedOnes()
    {
        var policy = SelectorPolicy.All.OnlyFunctions(f => f.Name is "Round" or "*");

        policy.Parse<Item>("Price * 2m|Round(1)");
        Assert.Equal("'Floor' isn't available for a decimal value.", Rejected(policy, "Price|Floor()").Detail);
        Assert.Equal("'+' isn't available for a decimal value.", Rejected(policy, "Price + 1").Detail);
    }

    [Fact]
    public void Rules_Compose_TheStrictestWins()
    {
        var policy = SelectorPolicy.All.OnlyFunctions(f => f.Name is "Round" or "Floor").ExceptFunctions(f => f.Name == "Floor");

        policy.Parse<Item>("Price|Round()");
        Rejected(policy, "Price|Floor()");
        Assert.False(policy.IsAll);
        Assert.False(policy.Allows(new FunctionContext("Floor", typeof(decimal), true)));
        Assert.True(policy.Allows(new FunctionContext("Round", typeof(decimal), true)));
    }

    [Fact]
    public void FunctionRules_KeepTheMemberRules_AndTheOtherWayRound()
    {
        var policy = SelectorPolicy.All.Except((_, p) => p.Name == "Name").ExceptFunctions(f => f.Name == "Floor").Except((_, p) => p.Name == "Count");

        Assert.Contains("not found", Rejected(policy, "Name").Message);
        Assert.Contains("not found", Rejected(policy, "Count").Message);
        Rejected(policy, "Price|Floor()");
    }

    [Fact]
    public void APlainParse_DoesntCheckTheRules()
    {
        PropertySelector<Item> selector = "Stamp|AddDays(1)";

        Assert.NotNull(selector);
    }

    [Fact]
    public void ARuleOnIsBuiltIn_LeavesTheAppsShadowingFunction()
    {
        SelectorRegistry.RegisterAsBuiltIn("TestRuleShadowed", [new([], (_, _) => typeof(int), _ => _ => Expression.Constant(1))]);
        var policy = SelectorPolicy.All.ExceptFunctions(f => f.Name == "TestRuleShadowed" && f.IsBuiltIn);

        Rejected(policy, "TestRuleShadowed()");

        SelectorRegistry.Register("TestRuleShadowed", [new([], (_, _) => typeof(int), _ => _ => Expression.Constant(2))]);
        policy.Parse<Item>("TestRuleShadowed()");
    }

    [Fact]
    public void Completion_LeavesOutHiddenFunctions_AndOperators()
    {
        var functions = NoOffsetMath.Complete<Item>("Stamp|").Functions.Select(f => f.Function.Name).ToList();
        var dates = NoOffsetMath.Complete<Item>("Created|").Functions.Select(f => f.Function.Name).ToList();
        var operators = NoOffsetMath.Complete<Item>("Stamp").Operators.Select(o => o.Text).ToList();

        Assert.DoesNotContain("AddDays", functions);
        Assert.Contains("AddHours", functions);
        Assert.Contains("AddDays", dates);
        Assert.DoesNotContain("==", operators);
        Assert.DoesNotContain("<", operators);
        Assert.Contains("!=", operators);
    }

    [Fact]
    public void Completion_InsideAHiddenFunctionsArguments_IsRejected()
    {
        var exception = Assert.Throws<SelectorParseException>(() => NoOffsetMath.Complete<Item>("Stamp|AddDays("));

        Assert.Equal("'AddDays' isn't available for a DateTimeOffset value.", exception.Detail);
    }

    [Fact]
    public void TheCatalogs_UnderAPolicy_LeaveOutWhatItHides()
    {
        Assert.Contains(FunctionCatalog.After(typeof(DateTimeOffset)), m => m.Function.Name == "AddDays");
        Assert.DoesNotContain(FunctionCatalog.After(typeof(DateTimeOffset), NoOffsetMath), m => m.Function.Name == "AddDays");
        Assert.DoesNotContain(FunctionCatalog.After(typeof(DateTimeOffset?), NoOffsetMath), m => m.Function.Name == "AddDays");
        Assert.Contains(FunctionCatalog.After(typeof(DateTime), NoOffsetMath), m => m.Function.Name == "AddDays");

        Assert.Contains(OperatorCatalog.After(typeof(DateTimeOffset)), o => o.Text == "==");
        Assert.DoesNotContain(OperatorCatalog.After(typeof(DateTimeOffset), NoOffsetMath), o => o.Text == "==");
        Assert.Contains(OperatorCatalog.After(typeof(DateTimeOffset), NoOffsetMath), o => o.Text == "!=");
    }
}
