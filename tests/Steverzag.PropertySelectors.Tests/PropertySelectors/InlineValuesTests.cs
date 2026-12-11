using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests;

public class DecimalRow
{
    public decimal Amount { get; set; }
    public decimal? MaybeAmount { get; set; }
    public int Number { get; set; }
}

/// <summary>
/// Decision 132: under <see cref="SelectorPolicy.InlineValuesOf"/> a decimal value from the client is a constant in the
/// built expression, so an engine that types a decimal parameter with a fixed scale doesn't round it. Other values stay
/// parameters.
/// </summary>
public class InlineValuesTests
{
    private static readonly SelectorPolicy Inline = SelectorPolicy.All.InlineValuesOf(typeof(decimal));

    private static readonly SelectorNames Names = SelectorNames.Empty.AddValue("m", 10.504m).AddValue("d", 10.504d).AddValue("n", 7);

    private static Expression Build(SelectorPolicy policy, string text)
        => SelectorExpressions.CreateMemberAccess(Expression.Parameter(typeof(DecimalRow), "r"), policy.Parse<DecimalRow>(text, Names));

    private static IReadOnlyList<Expression> Values(Expression body)
    {
        var finder = new ValueFinder();
        finder.Visit(body);
        return finder.Found;
    }

    [Theory]
    [InlineData("Amount < 10.504")]
    [InlineData("Amount * 1.004 > 10.53")]
    [InlineData("MaybeAmount < 10.504")]
    [InlineData("Amount < :m")]
    [InlineData("Amount < :d")]
    public void AClientDecimal_IsAConstant(string text)
    {
        var values = Values(Build(Inline, text));
        Assert.NotEmpty(values);
        Assert.All(values, v => Assert.IsAssignableFrom<ConstantExpression>(v));
    }

    [Theory]
    [InlineData("Amount < 10.504")]
    [InlineData("Amount < :m")]
    public void WithoutTheSwitch_AClientDecimal_IsAParameter(string text)
        => Assert.All(Values(Build(SelectorPolicy.All, text)), v => Assert.IsNotAssignableFrom<ConstantExpression>(v));

    [Fact]
    public void AnotherType_StaysAParameter()
        => Assert.All(Values(Build(Inline, "Number > :n + 0")), v => Assert.IsNotAssignableFrom<ConstantExpression>(v));

    [Fact]
    public void AConditionWithTheSwitch_MatchesTheOneWithout()
    {
        var parameter = Expression.Parameter(typeof(DecimalRow), "r");
        bool Run(SelectorPolicy policy, DecimalRow row)
            => Expression.Lambda<Func<DecimalRow, bool>>(SelectorExpressions.CreateMemberAccess(parameter, policy.Parse<DecimalRow>("Amount < :d", Names)), parameter).Compile()(row);

        foreach (var amount in new[] { 10.5m, 10.504m, 10.51m })
            Assert.Equal(Run(SelectorPolicy.All, new() { Amount = amount }), Run(Inline, new() { Amount = amount }));
    }

    [Fact]
    public void TheTypes_AreKeptByOtherMethods_AndByAnd()
    {
        Assert.Empty(SelectorPolicy.All.InlinedTypes);
        Assert.False(Inline.IsAll);
        Assert.Equal([typeof(decimal)], Inline.Except((type, _) => type == typeof(Guid)).InlinedTypes);
        Assert.Equal([typeof(decimal)], SelectorPolicy.All.Except((type, _) => type == typeof(Guid)).And(Inline).InlinedTypes);
        Assert.Equal([typeof(decimal)], SelectorPolicy.All.InlineValuesOf(typeof(decimal?)).InlinedTypes);
    }

    [Theory]
    [InlineData(typeof(int))]
    [InlineData(typeof(DateTime))]
    [InlineData(typeof(string))]
    public void ATypeOutsideTheAllowlist_IsRefused(Type type)
    {
        var error = Assert.Throws<ArgumentException>(() => SelectorPolicy.All.InlineValuesOf(type));
        Assert.Contains("decimal", error.Message);
    }

    [Fact]
    public void TheAllowlist_IsDecimal()
        => Assert.Equal([typeof(decimal)], SelectorPolicy.InlinableTypes);

    // The values a comparison or an arithmetic operation reads that aren't the row's members.
    private sealed class ValueFinder : ExpressionVisitor
    {
        public List<Expression> Found { get; } = [];

        protected override Expression VisitBinary(BinaryExpression node)
        {
            foreach (var side in new[] { node.Left, node.Right })
            {
                var operand = side is UnaryExpression { NodeType: ExpressionType.Convert } convert ? convert.Operand : side;
                if (operand is ConstantExpression || operand is MemberExpression { Expression: ConstantExpression })
                    Found.Add(operand);
            }
            return base.VisitBinary(node);
        }
    }
}
