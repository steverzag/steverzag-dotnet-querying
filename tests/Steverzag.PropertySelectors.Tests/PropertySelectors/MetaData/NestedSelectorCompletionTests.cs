using Steverzag.PropertySelectors.Metadata;
using static Steverzag.PropertySelectors.Tests.MetaData.SelectorCompletionTests;

namespace Steverzag.PropertySelectors.Tests.MetaData;

// Decision 069: filter.Next<T>(prefix) inside function arguments, string literals and arithmetic.
public class NestedSelectorCompletionTests
{
    private static List<string> Names(SelectorContinuations next) => [.. next.Members.Select(m => m.Name)];

    private static readonly string[] ProductMembers = ["Name", "Price", "Created", "Deleted", "Reviews", "Replacement"];
    private static readonly string[] ReviewMembers = ["Stars", "CreatedAt", "Customer", "True"];

    [Fact]
    public void InAnOrderingArgument_TheElementsMembersFollow()
    {
        var next = SelectorPolicy.All.Complete<Product>("Reviews|OrderByDescending(Cre");

        Assert.Equal(SelectorSeparator.None, next.Separator);
        Assert.Equal("Cre", next.Partial);
        Assert.Equal(ReviewMembers, Names(next));
        Assert.Empty(next.Functions);

        var argument = Assert.IsType<SelectorArgument>(next.Argument);
        Assert.Equal(SelectorDefaults.OrderDescending, argument.Function.Name);
        Assert.Equal(0, argument.Index);
        Assert.Equal(typeof(Review), argument.ScopeType);
    }

    [Fact]
    public void InAnArgument_APipeContinuesFromTheArgumentsChain()
    {
        var next = SelectorPolicy.All.Complete<Product>("Reviews|OrderByDescending(Customer|");

        Assert.Equal("Customer", next.Prefix);
        Assert.Equal(SelectorSeparator.Pipe, next.Separator);
        Assert.Equal(typeof(Customer), next.ChainType);
        Assert.Equal(["Name", "PasswordHash"], Names(next));
        Assert.Contains(next.Functions, f => f.Function.Name == SelectorDefaults.Coalesce);
    }

    // Finding R28.
    [Theory]
    [InlineData("Reviews|Count(")]
    [InlineData("Reviews|Count(St")]
    [InlineData("Created|ToDateOnly(")]
    [InlineData("Price|Round(2, ")]
    public void WhereTheFunctionTakesNoMoreArguments_NothingFollows(string text)
    {
        var next = SelectorPolicy.All.Complete<Product>(text);

        Assert.Empty(next.Members);
        Assert.Empty(next.Functions);
        Assert.NotNull(next.Argument);
    }

    [Fact]
    public void InARootScopedArgument_TheRootsMembersFollow()
    {
        var next = SelectorPolicy.All.Complete<Product>("Price|Greatest(Re");

        Assert.Equal(ProductMembers, Names(next));
        Assert.Equal(typeof(Product), next.Argument!.ScopeType);
        Assert.Equal(0, next.Argument.Index);
    }

    [Fact]
    public void InALaterArgument_TheIndexCountsTheCommas_AndLeadingSpaceIsSkipped()
    {
        var next = SelectorPolicy.All.Complete<Product>("Greatest(Price,  Replacement.Pr");

        Assert.Equal("Replacement", next.Prefix);
        Assert.Equal(SelectorSeparator.Dot, next.Separator);
        Assert.Equal("Pr", next.Partial);
        Assert.Equal(1, next.Argument!.Index);
    }

    [Fact]
    public void Constraints_AreThoseAtThePosition_CountingThePipedValue()
    {
        var piped = SelectorPolicy.All.Complete<Product>("Price|Greatest(");
        var @static = SelectorPolicy.All.Complete<Product>("Greatest(Price, ");

        Assert.Equal(piped.Argument!.Constraints.Select(c => c.Description), @static.Argument!.Constraints.Select(c => c.Description));
        Assert.NotEmpty(piped.Argument.Constraints);
    }

    [Fact]
    public void WhereOnlyALiteralFits_NothingIsOffered()
    {
        var next = SelectorPolicy.All.Complete<Product>("Reviews|ElementAt(");

        Assert.Empty(next.Members);
        Assert.Empty(next.Functions);
        Assert.All(next.Argument!.Constraints, c => Assert.True(c.IsLiteral));
    }

    [Fact]
    public void InAnAggregatesArgument_ArithmeticOperandsReadTheElements()
    {
        var next = SelectorPolicy.All.Complete<Product>("Reviews|Sum(Stars * Cr");

        Assert.Equal("Cr", next.Partial);
        Assert.Equal(ReviewMembers, Names(next));
        Assert.Equal(SelectorDefaults.SumAggregateFunction, next.Argument!.Function.Name);
    }

    [Fact]
    public void WhenTheTargetIsNotACollection_AnElementScopedArgumentOffersNothing()
    {
        var next = SelectorPolicy.All.Complete<Product>("Price|Sum(");

        Assert.Null(next.Argument!.ScopeType);
        Assert.Empty(next.Members);
        Assert.Null(next.ChainType);
    }

    [Fact]
    public void InANestedCall_TheInnermostFunctionAndItsScopeApply()
    {
        var next = SelectorPolicy.All.Complete<Product>("Reviews|OrderByDescending(Greatest(Stars, ");

        Assert.Equal(SelectorDefaults.MathMax, next.Argument!.Function.Name);
        Assert.Equal(1, next.Argument.Index);
        Assert.Equal(typeof(Review), next.Argument.ScopeType);
        Assert.Equal(ReviewMembers, Names(next));
    }

    [Fact]
    public void InsideAStringLiteral_NothingIsOffered_AndThePartialIsTheText()
    {
        var next = SelectorPolicy.All.Complete<Product>("Name|Contains(\"a, b|c");

        Assert.True(next.InStringLiteral);
        Assert.Equal("a, b|c", next.Partial);
        Assert.Empty(next.Members);
        Assert.Empty(next.Functions);
        Assert.Equal(SelectorDefaults.StringContains, next.Argument!.Function.Name);
    }

    [Fact]
    public void AfterAClosedStringLiteral_CompletionResumes()
    {
        var next = SelectorPolicy.All.Complete<Product>("Concat(\"a(b\", Na");

        Assert.False(next.InStringLiteral);
        Assert.Equal("Na", next.Partial);
        Assert.Equal(1, next.Argument!.Index);
        Assert.Equal(ProductMembers, Names(next));
    }

    [Fact]
    public void InArithmetic_TheOperandIsCompletedAgainstTheRoot()
    {
        var next = SelectorPolicy.All.Complete<Product>("Price * Pri");

        Assert.Equal(SelectorSeparator.None, next.Separator);
        Assert.Equal("Pri", next.Partial);
        Assert.Equal(ProductMembers, Names(next));
        Assert.Null(next.Argument);

        var dotted = SelectorPolicy.All.Complete<Product>("Price - Replacement.");
        Assert.Equal(typeof(Product), dotted.ChainType);
        Assert.Equal(ProductMembers, Names(dotted));
    }

    [Fact]
    public void InArithmetic_APipedOperandOffersFunctions()
    {
        var next = SelectorPolicy.All.Complete<Product>("Price + Reviews|");

        Assert.Equal("Reviews", next.Prefix);
        Assert.Contains(next.Functions, f => f.Function.Name == SelectorDefaults.SumAggregateFunction);
    }

    [Fact]
    public void InAGroup_TheRootsMembersFollow_AndAfterItTheGroupIsPiped()
    {
        Assert.Equal(ProductMembers, Names(SelectorPolicy.All.Complete<Product>("(Price + Re")));

        var after = SelectorPolicy.All.Complete<Product>("(Price + 1)|");
        Assert.Equal(typeof(decimal), after.ChainType);
        Assert.Contains(after.Functions, f => f.Function.Name == SelectorDefaults.MathRound);
    }

    [Fact]
    public void AnExponentSign_IsPartOfTheNumber()
    {
        Assert.Equal("1e-3", SelectorPolicy.All.Complete<Product>("Price * 1e-3").Partial);
    }

    [Fact]
    public void AfterAClosedCall_TheTopLevelChainContinues()
    {
        var next = SelectorPolicy.All.Complete<Product>("Reviews|OrderByDescending(Stars)|First()|");

        Assert.Equal(typeof(Review), next.ChainType);
        Assert.Null(next.Argument);
    }

    [Fact]
    public void TheFilterAppliesInsideArguments()
    {
        var filter = SelectorPolicy.All.Hide<Customer>(c => c.PasswordHash);

        var next = filter.Complete<Product>("Reviews|OrderByDescending(Customer.");

        Assert.Equal(["Name"], Names(next));
    }

    [Theory]
    [InlineData("Reviews|Nope(")]
    [InlineData("Nope|OrderByDescending(")]
    [InlineData("Reviews|OrderByDescending(Nope|")]
    public void AnInvalidFunctionTargetOrArgumentPrefix_Throws(string prefix)
    {
        Assert.Throws<SelectorParseException>(() => SelectorPolicy.All.Complete<Product>(prefix));
    }

    [Fact]
    public void TheNonGenericForm_GivesTheSameAnswerInArguments()
    {
        var generic = SelectorPolicy.All.Complete<Product>("Reviews|OrderByDescending(Customer.");
        var nonGeneric = SelectorPolicy.All.Complete(typeof(Product), "Reviews|OrderByDescending(Customer.");

        Assert.Equal(generic.Members, nonGeneric.Members);
        Assert.Equal(generic.Argument!.Function, nonGeneric.Argument!.Function);
        Assert.Equal(generic.Argument.ScopeType, nonGeneric.Argument.ScopeType);
        Assert.Equal(generic.Argument.Constraints, nonGeneric.Argument.Constraints);
    }
}
