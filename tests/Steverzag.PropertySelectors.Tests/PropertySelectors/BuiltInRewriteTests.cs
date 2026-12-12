using System.Linq.Expressions;
using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.Tests;

/// <summary>
/// Decision 097: a policy carries an engine's version of a built-in function, a rewrite of what the built-in builds,
/// applied to that call alone when a selector is parsed under the policy. Decision 138: <c>Round</c> is C#'s
/// <c>Math.Round</c>, which rounds a half to even.
/// </summary>
public class BuiltInRewriteTests
{
    public class Item
    {
        public decimal Price { get; set; } = 2.6m;
        public decimal Half { get; set; } = 2.5m;
        public double Real { get; set; } = 10.25;
        public decimal? Maybe { get; set; }
        public DateTime Created { get; set; } = new(2026, 1, 1);
    }

    private static readonly Item Sample = new();

    private static object? Evaluate(PropertySelector<Item> selector)
    {
        var parameter = Expression.Parameter(typeof(Item), "x");
        var body = Expression.Convert(SelectorExpressions.CreateMemberAccess(parameter, selector), typeof(object));
        return Expression.Lambda<Func<Item, object?>>(body, parameter).Compile()(Sample);
    }

    private static Expression Body(PropertySelector<Item> selector)
        => SelectorExpressions.CreateMemberAccess(Expression.Parameter(typeof(Item), "x"), selector);

    // Adds one to whatever the built-in built, so the tests can see that the rewrite ran and on what.
    private static Expression PlusOne(Expression built) => Expression.Add(built, Expression.Constant(1m, built.Type));

    [Theory]
    [InlineData("Half|Round()", 2)]
    [InlineData("Round(Half)", 2)]
    [InlineData("Half|Round() + Half|Round()", 4)]
    public void Round_RoundsAHalfToEven_AsCSharpDoes(string text, int expected)
    {
        Assert.Equal((decimal)expected, Evaluate(text));
    }

    [Fact]
    public void Round_ToDigits_RoundsAHalfToEven_OnADouble()
    {
        Assert.Equal(10.2, Evaluate("Real|Round(1)"));
    }

    [Fact]
    public void Round_BuildsCSharpsDefaultOverload()
    {
        var call = Assert.IsAssignableFrom<MethodCallExpression>(Body("Price|Round(1)"));

        Assert.Equal(typeof(Math).GetMethod(nameof(Math.Round), [typeof(decimal), typeof(int)]), call.Method);
    }

    [Fact]
    public void ARewrite_ChangesTheBuiltInsCall_ForTheTypesItAppliesTo()
    {
        var policy = SelectorPolicy.All.RewriteBuiltIn("Round", type => type == typeof(decimal), PlusOne);

        Assert.Equal(4m, Evaluate(policy.Parse<Item>("Price|Round()")));
        Assert.Equal(10.0, Evaluate(policy.Parse<Item>("Real|Round()")));
    }

    [Fact]
    public void ARewrite_SeesTheCallAlone_NotTheRestOfTheSelector()
    {
        Expression? seen = null;
        var policy = SelectorPolicy.All.RewriteBuiltIn("Round", _ => true, built => seen = built);

        Evaluate(policy.Parse<Item>("Price * 2m|Round() + 1"));

        Assert.IsAssignableFrom<MethodCallExpression>(seen);
    }

    [Fact]
    public void ARewrite_SeesTheUnderlyingTypeOfANullable()
    {
        Type? seen = null;
        var policy = SelectorPolicy.All.RewriteBuiltIn("Round", type => (seen = type) is not null, built => built);

        policy.Parse<Item>("Maybe|Round()");

        Assert.Equal(typeof(decimal), seen);
    }

    [Fact]
    public void APlainParse_AndThePolicyAll_RewriteNothing()
    {
        Assert.Equal(3m, Evaluate("Price|Round()"));
        Assert.Equal(3m, Evaluate(SelectorPolicy.All.Parse<Item>("Price|Round()")));
    }

    [Fact]
    public void ARewrite_MakesThePolicyNotAll()
    {
        Assert.False(SelectorPolicy.All.RewriteBuiltIn("Round", _ => true, e => e).IsAll);
    }

    [Fact]
    public void Rewrites_RunInTheOrderTheyWereAdded()
    {
        var policy = SelectorPolicy.All
            .RewriteBuiltIn("Round", _ => true, PlusOne)
            .RewriteBuiltIn("Round", _ => true, built => Expression.Multiply(built, Expression.Constant(10m)));

        Assert.Equal(40m, Evaluate(policy.Parse<Item>("Price|Round()")));
    }

    [Fact]
    public void ARewrite_ThatChangesTheType_FailsWhenBuilt()
    {
        var policy = SelectorPolicy.All.RewriteBuiltIn("Round", _ => true, built => Expression.Convert(built, typeof(double)));

        var exception = Assert.Throws<InvalidOperationException>(() => Body(policy.Parse<Item>("Price|Round()")));

        Assert.Equal("The rewrite of 'Round' returned double; it must return decimal, the type the built-in built.", exception.Message);
    }

    [Fact]
    public void TheAppsOwnFunction_IsNotRewritten_WhereItShadowsTheBuiltIn()
    {
        const string name = "TestRewriteShadowed";
        var options = new FunctionOptions { Piped = PipedForm.FirstArgument };
        SelectorRegistry.RegisterAsBuiltIn(name,
            [new([ArgumentConstraint.Numeric], (_, _) => typeof(decimal), _ => _ => Expression.Constant(5m))], options);
        SelectorRegistry.Register(name,
            [new([ArgumentConstraint.Of(typeof(decimal))], (_, _) => typeof(decimal), _ => _ => Expression.Constant(2m))], options);
        var policy = SelectorPolicy.All.RewriteBuiltIn(name, _ => true, PlusOne);

        Assert.Equal(2m, Evaluate(policy.Parse<Item>($"Price|{name}()")));
        Assert.Equal(6m, Evaluate(policy.Parse<Item>($"Real|{name}()")));
    }

    [Fact]
    public void RewriteBuiltIn_RejectsAnEmptyName_AndNulls()
    {
        Assert.Throws<ArgumentException>(() => SelectorPolicy.All.RewriteBuiltIn(" ", _ => true, e => e));
        Assert.Throws<ArgumentNullException>(() => SelectorPolicy.All.RewriteBuiltIn("Round", null!, e => e));
        Assert.Throws<ArgumentNullException>(() => SelectorPolicy.All.RewriteBuiltIn("Round", _ => true, null!));
    }

    [Fact]
    public void And_AllowsWhatBothAllow_AndKeepsBothRewrites()
    {
        var app = SelectorPolicy.All.Except((_, p) => p.Name == nameof(Item.Real)).RewriteBuiltIn("Round", _ => true, PlusOne);
        var engine = SelectorPolicy.All
            .ExceptFunctions(f => f.Name == "AddDays")
            .RewriteBuiltIn("Round", _ => true, built => Expression.Multiply(built, Expression.Constant(10m)));

        var both = app.And(engine);

        Assert.Throws<SelectorParseException>(() => both.Parse<Item>("Real"));
        Assert.Throws<SelectorParseException>(() => both.Parse<Item>("Created|AddDays(1)"));
        Assert.Equal(40m, Evaluate(both.Parse<Item>("Price|Round()")));
    }

    [Fact]
    public void And_WithAll_IsTheOtherPolicy()
    {
        var policy = SelectorPolicy.All.Except((_, p) => p.Name == nameof(Item.Real));

        Assert.Same(policy, policy.And(SelectorPolicy.All));
        Assert.Same(policy, SelectorPolicy.All.And(policy));
        Assert.Throws<ArgumentNullException>(() => policy.And(null!));
    }
}
