using Steverzag.PropertySelectors.Metadata;

namespace Steverzag.PropertySelectors.Tests.PropertySelectors;

/// <summary><c>Complete</c> with names lists them where a selector starts, and completes what follows one by its type.</summary>
public class NameCompletionTests
{
    private sealed class Line
    {
        public int Quantity { get; set; }
        public List<int> Parts { get; set; } = [];
    }

    private sealed class Other { public int Id { get; set; } }

    private static readonly SelectorNames Names = SelectorNames.Empty
        .AddValue("total", 10)
        .AddValue("label", "x")
        .Add("double", (Line line) => line.Quantity * 2m);

    [Theory]
    [InlineData("")]
    [InlineData(":t")]
    [InlineData("Quantity / ")]
    [InlineData("Coalesce(")]
    public void AreListed_WhereASelectorStarts(string text)
    {
        var next = SelectorPolicy.All.Complete<Line>(text, Names);

        Assert.Equal([new("double", ":double", typeof(decimal)), new("label", ":label", typeof(string)), new NameContinuation("total", ":total", typeof(int))], next.Names);
        Assert.Empty(SelectorPolicy.All.Complete<Line>(text).Names);
    }

    [Fact]
    public void AfterAName_ItsTypeDecides()
    {
        Assert.Equal(typeof(string), SelectorPolicy.All.Complete<Line>(":label|", Names).ChainType);
        Assert.Contains(SelectorPolicy.All.Complete(typeof(Line), ":label|", Names).Functions, f => f.Function.Name == "Trim");
        Assert.Empty(SelectorPolicy.All.Complete<Line>(":label|", Names).Names);
        Assert.Throws<SelectorParseException>(() => SelectorPolicy.All.Complete<Line>(":nope|", Names));
        Assert.Throws<SelectorParseException>(() => SelectorPolicy.All.Complete<Line>(":label|"));
    }

    [Fact]
    public void ANameOfAnotherRow_IsLeftOut()
    {
        Assert.Equal(["label", "total"], SelectorPolicy.All.Complete<Other>("", Names).Names.Select(n => n.Name));
        Assert.Equal(["label", "total"], SelectorPolicy.All.Complete<Line>("Parts|Sum(", Names).Names.Select(n => n.Name));
    }
}
