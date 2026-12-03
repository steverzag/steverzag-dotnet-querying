using System.Linq.Expressions;
using Steverzag.PropertySelectors.MetaData;
using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.Tests.ConditionalSelectors;

/// <summary>
/// <c>If()</c> and <c>Switch()</c>: a value chosen by conditions or by matches, like SQL's <c>CASE</c>. Each case runs
/// through both selector forms; the generic form reports a type error when parsed, the non-generic form when built.
/// </summary>
public class ConditionalSelectorTests
{
    public enum Status { Open, Pending, Closed }

    public class Customer
    {
        public bool IsVip { get; set; }
        public string Name { get; set; } = "Ann";
    }

    public class Line
    {
        public int Quantity { get; set; }
        public bool Returned { get; set; }
    }

    public class Order
    {
        public int Quantity { get; set; } = 3;
        public long Views { get; set; } = 7;
        public decimal Price { get; set; } = 50m;
        public double Score { get; set; } = 2.5;
        public int? Rating { get; set; }
        public string Name { get; set; } = "Rake";
        public string? Nickname { get; set; }
        public bool IsActive { get; set; } = true;
        public bool? IsGift { get; set; }
        public DateTime CreatedAt { get; set; } = new(2026, 1, 10);
        public Status Status { get; set; } = Status.Pending;
        public Status? PreviousStatus { get; set; }
        public Customer? Customer { get; set; }
        public List<int> Numbers { get; set; } = [1, 2, 3];
        public List<Line> Lines { get; set; } = [new() { Quantity = 2 }, new() { Quantity = 5, Returned = true }];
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

    private static void AssertBoth(string text, object? expected, Order? order = null)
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

    // ── If: values ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("If(Price > 100, \"High\", \"Low\")", "Low")]
    [InlineData("If(Price > 10, \"High\", \"Low\")", "High")]
    [InlineData("If(Price < 10, \"Cheap\", Price < 100, \"Mid\", \"Premium\")", "Mid")]
    [InlineData("If(Price < 10, \"Cheap\", Price < 20, \"Mid\", \"Premium\")", "Premium")]
    [InlineData("If(IsActive, Name, \"-\")", "Rake")]
    [InlineData("If(!IsActive, Name, \"-\")", "-")]
    [InlineData("If(Name|StartsWith(\"R\"), 1, 2)", 1)]
    [InlineData("If(Quantity > 1 && IsActive, \"yes\", \"no\")", "yes")]
    [InlineData("IsActive|If(\"Yes\", \"No\")", "Yes")]
    [InlineData("If(Price > 10, \"A\", Price > 20, \"B\", \"C\")", "A")]
    [InlineData("If(Price > 100, \"High\")", null)]
    [InlineData("If(Price > 10, \"High\")", "High")]
    public void If_PicksTheValueOfTheFirstTrueCondition(string text, object? expected)
        => AssertBoth(text, expected);

    [Fact]
    public void If_WithoutAnElse_IsNullWhenNothingMatches_AndLiftsAValueType()
    {
        foreach (var selector in BothForms("If(Price > 100, 1)"))
        {
            Assert.Equal(typeof(int?), Build(selector).Type);
            Assert.Null(Evaluate(selector, Sample));
            Assert.Equal(1, Evaluate(selector, new Order { Price = 200 }));
        }
    }

    [Theory]
    [InlineData("If(IsActive, Quantity, Price)", typeof(decimal), 3)]
    [InlineData("If(IsActive, Quantity, Views)", typeof(long), 3)]
    [InlineData("If(IsActive, Score, 0)", typeof(double), 2.5)]
    [InlineData("If(IsActive, Rating, 0)", typeof(int?), null)]
    [InlineData("If(IsActive, 0, Rating)", typeof(int?), 0)]
    [InlineData("If(IsActive, Name, Nickname)", typeof(string), "Rake")]
    [InlineData("If(IsActive, Status, Status)", typeof(Status), Status.Pending)]
    [InlineData("If(IsActive, Status, PreviousStatus)", typeof(Status?), Status.Pending)]
    [InlineData("If(IsActive, CreatedAt|AddDays(1), CreatedAt)", typeof(DateTime), null)]
    public void If_ValuesUnifyLikeCoalesce(string text, Type expectedType, object? expected)
    {
        foreach (var selector in BothForms(text))
        {
            Assert.Equal(expectedType, Build(selector).Type);
            var value = Evaluate(selector, Sample);
            if (expected is not null)
                Assert.Equal(Convert.ChangeType(expected, Nullable.GetUnderlyingType(expectedType) ?? expectedType), value);
            else if (expectedType == typeof(int?))
                Assert.Null(value);
        }
    }

    [Fact]
    public void If_GenericForm_DeclaresItsTypeWhenParsed()
    {
        Assert.Equal(typeof(decimal), ((PropertySelector<Order>)"If(IsActive, Quantity, Price)").Type);
        Assert.Equal(typeof(string), ((PropertySelector<Order>)"If(Price > 100, \"High\")").Type);
        Assert.Equal(typeof(int?), ((PropertySelector<Order>)"If(Price > 100, 1)").Type);
    }

    [Fact]
    public void If_CanBeChainedAndNested()
    {
        AssertBoth("If(IsActive, Name, \"none\")|ToUpper()", "RAKE");
        AssertBoth("If(IsActive, If(Price > 100, \"A\", \"B\"), \"C\")", "B");
        AssertBoth("If(IsActive, Quantity, 0) * 2", 6);
        AssertBoth("If(IsActive, Quantity, 0) > 2", true);
        AssertBoth("If(Price > 100, 1)|Coalesce(0)", 0);
    }

    [Fact]
    public void If_InsideAPerElementAggregate_ReadsTheElement()
    {
        AssertBoth("Lines|Sum(If(Returned, 0, Quantity))", 2);
    }

    [Fact]
    public void If_ANullableConditionFromAnOptionalNavigation_IsRejectedWithAHint()
        => AssertRejected("If(Customer.IsVip, \"VIP\", \"-\")",
            "If: condition 1 ('Customer.IsVip') is bool?, and a condition must be bool. Write 'Customer.IsVip == true' (null counts as false) or 'Customer.IsVip != false' (null counts as true).");

    [Fact]
    public void If_ANullableConditionCompared_Works()
    {
        AssertBoth("If(Customer.IsVip == true, \"VIP\", \"-\")", "-");
        AssertBoth("If(Customer.IsVip == true, \"VIP\", \"-\")", "VIP", new Order { Customer = new() { IsVip = true } });
        AssertBoth("If(IsGift == true, 1, 0)", 0);
    }

    [Theory]
    [InlineData("If(Quantity, 1, 2)", "If: argument 1 ('Quantity') must be a boolean, not an int: 'If(Quantity, 1, 2)'.")]
    [InlineData("If(IsActive, 1, Name, 2)", "If: condition 2 ('Name') must be a bool, not a string.")]
    [InlineData("If(IsActive, 1, \"x\")", "If: the else value ('\"x\"') is a string, which doesn't match the value for condition 1 ('1'), an int. The values must all have one type, or all be numbers.")]
    [InlineData("If(IsActive, Name, Status)", "If: the else value ('Status') is a Status, which doesn't match the value for condition 1 ('Name'), a string. The values must all have one type, or all be numbers.")]
    [InlineData("If(IsActive, Numbers, Numbers)", "If: the value for condition 1 ('Numbers') is a List<int>; a collection can't be a result.")]
    public void If_RejectsWrongTypes(string text, string detail)
        => AssertRejected(text, detail);

    [Fact]
    public void If_PipingANonBool_IsRejected()
    {
        foreach (var generic in new[] { true, false })
            Assert.StartsWith("If: the piped value 'Name' must be a boolean, not a string", RejectedWhenParsedOrBuilt("Name|If(1, 2)", generic).Detail);
    }

    [Theory]
    [InlineData("If()")]
    [InlineData("If(IsActive)")]
    public void If_NeedsAConditionAndAValue(string text)
    {
        foreach (var generic in new[] { true, false })
            RejectedWhenParsedOrBuilt(text, generic);
    }

    // ── Switch ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Status|Switch(\"Open\", 1, \"Pending\", 2, 3)", 2)]
    [InlineData("Status|Switch(\"Open\", 1, \"Closed\", 2, 3)", 3)]
    [InlineData("Switch(Status, \"Pending\", \"P\", \"-\")", "P")]
    [InlineData("Quantity|Switch(1, \"one\", 3, \"three\", \"many\")", "three")]
    [InlineData("Quantity|Switch(3L, \"three\", \"other\")", "three")]
    [InlineData("Price|Switch(50, \"fifty\", \"other\")", "fifty")]
    [InlineData("Name|Switch(\"Rake\", 1, 0)", 1)]
    [InlineData("Name|Switch(\"rake\", 1, 0)", 0)]
    [InlineData("IsActive|Switch(true, \"Y\", \"N\")", "Y")]
    [InlineData("Quantity|Switch(Views, \"same\", Quantity, \"self\", \"none\")", "self")]
    [InlineData("Numbers|Count()|Switch(3, \"three\", \"other\")", "three")]
    [InlineData("Status|Switch(\"Open\", 1)", null)]
    public void Switch_PicksTheValueOfTheFirstMatch(string text, object? expected)
        => AssertBoth(text, expected);

    [Fact]
    public void Switch_ANullSubject_MatchesNothing()
    {
        AssertBoth("Nickname|Switch(\"Rake\", 1, 0)", 0);
        AssertBoth("Rating|Switch(3, \"three\", \"none\")", "none");
        AssertBoth("PreviousStatus|Switch(\"Open\", 1, 2)", 2);
        AssertBoth("Customer.Name|Switch(\"Ann\", 1, 0)", 0);
        AssertBoth("Customer.Name|Switch(\"Ann\", 1, 0)", 1, new Order { Customer = new() });
        AssertBoth("Rating|Switch(3, \"three\", \"none\")", "three", new Order { Rating = 3 });
    }

    [Fact]
    public void Switch_DeclaresItsType()
    {
        Assert.Equal(typeof(int), ((PropertySelector<Order>)"Status|Switch(\"Open\", 1, 2)").Type);
        Assert.Equal(typeof(int?), ((PropertySelector<Order>)"Status|Switch(\"Open\", 1)").Type);
        Assert.Equal(typeof(decimal), ((PropertySelector<Order>)"Status|Switch(\"Open\", 1, Price)").Type);
        foreach (var selector in BothForms("Status|Switch(\"Open\", 1)"))
            Assert.Equal(typeof(int?), Build(selector).Type);
    }

    [Fact]
    public void Switch_LiteralMatchesAreQueryParameters()
    {
        foreach (var selector in BothForms("Quantity|Switch(3, \"three\", \"other\")"))
        {
            var text = Build(selector).ToString();
            Assert.Contains("ParameterValue", text);
            Assert.Contains("\"three\"", text);
        }
    }

    [Theory]
    [InlineData("Status|Switch(\"Shut\", 1, 2)", "Switch: match 1 ('\"Shut\"') doesn't fit. 'Shut' is not a member of Status. Member names are case-sensitive.")]
    [InlineData("Status|Switch(\"Open\", 1, 2, 3, 4)", "Switch: match 2 ('2') doesn't fit. '==' can't compare 'Status' (Status) with '2' (int).")]
    [InlineData("Name|Switch(1, \"one\", \"other\")", "Switch: match 1 ('1') doesn't fit. '==' can't compare 'Name' (string) with '1' (int).")]
    [InlineData("Status|Switch(\"Open\", 1, \"x\")", "Switch: the else value ('\"x\"') is a string, which doesn't match the value for match 1 ('1'), an int. The values must all have one type, or all be numbers.")]
    [InlineData("Numbers|Switch(1, 2, 3)", "Switch: the piped value 'Numbers' must be a single value, not a List<int>: 'Numbers|Switch(1, 2, 3)'.")]
    public void Switch_RejectsWrongTypes(string text, string detail)
    {
        foreach (var generic in new[] { true, false })
            Assert.Equal(detail, RejectedWhenParsedOrBuilt(text, generic).Detail);
    }

    [Theory]
    [InlineData("Status|Switch()")]
    [InlineData("Status|Switch(\"Open\")")]
    public void Switch_NeedsAMatchAndAValue(string text)
    {
        foreach (var generic in new[] { true, false })
            RejectedWhenParsedOrBuilt(text, generic);
    }

    // ── Text and metadata ───────────────────────────────────────────────────

    [Theory]
    [InlineData("If(Price>100,\"High\",\"Low\")", "If(Price > 100, \"High\", \"Low\")")]
    [InlineData("IsActive|If(\"Yes\", \"No\")", "IsActive|If(\"Yes\", \"No\")")]
    [InlineData("Status|Switch(\"Open\", 1, 2)", "Status|Switch(\"Open\", 1, 2)")]
    public void ToString_IsCanonical(string text, string expected)
    {
        foreach (var selector in BothForms(text))
            Assert.Equal(expected, selector.ToString());
    }

    [Fact]
    public void TheFunctionsAreInTheCatalog()
    {
        Assert.Equal(FunctionCategory.Conditional, FunctionCatalog.Find("If")!.Category);
        Assert.Equal(FunctionCategory.Conditional, FunctionCatalog.Find("Switch")!.Category);
        Assert.Contains(FunctionCatalog.After(typeof(bool)), f => f.Function.Name == "If");
        Assert.Contains(FunctionCatalog.After(typeof(Status)), f => f.Function.Name == "Switch");
        Assert.DoesNotContain(FunctionCatalog.After(typeof(int)), f => f.Function.Name == "If");
        Assert.DoesNotContain(FunctionCatalog.After(typeof(List<int>)), f => f.Function.Name == "Switch");
    }
}
