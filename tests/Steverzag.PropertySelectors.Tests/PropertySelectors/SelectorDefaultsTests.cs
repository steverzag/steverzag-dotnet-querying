using Steverzag.PropertySelectors;
using Steverzag.PropertySelectors.Registration;

namespace Steverzag.PropertySelectors.Tests;

public class SelectorDefaultsTests
{
    private static IEnumerable<string> FunctionNames() =>
        typeof(SelectorDefaults)
            .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string) && f.Name != nameof(SelectorDefaults.PropertyDelimiter))
            .Select(f => (string)f.GetValue(null)!);

    [Theory]
    [InlineData(nameof(SelectorDefaults.CountAggregateFunction), "Count")]
    [InlineData(nameof(SelectorDefaults.AvgAggregateFunction), "Average")]
    [InlineData(nameof(SelectorDefaults.ElementAtIndex), "ElementAt")]
    [InlineData(nameof(SelectorDefaults.OrderDescending), "OrderByDescending")]
    [InlineData(nameof(SelectorDefaults.ThenOrderByAscending), "ThenBy")]
    [InlineData(nameof(SelectorDefaults.MathMax), "Greatest")]
    [InlineData(nameof(SelectorDefaults.MathMin), "Least")]
    [InlineData(nameof(SelectorDefaults.MaxAggregateFunction), "Max")]
    [InlineData(nameof(SelectorDefaults.DateDiffDays), "DiffDays")]
    [InlineData(nameof(SelectorDefaults.DateUtcNowOffset), "UtcNowOffset")]
    [InlineData(nameof(SelectorDefaults.DateTimeLiteral), "DateTime")]
    [InlineData(nameof(SelectorDefaults.Coalesce), "Coalesce")]
    public void Constants_HoldTheFunctionNames(string field, string name)
    {
        Assert.Equal(name, typeof(SelectorDefaults).GetField(field)!.GetValue(null));
    }

    [Fact]
    public void EveryFunctionName_IsAnIdentifier()
    {
        Assert.All(FunctionNames(), name => Assert.Matches("^[A-Z][A-Za-z0-9]*$", name));
    }

    [Fact]
    public void EveryFunctionName_IsRegistered()
    {
        var registered = SelectorRegistry.Snapshot().Select(entry => entry.Token).ToHashSet();

        Assert.All(FunctionNames(), name => Assert.Contains(name, registered));
    }

    [Fact]
    public void AllConstants_ShouldBeUnique()
    {
        var names = FunctionNames().ToList();

        Assert.Equal(names.Count, names.Distinct().Count());
    }
}
