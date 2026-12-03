using System.Linq.Expressions;
using Steverzag.PropertySelectors.ConditionSelectors;
using Steverzag.PropertySelectors.Extensions;

namespace Steverzag.PropertySelectors.Tests.ConditionSelectors;

/// <summary>
/// Decision 079: comparisons, logical operators and <c>null</c> in a selector, giving a <c>bool</c>. Each case runs
/// through both selector forms; the generic form reports a type error when parsed, the non-generic form when built.
/// </summary>
public class ConditionSelectorTests
{
    public enum Status { Open, Pending, Closed }

    [Flags]
    public enum Feature { None = 0, Gift = 1, Express = 2 }

    public class Customer
    {
        public bool IsVip { get; set; }
        public int Age { get; set; }
    }

    public class Order
    {
        public int Quantity { get; set; } = 3;
        public long Views { get; set; } = 3;
        public decimal Price { get; set; } = 10.5m;
        public decimal Cost { get; set; } = 8m;
        public double Score { get; set; } = 2.5;
        public int? Rating { get; set; }
        public string Name { get; set; } = "Rake";
        public string? Nickname { get; set; }
        public bool IsActive { get; set; } = true;
        public bool? IsGift { get; set; }
        public DateTime CreatedAt { get; set; } = new(2026, 1, 10);
        public DateTime? ShippedAt { get; set; }
        public DateOnly Day { get; set; } = new(2026, 1, 10);
        public TimeOnly OpensAt { get; set; } = new(9, 0);
        public DateTimeOffset At { get; set; } = new(2026, 1, 10, 0, 0, 0, TimeSpan.Zero);
        public TimeSpan Duration { get; set; } = TimeSpan.FromHours(2);
        public Guid Id { get; set; } = Guid.Parse("11111111-1111-1111-1111-111111111111");
        public Guid OtherId { get; set; } = Guid.Parse("22222222-2222-2222-2222-222222222222");
        public Status Status { get; set; } = Status.Pending;
        public Status? PreviousStatus { get; set; }
        public Feature Features { get; set; } = Feature.Gift | Feature.Express;
        public Customer? Customer { get; set; }
        public List<int> Numbers { get; set; } = [1, 2, 3];
    }

    private static readonly Order Sample = new();

    private static Expression Build(PropertySelector selector)
        => SelectorExpressions.CreateMemberAccess(Expression.Parameter(typeof(Order), "x"), selector);

    private static object? Evaluate(PropertySelector selector, Order order)
    {
        var parameter = Expression.Parameter(typeof(Order), "x");
        var body = SelectorExpressions.CreateMemberAccess(parameter, selector);
        return Expression.Lambda(body, parameter).Compile().DynamicInvoke(order);
    }

    private static IEnumerable<PropertySelector> BothForms(string text)
    {
        yield return (PropertySelector<Order>)text;
        yield return (PropertySelector)text;
    }

    private static void AssertBoth(string text, bool expected, Order? order = null)
    {
        foreach (var selector in BothForms(text))
            Assert.Equal(expected, Evaluate(selector, order ?? Sample));
    }

    private static SelectorParseException RejectedWhenParsedOrBuilt(string text, bool generic)
        => generic
            ? Assert.Throws<SelectorParseException>(() => (PropertySelector<Order>)text)
            : Assert.Throws<SelectorParseException>(() => Build((PropertySelector)text));

    private static void AssertRejected(string text, string detail)
    {
        foreach (var generic in new[] { true, false })
            Assert.Equal(detail, RejectedWhenParsedOrBuilt(text, generic).Detail);
    }

    // ── Values ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Quantity == 3", true)]
    [InlineData("Quantity != 3", false)]
    [InlineData("Quantity < 4", true)]
    [InlineData("Quantity > 4", false)]
    [InlineData("Quantity <= 3", true)]
    [InlineData("Quantity >= 4", false)]
    [InlineData("Price > Cost", true)]
    [InlineData("Price * 1.21m > Cost + 4", true)]
    [InlineData("Quantity == Views", true)]
    [InlineData("Score < Quantity", true)]
    [InlineData("Price > 10", true)]
    [InlineData("Price > 10.6", false)]
    [InlineData("Quantity > -1", true)]
    [InlineData("-Quantity < 0", true)]
    [InlineData("IsActive", true)]
    [InlineData("!IsActive", false)]
    [InlineData("IsActive && Quantity > 1", true)]
    [InlineData("!IsActive || Quantity > 1", true)]
    [InlineData("!(IsActive && Quantity > 5)", true)]
    [InlineData("IsActive == true", true)]
    [InlineData("IsActive != false", true)]
    [InlineData("Name == \"Rake\"", true)]
    [InlineData("Name != \"rake\"", true)]
    [InlineData("\"Rake\" == Name", true)]
    [InlineData("CreatedAt < ShippedAt", false)]
    [InlineData("CreatedAt >= DateTime(\"2026-01-10\")", true)]
    [InlineData("Day == DateOnly(\"2026-01-10\")", true)]
    [InlineData("OpensAt < TimeOnly(\"10:00\")", true)]
    [InlineData("At > At", false)]
    [InlineData("Duration > Duration", false)]
    [InlineData("Id != OtherId", true)]
    [InlineData("Numbers|Count() > 2", true)]
    [InlineData("Numbers|Count() > 2||Quantity > 100", true)]
    [InlineData("Name|Length == 4", true)]
    [InlineData("Round(Price) > 10", false)]
    [InlineData("Greatest(Quantity, 5) == 5", true)]
    public void Conditions_GiveTheirValue_InBothForms(string text, bool expected)
        => AssertBoth(text, expected);

    [Theory]
    [InlineData("Quantity > 1 || Quantity > 5 && Quantity > 10", true)]
    [InlineData("(Quantity > 1 || Quantity > 5) && Quantity > 10", false)]
    [InlineData("Quantity + 1 > 2 * 2", false)]
    [InlineData("!IsActive && IsActive", false)]
    [InlineData("Quantity == 3 && Quantity != 4", true)]
    public void Precedence_FollowsCSharp(string text, bool expected)
        => AssertBoth(text, expected);

    [Theory]
    [InlineData("Quantity > 1")]
    [InlineData("IsActive && IsActive")]
    [InlineData("!IsActive")]
    [InlineData("ShippedAt == null")]
    public void TheDeclaredType_IsBool_InBothForms(string text)
    {
        foreach (var selector in BothForms(text))
        {
            Assert.Equal(typeof(bool), selector.Type);
            Assert.Equal(typeof(bool), Build(selector).Type);
        }
    }

    [Fact]
    public void Operators_BuildTheirExpressionNodes()
    {
        var condition = Assert.IsType<ConditionSelector<Order>>((PropertySelector<Order>)"IsActive && Quantity > 1 || !IsActive");

        Assert.Equal(ConditionOperator.Or, condition.Operator);
        Assert.Equal(ExpressionType.OrElse, Build(condition).NodeType);
        Assert.Equal(ExpressionType.AndAlso, ((BinaryExpression)Build(condition)).Left.NodeType);
    }

    // ── Nullable operands ───────────────────────────────────────────────────

    [Theory]
    [InlineData("Rating > 3", false)]
    [InlineData("Rating < 3", false)]
    [InlineData("Rating == 3", false)]
    [InlineData("Rating != 3", true)]
    [InlineData("Rating == Rating", true)]
    public void ANullOperand_ComparesLikeCSharp(string text, bool expected)
        => AssertBoth(text, expected, new Order { Rating = null });

    [Theory]
    [InlineData("Rating > 3", true)]
    [InlineData("Rating == 4", true)]
    [InlineData("Rating > Quantity", true)]
    [InlineData("Rating == 4L", true)]
    public void ANullableOperandWithAValue_Compares(string text, bool expected)
        => AssertBoth(text, expected, new Order { Rating = 4 });

    [Theory]
    [InlineData("ShippedAt == null", true)]
    [InlineData("ShippedAt != null", false)]
    [InlineData("null == ShippedAt", true)]
    [InlineData("Rating == null", true)]
    [InlineData("Nickname == null", true)]
    [InlineData("Customer == null", true)]
    [InlineData("Customer != null && Customer.Age > 18", false)]
    [InlineData("IsGift == null", true)]
    public void TheNullLiteral_ComparesWithANullableOperand(string text, bool expected)
        => AssertBoth(text, expected);

    [Fact]
    public void TheNullLiteral_SeesAValue()
        => AssertBoth("ShippedAt != null && Nickname != null", true, new Order { ShippedAt = DateTime.Now, Nickname = "R" });

    [Theory]
    [InlineData("Quantity == null", "'Quantity' is int, which is never null.")]
    [InlineData("null != IsActive", "'IsActive' is bool, which is never null.")]
    [InlineData("ShippedAt > null", "'null' can only be compared with '==' or '!='.")]
    [InlineData("null == null", "'null' is compared with 'null': one side must be a value.")]
    [InlineData("null + 1 > 2", "'null' can only be compared with '==' or '!='.")]
    [InlineData("!null", "'null' can only be compared with '==' or '!='.")]
    [InlineData("null && IsActive", "'null' can only be compared with '==' or '!='.")]
    public void TheNullLiteral_IsRejectedOutsideAnEqualityWithANullableOperand(string text, string detail)
        => AssertRejected(text, detail);

    [Fact]
    public void Null_OutsideACondition_IsStillAPropertyName()
    {
        var exception = Assert.Throws<SelectorParseException>(() => (PropertySelector<Order>)"null");

        Assert.Contains("'null'", exception.Detail);
        Assert.DoesNotContain("compared", exception.Detail);
    }

    // ── bool? in logical operators ──────────────────────────────────────────

    [Theory]
    [InlineData("IsGift && IsActive", "'&&' needs bool operands, and 'IsGift' is bool?. Write 'IsGift == true' (null counts as false) or 'IsGift != false' (null counts as true).")]
    [InlineData("IsActive || IsGift", "'||' needs bool operands, and 'IsGift' is bool?. Write 'IsGift == true' (null counts as false) or 'IsGift != false' (null counts as true).")]
    [InlineData("!IsGift", "'!' needs a bool operand, and 'IsGift' is bool?. Write 'IsGift == true' (null counts as false) or 'IsGift != false' (null counts as true).")]
    [InlineData("Customer.IsVip && IsActive", "'&&' needs bool operands, and 'Customer.IsVip' is bool?. Write 'Customer.IsVip == true' (null counts as false) or 'Customer.IsVip != false' (null counts as true).")]
    public void ANullableBool_IsRejectedInLogic_WithAHint(string text, string detail)
        => AssertRejected(text, detail);

    [Theory]
    [InlineData("IsGift == true && IsActive", false)]
    [InlineData("IsGift != false && IsActive", true)]
    [InlineData("Customer.IsVip == true || IsActive", true)]
    public void TheHint_Works(string text, bool expected)
        => AssertBoth(text, expected);

    [Theory]
    [InlineData("Quantity && IsActive", "'&&' needs bool operands: 'Quantity' is int.")]
    [InlineData("!Name", "'!' needs a bool operand: 'Name' is string.")]
    [InlineData("IsActive || Quantity + 1", "'||' needs bool operands: '(Quantity + 1)' is int.")]
    public void Logic_NeedsBoolOperands(string text, string detail)
        => AssertRejected(text, detail);

    // ── Enums ───────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Status == \"Pending\"", true)]
    [InlineData("\"Pending\" == Status", true)]
    [InlineData("Status != \"Open\"", true)]
    [InlineData("Status > \"Open\"", true)]
    [InlineData("Status >= \"Closed\"", false)]
    [InlineData("Status == Status", true)]
    [InlineData("PreviousStatus == \"Open\"", false)]
    [InlineData("PreviousStatus == null", true)]
    [InlineData("Features == \"Gift, Express\"", true)]
    [InlineData("Features != \"Gift\"", true)]
    public void AnEnum_ComparesWithAMemberName(string text, bool expected)
        => AssertBoth(text, expected);

    [Theory]
    [InlineData("Status == \"pending\"", "'pending' is not a member of Status. Member names are case-sensitive.")]
    [InlineData("Status == \"Open, Closed\"", "'Open, Closed' is not a member of Status. Member names are case-sensitive.")]
    [InlineData("Status == \"1\"", "'1' is not a member of Status. Member names are case-sensitive.")]
    [InlineData("Status == 1", "'==' can't compare 'Status' (Status) with '1' (int).")]
    public void AnEnum_RejectsWhatIsntAMemberName(string text, string detail)
        => AssertRejected(text, detail);

    // ── Type rules ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Name < \"B\"", "'<' doesn't order strings: write 'Compare(Name, \"B\") < 0'.")]
    [InlineData("Name == Quantity", "'==' can't compare 'Name' (string) with 'Quantity' (int).")]
    [InlineData("Id < OtherId", "'<' doesn't apply to Guid: only '==' and '!=' do.")]
    [InlineData("IsActive > IsActive", "'>' doesn't apply to bool: only '==' and '!=' do.")]
    [InlineData("CreatedAt == Day", "'==' can't compare 'CreatedAt' (DateTime) with 'Day' (DateOnly).")]
    [InlineData("Customer == Customer", "'==' can't compare Customer values: 'Customer' and 'Customer'.")]
    public void Comparisons_FollowTheTypeRules(string text, string detail)
        => AssertRejected(text, detail);

    [Fact]
    public void ATypeError_IsReportedWhenParsedInTheGenericForm_AtTheOperator()
    {
        var exception = Assert.Throws<SelectorParseException>(() => (PropertySelector<Order>)"Quantity > 1 && Name > Quantity");

        Assert.Equal(21, exception.Position);
        Assert.Equal(">", exception.Token);
    }

    [Fact]
    public void ATypeError_ParsesInTheNonGenericForm_AndIsReportedWhenBuilt()
    {
        PropertySelector selector = "Name > Quantity";

        var exception = Assert.Throws<SelectorParseException>(() => Build(selector));
        Assert.Equal("Name > Quantity", exception.Selector);
        Assert.Equal(5, exception.Position);
    }

    // ── Syntax ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Quantity < 5 < 6", 13, "<")]
    [InlineData("Quantity == 3 == true", 14, "==")]
    [InlineData("Quantity < 5 == true", 13, "==")]
    [InlineData("true == Quantity < 5", 5, "==")]
    public void ChainedComparisons_AreRejected(string text, int position, string token)
    {
        foreach (var generic in new[] { true, false })
        {
            var exception = generic
                ? Assert.Throws<SelectorParseException>(() => (PropertySelector<Order>)text)
                : Assert.Throws<SelectorParseException>(() => (PropertySelector)text);

            Assert.Equal("Comparisons can't be chained: join them with '&&', as in 'a < b && b < c', or group one in parentheses.", exception.Detail);
            Assert.Equal(position, exception.Position);
            Assert.Equal(token, exception.Token);
        }
    }

    [Theory]
    [InlineData("(Quantity < 5) == true", true)]
    [InlineData("true == (Quantity < 5)", true)]
    [InlineData("(Quantity < 5) != (Price > 100)", true)]
    public void AGroupedComparison_CanBeCompared(string text, bool expected)
        => AssertBoth(text, expected);

    [Theory]
    [InlineData("Quantity = 3", "'=' isn't an operator: write '==' to compare.", 9)]
    [InlineData("IsActive & IsActive", "'&' isn't an operator: write '&&'.", 9)]
    [InlineData("Quantity >", "The expression ends where an operand is expected.", 10)]
    [InlineData("&& IsActive", "Unexpected '&&': an operand is expected here.", 0)]
    public void SyntaxErrors_GiveAHint(string text, string detail, int position)
    {
        foreach (var exception in new[]
        {
            Assert.Throws<SelectorParseException>(() => (PropertySelector<Order>)text),
            Assert.Throws<SelectorParseException>(() => (PropertySelector)text),
        })
        {
            Assert.Equal(detail, exception.Detail);
            Assert.Equal(position, exception.Position);
        }
    }

    [Theory]
    [InlineData("IsActive||IsActive")]
    [InlineData("IsActive ||IsActive")]
    [InlineData("Name|Length > 2||IsActive")]
    [InlineData("(IsActive)||IsActive")]
    public void TwoPipes_AreOr(string text)
    {
        foreach (var selector in BothForms(text))
            Assert.Equal(ConditionOperator.Or, Assert.IsAssignableFrom<IConditionSelector>(selector).Operator);
    }

    [Fact]
    public void APipeWithASpace_IsStillAnEmptyStep()
    {
        var exception = Assert.Throws<SelectorParseException>(() => (PropertySelector<Order>)"IsActive| |IsActive");

        Assert.Equal("Empty part: '|' must sit between two parts.", exception.Detail);
    }

    [Fact]
    public void AConditionInsideAQuotedString_IsText()
        => AssertBoth("Name != \"a > b && !c\"", true);

    // ── Inside other selectors ──────────────────────────────────────────────

    [Theory]
    [InlineData("IsGift|Coalesce(Quantity > 1)", true)]
    public void AConditionIsAnOrdinaryBoolSelector(string text, bool expected)
        => AssertBoth(text, expected);

    [Fact]
    public void AConditionCantBeAnArithmeticOperand()
    {
        var exception = Assert.Throws<SelectorParseException>(() => (PropertySelector<Order>)"(Quantity > 1) + 1");

        Assert.Equal("'+' needs numeric operands: 'Quantity > 1' is bool.", exception.Detail);
    }

    // ── Literals become parameters ──────────────────────────────────────────

    private static List<Expression> Nodes(Expression expression)
    {
        var collector = new NodeCollector();
        collector.Visit(expression);
        return collector.Nodes;
    }

    private sealed class NodeCollector : ExpressionVisitor
    {
        public List<Expression> Nodes { get; } = [];

        public override Expression? Visit(Expression? node)
        {
            if (node is not null)
                Nodes.Add(node);
            return base.Visit(node);
        }
    }

    private static bool HasConstant(Expression expression, object value)
        => Nodes(expression).OfType<ConstantExpression>().Any(c => Equals(c.Value, value));

    private static bool HasParameterValue(Expression expression, object value)
        => Nodes(expression).OfType<MemberExpression>().Any(m => m.Expression is ConstantExpression holder
            && holder.Value is not null && holder.Type.Name.StartsWith("ParameterValue")
            && Equals(holder.Type.GetProperty("Value")!.GetValue(holder.Value), value));

    [Theory]
    [InlineData("Quantity > 137", 137)]
    [InlineData("Price * 2 > Cost", 2)]
    [InlineData("\"Rake\" == Name", "Rake")]
    [InlineData("Quantity > -2", -2)]
    public void LiteralsInACondition_AreParameters(string text, object value)
    {
        foreach (var selector in BothForms(text))
        {
            var built = Build(selector);
            Assert.True(HasParameterValue(built, value));
            Assert.False(HasConstant(built, value));
        }
    }

    [Fact]
    public void AnEnumName_IsAParameterOfTheEnumType()
    {
        foreach (var selector in BothForms("Status == \"Closed\""))
            Assert.True(HasParameterValue(Build(selector), Status.Closed));
    }

    [Theory]
    [InlineData("Round(Price, 2) > 1", 2)]
    [InlineData("Price * 2", 2)]
    public void FunctionArgumentsAndPlainArithmetic_KeepConstants(string text, int value)
    {
        foreach (var selector in BothForms(text))
            Assert.True(HasConstant(Build(selector), value));
    }

    [Fact]
    public void TwoValues_ShareTheExpressionShape()
    {
        var first = Build((PropertySelector<Order>)"Quantity > 137").ToString();
        var second = Build((PropertySelector<Order>)"Quantity > 138").ToString();

        Assert.Equal(first, second);
    }

    // ── Back to text ────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Quantity>1&&IsActive", "Quantity > 1 && IsActive")]
    [InlineData("(Quantity > 1)", "Quantity > 1")]
    [InlineData("(A || B) && C", "(A || B) && C")]
    [InlineData("A || (B && C)", "A || B && C")]
    [InlineData("(A && B) && C", "A && B && C")]
    [InlineData("A && (B && C)", "A && (B && C)")]
    [InlineData("!(A && B)", "!(A && B)")]
    [InlineData("!A", "!A")]
    [InlineData("(A < 1) == true", "(A < 1) == true")]
    [InlineData("A * (2 + B) >= C - 1", "A * (2 + B) >= C - 1")]
    [InlineData("A == null", "A == null")]
    [InlineData("Name != \"x\"", "Name != \"x\"")]
    [InlineData("A|Count() > 2||B", "A|Count() > 2 || B")]
    public void ToString_WritesCanonicalText_ThatParsesBack(string text, string expected)
    {
        PropertySelector selector = text;

        Assert.Equal(expected, selector.ToString());
        Assert.Equal(expected, ((PropertySelector)expected).ToString());
    }

    [Fact]
    public void ToGeneric_KeepsTheCondition()
    {
        PropertySelector selector = "Quantity > 1 && Status == \"Pending\"";

        var generic = selector.ToGeneric<Order>();

        Assert.Equal(typeof(bool), generic.Type);
        Assert.Equal(true, Evaluate(generic, Sample));
    }

    // ── Limits ──────────────────────────────────────────────────────────────

    [Fact]
    public void ADeepCondition_HitsTheDepthLimit()
    {
        var text = string.Concat(Enumerable.Repeat("!(", 200)) + "IsActive" + new string(')', 200);

        var exception = Assert.Throws<SelectorParseException>(() => (PropertySelector<Order>)text);
        Assert.True(exception.IsLimit);
    }
}
