using System.Linq.Expressions;
using Steverzag.PropertySelectors.MetaData;
using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.Tests;

/// <summary>
/// Null propagates through a chain like C#'s <c>?.</c> (Shapely Shop findings N4 and N6): a step whose input can be null
/// gives null instead of failing, and a value result becomes nullable. The declared type, the built type and the value
/// in memory agree, as SQL already did.
/// </summary>
public class NullPropagationTests
{
    private const string Doubled = "$FN_TESTNULL_DOUBLED";
    private const string OrZero = "$FN_TESTNULL_ORZERO";

    public class Item
    {
        public int Quantity { get; set; } = 4;
        public int? MaybeQuantity { get; set; }
        public double? MaybeAverage { get; set; }
        public DateTime Created { get; set; } = new(2026, 1, 1);
        public DateTime? Deleted { get; set; }
        public string Name { get; set; } = "Rake";
        public string? Description { get; set; }
        public Part Required { get; set; } = new();
        public Part? Optional { get; set; }
        public List<Part> Parts { get; set; } = [];
        public List<int> Numbers { get; set; } = [];
    }

    public class Part
    {
        public int Id { get; set; } = 7;
        public string Label { get; set; } = "part";
        public DateTime Made { get; set; } = new(2025, 6, 1);
        public Part? Next { get; set; }
    }

    private static readonly Item Empty = new();

    private static readonly Item Full = new()
    {
        MaybeQuantity = 9, MaybeAverage = 3.456, Deleted = new(2026, 2, 1), Description = "Garden rake",
        Optional = new Part { Id = 3, Label = "opt", Next = new Part { Id = 5 } }, Parts = [new Part { Id = 11 }],
    };

    private static readonly IReadOnlyList<FunctionSignature> DoubledTable =
    [
        new([ArgumentConstraint.Numeric], (_, _) => typeof(int),
            p => target => Expression.Multiply(Expression.Convert(SelectorExpressions.ResolveArgument(target, p[0]), typeof(int)), Expression.Constant(2))),
    ];

    private static readonly IReadOnlyList<FunctionSignature> OrZeroTable =
    [
        new([ArgumentConstraint.Numeric], (_, _) => typeof(int),
            p => target => Expression.Coalesce(SelectorExpressions.ResolveArgument(target, p[0]), Expression.Constant(0))),
    ];

    private static readonly FunctionOptions DoubledOptions = new() { Piped = PipedForm.FirstArgument };

    private static readonly FunctionOptions OrZeroOptions = new() { Piped = PipedForm.FirstArgument, HandlesNull = true };

    public NullPropagationTests()
    {
        SelectorRegistry.Register(Doubled, DoubledTable, DoubledOptions);
        SelectorRegistry.Register(OrZero, OrZeroTable, OrZeroOptions);
    }

    private static PropertySelector Parse(string text, bool generic) => generic ? (PropertySelector<Item>)text : (PropertySelector)text;

    private static Expression Build(PropertySelector selector)
        => SelectorExpressions.CreateMemberAccess(Expression.Parameter(typeof(Item), "x"), selector);

    private static object? Evaluate(PropertySelector selector, Item item)
    {
        var parameter = Expression.Parameter(typeof(Item), "x");
        var body = Expression.Convert(SelectorExpressions.CreateMemberAccess(parameter, selector), typeof(object));
        return Expression.Lambda<Func<Item, object?>>(body, parameter).Compile()(item);
    }

    public static TheoryData<string, Type, object?> Propagating() => new()
    {
        // A function on a nullable value (N6).
        { "MaybeAverage|$FN_MATH_ROUND(2)", typeof(double?), 3.46 },
        { "MaybeAverage|$FN_MATH_FLOOR", typeof(double?), 3d },
        { "MaybeQuantity|$FN_MATH_SQRT", typeof(double?), 3d },
        { "MaybeQuantity|$FN_MATH_POW(2)", typeof(double?), 81d },
        { "Deleted|$FN_DT_ADDDAYS(1)", typeof(DateTime?), new DateTime(2026, 2, 2) },
        // A nullable argument.
        { "$FN_MATH_ROUND(MaybeAverage)", typeof(double?), 3d },
        { "Quantity|$FN_MATH_POW(MaybeQuantity)", typeof(double?), 262144d },
        { "Created|$FN_DT_ADDDAYS(MaybeQuantity)", typeof(DateTime?), new DateTime(2026, 1, 10) },
        { "$FN_DT_ADDDAYS(Deleted, 1)", typeof(DateTime?), new DateTime(2026, 2, 2) },
        // A string function on an annotated nullable string.
        { "Description|$FN_STR_LENGTH", typeof(int?), 11 },
        { "Description|$FN_STR_TOUPPER", typeof(string), "GARDEN RAKE" },
        // A value behind an optional navigation (N4).
        { "Optional.Id", typeof(int?), 3 },
        { "Optional.Made.Year", typeof(int?), 2025 },
        { "Optional.Label", typeof(string), "opt" },
        { "Optional.Label|$FN_STR_LENGTH", typeof(int?), 3 },
        { "Optional.Next.Id", typeof(int?), 5 },
        { "Optional|$FN_COALESCE(Required)|Id", typeof(int), 3 },
        // An element that may not exist.
        { "Parts|$FN_ELM_FIRST|Id", typeof(int?), 11 },
        { "Parts|$FN_ELM_LAST|Label|$FN_STR_LENGTH", typeof(int?), 4 },
        // A function that doesn't handle null (the default), registered from a table.
        { "MaybeQuantity|$FN_TESTNULL_DOUBLED", typeof(int?), 18 },
    };

    [Theory]
    [MemberData(nameof(Propagating))]
    public void DeclaredType_BuiltType_AndValue_Agree(string text, Type type, object? full)
    {
        var generic = Parse(text, generic: true);
        Assert.Equal(type, generic.Type);
        Assert.Equal(type, Build(generic).Type);
        Assert.Equal(full, Evaluate(generic, Full));

        var nonGeneric = Parse(text, generic: false);
        Assert.Equal(type, Build(nonGeneric).Type);
        Assert.Equal(full, Evaluate(nonGeneric, Full));
    }

    [Theory]
    [MemberData(nameof(Propagating))]
    public void ANullInput_GivesNull_InsteadOfThrowing(string text, Type type, object? _)
    {
        if (text.StartsWith("Optional|$FN_COALESCE"))
            return; // the coalesce falls back to Required

        Assert.True(type == typeof(string) || Nullable.GetUnderlyingType(type) is not null);
        Assert.Null(Evaluate(Parse(text, generic: true), Empty));
        Assert.Null(Evaluate(Parse(text, generic: false), Empty));
    }

    [Theory]
    [InlineData("Quantity|$FN_MATH_ROUND", typeof(double))]
    [InlineData("Required.Id", typeof(int))]
    [InlineData("Required.Made.Year", typeof(int))]
    [InlineData("Name|$FN_STR_LENGTH", typeof(int))]
    [InlineData("Created|$FN_DT_ADDDAYS(1)", typeof(DateTime))]
    [InlineData("Numbers|$FN_ELM_FIRST", typeof(int))]
    [InlineData("Parts.Id", typeof(IEnumerable<int>))]
    [InlineData("Parts.Id|$FN_AGGR_SUM", typeof(int))]
    public void AValueThatCantBeNull_KeepsItsType(string text, Type type)
    {
        var selector = Parse(text, generic: true);
        Assert.Equal(type, selector.Type);
        Assert.Equal(type, Build(selector).Type);
    }

    [Theory]
    [InlineData("MaybeQuantity|$FN_COALESCE(0)", typeof(int), 0)]
    [InlineData("Description|$FN_STR_ISNULLOREMPTY", typeof(bool), true)]
    [InlineData("Description|$FN_COALESCE(Name)", typeof(string), "Rake")]
    [InlineData("Deleted|$FN_DT_DIFFDAYS(Created)", typeof(double?), null)]
    [InlineData("MaybeQuantity|$FN_MATH_MAX(3)", typeof(int), 3)]
    [InlineData("MaybeQuantity|$FN_TESTNULL_ORZERO", typeof(int), 0)]
    public void AFunctionThatHandlesNull_IsCalledWithIt(string text, Type type, object? empty)
    {
        var selector = Parse(text, generic: true);
        Assert.Equal(type, selector.Type);
        Assert.Equal(type, Build(selector).Type);
        Assert.Equal(empty, Evaluate(selector, Empty));
    }

    [Fact]
    public void ANullablePath_GuardsTheRestOfThePath()
    {
        Assert.Equal("IIF((x.Optional == null), null, Convert(x.Optional.Id, Nullable`1))", Build(Parse("Optional.Id", generic: true)).ToString());
    }

    [Fact]
    public void AnElementInACollection_IsReadPerElement()
    {
        var selector = Parse("Parts.Next.Id", generic: true);
        Assert.Equal(typeof(IEnumerable<int?>), selector.Type);
        Assert.Equal(typeof(IEnumerable<int?>), Build(selector).Type);
        Assert.Equal(new int?[] { null }, (IEnumerable<int?>)Evaluate(selector, Full)!);
    }

    [Fact]
    public void Completion_AndTheCatalog_ReportTheLiftedType()
    {
        Assert.Equal(typeof(int?), MemberFilter.All.Next<Item>("Optional.").Members.Single(m => m.Name == "Id").ChainType);
        Assert.Equal(typeof(int), MemberFilter.All.Next<Item>("Required.").Members.Single(m => m.Name == "Id").ChainType);

        var round = FunctionCatalog.After(typeof(double?)).First(m => m.Function.Token == SelectorDefaults.MathRound && m.Parameters.Count == 0);
        Assert.Equal(typeof(double?), round.ResultType);
        var coalesce = FunctionCatalog.After(typeof(int?)).First(m => m.Function.Token == SelectorDefaults.Coalesce);
        Assert.True(coalesce.Function.HandlesNull);
        Assert.False(FunctionCatalog.Find(SelectorDefaults.MathRound)!.HandlesNull);
    }

#nullable disable
    public class Unannotated
    {
        public Part Part { get; set; }
        public string Text { get; set; }
    }
#nullable restore

    [Fact]
    public void CodeWithoutNullableAnnotations_IsNotLifted()
    {
        Assert.Equal(typeof(int), ((PropertySelector<Unannotated>)"Part.Id").Type);
        Assert.Equal(typeof(int), ((PropertySelector<Unannotated>)"Text|$FN_STR_LENGTH").Type);
    }
}
