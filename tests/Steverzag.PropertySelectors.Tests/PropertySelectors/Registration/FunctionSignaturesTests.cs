using Steverzag.PropertySelectors.ArithmeticSelectors;
using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.Tests.Registration;

public record TestUnsignedSelector<T> : FunctionPropertySelector<T>
{
    public const string Token = "TestSigUnsigned";
    public TestUnsignedSelector() : base(Token) { }
    public TestUnsignedSelector(List<PropertySelector> parameters) : base(Token, parameters) { }
}

public record TestUnsignedSelector : FunctionPropertySelector
{
    public TestUnsignedSelector() : base(TestUnsignedSelector<object>.Token) { }
    public TestUnsignedSelector(List<PropertySelector> parameters) : base(TestUnsignedSelector<object>.Token, parameters) { }
}

public class FunctionSignaturesTests
{
    private const string Message = "declares no signatures. A function selector must implement IFunctionSignatures.";

    public class Item
    {
        public decimal Price { get; set; }
    }

    public static TheoryData<string> BuiltInNames() => [.. BuiltInFunctions.All.Select(f => f.Name)];

    [Fact]
    public void EveryBuiltInName_IsListedOnce()
    {
        var names = BuiltInFunctions.All.Select(f => f.Name).ToList();

        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Theory]
    [MemberData(nameof(BuiltInNames))]
    public void EveryBuiltInFunction_IsRegisteredFromItsTable(string name)
    {
        var function = BuiltInFunctions.All.Single(f => f.Name == name);

        Assert.True(SelectorRegistry.TryGetRegistration(name, out var registration));
        var table = Assert.IsType<FunctionTable>(registration.Table);
        Assert.Null(registration.OpenGenericSelectorType);
        Assert.Null(registration.NonGenericSelectorType);
        Assert.NotEmpty(function.Signatures);
        Assert.Equal(function.Signatures, table.Signatures);
        Assert.Equal(function.Options, table.Options);
        Assert.Equal(name, table.Name);
    }

    [Fact]
    public void TheTable_IsReadable_WithoutAnInstance()
    {
        Assert.Equal(2, MathRound.Table.Count);
        Assert.Same(MathRound.Table, MathRound.Function.Signatures);
    }

    [Fact]
    public void AResolvedSelector_UsesASignatureFromItsTable()
    {
        var generic = (FunctionPropertySelector<Item>)(PropertySelector<Item>)"Round(Price, 2)";
        var nonGeneric = (FunctionPropertySelector)(PropertySelector)"Round(Price, 2)";

        Assert.Same(MathRound.Table[1], generic.Signature);
        Assert.Same(MathRound.Table[1], nonGeneric.Signature);
    }

    [Fact]
    public void Register_RejectsAGenericSelectorWithoutSignatures()
    {
        var error = Assert.Throws<ArgumentException>(() =>
            SelectorRegistry.Register(TestUnsignedSelector<object>.Token, typeof(TestUnsignedSelector<>), null));

        Assert.StartsWith($"The provided type {typeof(TestUnsignedSelector<>).FullName} {Message}", error.Message);
        Assert.Equal("openGenericSelectorType", error.ParamName);
        Assert.False(SelectorRegistry.IsRegistered(TestUnsignedSelector<object>.Token));
    }

    [Fact]
    public void Register_RejectsANonGenericSelectorWithoutSignatures()
    {
        var error = Assert.Throws<ArgumentException>(() =>
            SelectorRegistry.Register(TestUnsignedSelector<object>.Token, null, typeof(TestUnsignedSelector)));

        Assert.StartsWith($"The provided type {typeof(TestUnsignedSelector).FullName} {Message}", error.Message);
        Assert.Equal("nonGenericSelectorType", error.ParamName);
        Assert.False(SelectorRegistry.IsRegistered(TestUnsignedSelector<object>.Token));
    }

    [Fact]
    public void ConstructingASelectorWithoutSignatures_Throws()
    {
        var error = Assert.Throws<InvalidOperationException>(() => new TestUnsignedSelector());

        Assert.Equal($"{typeof(TestUnsignedSelector).FullName} {Message}", error.Message);
    }
}
