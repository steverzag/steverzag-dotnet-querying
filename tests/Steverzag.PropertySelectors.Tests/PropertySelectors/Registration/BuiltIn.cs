using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.Tests;

/// <summary>Builds and recognizes built-in functions, which are registered from tables rather than selector types.</summary>
internal static class BuiltIn
{
    public static TableFunctionSelector Create(BuiltInFunction function, List<PropertySelector>? parameters = null)
        => new(function.Name, parameters ?? [], Table(function));

    public static TableFunctionSelector<T> Create<T>(BuiltInFunction function, List<PropertySelector>? parameters = null)
        => new(function.Name, parameters ?? [], Table(function));

    public static FunctionPropertySelector AssertIs(BuiltInFunction function, PropertySelector selector)
    {
        var resolved = Assert.IsType<TableFunctionSelector>(selector);
        AssertFrom(function, resolved.PlainValue, resolved.Signature);
        return resolved;
    }

    public static FunctionPropertySelector<T> AssertIs<T>(BuiltInFunction function, PropertySelector selector)
    {
        var resolved = Assert.IsType<TableFunctionSelector<T>>(selector);
        AssertFrom(function, resolved.PlainValue, resolved.Signature);
        return resolved;
    }

    private static void AssertFrom(BuiltInFunction function, string plainValue, FunctionSignature? signature)
    {
        Assert.StartsWith(function.Name + "(", plainValue);
        if (signature is not null)
            Assert.Contains(signature, function.Signatures);
    }

    private static FunctionTable Table(BuiltInFunction function)
    {
        Assert.True(SelectorRegistry.TryGetRegistration(function.Name, out var registration));
        return Assert.IsType<FunctionTable>(registration.Table);
    }
}
