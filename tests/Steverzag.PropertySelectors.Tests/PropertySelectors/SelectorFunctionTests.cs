using System.Linq.Expressions;
using Steverzag.PropertySelectors.Metadata;

namespace Steverzag.PropertySelectors.Tests;

public class SelectorFunctionTests
{
    public class Maker
    {
        public string? Nickname { get; set; }
    }

    public class Item
    {
        public decimal Price { get; set; } = 10.25m;
        public decimal? Discount { get; set; }
        public double Weight { get; set; } = 2.5;
        public float Size { get; set; } = 2.5f;
        public int Count { get; set; } = 3;
        public long Big { get; set; } = 4;
        public string Name { get; set; } = "lamp";
        public string? Alias { get; set; }
        public Maker? Maker { get; set; }
        public List<Item> Parts { get; set; } = [];
    }

    private static readonly SelectorFunction RoundAway = SelectorFunction
        .Define("RoundAway", (decimal value, int digits) => Math.Round(value, digits, MidpointRounding.AwayFromZero))
        .Overload((double value, int digits) => Math.Round(value, digits, MidpointRounding.AwayFromZero))
        .Overload((decimal value) => Math.Round(value, MidpointRounding.AwayFromZero));

    private static readonly SelectorFunction Kind = SelectorFunction
        .Define("Kind", (decimal value) => "decimal").Overload((double value) => "double").Overload((long value) => "long").Overload((string value) => "string");

    private static readonly SelectorFunction Twice = SelectorFunction.Define("Twice", (decimal value) => value * 2);
    private static readonly SelectorFunction Letters = SelectorFunction.Define("Letters", (string text) => text.Length);
    private static readonly SelectorFunction Loud = SelectorFunction.Define("Loud", (string text) => text.ToUpper() + "!");
    private static readonly SelectorFunction Net = SelectorFunction.Define("Net", (decimal? price, decimal? discount) => (price ?? 0) - (discount ?? 0));
    private static readonly SelectorFunction Vat = SelectorFunction.Define("Vat", () => 0.21m);

    private static readonly SelectorPolicy Policy = SelectorPolicy.All.WithFunctions(RoundAway, Kind, Twice, Letters, Loud, Net, Vat);

    private static object? Run(string text, Item? item = null, SelectorPolicy? policy = null)
    {
        var selector = (policy ?? Policy).Parse<Item>(text);
        var row = Expression.Parameter(typeof(Item), "i");
        var body = SelectorExpressions.CreateMemberAccess(row, selector);
        Assert.Equal(selector.Type, body.Type);
        return Expression.Lambda<Func<Item, object?>>(Expression.Convert(body, typeof(object)), row).Compile()(item ?? new Item());
    }

    [Theory]
    [InlineData("Price|RoundAway(1)", 10.3)]
    [InlineData("RoundAway(Price, 1)", 10.3)]
    [InlineData("RoundAway(Price, Count - 2)", 10.3)]
    [InlineData("Price|RoundAway()", 10)]
    [InlineData("Weight|RoundAway(0)", 3)]
    [InlineData("RoundAway(2.5, 0)", 3)]
    [InlineData("Price|Twice()|RoundAway(0) + 1", 22)]
    [InlineData("Price * Vat()", 2.1525)]
    public void RunsLikeABuiltIn(string text, double expected) => Assert.Equal(expected, Convert.ToDouble(Run(text)), 10);

    [Theory]
    [InlineData("Price", "decimal")]
    [InlineData("Weight", "double")]
    [InlineData("Size", "double")]
    [InlineData("Count", "long")]
    [InlineData("Big", "long")]
    [InlineData("Name", "string")]
    public void TheOverloadIsTheExactType_OrTheNearestConversion(string member, string expected)
    {
        Assert.Equal(expected, Run($"{member}|Kind()"));
        Assert.Equal(expected, Run($"Kind({member})"));
    }

    [Fact]
    public void BetweenDecimalAndDouble_AnIntegerTakesTheDouble()
    {
        Assert.Equal(typeof(double), Policy.Parse<Item>("Count|RoundAway(0)").Type);
        Assert.Equal(6m, Run("Count|Twice()"));
    }

    [Fact]
    public void WhenNoOverloadFits_TheErrorNamesWhatItTakes()
    {
        var one = Assert.Throws<SelectorParseException>(() => Policy.Parse<Item>("Weight|Twice()"));
        Assert.Equal("Twice: the piped value 'Weight' must be a decimal, not a double: 'Weight|Twice()'.", one.Detail);

        var several = Assert.Throws<SelectorParseException>(() => Policy.Parse<Item>("Name|RoundAway(1)"));
        Assert.Contains("It takes (a decimal, an int) or (a double, an int)", several.Detail);
    }

    [Fact]
    public void AWrittenNumber_FitsADecimal_AndADoublePropertyDoesnt()
    {
        var percent = SelectorPolicy.All.WithFunctions(SelectorFunction.Define("Percent", (decimal value, decimal percent) => value * percent / 100));

        Assert.Equal(1.23m, Run("Price|Percent(12)", policy: percent));
        Assert.Equal(1.25m, Run("Percent(10, 12.5)", policy: percent));
        Assert.Equal(10.25m * 12.1m / 100, Run("Price|Percent(12.1)", policy: percent));
        Assert.Equal(-10.25m * 0.5m / 100, Run("Percent(Price, -0.5)", policy: percent));
        Assert.Equal("Percent: argument 1 ('Weight') must be a decimal, not a double: 'Price|Percent(Weight)'.",
            Assert.Throws<SelectorParseException>(() => percent.Parse<Item>("Price|Percent(Weight)")).Detail);
        Assert.Throws<SelectorParseException>(() => percent.Parse<Item>("Price|Percent(\"a\")"));
        Assert.Equal("double", Run("Kind(2.5)"));
        Assert.Equal("decimal", Run("Kind(2.5m)"));
    }

    [Fact]
    public void ANullArgument_GivesNull()
    {
        Assert.Equal(typeof(decimal?), Policy.Parse<Item>("Discount|RoundAway(1)").Type);
        Assert.Null(Run("Discount|RoundAway(1)"));
        Assert.Null(Run("RoundAway(Discount, 1)"));
        Assert.Equal(1.3m, Run("RoundAway(Discount, 1)", new Item { Discount = 1.25m }));

        Assert.Equal(typeof(int?), Policy.Parse<Item>("Letters(Alias)").Type);
        Assert.Null(Run("Letters(Alias)"));
        Assert.Null(Run("Alias|Letters()"));
        Assert.Null(Run("Letters(Maker.Nickname)"));
        Assert.Null(Run("Letters(Loud(Alias))"));
        Assert.Null(Run("Loud(Alias)|ToUpper()"));
        Assert.Null(Run("Loud(Alias)|Length"));
        Assert.Equal(3, Run("Letters(Alias)", new Item { Alias = "abc" }));
        Assert.Equal(typeof(int), Policy.Parse<Item>("Letters(Name)").Type);
    }

    [Fact]
    public void ANullableParameter_ReceivesTheNull()
    {
        Assert.Equal(typeof(decimal), Policy.Parse<Item>("Discount|Net(Discount)").Type);
        Assert.Equal(10.25m, Run("Price|Net(Discount)"));
        Assert.Equal(0m, Run("Net(Discount, Discount)"));
        Assert.Equal(-10.25m, Run("Discount|Net(Price)"));
    }

    [Fact]
    public void InsideACollectionFunction_ItReadsTheElement()
    {
        var item = new Item { Parts = [new Item(), new Item { Price = 1.25m }] };
        Assert.Equal(11.6m, Run("Parts|Sum(RoundAway(Price, 1))", item));
    }

    [Fact]
    public void OnlyThePolicyThatCarriesIt_KnowsIt()
    {
        foreach (var parse in new Action[] { () => SelectorPolicy.All.Parse<Item>("Price|Twice()"), () => _ = (PropertySelector<Item>)"Price|Twice()", () => _ = (PropertySelector)"Price|Twice()" })
            Assert.StartsWith("Unknown function 'Twice'.", Assert.Throws<SelectorParseException>(parse).Detail);

        Assert.Null(FunctionCatalog.Find("Twice"));
        Assert.DoesNotContain(FunctionCatalog.After(typeof(decimal)), m => m.Function.Name == "Twice");
        Assert.False(Policy.IsAll);
    }

    [Fact]
    public void AWronglyCasedName_IsHinted()
        => Assert.Equal("Unknown function 'twice'. Function names are case-sensitive: 'Twice'.",
            Assert.Throws<SelectorParseException>(() => Policy.Parse<Item>("Price|twice()")).Detail);

    [Fact]
    public void EveryRuleKeepsTheFunctions()
    {
        SelectorPolicy[] policies =
        [
            Policy.Except((_, p) => p.Name == "Big"), Policy.Only((_, p) => p.Name != "Big"), Policy.ExceptFunctions(f => f.Name == "Sum"),
            Policy.OnlyFunctions(f => f.Name == "Twice"), Policy.MayBeNull((_, _) => false), Policy.InlineValuesOf(typeof(decimal)),
            Policy.RewriteBuiltIn("Round", _ => true, e => e), Policy.Hide<Item>(i => i.Big), Policy.For<Item>(r => r.Hide(i => i.Big)),
            Policy.WithMembers(SelectorMembers.Empty.Add<Item, int>("Extra", i => i.Count)),
            Policy.And(SelectorPolicy.All.ExceptFunctions(f => f.Name == "Sum")), SelectorPolicy.All.ExceptFunctions(f => f.Name == "Sum").And(Policy), Policy.And(Policy),
        ];

        Assert.All(policies, policy => Assert.Equal(20.5m, Run("Price|Twice()", policy: policy)));
    }

    [Fact]
    public void APolicyCanHideIt()
    {
        var hidden = Policy.ExceptFunctions(f => f is { Name: "Twice", IsBuiltIn: false });
        Assert.Equal("'Twice' isn't available for a decimal value.", Assert.Throws<SelectorParseException>(() => hidden.Parse<Item>("Price|Twice()")).Detail);
        Assert.DoesNotContain(FunctionCatalog.After(typeof(decimal), hidden), m => m.Function.Name == "Twice");
    }

    [Fact]
    public void TheCatalogAndCompletion_OfferIt()
    {
        var after = FunctionCatalog.After(typeof(decimal), Policy).Where(m => m.Function.Name == "RoundAway").ToList();
        Assert.Equal(2, after.Count);
        Assert.All(after, m => Assert.False(m.Function.IsBuiltIn));
        Assert.Equal(["an int"], after.Single(m => m.Parameters.Count == 1).Parameters.Select(p => p.Description));

        Assert.Contains(Policy.Complete<Item>("Price|").Functions, m => m.Function.Name == "Twice");
        Assert.Contains(Policy.Complete<Item>("Price|Twice()|").Functions, m => m.Function.Name == "Twice");
        Assert.DoesNotContain(SelectorPolicy.All.Complete<Item>("Price|").Functions, m => m.Function.Name == "Twice");
        Assert.Contains(Policy.Complete<Item>("RoundAway(Pri").Members, m => m.Name == "Price");
    }

    [Fact]
    public void ABuiltInsName_ShadowsItForTheTypesItTakes()
    {
        var policy = SelectorPolicy.All.WithFunctions(SelectorFunction
            .Define("Round", (decimal value, int digits) => Math.Round(value, digits, MidpointRounding.AwayFromZero)));

        Assert.Equal(10.3m, Run("Price|Round(1)", policy: policy));
        Assert.Equal(2d, Run("Weight|Round()", policy: policy));
        Assert.Equal(10.2m, Run("Price|Round(1)"));
        Assert.True(FunctionCatalog.After(typeof(decimal), policy).Single(m => m.Function.Name == "Round").ShadowsBuiltIn);
        Assert.False(FunctionCatalog.After(typeof(double), policy).First(m => m.Function.Name == "Round").ShadowsBuiltIn);
    }

    [Fact]
    public void AnOverride_ReplacesOneOverload_WhereACallReadsARow()
    {
        var overridden = Policy.OverrideFunction(RoundAway, (decimal value, int digits) => value + 1000);

        Assert.Equal(1010.25m, Run("Price|RoundAway(1)", policy: overridden));
        Assert.Equal(1010.25m, Run("RoundAway(Price, 1)", policy: overridden));
        Assert.Equal(1002.5m, Run("RoundAway(2.5m, Count)", policy: overridden));
        Assert.Equal(3m, Run("RoundAway(2.5m, 0)", policy: overridden));
        Assert.Equal(3d, Run("Weight|RoundAway(0)", policy: overridden));
        Assert.Equal(2020.5m, Run("Twice(Price|RoundAway(1))", policy: overridden));
        Assert.Null(Run("Discount|RoundAway(1)", policy: overridden));
        Assert.Equal(10.3m, Run("Price|RoundAway(1)"));
    }

    [Fact]
    public void Overrides_Combine_AndTheLastWins()
    {
        var first = SelectorPolicy.All.OverrideFunction(RoundAway, (decimal value, int digits) => 1m);
        var second = SelectorPolicy.All.OverrideFunction(RoundAway, (decimal value, int digits) => 2m).OverrideFunction(Twice, (decimal value) => 3m);

        Assert.False(first.IsAll);
        Assert.Equal(1m, Run("Price|RoundAway(1)", policy: first.And(Policy)));
        Assert.Equal(1m, Run("Price|RoundAway(1)", policy: Policy.And(first).Except((_, p) => p.Name == "Big")));
        Assert.Equal(2m, Run("Price|RoundAway(1)", policy: Policy.And(first).And(second)));
        Assert.Equal(1m, Run("Price|RoundAway(1)", policy: Policy.And(second).And(first)));
        Assert.Equal(3m, Run("Price|Twice()", policy: Policy.And(first).And(second)));
        Assert.StartsWith("Unknown function", Assert.Throws<SelectorParseException>(() => first.Parse<Item>("Price|RoundAway(1)")).Detail);
    }

    [Fact]
    public void AnOverrideThatDoesntMatch_IsRefused()
    {
        string Error(SelectorFunction function, LambdaExpression body) => Assert.Throws<ArgumentException>(() => SelectorPolicy.All.OverrideFunction(function, body)).Message;

        Assert.StartsWith("Twice has no overload for (double). It has Twice(decimal).", Error(Twice, (double value) => value));
        Assert.StartsWith("Net has no overload for (decimal, decimal).", Error(Net, (decimal a, decimal b) => a));
        Assert.StartsWith("The override of Twice(decimal) returns double; it must return decimal, as the function does.", Error(Twice, (decimal value) => 1d));
        Assert.StartsWith("Vat() can't be overridden", Error(Vat, () => 1m));
    }

    [Fact]
    public void TwoFunctionsOfOneName_AreRefused()
    {
        var other = SelectorFunction.Define("Twice", (int value) => value * 2);
        Assert.Equal("The policy already has another function 'Twice'. (Parameter 'functions')", Assert.Throws<ArgumentException>(() => Policy.WithFunctions(other)).Message);
        Assert.Throws<ArgumentException>(() => Policy.And(SelectorPolicy.All.WithFunctions(other)));
        Assert.Contains("only by case", Assert.Throws<ArgumentException>(() => Policy.WithFunctions(SelectorFunction.Define("twice", (int value) => value))).Message);
        Assert.Equal(20.5m, Run("Price|Twice()", policy: Policy.WithFunctions(Twice)));
    }

    [Fact]
    public void AnInvalidDefinition_IsRefusedWhereItsWritten()
    {
        Assert.Throws<ArgumentException>(() => SelectorFunction.Define("not a name", (int value) => value));
        Assert.Contains("must return a value", Assert.Throws<ArgumentException>(() => SelectorFunction.Define("F", (int value) => Console.WriteLine(value))).Message);
        Assert.Contains("register a table", Assert.Throws<ArgumentException>(() => SelectorFunction.Define("F", (List<int> values) => values.Count)).Message);
        Assert.Contains("register a table", Assert.Throws<ArgumentException>(() => SelectorFunction.Define("F", (object value) => value.ToString())).Message);
        Assert.Contains("already has an overload for (decimal?)", Assert.Throws<ArgumentException>(() => Twice.Overload((decimal? value) => value)).Message);
        Assert.Contains("in every overload or in none", Assert.Throws<ArgumentException>(() => Twice.Overload((int? value) => value)).Message);
    }

    [Fact]
    public void ToString_ListsTheOverloads() => Assert.Equal("RoundAway(decimal, int), RoundAway(double, int), RoundAway(decimal)", RoundAway.ToString());
}
