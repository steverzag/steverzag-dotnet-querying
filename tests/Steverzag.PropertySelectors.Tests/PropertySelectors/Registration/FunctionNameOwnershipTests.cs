using Steverzag.PropertySelectors.ArithmeticSelectors;
using Steverzag.PropertySelectors.Registration;
using System.Linq.Expressions;

namespace Steverzag.PropertySelectors.Tests.Registration;

/// <summary>
/// Decision 077.7: a function name belongs to one registration, whatever its signatures. A built-in's name is taken
/// over only with Replace, names that differ only by case are rejected, and registering the same thing again does
/// nothing. Built-ins that a test takes over are stand-ins registered under test-only names, so the real built-ins
/// stay intact for the tests running in parallel.
/// </summary>
public class FunctionNameOwnershipTests
{
    public class TestItem
    {
        public int A { get; set; } = 5;
    }

    private static IReadOnlyList<FunctionSignature> Constant(int value) =>
    [
        new([], (_, _) => typeof(int), _ => _ => Expression.Constant(value)),
    ];

    private static readonly IReadOnlyList<FunctionSignature> One = Constant(1);
    private static readonly IReadOnlyList<FunctionSignature> Two = Constant(2);

    private static int Evaluate(string text)
    {
        PropertySelector<TestItem> selector = text;
        var parameter = Expression.Parameter(typeof(TestItem), "x");
        var body = SelectorExpressions.CreateMemberAccess(parameter, selector);
        return Expression.Lambda<Func<TestItem, int>>(body, parameter).Compile()(new TestItem());
    }

    [Theory]
    [InlineData("Round")]
    [InlineData("First")]
    [InlineData("Coalesce")]
    public void ABuiltInsName_IsTaken_WhateverTheSignatures(string name)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => SelectorRegistry.Register(name, One));

        Assert.Equal($"'{name}' is a built-in function. Rename yours, or register it with Replace = true to keep it.", exception.Message);
    }

    [Fact]
    public void ABuiltInsName_IsTaken_ByTypesToo()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            SelectorRegistry.Register(SelectorDefaults.MathRound, typeof(TestPipeSumSelector<>), typeof(TestPipeSumSelector)));

        Assert.StartsWith("'Round' is a built-in function.", exception.Message);
    }

    [Fact]
    public void RegisteringTheBuiltInsAgain_DoesNothing()
    {
        var greatest = MathMax.Function;
        SelectorRegistry.Register(greatest.Name, greatest.Signatures, greatest.Options);
        SelectorRegistry.RegisterAssembly(typeof(SelectorRegistry).Assembly);

        Assert.True(SelectorRegistry.TryGetRegistration(greatest.Name, out var registration));
        Assert.Equal(greatest.Signatures, registration.Table!.Signatures);
        Assert.Equal(5, Evaluate("Greatest(A, 1)"));
    }

    [Fact]
    public void Replace_TakesOverABuiltInsName()
    {
        SelectorRegistry.RegisterAsBuiltIn("TestOwnBuiltInReplaced", One);
        Assert.Throws<InvalidOperationException>(() => SelectorRegistry.Register("TestOwnBuiltInReplaced", Two));

        SelectorRegistry.Register("TestOwnBuiltInReplaced", Two, new FunctionOptions { Replace = true });
        SelectorRegistry.Register("TestOwnBuiltInReplaced", Two, new FunctionOptions { Replace = true });
        SelectorRegistry.Register("TestOwnBuiltInReplaced", Two);

        Assert.Equal(2, Evaluate("TestOwnBuiltInReplaced()"));
    }

    [Fact]
    public void Replace_DoesNotTakeOverAnotherRegisteredFunction()
    {
        SelectorRegistry.Register("TestOwnAppFunction", One);

        var exception = Assert.Throws<InvalidOperationException>(() =>
            SelectorRegistry.Register("TestOwnAppFunction", Two, new FunctionOptions { Replace = true }));

        Assert.Equal("The function 'TestOwnAppFunction' is already registered with different signatures or options.", exception.Message);
        Assert.Equal(1, Evaluate("TestOwnAppFunction()"));
    }

    [Fact]
    public void Replace_OnAFreeName_JustRegisters()
    {
        SelectorRegistry.Register("TestOwnFreeName", Two, new FunctionOptions { Replace = true });

        Assert.Equal(2, Evaluate("TestOwnFreeName()"));
    }

    [Theory]
    [InlineData("round", "Round")]
    [InlineData("ROUND", "Round")]
    [InlineData("testOwnCased", "TestOwnCased")]
    public void ANameThatDiffersOnlyByCase_IsRejected(string name, string registered)
    {
        SelectorRegistry.Register("TestOwnCased", One);

        var exception = Assert.Throws<InvalidOperationException>(() => SelectorRegistry.Register(name, Two));

        Assert.Equal($"'{name}' differs from the registered function '{registered}' only by case. Function names are case-sensitive, so two can't differ only by case.", exception.Message);
    }

}
