using Steverzag.PropertySelectors.MetaData;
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
        var next = MemberFilter.All.Next<Product>("Reviews|$FN_ORDER_DESC(Cre");

        Assert.Equal(SelectorSeparator.None, next.Separator);
        Assert.Equal("Cre", next.Partial);
        Assert.Equal(ReviewMembers, Names(next));
        Assert.Empty(next.Functions);

        var argument = Assert.IsType<SelectorArgument>(next.Argument);
        Assert.Equal(SelectorDefaults.OrderDescending, argument.Function.Token);
        Assert.Equal(0, argument.Index);
        Assert.Equal(typeof(Review), argument.ScopeType);
    }

    [Fact]
    public void InAnArgument_APipeContinuesFromTheArgumentsChain()
    {
        var next = MemberFilter.All.Next<Product>("Reviews|$FN_ORDER_DESC(Customer|");

        Assert.Equal("Customer", next.Prefix);
        Assert.Equal(SelectorSeparator.Pipe, next.Separator);
        Assert.Equal(typeof(Customer), next.ChainType);
        Assert.Equal(["Name", "PasswordHash"], Names(next));
        Assert.Contains(next.Functions, f => f.Function.Token == SelectorDefaults.Coalesce);
    }

    [Fact]
    public void InARootScopedArgument_TheRootsMembersFollow()
    {
        var next = MemberFilter.All.Next<Product>("Price|$FN_MATH_MAX(Re");

        Assert.Equal(ProductMembers, Names(next));
        Assert.Equal(typeof(Product), next.Argument!.ScopeType);
        Assert.Equal(0, next.Argument.Index);
    }

    [Fact]
    public void InALaterArgument_TheIndexCountsTheCommas_AndLeadingSpaceIsSkipped()
    {
        var next = MemberFilter.All.Next<Product>("$FN_MATH_MAX(Price,  Replacement.Pr");

        Assert.Equal("Replacement", next.Prefix);
        Assert.Equal(SelectorSeparator.Dot, next.Separator);
        Assert.Equal("Pr", next.Partial);
        Assert.Equal(1, next.Argument!.Index);
    }

    [Fact]
    public void Constraints_AreThoseAtThePosition_CountingThePipedValue()
    {
        var piped = MemberFilter.All.Next<Product>("Price|$FN_MATH_MAX(");
        var @static = MemberFilter.All.Next<Product>("$FN_MATH_MAX(Price, ");

        Assert.Equal(piped.Argument!.Constraints.Select(c => c.Description), @static.Argument!.Constraints.Select(c => c.Description));
        Assert.NotEmpty(piped.Argument.Constraints);
    }

    [Fact]
    public void WhereOnlyALiteralFits_NothingIsOffered()
    {
        var next = MemberFilter.All.Next<Product>("Reviews|$FN_ELM_ATINDEX(");

        Assert.Empty(next.Members);
        Assert.Empty(next.Functions);
        Assert.All(next.Argument!.Constraints, c => Assert.True(c.IsLiteral));
    }

    [Fact]
    public void InAnAggregatesArgument_ArithmeticOperandsReadTheElements()
    {
        var next = MemberFilter.All.Next<Product>("Reviews|$FN_AGGR_SUM(Stars * Cr");

        Assert.Equal("Cr", next.Partial);
        Assert.Equal(ReviewMembers, Names(next));
        Assert.Equal(SelectorDefaults.SumAggregateFunction, next.Argument!.Function.Token);
    }

    [Fact]
    public void WhenTheTargetIsNotACollection_AnElementScopedArgumentOffersNothing()
    {
        var next = MemberFilter.All.Next<Product>("Price|$FN_AGGR_SUM(");

        Assert.Null(next.Argument!.ScopeType);
        Assert.Empty(next.Members);
        Assert.Null(next.ChainType);
    }

    [Fact]
    public void InANestedCall_TheInnermostFunctionAndItsScopeApply()
    {
        var next = MemberFilter.All.Next<Product>("Reviews|$FN_ORDER_DESC($FN_MATH_MAX(Stars, ");

        Assert.Equal(SelectorDefaults.MathMax, next.Argument!.Function.Token);
        Assert.Equal(1, next.Argument.Index);
        Assert.Equal(typeof(Review), next.Argument.ScopeType);
        Assert.Equal(ReviewMembers, Names(next));
    }

    [Fact]
    public void InsideAStringLiteral_NothingIsOffered_AndThePartialIsTheText()
    {
        var next = MemberFilter.All.Next<Product>("Name|$FN_STR_CONTAINS(\"a, b|c");

        Assert.True(next.InStringLiteral);
        Assert.Equal("a, b|c", next.Partial);
        Assert.Empty(next.Members);
        Assert.Empty(next.Functions);
        Assert.Equal(SelectorDefaults.StringContains, next.Argument!.Function.Token);
    }

    [Fact]
    public void AfterAClosedStringLiteral_CompletionResumes()
    {
        var next = MemberFilter.All.Next<Product>("$FN_STR_CONCAT(\"a(b\", Na");

        Assert.False(next.InStringLiteral);
        Assert.Equal("Na", next.Partial);
        Assert.Equal(1, next.Argument!.Index);
        Assert.Equal(ProductMembers, Names(next));
    }

    [Fact]
    public void InArithmetic_TheOperandIsCompletedAgainstTheRoot()
    {
        var next = MemberFilter.All.Next<Product>("Price * Pri");

        Assert.Equal(SelectorSeparator.None, next.Separator);
        Assert.Equal("Pri", next.Partial);
        Assert.Equal(ProductMembers, Names(next));
        Assert.Null(next.Argument);

        var dotted = MemberFilter.All.Next<Product>("Price - Replacement.");
        Assert.Equal(typeof(Product), dotted.ChainType);
        Assert.Equal(ProductMembers, Names(dotted));
    }

    [Fact]
    public void InArithmetic_APipedOperandOffersFunctions()
    {
        var next = MemberFilter.All.Next<Product>("Price + Reviews|");

        Assert.Equal("Reviews", next.Prefix);
        Assert.Contains(next.Functions, f => f.Function.Token == SelectorDefaults.SumAggregateFunction);
    }

    [Fact]
    public void InAGroup_TheRootsMembersFollow_AndAfterItTheGroupIsPiped()
    {
        Assert.Equal(ProductMembers, Names(MemberFilter.All.Next<Product>("(Price + Re")));

        var after = MemberFilter.All.Next<Product>("(Price + 1)|");
        Assert.Equal(typeof(decimal), after.ChainType);
        Assert.Contains(after.Functions, f => f.Function.Token == SelectorDefaults.MathRound);
    }

    [Fact]
    public void AnExponentSign_IsPartOfTheNumber()
    {
        Assert.Equal("1e-3", MemberFilter.All.Next<Product>("Price * 1e-3").Partial);
    }

    [Fact]
    public void AfterAClosedCall_TheTopLevelChainContinues()
    {
        var next = MemberFilter.All.Next<Product>("Reviews|$FN_ORDER_DESC(Stars)|$FN_ELM_FIRST|");

        Assert.Equal(typeof(Review), next.ChainType);
        Assert.Null(next.Argument);
    }

    [Fact]
    public void TheFilterAppliesInsideArguments()
    {
        var filter = MemberFilter.All.Hide<Customer>(c => c.PasswordHash);

        var next = filter.Next<Product>("Reviews|$FN_ORDER_DESC(Customer.");

        Assert.Equal(["Name"], Names(next));
    }

    [Theory]
    [InlineData("Reviews|$FN_NOPE(")]
    [InlineData("Nope|$FN_ORDER_DESC(")]
    [InlineData("Reviews|$FN_ORDER_DESC(Nope|")]
    public void AnInvalidFunctionTargetOrArgumentPrefix_Throws(string prefix)
    {
        Assert.Throws<SelectorParseException>(() => MemberFilter.All.Next<Product>(prefix));
    }

    [Fact]
    public void TheNonGenericForm_GivesTheSameAnswerInArguments()
    {
        var generic = MemberFilter.All.Next<Product>("Reviews|$FN_ORDER_DESC(Customer.");
        var nonGeneric = MemberFilter.All.Next(typeof(Product), "Reviews|$FN_ORDER_DESC(Customer.");

        Assert.Equal(generic.Members, nonGeneric.Members);
        Assert.Equal(generic.Argument!.Function, nonGeneric.Argument!.Function);
        Assert.Equal(generic.Argument.ScopeType, nonGeneric.Argument.ScopeType);
        Assert.Equal(generic.Argument.Constraints, nonGeneric.Argument.Constraints);
    }
}
